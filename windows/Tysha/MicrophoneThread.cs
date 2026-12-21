using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading;
using TyshaCore;

namespace Tysha
{
    /// <summary>Opens the way to see the microphone, on the thread of the microphone. Tysha.exe has only one, the audio sessions
    /// of Windows; the check on GitHub, which has no microphone, compiles another one into a program of its own.</summary>
    /// <param name="onEvent">Wakes the thread for a look, from any thread.</param>
    internal delegate IMicrophoneSource MicrophoneOpener(Action<string> onEvent, Action<string> onProblem);

    /// <summary>
    /// Looks at the microphone at launch, after every event and once a second in case an event never came, like the timer and
    /// the events of MicrophoneListener.swift. All of it on one thread of its own, in the multithreaded apartment that the
    /// audio sessions of Windows need. Events only wake it: several in a row give one look.
    ///
    /// Every callback comes from this thread, one at a time. The normal run passes them on to DictationDriver.
    /// </summary>
    internal sealed class MicrophoneThread : IDisposable
    {
        private readonly Settings settings;
        private readonly Action<ListeningChange, LookSource> onChange;
        private readonly Action<bool> onVisible;
        private readonly Action<string> onProblem;
        private readonly Action<DateTime, string>? onEvent;
        private readonly ConcurrentQueue<Tuple<DateTime, string>> events = new ConcurrentQueue<Tuple<DateTime, string>>();
        private readonly Action<AudioSessions, LookSource>? afterLook;
        private readonly bool watchEverySession;
        private readonly Action? onFirstLook;
        private readonly MicrophoneOpener? open;
        private readonly AutoResetEvent wake = new AutoResetEvent(false);
        private readonly ManualResetEvent stop = new ManualResetEvent(false);
        private Thread? thread;

        /// <param name="onEvent">For the diagnosis: when and what Windows said. Called on this thread before the look that the
        /// event caused, never on a thread of Windows, which must not wait for a console.</param>
        /// <param name="afterLook">For the diagnosis: called on this thread after each look of the audio sessions.</param>
        /// <param name="onFirstLook">Called once, after the look at launch, even if it failed.</param>
        /// <param name="open">The way to see the microphone; the audio sessions of Windows when null.</param>
        public MicrophoneThread(
            Settings settings,
            Action<ListeningChange, LookSource> onChange,
            Action<bool> onVisible,
            Action<string> onProblem,
            Action<DateTime, string>? onEvent = null,
            Action<AudioSessions, LookSource>? afterLook = null,
            bool watchEverySession = false,
            Action? onFirstLook = null,
            MicrophoneOpener? open = null)
        {
            this.settings = settings;
            this.onChange = onChange;
            this.onVisible = onVisible;
            this.onProblem = onProblem;
            this.onEvent = onEvent;
            this.afterLook = afterLook;
            this.watchEverySession = watchEverySession;
            this.onFirstLook = onFirstLook;
            this.open = open;
        }

        public void Start()
        {
            thread = new Thread(Run) { IsBackground = true, Name = "microphone" };
            thread.SetApartmentState(ApartmentState.MTA);
            thread.Start();
        }

        /// <summary>Unsubscribes from Windows and ends the thread.</summary>
        public void Dispose()
        {
            stop.Set();
            thread?.Join(TimeSpan.FromSeconds(5));
        }

        private void Run()
        {
            Action<string> wakeUp = what =>
            {
                if (onEvent != null) events.Enqueue(Tuple.Create(DateTime.Now, what));
                wake.Set();
            };
            var interval = TimeSpan.FromSeconds(settings.PollIntervalSeconds);
            IMicrophoneSource? sessions = null;
            var hasFailed = false;
            while (sessions == null)
            {
                try
                {
                    sessions = open != null ? open(wakeUp, onProblem) : new AudioSessions(settings, wakeUp, onProblem, watchEverySession);
                }
                catch (Exception unexpected)
                {
                    // At login the audio of Windows may not be ready yet. Without it nothing can be seen, but the headphones
                    // that the last run left off must still come back, and the owner must see that the microphone is not
                    // visible, as on the Mac. Told once, tried again once a second.
                    if (!hasFailed)
                    {
                        Tell($"cannot see the microphone at all, trying again every second: {AudioSessions.Describe(unexpected)}");
                        Safely(() => onVisible(false));
                        onFirstLook?.Invoke();
                        hasFailed = true;
                    }
                    if (stop.WaitOne(interval)) return;
                }
            }
            try
            {
                var listener = new MicrophoneListener(sessions, onChange, onVisible, onProblem);
                Look(listener, sessions, hasFailed ? LookSource.Poll : LookSource.Launch);
                if (!hasFailed) onFirstLook?.Invoke();

                var clock = Stopwatch.StartNew();
                var nextPoll = interval;
                var handles = new WaitHandle[] { stop, wake };
                while (true)
                {
                    var wait = nextPoll - clock.Elapsed;
                    if (wait < TimeSpan.Zero) wait = TimeSpan.Zero;
                    var which = WaitHandle.WaitAny(handles, wait);
                    if (which == 0) break;
                    if (which == 1)
                    {
                        Look(listener, sessions, LookSource.Event);
                    }
                    else
                    {
                        Look(listener, sessions, LookSource.Poll);
                        nextPoll += interval;
                        // After a long sleep of Windows: one poll, not all the missed ones.
                        if (nextPoll < clock.Elapsed) nextPoll = clock.Elapsed + interval;
                    }
                }
            }
            finally
            {
                try
                {
                    (sessions as IDisposable)?.Dispose();
                }
                catch (Exception unexpected)
                {
                    Tell($"cannot unsubscribe from Windows: {AudioSessions.Describe(unexpected)}");
                }
            }
        }

        private void Look(MicrophoneListener listener, IMicrophoneSource source, LookSource why)
        {
            try
            {
                while (events.TryDequeue(out var told)) onEvent?.Invoke(told.Item1, told.Item2);
                listener.Look(why);
                if (source is AudioSessions sessions) afterLook?.Invoke(sessions, why);
            }
            catch (Exception unexpected)
            {
                // The thread must go on: the next look may succeed.
                Tell($"the look failed: {AudioSessions.Describe(unexpected)}");
            }
        }

        /// <summary>An exception from here would end the whole program, so a problem with telling a problem stays here.</summary>
        private void Tell(string problem) => Safely(() => onProblem(problem));

        private static void Safely(Action action)
        {
            try
            {
                action();
            }
            catch
            {
                // Nowhere else to tell it.
            }
        }
    }
}
