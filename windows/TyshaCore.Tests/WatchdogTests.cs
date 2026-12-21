using TyshaCore;
using Xunit;

namespace TyshaCore.Tests
{
    /// <summary>
    /// What the watchdog does when Tysha has ended. Only on Windows, see windows/tests-on-one-system.md: on the Mac launchd
    /// does it, and PlacesTests.launchdStartsItAtLoginAndAfterACrashOnly checks what it is told.
    /// </summary>
    public class WatchdogTests
    {
        private readonly WatchdogLogic watchdog = new WatchdogLogic(new Settings());

        private static WatchdogStep StartAt(double at) => new WatchdogStep(WatchdogStepKind.StartAgain, at);

        private static WatchdogStep WaitUntil(double at) => new WatchdogStep(WatchdogStepKind.WaitForTheSession, at);

        [Fact]
        public void AnOrdinaryStopEndsTheWatchdog()
        {
            Assert.Equal(WatchdogStep.End, watchdog.Ended(ExitCodes.Stopped, 60, now: 100));
            Assert.Equal(WatchdogStep.End, watchdog.Next(200));
        }

        [Theory]
        [InlineData(1)]
        [InlineData(-532462766)] // an exception nobody caught, 0xE0434352
        [InlineData(255)]
        public void ACrashStartsTyshaAgainAtOnce(int code)
        {
            Assert.Equal(StartAt(100), watchdog.Ended(code, 60, now: 100));
        }

        /// <summary>As launchd: not more often than once in 10 s, so one that fails at once does not run again and
        /// again.</summary>
        [Fact]
        public void OneThatFailsSoonAfterItsStartWaitsForTenSeconds()
        {
            Assert.Equal(StartAt(108), watchdog.Ended(ExitCodes.Failed, 2, now: 100));
            Assert.Equal(StartAt(108), watchdog.Next(105));
            Assert.Equal(StartAt(108), watchdog.Next(108));
            watchdog.Started();
            Assert.Equal(StartAt(118.5), watchdog.Ended(ExitCodes.Failed, 0.5, now: 109));
        }

        [Fact]
        public void TheEndOfTheSessionWaitsForWindows()
        {
            watchdog.SessionEnding();
            Assert.Equal(WaitUntil(130), watchdog.Ended(ExitCodes.EndOfSession, 600, now: 100));
            Assert.Equal(WaitUntil(130), watchdog.Next(110));
            watchdog.SessionEnded(true, now: 111);
            Assert.Equal(WatchdogStep.End, watchdog.Next(111));
        }

        /// <summary>The gap of DM-CORE-007: another program or the owner cancels the end of the session after Tysha has
        /// stopped.</summary>
        [Fact]
        public void ACancelledEndOfTheSessionStartsTyshaAgain()
        {
            watchdog.SessionEnding();
            Assert.Equal(WaitUntil(130), watchdog.Ended(ExitCodes.EndOfSession, 600, now: 100));
            watchdog.SessionEnded(false, now: 105);
            Assert.Equal(StartAt(105), watchdog.Next(105));
        }

        /// <summary>Windows may tell the watchdog before Tysha has put the headphones back and ended.</summary>
        [Fact]
        public void ACancelBeforeTyshaHasEndedCountsToo()
        {
            watchdog.SessionEnding();
            watchdog.SessionEnded(false, now: 100);
            Assert.Equal(StartAt(101), watchdog.Ended(ExitCodes.EndOfSession, 600, now: 101));
        }

        /// <summary>The watchdog has not heard Windows, so it does not know how the end has ended: if Windows is still there
        /// after half a minute, the session has gone on.</summary>
        [Fact]
        public void WithoutAWordOfWindowsTyshaStartsAgainAfterHalfAMinute()
        {
            Assert.Equal(WaitUntil(130), watchdog.Ended(ExitCodes.EndOfSession, 600, now: 100));
            Assert.Equal(WaitUntil(130), watchdog.Next(129));
            Assert.Equal(StartAt(130), watchdog.Next(130));
        }

        /// <summary>Windows has asked the watchdog too, so it will answer: the owner may look at its screen of programs that
        /// keep it waiting for longer than half a minute.</summary>
        [Fact]
        public void HavingHeardWindowsTheWatchdogWaitsForItsWord()
        {
            watchdog.SessionEnding();
            Assert.Equal(WaitUntil(130), watchdog.Ended(ExitCodes.EndOfSession, 600, now: 100));
            Assert.Equal(WaitUntil(160), watchdog.Next(130));
            watchdog.SessionEnded(false, now: 170);
            Assert.Equal(StartAt(170), watchdog.Next(170));
        }

        [Fact]
        public void ACancelLongAgoDoesNotCount()
        {
            watchdog.SessionEnded(false, now: 100);
            Assert.Equal(WaitUntil(230), watchdog.Ended(ExitCodes.EndOfSession, 600, now: 200));
        }

        /// <summary>A crash while Windows is ending the session: a new Tysha would only be ended too.</summary>
        [Fact]
        public void NothingStartsWhileTheSessionEnds()
        {
            watchdog.SessionEnding();
            Assert.Equal(WaitUntil(130), watchdog.Ended(1, 600, now: 100));
            watchdog.SessionEnded(true, now: 101);
            Assert.Equal(WatchdogStep.End, watchdog.Next(101));
        }

        [Fact]
        public void AStopEndsEvenAWait()
        {
            Assert.Equal(StartAt(108), watchdog.Ended(1, 2, now: 100));
            watchdog.StopWanted();
            Assert.Equal(WatchdogStep.End, watchdog.Next(101));
        }

        /// <summary>Quit in the menu right after a cancelled end of the session: the owner's choice wins.</summary>
        [Fact]
        public void AnOrdinaryStopAfterACancelStillEnds()
        {
            watchdog.SessionEnding();
            watchdog.SessionEnded(false, now: 100);
            Assert.Equal(WatchdogStep.End, watchdog.Ended(ExitCodes.Stopped, 600, now: 101));
        }
    }
}
