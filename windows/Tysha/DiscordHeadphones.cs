using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using TyshaCore;

namespace Tysha
{
    /// <summary>A clock that only goes forward.</summary>
    internal sealed class SteadyClock : IClock
    {
        private readonly Stopwatch watch = Stopwatch.StartNew();

        public double Seconds => watch.Elapsed.TotalSeconds;

        public void Sleep(double seconds) => Thread.Sleep(TimeSpan.FromSeconds(seconds));
    }

    /// <summary>
    /// Reads and switches the headphones in Discord, wherever its window is, like DiscordHeadphones.swift. Never raises or
    /// shows it.
    ///
    /// Everything runs on one thread of its own, in the multithreaded apartment that UI Automation wants, one command at a
    /// time: the second one cannot read the state while the first is changing it. Waiting for Discord never stops the
    /// caller's thread from going on with anything but this command.
    /// </summary>
    internal sealed class DiscordHeadphones : IDisposable
    {
        private readonly Settings settings;
        private readonly Action<string> onProblem;
        private readonly Action<UiaDiscord>? configure;
        private readonly Action<DiscordReading>? onReadyLook;
        private readonly BlockingCollection<Action> work = new BlockingCollection<Action>();
        private readonly SteadyClock clock = new SteadyClock();
        private readonly Thread thread;
        private UiaDiscord? way;
        private bool keepingReady;
        private double nextReady;
        private int readyMisses;
        private HashSet<int> readyProcesses = new HashSet<int>();

        /// <param name="onProblem">Called on the thread of Discord.</param>
        /// <param name="configure">For the diagnosis: called on the thread of Discord with the way, before the first
        /// command.</param>
        /// <param name="onReadyLook">What each look of <see cref="KeepReady"/> saw, on the thread of Discord. Only for the
        /// status: whether Windows lets Tysha reach Discord is seen in no other way between dictations.</param>
        public DiscordHeadphones(Settings settings, Action<string> onProblem, Action<UiaDiscord>? configure = null,
            Action<DiscordReading>? onReadyLook = null)
        {
            this.settings = settings;
            this.onProblem = onProblem;
            this.configure = configure;
            this.onReadyLook = onReadyLook;
            thread = new Thread(Run) { IsBackground = true, Name = "discord" };
            thread.SetApartmentState(ApartmentState.MTA);
            thread.Start();
        }

        public DiscordReading Read() => Call(discord =>
        {
            using (var look = discord.Look()) return look.Reading;
        });

        /// <param name="beforePress">Called only when the button is about to be pressed. If it throws, nothing is
        /// pressed.</param>
        public HeadphonesResult TurnOff(Action? beforePress = null) =>
            Call(discord => HeadphonesSwitch.CarryOut(HeadphonesCommand.TurnOff, discord, settings.Discord, clock, beforePress ?? (() => { })));

        /// <param name="beforePress">As for <see cref="TurnOff"/>; the normal run uses it to give up a command that took too
        /// long.</param>
        public HeadphonesResult TurnOn(Action? beforePress = null) =>
            Call(discord => HeadphonesSwitch.CarryOut(HeadphonesCommand.TurnOn, discord, settings.Discord, clock, beforePress ?? (() => { })));

        /// <summary>
        /// Discord builds its buttons only after a question and only while its window is not hidden or minimized; a question
        /// asked while it is hidden counts from the moment its window is shown (DM-RES-003). So every new Discord is asked
        /// early, not when a dictation starts: every ReadyIntervalSeconds, a look while its buttons have not been seen.
        /// </summary>
        public void KeepReady() => work.Add(() =>
        {
            keepingReady = true;
            nextReady = clock.Seconds;
        });

        /// <summary>Runs something on the thread of Discord, between commands, and waits for it, but not for ever: every
        /// question to Discord has its limit, so a minute means that something else is stuck.</summary>
        public T Call<T>(Func<UiaDiscord, T> action)
        {
            // Not disposed: if the wait ends first, the thread of Discord still sets it later.
            var done = new ManualResetEventSlim(false);
            var result = default(T)!;
            Exception? failure = null;
            work.Add(() =>
            {
                try
                {
                    result = action(way!);
                }
                catch (Exception unexpected)
                {
                    failure = unexpected;
                }
                finally
                {
                    done.Set();
                }
            });
            if (!done.Wait(TimeSpan.FromSeconds(CallSeconds))) throw new TimeoutException($"the command with Discord took more than {CallSeconds} s");
            if (failure != null) throw new InvalidOperationException("the command with Discord failed", failure);
            return result;
        }

        private const int CallSeconds = 60;

        public void Dispose()
        {
            work.CompleteAdding();
            thread.Join(TimeSpan.FromSeconds(5));
        }

        private void Run()
        {
            way = new UiaDiscord(settings.Discord, Tell);
            try
            {
                configure?.Invoke(way);
                while (!work.IsCompleted)
                {
                    var wait = keepingReady ? Math.Max(0, nextReady - clock.Seconds) : -1;
                    if (work.TryTake(out var action, wait < 0 ? Timeout.Infinite : (int)Math.Ceiling(wait * 1000)))
                    {
                        action();
                        continue;
                    }
                    if (work.IsCompleted) break;
                    if (keepingReady && clock.Seconds >= nextReady) nextReady = clock.Seconds + GetReady();
                }
            }
            catch (InvalidOperationException) when (work.IsCompleted)
            {
                // Disposed while waiting.
            }
            finally
            {
                way.Dispose();
            }
        }

        /// <summary>Looks only while the buttons of this Discord have not been seen: once they have, Chromium keeps them. A
        /// Discord that does not show them for long is asked less often; a new one at once.</summary>
        /// <returns>Seconds until the next look.</returns>
        private double GetReady()
        {
            var discord = settings.Discord;
            try
            {
                var processes = DiscordSystem.Processes(discord);
                if (!processes.SetEquals(readyProcesses)) readyMisses = 0;
                readyProcesses = processes;
                if (processes.Count == 0)
                {
                    TellReady(new DiscordReading(UnknownReason.DiscordNotRunning));
                    return discord.ReadyIntervalSeconds;
                }
                if (way!.ReadyProcess is int ready && processes.Contains(ready))
                {
                    readyMisses = 0;
                    return discord.ReadyIntervalSeconds;
                }
                using (var look = way.Look()) TellReady(look.Reading);
                if (way.ReadyProcess != null)
                {
                    readyMisses = 0;
                    return discord.ReadyIntervalSeconds;
                }
            }
            catch (Exception unexpected)
            {
                Tell($"cannot look for Discord: {unexpected.Message}");
            }
            readyMisses = Math.Min(readyMisses + 1, 10);
            return Math.Min(discord.ReadyIntervalSeconds * Math.Pow(2, readyMisses - 1), discord.ReadyMaximumIntervalSeconds);
        }

        private void TellReady(DiscordReading reading)
        {
            try
            {
                onReadyLook?.Invoke(reading);
            }
            catch (Exception unexpected)
            {
                Tell($"cannot pass on what Discord showed: {unexpected.Message}");
            }
        }

        /// <summary>A problem with telling a problem must not end the thread.</summary>
        private void Tell(string problem)
        {
            try
            {
                onProblem(problem);
            }
            catch
            {
                // Nowhere else to tell it.
            }
        }
    }
}
