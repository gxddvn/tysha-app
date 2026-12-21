using System.Collections.Generic;
using TyshaCore;
using Xunit;

namespace TyshaCore.Tests
{
    /// <summary>Which icon and which message the owner sees. A twin of Tests/TyshaCoreTests/StatusTests.swift. Windows has
    /// no Accessibility permission: its place is whether Tysha can reach Discord, which it cannot while Discord runs as
    /// administrator.</summary>
    public class StatusTests
    {
        private readonly Simulation mac = new Simulation();

        public StatusTests()
        {
            mac.LaunchTysha();
        }

        private Status Status(bool canReachDiscord = true) => mac.Logic!.Status(canReachDiscord);

        [Fact]
        public void FollowsAnOrdinaryDictation()
        {
            Assert.Equal(Mood.Active, Status().Mood);
            Assert.Equal(StatusMessage.Waiting, Status().Message);
            mac.ClaudeStarts();
            Assert.True(Status().Mood == Mood.Active, "they are not off yet");
            mac.Wait(5);
            Assert.Equal(Mood.SoundOff, Status().Mood);
            Assert.Equal(StatusMessage.KeepsSoundOff, Status().Message);
            mac.ClaudeStops();
            mac.Wait(1.55);
            Assert.Equal(StatusMessage.BringsSoundBack, Status().Message);
            mac.Wait(5);
            Assert.Equal(Mood.Active, Status().Mood);
            Assert.Equal(StatusMessage.Waiting, Status().Message);
        }

        /// <summary>Between the choice of the owner and the answer of Discord goes a moment. Nothing may flash in the menu
        /// then.</summary>
        [Fact]
        public void NothingFlashesWhileDiscordIsBeingAsked()
        {
            mac.ClaudeStarts();
            mac.Wait(5);
            mac.PauseTysha();
            mac.Wait(5);
            mac.ResumeTysha();
            mac.Wait(5);
            mac.ClaudeStops();
            mac.Wait(5);
            Assert.Equal(
                new List<StatusMessage>
                {
                    StatusMessage.Waiting, StatusMessage.KeepsSoundOff, StatusMessage.BringsSoundBack, StatusMessage.Sleeps,
                    StatusMessage.KeepsSoundOff, StatusMessage.BringsSoundBack, StatusMessage.Waiting,
                },
                mac.Shown);
        }

        [Fact]
        public void ADictationToLeaveAloneIsNamedOnceThatIsKnown()
        {
            mac.Discord.IsInVoice = false;
            mac.ClaudeStarts();
            mac.Wait(0.05);
            Assert.Equal(new List<StatusMessage> { StatusMessage.Waiting }, mac.Shown);
            mac.Wait(60);
            Assert.Equal(new List<StatusMessage> { StatusMessage.Waiting, StatusMessage.LeavesDictationAlone }, mac.Shown);
            mac.PauseTysha();
            mac.ResumeTysha();
            mac.Wait(60);
            Assert.Equal(
                new List<StatusMessage>
                {
                    StatusMessage.Waiting, StatusMessage.LeavesDictationAlone, StatusMessage.Sleeps, StatusMessage.LeavesDictationAlone,
                },
                mac.Shown);
        }

        /// <summary>The button changes at once, only the cat wakes up a moment later.</summary>
        [Fact]
        public void ResumeIsSeenAtOnceOnTheButton()
        {
            mac.PauseTysha();
            mac.ClaudeStarts();
            mac.ResumeTysha();
            Assert.False(mac.Logic!.Status(true, before: StatusMessage.Sleeps).IsPaused);
            Assert.Equal(StatusMessage.NeedsAccess, mac.Logic!.Status(false, before: StatusMessage.Sleeps).Message);
        }

        /// <summary>The next dictation starts right when the sound comes back: it goes off again, and green is never
        /// seen.</summary>
        [Fact]
        public void ADictationThatStartsAtTheEndOfAnotherDoesNotFlash()
        {
            mac.ClaudeStarts();
            mac.Wait(5);
            mac.ClaudeStops();
            mac.Wait(1.55);
            mac.ClaudeStarts();
            mac.Wait(5);
            Assert.Equal(
                new List<StatusMessage>
                {
                    StatusMessage.Waiting, StatusMessage.KeepsSoundOff, StatusMessage.BringsSoundBack, StatusMessage.KeepsSoundOff,
                },
                mac.Shown);
        }

        [Fact]
        public void SaysThatItLeavesADictationAlone()
        {
            mac.Discord.OwnerPressesHeadphones();
            mac.ClaudeStarts();
            mac.Wait(5);
            Assert.Equal(Mood.Active, Status().Mood);
            Assert.Equal(StatusMessage.LeavesDictationAlone, Status().Message);
            mac.ClaudeStops();
            mac.Wait(5);
            Assert.Equal(StatusMessage.Waiting, Status().Message);
        }

        [Fact]
        public void APauseIsSeenAllTheTime()
        {
            mac.PauseTysha();
            Assert.Equal(Mood.Paused, Status().Mood);
            Assert.True(Status().IsPaused);
            mac.ClaudeStarts();
            mac.Wait(5);
            Assert.Equal(StatusMessage.Sleeps, Status().Message);
            mac.ResumeTysha();
            mac.Wait(1);
            Assert.Equal(Mood.SoundOff, Status().Mood);
            Assert.False(Status().IsPaused);
        }

        [Fact]
        public void HeadphonesThatAreStillOffComeBeforeThePause()
        {
            mac.ClaudeStarts();
            mac.Wait(5);
            mac.Discord.Unknown = UnknownReason.ScreenLocked;
            mac.PauseTysha();
            mac.Wait(5);
            Assert.Equal(StatusMessage.BringsSoundBack, Status().Message);
            Assert.True(Status().IsPaused, "the menu offers to resume");
            mac.Discord.Unknown = UnknownReason.ButtonsNotVisible;
            mac.Wait(5);
            Assert.Equal(StatusMessage.CannotBringSoundBack(Trouble.ButtonsNotVisible), Status().Message);
            Assert.Equal(StatusMessage.NeedsAccessToBringSoundBack, Status(false).Message);
            Assert.Equal(Mood.NoAccess, Status(false).Mood);
            mac.Discord.Unknown = null;
            mac.Wait(5);
            Assert.Equal(Mood.Paused, Status().Mood);
        }

        [Fact]
        public void WithoutAccessToDiscordItSaysSo()
        {
            Assert.Equal(StatusMessage.NeedsAccess, Status(false).Message);
            Assert.Equal(Mood.NoAccess, Status(false).Mood);
            Assert.False(Status(false).CanReachDiscord);
            mac.PauseTysha();
            Assert.True(Status(false).Mood == Mood.Paused, "in a pause the access is not needed");
            Assert.True(Status(false).Message == StatusMessage.SleepsWithoutAccess, "but the menu still says what to change");
        }

        [Fact]
        public void WithoutTheMicrophoneItSaysSo()
        {
            Assert.Equal(StatusMessage.Failed(Trouble.MicrophoneNotVisible), mac.Logic!.Status(true, isMicrophoneVisible: false).Message);
            Assert.Equal(Mood.NoAccess, mac.Logic!.Status(false, isMicrophoneVisible: false).Mood);
            mac.PauseTysha();
            Assert.Equal(Mood.Paused, mac.Logic!.Status(true, isMicrophoneVisible: false).Mood);
        }
    }
}
