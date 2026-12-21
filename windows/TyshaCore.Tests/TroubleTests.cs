using TyshaCore;
using Xunit;

namespace TyshaCore.Tests
{
    /// <summary>What the owner sees as an error, when it comes and when it goes, see docs/specs/DM-APP-004.md. A twin of
    /// Tests/TyshaCoreTests/TroubleTests.swift; DiscordElevated stands where the Mac has notAllowed.</summary>
    public class TroubleTests
    {
        private readonly Simulation mac = new Simulation();

        public TroubleTests()
        {
            mac.LaunchTysha();
        }

        private StatusMessage Message => mac.Logic!.Status(true).Message;

        public static readonly TheoryData<UnknownReason, Trouble> FriendsHearIt = new TheoryData<UnknownReason, Trouble>
        {
            { UnknownReason.ButtonsNotVisible, Trouble.ButtonsNotVisible },
            { UnknownReason.ButtonsNotRecognized, Trouble.ButtonsStrange },
            { UnknownReason.SignsDisagree, Trouble.ButtonsStrange },
            { UnknownReason.DiscordNotAnswering, Trouble.DiscordNotAnswering },
        };

        public static readonly TheoryData<UnknownReason> OrdinaryStates = new TheoryData<UnknownReason>
        {
            UnknownReason.DiscordNotRunning,
            UnknownReason.ScreenLocked,
            UnknownReason.DiscordElevated,
        };

        public static readonly TheoryData<UnknownReason> ThenReasons = new TheoryData<UnknownReason>
        {
            UnknownReason.ButtonsNotVisible,
            UnknownReason.ScreenLocked,
        };

        public static readonly TheoryData<double> ShortMoments = Simulation.MomentData(0.0, 6, 0.05);
        public static readonly TheoryData<double> SlowMoments = Simulation.MomentData(0.0, 9, 0.25);

        [Theory]
        [MemberData(nameof(FriendsHearIt))]
        public void ADictationThatFriendsHearIsAnError(UnknownReason reason, Trouble trouble)
        {
            mac.Discord.Unknown = reason;
            mac.ClaudeStarts();
            mac.Wait(0.2);
            Assert.True(Message == StatusMessage.Failed(trouble), "at once, a dictation may be short");
            mac.ClaudeStops();
            mac.Wait(60);
            Assert.True(Message == StatusMessage.Failed(trouble), "the owner may look at it later");
            Assert.Equal(0, mac.Discord.PressesByTysha);
        }

        /// <summary>There is nothing to repair in any of these.</summary>
        [Theory]
        [MemberData(nameof(OrdinaryStates))]
        public void AnOrdinaryStateIsNotAnError(UnknownReason reason)
        {
            mac.Discord.Unknown = reason;
            mac.ClaudeStarts();
            mac.Wait(5);
            Assert.Equal(StatusMessage.LeavesDictationAlone, Message);
            mac.ClaudeStops();
            mac.Wait(5);
            Assert.Equal(StatusMessage.Waiting, Message);
            Assert.Equal(0, mac.Checks);
        }

        [Fact]
        public void OutsideAVoiceChannelThereIsNoError()
        {
            mac.Discord.IsInVoice = false;
            mac.ClaudeStarts();
            mac.Wait(5);
            Assert.Equal(StatusMessage.LeavesDictationAlone, Message);
        }

        [Fact]
        public void ItGoesAwayInTheSameDictation()
        {
            mac.Discord.Unknown = UnknownReason.ButtonsNotVisible;
            mac.ClaudeStarts();
            mac.Wait(5);
            mac.Discord.Unknown = null;
            mac.Wait(2);
            Assert.Equal(StatusMessage.KeepsSoundOff, Message);
            mac.ClaudeStops();
            mac.Wait(5);
            Assert.Equal(StatusMessage.Waiting, Message);
            Assert.Equal(0, mac.Checks);
        }

        /// <summary>The owner opens the window of Discord and sees that it has helped.</summary>
        [Fact]
        public void ItGoesAwayWithoutADictation()
        {
            mac.Discord.Unknown = UnknownReason.ButtonsNotVisible;
            mac.Dictate(5);
            mac.Wait(30);
            Assert.Equal(StatusMessage.Failed(Trouble.ButtonsNotVisible), Message);
            mac.Discord.Unknown = null;
            mac.Wait(new Settings().CheckIntervalSeconds + 0.2);
            Assert.Equal(StatusMessage.Waiting, Message);
            var checks = mac.Checks;
            mac.Wait(3600);
            Assert.True(mac.Checks == checks, "without trouble Tysha leaves Discord alone");
            Assert.Equal(0, mac.Discord.PressesByTysha);
        }

        [Fact]
        public void AClosedDiscordEndsIt()
        {
            mac.Discord.Unknown = UnknownReason.DiscordNotAnswering;
            mac.Dictate(5);
            mac.Wait(5);
            mac.Discord.Unknown = UnknownReason.DiscordNotRunning;
            mac.Wait(10);
            Assert.Equal(StatusMessage.Waiting, Message);
        }

        [Fact]
        public void ALockedScreenDoesNotHideIt()
        {
            mac.Discord.Unknown = UnknownReason.ButtonsNotVisible;
            mac.Dictate(5);
            mac.Discord.Unknown = UnknownReason.ScreenLocked;
            mac.Wait(600);
            Assert.Equal(StatusMessage.Failed(Trouble.ButtonsNotVisible), Message);
        }

        [Fact]
        public void APauseLooksAtNothing()
        {
            mac.Discord.Unknown = UnknownReason.ButtonsNotVisible;
            mac.Dictate(5);
            mac.Wait(5);
            mac.PauseTysha();
            var checks = mac.Checks;
            mac.Wait(600);
            Assert.Equal(checks, mac.Checks);
            Assert.Equal(StatusMessage.Sleeps, Message);
            mac.Discord.Unknown = null;
            mac.ResumeTysha();
            mac.Wait(1);
            Assert.Equal(StatusMessage.Waiting, Message);
        }

        /// <summary>A check is only a look. A dictation that starts in the middle of it goes on as always.</summary>
        [Theory]
        [MemberData(nameof(ShortMoments))]
        public void ADictationMayStartDuringACheck(double moment)
        {
            mac.Discord.Unknown = UnknownReason.ButtonsNotVisible;
            mac.Dictate(5);
            mac.Wait(10);
            mac.Discord.Unknown = null;
            mac.Wait(moment);
            mac.ClaudeStarts();
            mac.Wait(0.2);
            Assert.True(mac.Discord.HeadphonesAreOff);
            Assert.Equal(StatusMessage.KeepsSoundOff, Message);
            mac.ClaudeStops();
            mac.Wait(5);
            Assert.True(mac.IsAsTheOwnerLeftIt);
            Assert.Equal(2, mac.Discord.PressesByTysha);
        }

        /// <summary>A slow Discord holds a check up, and the new dictation waits for that one look, not longer.</summary>
        [Theory]
        [MemberData(nameof(SlowMoments))]
        public void ADictationWaitsForOneSlowCheckAtMost(double moment)
        {
            mac.Discord.Unknown = UnknownReason.DiscordNotAnswering;
            mac.Dictate(5);
            mac.Wait(10);
            mac.StepSeconds = 2;
            mac.Discord.Unknown = null;
            mac.Wait(moment);
            mac.ClaudeStarts();
            mac.Wait(2 * mac.StepSeconds + 0.1);
            Assert.True(mac.Discord.HeadphonesAreOff);
            mac.ClaudeStops();
            mac.Wait(20);
            Assert.True(mac.IsAsTheOwnerLeftIt);
            Assert.Equal(2, mac.Discord.PressesByTysha);
        }

        [Theory]
        [MemberData(nameof(SlowMoments))]
        public void APauseMayComeInTheMiddleOfASlowCheck(double moment)
        {
            mac.Discord.Unknown = UnknownReason.ButtonsNotVisible;
            mac.Dictate(5);
            mac.StepSeconds = 2;
            mac.Wait(10 + moment);
            mac.PauseTysha();
            var checks = mac.Checks;
            mac.Wait(600);
            Assert.True(mac.Checks <= checks + 1);
            Assert.Equal(StatusMessage.Sleeps, Message);
            mac.ResumeTysha();
            mac.Wait(10);
            Assert.Equal(StatusMessage.Failed(Trouble.ButtonsNotVisible), Message);
            mac.QuitTysha();
            Assert.False(mac.IsRunning);
            Assert.Equal(0, mac.Discord.PressesByTysha);
        }

        [Theory]
        [MemberData(nameof(ThenReasons))]
        public void ItLooksOnlyOnceInAWhile(UnknownReason reason)
        {
            mac.Discord.Unknown = UnknownReason.ButtonsNotVisible;
            mac.Dictate(5);
            mac.Wait(5);
            mac.Discord.Unknown = reason;
            var checks = mac.Checks;
            mac.Wait(600);
            Assert.InRange(mac.Checks - checks, 100, 120);
        }

        /// <summary>The menu then speaks of the access to Discord, and what was wrong before is seen anew at the next
        /// dictation.</summary>
        [Fact]
        public void ALostAccessToDiscordTakesItsPlace()
        {
            mac.Discord.Unknown = UnknownReason.ButtonsNotVisible;
            mac.Dictate(5);
            mac.Discord.Unknown = UnknownReason.DiscordElevated;
            mac.Wait(10);
            Assert.Equal(StatusMessage.NeedsAccess, mac.Logic!.Status(false).Message);
            var checks = mac.Checks;
            mac.Wait(600);
            Assert.Equal(checks, mac.Checks);
        }

        [Fact]
        public void APressThatDiscordIgnoresIsAnError()
        {
            mac.Discord.IsDeaf = true;
            mac.ClaudeStarts();
            mac.Wait(2);
            Assert.Equal(StatusMessage.Failed(Trouble.PressIgnored), Message);
            mac.Discord.IsDeaf = false;
            mac.Wait(15);
            Assert.Equal(StatusMessage.KeepsSoundOff, Message);
        }

        [Fact]
        public void HeadphonesThatDoNotComeBackAreAnError()
        {
            mac.ClaudeStarts();
            mac.Wait(5);
            Assert.Equal(StatusMessage.KeepsSoundOff, Message);
            mac.Discord.Unknown = UnknownReason.DiscordNotAnswering;
            mac.Wait(5);
            Assert.True(Message == StatusMessage.KeepsSoundOff, "nothing has to be pressed yet");
            mac.ClaudeStops();
            mac.Wait(5);
            Assert.Equal(StatusMessage.CannotBringSoundBack(Trouble.DiscordNotAnswering), Message);
            mac.Discord.Unknown = null;
            mac.Wait(2);
            Assert.Equal(StatusMessage.Waiting, Message);
            Assert.True(mac.IsAsTheOwnerLeftIt);
        }

        /// <summary>Discord tells nothing about the disk, so only the next dictation can end this one.</summary>
        [Fact]
        public void AFullDiskIsAnErrorUntilTheNextDictation()
        {
            mac.DiskIsFull = true;
            mac.Dictate(5);
            mac.Wait(60);
            Assert.Equal(StatusMessage.Failed(Trouble.MarkNotSaved), Message);
            Assert.Equal(0, mac.Checks);
            mac.DiskIsFull = false;
            mac.Dictate(5);
            mac.Wait(5);
            Assert.Equal(StatusMessage.Waiting, Message);
        }

        [Fact]
        public void AQuitDoesNotWaitForTheCheck()
        {
            mac.Discord.Unknown = UnknownReason.ButtonsNotVisible;
            mac.Dictate(5);
            mac.Wait(12);
            mac.QuitTysha();
            Assert.False(mac.IsRunning);
        }
    }
}
