using TyshaCore;
using Xunit;

namespace TyshaCore.Tests
{
    /// <summary>
    /// How the sessions of all capture devices become one value for each Claude process. On the Mac macOS gives that value
    /// itself, so there are no twins: see windows/tests-on-one-system.md.
    /// </summary>
    public class MicrophoneUseTests
    {
        private static CaptureSession Claude(uint process, SessionState? state, bool shared = false) =>
            new CaptureSession(process, isClaude: true, state, shared);

        private static CaptureSession Other(uint process, SessionState? state) =>
            new CaptureSession(process, isClaude: false, state);

        [Fact]
        public void OneValueForEachClaudeProcessInTheOrderSeen()
        {
            var use = MicrophoneUse.PerClaudeProcess(new[]
            {
                Claude(20, SessionState.Inactive), Claude(10, SessionState.Active), Claude(30, SessionState.Expired),
            });
            Assert.Equal(new bool?[] { false, true, false }, use);
        }

        [Fact]
        public void OthersDoNotCountWhateverTheyDo()
        {
            var use = MicrophoneUse.PerClaudeProcess(new[]
            {
                Other(5, SessionState.Active), Other(6, null), Claude(10, SessionState.Inactive),
            });
            Assert.Equal(new bool?[] { false }, use);
        }

        [Fact]
        public void NoSessionsOfClaudeMeanNoValues()
        {
            Assert.Empty(MicrophoneUse.PerClaudeProcess(new[] { Other(5, SessionState.Active) }));
            Assert.Empty(MicrophoneUse.PerClaudeProcess(new CaptureSession[0]));
        }

        [Fact]
        public void AnActiveSessionOnAnyMicrophoneIsEnough()
        {
            Assert.Equal(new bool?[] { true }, MicrophoneUse.PerClaudeProcess(new[]
            {
                Claude(10, SessionState.Inactive), Claude(10, SessionState.Active), Claude(10, null),
            }));
            Assert.Equal(new bool?[] { true }, MicrophoneUse.PerClaudeProcess(new[]
            {
                Claude(10, null), Claude(10, SessionState.Active),
            }));
        }

        [Fact]
        public void ASessionThatCouldNotBeReadMakesItsProcessUnknown()
        {
            Assert.Equal(new bool?[] { null }, MicrophoneUse.PerClaudeProcess(new[]
            {
                Claude(10, SessionState.Inactive), Claude(10, null), Claude(10, SessionState.Expired),
            }));
        }

        [Fact]
        public void ASharedSessionCountsByTheProcessThatCreatedIt()
        {
            Assert.Equal(new bool?[] { true }, MicrophoneUse.PerClaudeProcess(new[] { Claude(10, SessionState.Active, shared: true) }));
            Assert.Equal(new bool?[] { false }, MicrophoneUse.PerClaudeProcess(new[] { Claude(10, SessionState.Inactive, shared: true) }));
            Assert.Empty(MicrophoneUse.PerClaudeProcess(new[] { new CaptureSession(5, false, SessionState.Active, isShared: true) }));
        }

        [Fact]
        public void EachUnreadableDeviceIsUnknown()
        {
            Assert.Equal(new bool?[] { false, null, null },
                MicrophoneUse.PerClaudeProcess(new[] { Claude(10, SessionState.Inactive) }, unreadableDevices: 2));
            Assert.Equal(new bool?[] { null }, MicrophoneUse.PerClaudeProcess(new CaptureSession[0], unreadableDevices: 1));
        }

        [Fact]
        public void TheTrackerSeesTheEndOfADictationOnAnotherMicrophone()
        {
            var tracker = new ListeningTracker();
            Assert.Equal(ListeningChange.Started, tracker.Update(MicrophoneUse.PerClaudeProcess(new[]
            {
                Claude(10, SessionState.Inactive), Claude(10, SessionState.Active),
            })));
            // The owner plugged in a headset in the middle: the session on the new microphone took over.
            Assert.Null(tracker.Update(MicrophoneUse.PerClaudeProcess(new[]
            {
                Claude(10, SessionState.Inactive), Claude(10, SessionState.Inactive), Claude(10, SessionState.Active),
            })));
            Assert.Equal(ListeningChange.Stopped, tracker.Update(MicrophoneUse.PerClaudeProcess(new[]
            {
                Claude(10, SessionState.Inactive), Claude(10, SessionState.Expired),
            })));
        }

        [Fact]
        public void AnUnreadableDeviceDoesNotEndADictationButDoesNotHideOne()
        {
            var tracker = new ListeningTracker();
            Assert.Equal(ListeningChange.Started, tracker.Update(MicrophoneUse.PerClaudeProcess(new[]
            {
                Claude(10, SessionState.Active),
            }, unreadableDevices: 1)));
            Assert.Null(tracker.Update(MicrophoneUse.PerClaudeProcess(new[] { Claude(10, SessionState.Inactive) }, unreadableDevices: 1)));
            Assert.Equal(ListeningChange.Stopped, tracker.Update(MicrophoneUse.PerClaudeProcess(new[] { Claude(10, SessionState.Inactive) })));
        }
    }
}
