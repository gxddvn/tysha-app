using System.Collections.Generic;
using TyshaCore;
using Xunit;

namespace TyshaCore.Tests
{
    /// <summary>
    /// How long a microphone that cannot be read keeps a dictation from ending. On the Mac one list of processes either
    /// reads or not, so there are no twins: see windows/tests-on-one-system.md.
    /// </summary>
    public class ReadFailuresTests
    {
        private readonly ReadFailures failures = new ReadFailures(graceSeconds: 10);
        private IReadOnlyList<string> ignored = new string[0];

        private IReadOnlyList<string> Look(double now, params string[] failedDevices)
        {
            var failed = new List<KeyValuePair<string, string>>();
            foreach (var device in failedDevices) failed.Add(new KeyValuePair<string, string>(device, $"{device} failed"));
            return failures.Update(failed, now, out ignored);
        }

        [Fact]
        public void AFreshFailureCountsAsUnknown()
        {
            Assert.Equal(new[] { "headset failed" }, Look(0, "headset"));
            Assert.Equal(new[] { "headset failed" }, Look(9.9, "headset"));
            Assert.Empty(ignored);
        }

        [Fact]
        public void AFailureStopsCountingAfterSomeTimeAndIsToldOnce()
        {
            Look(0, "headset");
            Assert.Empty(Look(10, "headset"));
            Assert.Equal(new[] { "headset failed" }, ignored);
            Assert.Empty(Look(11, "headset"));
            Assert.Empty(ignored);
        }

        [Fact]
        public void AFailureThatEndsStartsOver()
        {
            Look(0, "headset");
            Look(10, "headset");
            Assert.Empty(Look(11));
            Assert.Equal(new[] { "headset failed" }, Look(12, "headset"));
            Assert.Empty(Look(22, "headset"));
            Assert.Equal(new[] { "headset failed" }, ignored);
        }

        [Fact]
        public void EachPartHasItsOwnTime()
        {
            Look(0, "headset");
            Assert.Equal(new[] { "webcam failed" }, Look(10, "headset", "webcam"));
            Assert.Equal(new[] { "headset failed" }, ignored);
        }

        [Fact]
        public void ABrokenMicrophoneDoesNotKeepTheHeadphonesOffForGood()
        {
            var tracker = new ListeningTracker();
            var claude = new[] { new CaptureSession(10, isClaude: true, SessionState.Active) };
            var quiet = new[] { new CaptureSession(10, isClaude: true, SessionState.Inactive) };

            Assert.Equal(ListeningChange.Started, tracker.Update(MicrophoneUse.PerClaudeProcess(claude, Look(0, "webcam").Count)));
            // The dictation on the headset is over, but the webcam has not answered for a while yet.
            Assert.Null(tracker.Update(MicrophoneUse.PerClaudeProcess(quiet, Look(5, "webcam").Count)));
            Assert.Equal(ListeningChange.Stopped, tracker.Update(MicrophoneUse.PerClaudeProcess(quiet, Look(10, "webcam").Count)));
        }
    }
}
