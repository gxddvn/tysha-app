using System;
using System.Collections.Generic;
using System.Linq;
using TyshaCore;
using Xunit;

namespace TyshaCore.Tests
{
    /// <summary>Discord with two buttons and an owner who presses them. The same as PretendDiscord in Simulation.swift.</summary>
    public sealed class PretendDiscord
    {
        public bool HeadphonesAreOff { get; private set; }

        /// <summary>What the owner has chosen for the headphones. In the end it must be so, whatever Tysha did in
        /// between.</summary>
        public bool OwnerWantsThemOff { get; private set; }

        public bool MicrophoneIsOffByHand { get; set; }
        public bool IsInVoice { get; set; } = true;

        /// <summary>While it is not null, Tysha cannot tell the state.</summary>
        public UnknownReason? Unknown { get; set; }

        /// <summary>Presses go nowhere until it is set back.</summary>
        public bool IsDeaf { get; set; }

        public int PressesByTysha { get; private set; }

        public void OwnerPressesHeadphones()
        {
            HeadphonesAreOff = !HeadphonesAreOff;
            OwnerWantsThemOff = HeadphonesAreOff;
        }

        public void PressByTysha()
        {
            PressesByTysha++;
            if (!IsDeaf) HeadphonesAreOff = !HeadphonesAreOff;
        }

        /// <summary>The same two switches that the real window shows.</summary>
        public DiscordReading Reading
        {
            get
            {
                if (Unknown is UnknownReason reason) return new DiscordReading(reason);
                var microphoneIsOff = HeadphonesAreOff || MicrophoneIsOffByHand;
                return new DiscordReading(
                    new[] { new ButtonSigns(microphoneIsOff, microphoneIsOff), new ButtonSigns(HeadphonesAreOff, HeadphonesAreOff) },
                    IsInVoice);
            }
        }
    }

    public enum CrashPoint
    {
        BeforeMark,
        BeforePress,
        AfterPress,
    }

    /// <summary>
    /// Claude, Discord, the disk and Tysha itself, with a clock that goes only when a test says so. The same as Simulation.swift:
    /// a case is added there and here together. Tysha here is the real logic with the real decision about a press. Only the
    /// waiting is pretended.
    /// </summary>
    public sealed class Simulation
    {
        public static readonly CrashPoint[] CrashPoints = { CrashPoint.BeforeMark, CrashPoint.BeforePress, CrashPoint.AfterPress };

        private bool claudeIsListening;
        private DictationStep? stepGoingOn;
        private double stepEndsAt;

        public PretendDiscord Discord { get; } = new PretendDiscord();

        /// <summary>When the mark on the disk was saved, null when there is none.</summary>
        public double? MarkSavedAt { get; private set; }

        /// <summary>The other file: the owner has paused Tysha.</summary>
        public bool IsPausedOnDisk { get; private set; }

        public bool DiskIsFull { get; set; }

        /// <summary>How often Tysha has looked whether its trouble is over.</summary>
        public int Checks { get; private set; }

        /// <summary>Every message the owner has seen, one after another, as DictationDriver shows them.</summary>
        public List<StatusMessage> Shown { get; } = new List<StatusMessage>();

        /// <summary>Where Tysha crashes the next time it is about to press. crashPoint on the Mac.</summary>
        public CrashPoint? CrashAt { get; set; }

        public DictationLogic? Logic { get; private set; }

        public double Now { get; private set; } = 1000.0;

        /// <summary>The real ones usually take about as long, and up to a few seconds when Discord is slow.</summary>
        public double StepSeconds { get; set; } = 0.1;

        public bool IsRunning => Logic != null;
        public DictationPhase? Phase => Logic?.Phase;

        /// <summary>What the owner sees in the end: everything is as they left it, and nothing is left on the disk.</summary>
        public bool IsAsTheOwnerLeftIt => Discord.HeadphonesAreOff == Discord.OwnerWantsThemOff && MarkSavedAt == null;

        // What happens

        public void LaunchTysha()
        {
            var age = Now - MarkSavedAt;
            var logic = new DictationLogic(new Settings(), age, IsPausedOnDisk, Now);
            if (!logic.IsTurnedOffByTysha) MarkSavedAt = null;
            if (claudeIsListening) logic.Claude(ListeningChange.Started, Now);
            Logic = logic;
            Wait(0);
        }

        public void KillTysha()
        {
            Logic = null;
            stepGoingOn = null;
        }

        public void QuitTysha()
        {
            Logic?.Quit();
            Wait(5);
        }

        public void PauseTysha()
        {
            IsPausedOnDisk = true;
            Logic?.Pause(Now);
            Wait(0);
        }

        public void ResumeTysha()
        {
            IsPausedOnDisk = false;
            Logic?.Resume(Now);
            Wait(0);
        }

        public void ClaudeStarts()
        {
            claudeIsListening = true;
            Logic?.Claude(ListeningChange.Started, Now);
            Wait(0);
        }

        public void ClaudeStops()
        {
            claudeIsListening = false;
            Logic?.Claude(ListeningChange.Stopped, Now);
            Wait(0);
        }

        public void Dictate(double seconds)
        {
            ClaudeStarts();
            Wait(seconds);
            ClaudeStops();
        }

        public void ClockJumps(double seconds)
        {
            MarkSavedAt -= seconds;
        }

        /// <summary>Does the same as DictationDriver: one step at a time, and the mark goes away only between steps.</summary>
        public void Wait(double seconds)
        {
            var end = Now + seconds;
            while (Logic != null)
            {
                if (stepGoingOn is DictationStep going)
                {
                    if (stepEndsAt > end) break;
                    Now = Math.Max(Now, stepEndsAt);
                    stepGoingOn = null;
                    Finish(going);
                    continue;
                }
                var step = Logic.NextStep(Now);
                Show();
                if (step.Kind == StepKind.Wait)
                {
                    if (step.Until > end) break;
                    Assert.True(step.Until > Now, "Tysha would never wake up");
                    Now = Math.Max(Now + 0.001, step.Until);
                }
                else if (step.Kind == StepKind.Rest)
                {
                    break;
                }
                else if (step.Kind == StepKind.Quit)
                {
                    Logic = null;
                }
                else
                {
                    stepGoingOn = step;
                    stepEndsAt = Now + StepSeconds;
                }
            }
            Now = Math.Max(Now, end);
        }

        private void Show()
        {
            if (Logic == null) return;
            var message = Logic.Status(true, before: Shown.LastOrDefault()).Message;
            if (message != Shown.LastOrDefault()) Shown.Add(message);
        }

        // What Tysha does

        private void Finish(DictationStep step)
        {
            switch (step.Kind)
            {
                case StepKind.TurnOff:
                {
                    if (!(CarryOut(HeadphonesCommand.TurnOff) is HeadphonesResult result)) return;
                    Logic?.TurnedOff(result, Now);
                    break;
                }
                case StepKind.TurnOn:
                {
                    if (!(CarryOut(HeadphonesCommand.TurnOn) is HeadphonesResult result)) return;
                    Logic?.TurnedOn(result, Now);
                    break;
                }
                case StepKind.Check:
                    Checks++;
                    Logic?.Checked(Discord.Reading.Headphones, Now);
                    break;
                default:
                {
                    var headphones = Discord.Reading.Headphones;
                    Logic?.Looked(headphones, Now);
                    if (headphones == HeadphonesState.Off && Logic?.IsTurnedOffByTysha == true) MarkSavedAt = Now;
                    break;
                }
            }
            if (Logic?.IsTurnedOffByTysha == false) MarkSavedAt = null;
        }

        /// <returns>Null when Tysha has crashed.</returns>
        private HeadphonesResult? CarryOut(HeadphonesCommand command)
        {
            if (command.Decision(Discord.Reading).LeaveAloneReason is LeaveAloneReason reason) return HeadphonesResult.LeftAlone(reason);
            if (Crash(CrashPoint.BeforeMark)) return null;
            if (command == HeadphonesCommand.TurnOff)
            {
                if (DiskIsFull) return HeadphonesResult.LeftAlone(LeaveAloneReason.MarkNotSaved);
                MarkSavedAt = Now;
            }
            if (Crash(CrashPoint.BeforePress)) return null;
            Discord.PressByTysha();
            if (Crash(CrashPoint.AfterPress)) return null;
            var state = Discord.Reading.Headphones;
            return state == command.WantedState() ? HeadphonesResult.Switched(30) : HeadphonesResult.NotConfirmed(state);
        }

        private bool Crash(CrashPoint point)
        {
            if (CrashAt != point) return false;
            CrashAt = null;
            KillTysha();
            return true;
        }

        /// <summary>Arguments for a test that tries every moment: first, first + step, ... up to last, as stride(from:through:by:)
        /// gives them in Swift.</summary>
        public static IEnumerable<double> Moments(double first, double last, double step)
        {
            for (var i = 0; ; i++)
            {
                var moment = first + i * step;
                if (moment > last) yield break;
                yield return moment;
            }
        }

        /// <summary>The same, for [Theory] with [MemberData].</summary>
        public static TheoryData<double> MomentData(double first, double last, double step)
        {
            var data = new TheoryData<double>();
            foreach (var moment in Moments(first, last, step)) data.Add(moment);
            return data;
        }
    }

    /// <summary>
    /// SplitMix64, as SeededRandom in DictationLogicTests.swift, with the numbers in a range and the elements picked the way
    /// Swift picks them (Lemire's method), so that a seed tells the same story on both systems.
    /// </summary>
    public sealed class SeededRandom
    {
        private ulong state;

        public SeededRandom(ulong state)
        {
            this.state = state;
        }

        public ulong Next()
        {
            unchecked
            {
                state += 0x9E3779B97F4A7C15;
                var z = state;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EB;
                return z ^ (z >> 31);
            }
        }

        /// <summary>Int.random(in: 0..&lt;upperBound, using:) in Swift.</summary>
        public int Below(int upperBound)
        {
            var bound = (ulong)upperBound;
            var high = Math.BigMul(Next(), bound, out var low);
            if (low < bound)
            {
                var threshold = unchecked(0 - bound) % bound;
                while (low < threshold) high = Math.BigMul(Next(), bound, out low);
            }
            return (int)high;
        }

        /// <summary>randomElement(using:) in Swift.</summary>
        public T Element<T>(IReadOnlyList<T> elements) => elements[Below(elements.Count)];
    }
}
