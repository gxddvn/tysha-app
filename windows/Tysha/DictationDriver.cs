using System;
using System.Collections.Concurrent;
using System.Threading;
using TyshaCore;

namespace Tysha
{
    /// <summary>
    /// Carries out the steps of the logic one by one, writes them to the log and keeps the mark on the disk in step. The same
    /// as DictationDriver.swift, with the same lines in the log, so that scripts/log-summary.py reads both.
    ///
    /// The logic lives on one thread of its own, where everything that happens is queued, as on the main actor of the Mac.
    /// A command with Discord runs on the thread of Discord; meanwhile this thread goes on hearing the microphone, a pause
    /// or a stop, and tells the logic at once, like the Mac does.
    /// </summary>
    internal sealed class DictationDriver
    {
        private readonly DiscordHeadphones discord;
        private readonly TurnedOffMark mark;
        private readonly PauseMark pauseMark;
        private readonly DictationLogic logic;
        private readonly Action onQuit;
        private readonly double removeMarkAgainSeconds;
        private readonly SteadyClock clock = new SteadyClock();
        private readonly BlockingCollection<Action> work = new BlockingCollection<Action>();
        private readonly Thread thread;
        private bool isBusy;
        private double? wakeAt;
        /// <summary>When to try again to remove a mark that could not be removed. On Windows another program, such as an
        /// antivirus, may hold the file for a moment, and a mark left behind would make the next run press.</summary>
        private double? removeMarkAt;
        /// <summary>What the log already says about Discord. A state that stays unknown gives one line, not one every
        /// second.</summary>
        private string lastLine = "";
        private HeadphonesState lastSeen = HeadphonesState.Off;
        /// <summary>Until a look has shown that Discord runs as administrator.</summary>
        private bool canReachDiscord = true;
        private bool isMicrophoneVisible = true;
        private Status? lastStatus;

        /// <param name="folder">Where the marks are.</param>
        /// <param name="onQuit">Ends the program, with the status 0. Called on the thread of the logic.</param>
        /// <exception cref="Exception">The mark of the last run is there but cannot be read: then it must stay.</exception>
        public DictationDriver(Settings settings, string folder, DiscordHeadphones discord, Action onQuit)
        {
            this.discord = discord;
            this.onQuit = onQuit;
            removeMarkAgainSeconds = settings.CheckIntervalSeconds;
            mark = new TurnedOffMark(folder);
            pauseMark = new PauseMark(folder);
            var age = mark.AgeSeconds();
            logic = new DictationLogic(settings, age, pauseMark.IsThere, clock.Seconds);
            if (logic.IsPaused) Log.Write("still paused by the owner since an earlier run");
            if (age is double seconds)
            {
                var decision = logic.IsTurnedOffByTysha ? "will put them back" : "too long ago, leaving them as they are";
                Log.Write($"the last run turned the headphones off, seen so {(int)seconds} s ago: {decision}");
            }
            UpdateMark();
            thread = new Thread(Run) { IsBackground = true, Name = "logic" };
        }

        /// <summary>Gets the status whenever it changes, on the thread of the logic. For the menu of DM-APP-005.</summary>
        public Action<Status> OnStatus { get; set; } = _ => { };

        /// <summary>Set right before the program ends by <see cref="Quit"/>.</summary>
        public ManualResetEvent Stopped { get; } = new ManualResetEvent(false);

        /// <summary>Call it after the microphone listener has looked for the first time: a dictation may be going on
        /// already.</summary>
        public void Start()
        {
            thread.Start();
            Post(() =>
            {
                discord.KeepReady();
                Proceed();
            });
        }

        public void Claude(ListeningChange change) => Post(() =>
        {
            lastLine = "";
            logic.Claude(change, clock.Seconds);
            Proceed();
        });

        public void Pause() => Post(() =>
        {
            Log.Write("paused by the owner, will turn nothing off");
            lastLine = "";
            logic.Pause(clock.Seconds);
            try
            {
                pauseMark.Save();
            }
            catch (Exception failure)
            {
                Log.Write($"problem: cannot save the pause, it will end with this run, {failure.Message}");
            }
            Proceed();
        });

        public void Resume() => Post(() =>
        {
            Log.Write("resumed by the owner");
            lastLine = "";
            logic.Resume(clock.Seconds);
            try
            {
                pauseMark.Remove();
            }
            catch (Exception failure)
            {
                Log.Write($"problem: cannot remove the pause, the next run will be paused, {failure.Message}");
            }
            Proceed();
        });

        /// <summary>Only for the status.</summary>
        public void Microphone(bool isVisible) => Post(() =>
        {
            isMicrophoneVisible = isVisible;
            TellStatus();
        });

        /// <summary>Only for the status: each look at Discord tells whether Windows lets Tysha reach it.</summary>
        public void Seen(DiscordReading reading) => Post(() =>
        {
            Learn(reading.Headphones);
            TellStatus();
        });

        /// <summary>Puts the headphones back, if that is needed and possible, and ends the program.</summary>
        public void Quit() => Post(() =>
        {
            logic.Quit();
            Proceed();
        });

        public Status Status => logic.Status(canReachDiscord, isMicrophoneVisible, lastStatus?.Message);

        private void Post(Action action) => work.Add(action);

        private void Run()
        {
            while (true)
            {
                var timeout = Timeout.Infinite;
                var at = wakeAt is double wake ? Math.Min(wake, removeMarkAt ?? wake) : removeMarkAt;
                if (at is double moment) timeout = (int)Math.Min(int.MaxValue, Math.Max(0, Math.Ceiling((moment - clock.Seconds) * 1000)));
                if (work.TryTake(out var action, timeout))
                {
                    Do(action);
                    continue;
                }
                if (removeMarkAt is double remove && remove <= clock.Seconds && !isBusy) Do(UpdateMark);
                // The time that the logic waited for may have come: if not, it says to wait again.
                wakeAt = null;
                Do(Proceed);
            }
        }

        /// <summary>The thread must go on whatever happens: it alone can put the headphones back.</summary>
        private static void Do(Action action)
        {
            try
            {
                action();
            }
            catch (Exception unexpected)
            {
                Log.Write($"problem: {unexpected.Message}");
            }
        }

        private void Proceed()
        {
            try
            {
                if (isBusy) return;
                wakeAt = null;
                var step = logic.NextStep(clock.Seconds);
                switch (step.Kind)
                {
                    case StepKind.Rest:
                        break;
                    case StepKind.Wait:
                        wakeAt = step.Until;
                        break;
                    case StepKind.TurnOff:
                        CarryOut(() => Command(HeadphonesCommand.TurnOff), result =>
                        {
                            logic.TurnedOff(result, clock.Seconds);
                            lastSeen = HeadphonesState.Off;
                            Learn(result);
                            Write($"turn off: {result}{HandsOff}");
                        });
                        break;
                    case StepKind.Look:
                        CarryOut(Read, headphones =>
                        {
                            logic.Looked(headphones, clock.Seconds);
                            Learn(headphones);
                            WriteIfNew(headphones);
                            if (headphones == HeadphonesState.Off) RenewMark();
                        });
                        break;
                    case StepKind.Check:
                        CarryOut(Read, headphones =>
                        {
                            logic.Checked(headphones, clock.Seconds);
                            Learn(headphones);
                        });
                        break;
                    case StepKind.TurnOn:
                        CarryOut(() => Command(HeadphonesCommand.TurnOn), result =>
                        {
                            logic.TurnedOn(result, clock.Seconds);
                            Learn(result);
                            Write($"turn on: {result}");
                        });
                        break;
                    case StepKind.Quit:
                        Log.Write("Tysha stopped");
                        Stopped.Set();
                        onQuit();
                        break;
                }
            }
            finally
            {
                // At the end: the next step itself may end the dictation.
                TellStatus();
            }
        }

        /// <summary>Runs the step with Discord on another thread and comes back here with its answer. Until then no other step
        /// starts.</summary>
        private void CarryOut<T>(Func<T> inDiscord, Action<T> after)
        {
            isBusy = true;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                var answer = inDiscord();
                Post(() =>
                {
                    try
                    {
                        after(answer);
                        UpdateMark();
                    }
                    catch (Exception unexpected)
                    {
                        Log.Write($"problem: {unexpected.Message}");
                    }
                    isBusy = false;
                    Proceed();
                });
            });
        }

        // In Discord. These never throw: what went wrong is an answer the logic knows.

        /// <summary>
        /// One command. The mark appears right before the press. If the command takes longer than DiscordHeadphones waits,
        /// which only something stuck does, it may still be going on: then it must not press any more, or the logic would
        /// not know that it did.
        /// </summary>
        private HeadphonesResult Command(HeadphonesCommand command)
        {
            var gate = new object();
            var isAbandoned = false;
            var isPressing = false;
            Action beforePress = () =>
            {
                lock (gate)
                {
                    if (isAbandoned) throw new OperationCanceledException("the command was given up");
                    if (command == HeadphonesCommand.TurnOff) mark.Save();
                    isPressing = true;
                }
            };
            try
            {
                return command == HeadphonesCommand.TurnOff ? discord.TurnOff(beforePress) : discord.TurnOn(beforePress);
            }
            catch (Exception failure)
            {
                Log.Write($"problem: {Describe(failure)}");
                var notAnswering = HeadphonesState.Unknown(UnknownReason.DiscordNotAnswering);
                lock (gate)
                {
                    isAbandoned = true;
                    return isPressing ? HeadphonesResult.NotConfirmed(notAnswering)
                        : HeadphonesResult.LeftAlone(LeaveAloneReason.Unknown(UnknownReason.DiscordNotAnswering));
                }
            }
        }

        private HeadphonesState Read()
        {
            try
            {
                return discord.Read().Headphones;
            }
            catch (Exception failure)
            {
                Log.Write($"problem: {Describe(failure)}");
                return HeadphonesState.Unknown(UnknownReason.DiscordNotAnswering);
            }
        }

        private static string Describe(Exception failure) =>
            failure.InnerException is Exception inner ? $"{failure.Message}: {inner.Message}" : failure.Message;

        // Whether Windows lets Tysha reach Discord

        private void Learn(HeadphonesResult result)
        {
            if (result.Kind == HeadphonesResultKind.NotConfirmed) Learn(result.State!);
            else if (result.Kind == HeadphonesResultKind.LeftAlone && result.Reason!.Kind == LeaveAloneKind.Unknown)
                Learn(HeadphonesState.Unknown(result.Reason.Reason!.Value));
            else canReachDiscord = true;
        }

        /// <summary>Only a Discord that runs as administrator is out of reach; a closed one is not. Behind a locked screen
        /// nothing is known, so what was known before still counts.</summary>
        private void Learn(HeadphonesState headphones)
        {
            if (headphones.Reason == UnknownReason.DiscordElevated) canReachDiscord = false;
            else if (headphones.Reason != UnknownReason.ScreenLocked) canReachDiscord = true;
        }

        private void TellStatus()
        {
            var status = Status;
            if (status != lastStatus) OnStatus(status);
            lastStatus = status;
        }

        // The mark

        /// <summary>It appears in a command, right before the press. Here it only goes away, and never while a step is going
        /// on.</summary>
        private void UpdateMark()
        {
            removeMarkAt = null;
            if (logic.IsTurnedOffByTysha) return;
            try
            {
                mark.Remove();
            }
            catch (Exception failure)
            {
                Write($"problem: cannot remove the mark, {failure.Message}");
                removeMarkAt = clock.Seconds + removeMarkAgainSeconds;
            }
        }

        private void RenewMark()
        {
            if (!logic.IsTurnedOffByTysha) return;
            try
            {
                mark.Save();
            }
            catch (Exception failure)
            {
                Write($"problem: cannot renew the mark, {failure.Message}");
            }
        }

        // The log

        private void Write(string line)
        {
            if (line != lastLine) Log.Write(line);
            lastLine = line;
        }

        private void WriteIfNew(HeadphonesState headphones)
        {
            if (headphones == lastSeen) return;
            lastSeen = headphones;
            Log.Write($"look: {headphones}{HandsOff}");
        }

        private string HandsOff =>
            logic.Phase == DictationPhase.HandsOff ? ". The owner's choice, so hands off until the end of the dictation" : "";
    }
}
