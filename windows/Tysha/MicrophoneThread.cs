using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading;
using TyshaCore;

namespace Tysha
{
    /// <summary>
    /// Looks at the microphone at launch, after every event and once a second in case an event never came, like the timer and
    /// the events of MicrophoneListener.swift. All of it on one thread of its own, in the multithreaded apartment that the
    /// audio sessions of Windows need. Events only wake it: several in a row give one look.
    ///
    /// Every callback comes from this thread, one at a time. Where to pass them on is decided by DM-CORE-007.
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
        private readonly AutoResetEvent wake = new AutoResetEvent(false);
        private readonly ManualResetEvent stop = new ManualResetEvent(false);
        private Thread? thread;

        /// <param name="onEvent">For the diagnosis: when and what Windows said. Called on this thread before the look that the
        /// event caused, never on a thread of Windows, which must not wait for a console.</param>
        /// <param name="afterLook">For the diagnosis: called on this thread after each look.</param>
        public MicrophoneThread(
            Settings settings,
            Action<ListeningChange, LookSource> onChange,
            Action<bool> onVisible,
            Action<string> onProblem,
            Action<DateTime, string>? onEvent = null,
            Action<AudioSessions, LookSource>? afterLook = null,
            bool watchEverySession = false)
        {
            this.settings = settings;
            this.onChange = onChange;
            this.onVisible = onVisible;
            this.onProblem = onProblem;
            this.onEvent = onEvent;
            this.afterLook = afterLook;
            this.watchEverySession = watchEverySession;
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
            var sessions = new AudioSessions(settings, what =>
            {
                if (onEvent != null) events.Enqueue(Tuple.Create(DateTime.Now, what));
                wake.Set();
            }, onProblem, watchEverySession);
            try
            {
                var listener = new MicrophoneListener(sessions, onChange, onVisible, onProblem);
                Look(listener, sessions, LookSource.Launch);

                var interval = TimeSpan.FromSeconds(settings.PollIntervalSeconds);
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
                    sessions.Dispose();
                }
                catch (Exception unexpected)
                {
                    Tell($"cannot unsubscribe from Windows: {AudioSessions.Describe(unexpected)}");
                }
            }
        }

        private void Look(MicrophoneListener listener, AudioSessions sessions, LookSource why)
        {
            try
            {
                while (events.TryDequeue(out var told)) onEvent?.Invoke(told.Item1, told.Item2);
                listener.Look(why);
                afterLook?.Invoke(sessions, why);
            }
            catch (Exception unexpected)
            {
                // The thread must go on: the next look may succeed.
                Tell($"the look failed: {AudioSessions.Describe(unexpected)}");
            }
        }

        /// <summary>An exception from here would end the whole program, so a problem with telling a problem stays here.</summary>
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
