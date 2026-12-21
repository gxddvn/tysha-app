using System;
using System.Linq;
using TyshaCore;
using Xunit;

namespace TyshaCore.Tests
{
    /// <summary>Twins of Tests/TyshaCoreTests/HeadphonesCommandTests.swift.</summary>
    public class HeadphonesCommandTests
    {
        private static DiscordReading Reading(bool off, bool inVoice = true, bool microphoneOff = false) =>
            new DiscordReading(new[] { new ButtonSigns(off || microphoneOff, off), new ButtonSigns(off, off) }, inVoice);

        [Fact]
        public void PressesOnlyToChangeTheState()
        {
            Assert.Equal(HeadphonesDecision.Press, HeadphonesCommand.TurnOff.Decision(Reading(off: false)));
            Assert.Equal(HeadphonesDecision.Press, HeadphonesCommand.TurnOn.Decision(Reading(off: true)));
        }

        [Fact]
        public void ARepeatedCommandDoesNotToggleBack()
        {
            var alreadySo = HeadphonesDecision.LeaveAlone(LeaveAloneReason.AlreadySo);
            Assert.Equal(alreadySo, HeadphonesCommand.TurnOff.Decision(Reading(off: true)));
            Assert.Equal(alreadySo, HeadphonesCommand.TurnOn.Decision(Reading(off: false)));
        }

        [Fact]
        public void AMicrophoneTurnedOffByHandChangesNothing()
        {
            Assert.Equal(HeadphonesDecision.Press, HeadphonesCommand.TurnOff.Decision(Reading(off: false, microphoneOff: true)));
        }

        [Fact]
        public void OutsideAVoiceChannelOnlyTurningOnWorks()
        {
            Assert.Equal(HeadphonesDecision.LeaveAlone(LeaveAloneReason.NotInVoice),
                HeadphonesCommand.TurnOff.Decision(Reading(off: false, inVoice: false)));
            Assert.Equal(HeadphonesDecision.Press, HeadphonesCommand.TurnOn.Decision(Reading(off: true, inVoice: false)));
        }

        /// <summary>Every reason Windows has: the Mac's, without the permission and with Discord run as administrator.</summary>
        public static readonly TheoryData<UnknownReason> EveryReason = new TheoryData<UnknownReason>();

        static HeadphonesCommandTests()
        {
            foreach (var reason in Enum.GetValues(typeof(UnknownReason)).Cast<UnknownReason>()) EveryReason.Add(reason);
        }

        [Theory]
        [MemberData(nameof(EveryReason))]
        public void AnUnknownStateNeverLeadsToAPress(UnknownReason reason)
        {
            foreach (var command in new[] { HeadphonesCommand.TurnOff, HeadphonesCommand.TurnOn })
            {
                Assert.Equal(HeadphonesDecision.LeaveAlone(LeaveAloneReason.Unknown(reason)),
                    command.Decision(new DiscordReading(reason)));
            }
        }

        /// <summary>The value changes at once by itself, the red look only together with Discord.</summary>
        [Fact]
        public void APressCountsOnlyWhenDiscordShowsIt()
        {
            Assert.False(HeadphonesCommand.TurnOff.IsConfirmed(new ButtonSigns(true, false)));
            Assert.True(HeadphonesCommand.TurnOff.IsConfirmed(new ButtonSigns(true, true)));
            Assert.False(HeadphonesCommand.TurnOn.IsConfirmed(new ButtonSigns(false, true)));
            Assert.True(HeadphonesCommand.TurnOn.IsConfirmed(new ButtonSigns(false, false)));
            Assert.False(HeadphonesCommand.TurnOff.IsConfirmed(new ButtonSigns(null, true)));
        }

        [Fact]
        public void TheLogLineSaysWhatHappenedAndWhy()
        {
            Assert.Equal("done, Discord switched in 27 ms", HeadphonesResult.Switched(27).ToString());
            Assert.Equal("nothing pressed, state unknown: Discord runs as administrator, Windows does not let Tysha reach it",
                HeadphonesResult.LeftAlone(LeaveAloneReason.Unknown(UnknownReason.DiscordElevated)).ToString());
            Assert.Equal("pressed, but Discord did not confirm, now headphones on", HeadphonesResult.NotConfirmed(HeadphonesState.On).ToString());
        }
    }
}
