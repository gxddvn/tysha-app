using System.Collections.Generic;

namespace TyshaCore
{
    public enum ListeningChange
    {
        Started,
        Stopped,
    }

    /// <summary>
    /// Turns what Windows says about Claude's separate processes into one answer: is Claude listening. The same as
    /// ListeningTracker.swift.
    ///
    /// Changes are reported as they come. A microphone that blinks at the start of a dictation gives Started, Stopped,
    /// Started: waiting it out is not this type's job.
    /// </summary>
    public sealed class ListeningTracker
    {
        public bool IsListening { get; private set; }

        /// <param name="microphoneUse">One value for each Claude process that exists now: whether it uses the microphone,
        /// null when Windows could not tell. A process that has quit is simply not here.</param>
        /// <returns>Null when nothing changed.</returns>
        public ListeningChange? Update(IEnumerable<bool?> microphoneUse)
        {
            var anyTrue = false;
            var anyUnknown = false;
            foreach (var use in microphoneUse)
            {
                if (use == true) anyTrue = true;
                else if (use == null) anyUnknown = true;
            }

            bool isListeningNow;
            if (anyTrue) isListeningNow = true;
            else if (anyUnknown) return null; // Not a reason to end a dictation: the next look will tell.
            else isListeningNow = false;

            if (isListeningNow == IsListening) return null;
            IsListening = isListeningNow;
            return isListeningNow ? ListeningChange.Started : ListeningChange.Stopped;
        }
    }
}
