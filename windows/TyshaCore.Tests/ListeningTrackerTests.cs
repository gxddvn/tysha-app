using TyshaCore;
using Xunit;

namespace TyshaCore.Tests
{
    /// <summary>Twins of Tests/TyshaCoreTests/ListeningTrackerTests.swift, case by case.</summary>
    public class ListeningTrackerTests
    {
        private readonly ListeningTracker tracker = new ListeningTracker();

        private ListeningChange? Update(params bool?[] microphoneUse) => tracker.Update(microphoneUse);

        [Fact]
        public void ReportsTheStartAndTheEnd()
        {
            Assert.Null(Update(false));
            Assert.Equal(ListeningChange.Started, Update(true));
            Assert.True(tracker.IsListening);
            Assert.Equal(ListeningChange.Stopped, Update(false));
            Assert.False(tracker.IsListening);
        }

        [Fact]
        public void ReportsTheStartWhenClaudeWasAlreadyListeningAtLaunch()
        {
            Assert.Equal(ListeningChange.Started, Update(true));
        }

        [Fact]
        public void OneListeningProcessOfSeveralIsEnough()
        {
            Assert.Equal(ListeningChange.Started, Update(false, true, false));
        }

        [Fact]
        public void MovingTheMicrophoneBetweenProcessesChangesNothing()
        {
            Update(true, false);
            Assert.Null(Update(true, true));
            Assert.Null(Update(false, true));
            Assert.Equal(ListeningChange.Stopped, Update(false, false));
        }

        [Fact]
        public void AProcessThatQuitsWhileListeningEndsTheDictation()
        {
            Update(false, true);
            Assert.Equal(ListeningChange.Stopped, Update(false));
        }

        [Fact]
        public void SeesADictationAfterClaudeRestarts()
        {
            Update(true);
            Assert.Equal(ListeningChange.Stopped, Update());
            Assert.Null(Update());
            Assert.Null(Update(false));
            Assert.Equal(ListeningChange.Started, Update(true));
        }

        [Fact]
        public void RepeatedReadingsAreReportedOnce()
        {
            Assert.Equal(ListeningChange.Started, Update(true));
            Assert.Null(Update(true));
            Assert.Equal(ListeningChange.Stopped, Update(false));
            Assert.Null(Update(false));
        }

        [Fact]
        public void ABlinkIsReportedAsItIs()
        {
            Assert.Equal(ListeningChange.Started, Update(true));
            Assert.Equal(ListeningChange.Stopped, Update(false));
            Assert.Equal(ListeningChange.Started, Update(true));
        }

        [Fact]
        public void AnUnknownStateKeepsTheLastAnswer()
        {
            Assert.Null(Update(new bool?[] { null }));
            Assert.Equal(ListeningChange.Started, Update(null, true));
            Assert.Null(Update(null, false));
            Assert.True(tracker.IsListening);
            Assert.Equal(ListeningChange.Stopped, Update(false, false));
        }
    }
}
