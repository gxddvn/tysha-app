using System;
using System.Collections.Generic;

namespace TyshaCore
{
    /// <summary>What made the listener look.</summary>
    public enum LookSource
    {
        Launch,
        Event,
        Poll,
    }

    /// <summary>
    /// A way to see who uses the microphone. Today it is the audio sessions of Windows (AudioSessions.cs); another way, such
    /// as the ConsentStore in the registry, would be one more class behind this interface, and nothing else would change.
    /// </summary>
    public interface IMicrophoneSource
    {
        /// <summary>One look.</summary>
        /// <exception cref="MicrophoneUnreadableException">Windows told nothing at all.</exception>
        MicrophoneReading Read();
    }

    /// <summary>What one look saw.</summary>
    public sealed class MicrophoneReading
    {
        /// <param name="claudeProcesses">One value for each Claude process that exists now: whether it uses a microphone,
        /// null when Windows could not tell. A process that has quit is simply not here.</param>
        /// <param name="problem">Part of the look failed, for example one microphone did not tell its sessions; the values
        /// have a null for it. Null when everything was read.</param>
        public MicrophoneReading(IReadOnlyList<bool?> claudeProcesses, string? problem = null)
        {
            ClaudeProcesses = claudeProcesses;
            Problem = problem;
        }

        public IReadOnlyList<bool?> ClaudeProcesses { get; }
        public string? Problem { get; }
    }

    /// <summary>Windows told nothing about the microphone. The message goes to the log, in English.</summary>
    public sealed class MicrophoneUnreadableException : Exception
    {
        public MicrophoneUnreadableException(string message) : base(message)
        {
        }
    }

    /// <summary>
    /// Tells when Claude starts and stops using the microphone. The same as MicrophoneListener.swift, without its timer:
    /// on Windows the thread that looks lives in the program, so that the way to see the microphone can be replaced and this
    /// part can be tested anywhere. Call <see cref="Look"/> from one thread only.
    /// </summary>
    public sealed class MicrophoneListener
    {
        private readonly IMicrophoneSource source;
        private readonly Action<ListeningChange, LookSource> onChange;
        private readonly Action<bool> onVisible;
        private readonly Action<string> onProblem;
        private readonly ListeningTracker tracker = new ListeningTracker();
        private string? lastFailure;

        /// <param name="onVisible">Whether Windows tells who is using the microphone. May tell the same again.</param>
        public MicrophoneListener(
            IMicrophoneSource source,
            Action<ListeningChange, LookSource> onChange,
            Action<bool> onVisible,
            Action<string> onProblem)
        {
            this.source = source;
            this.onChange = onChange;
            this.onVisible = onVisible;
            this.onProblem = onProblem;
        }

        public bool IsListening => tracker.IsListening;

        public void Look(LookSource why)
        {
            MicrophoneReading reading;
            try
            {
                reading = source.Read();
            }
            catch (MicrophoneUnreadableException failure)
            {
                Failed(failure.Message);
                return;
            }

            // A look that failed in part is still worth its values: a dictation on another microphone is seen, and the
            // nulls keep one from ending. But it is a failure for the status, or a microphone that never answers would
            // keep the headphones off without a word.
            if (reading.Problem != null) Failed(reading.Problem);
            else Succeeded();

            var change = tracker.Update(reading.ClaudeProcesses);
            if (change != null) onChange(change.Value, why);
        }

        private void Failed(string problem)
        {
            // One failure may be only a moment, for example when Windows wakes up.
            if (lastFailure != null) onVisible(false);
            if (problem != lastFailure) onProblem(problem);
            lastFailure = problem;
        }

        private void Succeeded()
        {
            if (lastFailure != null) onVisible(true);
            lastFailure = null;
        }
    }
}
