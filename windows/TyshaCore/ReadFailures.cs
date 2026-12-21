using System.Collections.Generic;

namespace TyshaCore
{
    /// <summary>
    /// Which failed parts of a look still count as unknown. A microphone whose sessions cannot be read may hide the end of a
    /// dictation, so at first it counts as unknown and keeps the dictation going. But one that never answers would keep the
    /// headphones off for good, so after <see cref="Settings.UnreadableMicrophoneSeconds"/> it no longer counts: it is only
    /// written to the log. A part that reads well once starts over.
    /// </summary>
    public sealed class ReadFailures
    {
        private readonly double graceSeconds;
        private readonly Dictionary<string, double> since = new Dictionary<string, double>();
        private readonly HashSet<string> givenUp = new HashSet<string>();

        public ReadFailures(double graceSeconds)
        {
            this.graceSeconds = graceSeconds;
        }

        /// <param name="failures">The parts that failed in this look: a key that stays the same from look to look, such as
        /// the ID of the device, and what went wrong.</param>
        /// <param name="nowSeconds">Any clock that only goes forward.</param>
        /// <param name="newlyIgnored">What has just stopped counting, to be told once.</param>
        /// <returns>What still counts as unknown.</returns>
        public IReadOnlyList<string> Update(
            IEnumerable<KeyValuePair<string, string>> failures, double nowSeconds, out IReadOnlyList<string> newlyIgnored)
        {
            var counting = new List<string>();
            var ignored = new List<string>();
            var failedNow = new HashSet<string>();
            foreach (var failure in failures)
            {
                if (!failedNow.Add(failure.Key)) continue;
                if (!since.TryGetValue(failure.Key, out var start)) since[failure.Key] = start = nowSeconds;
                if (nowSeconds - start < graceSeconds) counting.Add(failure.Value);
                else if (givenUp.Add(failure.Key)) ignored.Add(failure.Value);
            }

            foreach (var key in new List<string>(since.Keys))
            {
                if (failedNow.Contains(key)) continue;
                since.Remove(key);
                givenUp.Remove(key);
            }
            newlyIgnored = ignored;
            return counting;
        }
    }
}
