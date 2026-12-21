using System.Linq;
using TyshaCore;
using Xunit;

namespace TyshaCore.Tests
{
    /// <summary>Twins of Tests/TyshaCoreTests/DiscordReadingTests.swift.</summary>
    public class DiscordReadingTests
    {
        private static DiscordReading Reading(bool? pressed, bool red, bool? microphoneOff = false, bool inVoice = true) =>
            new DiscordReading(new[] { new ButtonSigns(microphoneOff, false), new ButtonSigns(pressed, red) }, inVoice);

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void BothSignsOfTheButtonGiveTheState(bool microphoneOff)
        {
            Assert.Equal(HeadphonesState.On, Reading(pressed: false, red: false, microphoneOff).Headphones);
            Assert.Equal(HeadphonesState.Off, Reading(pressed: true, red: true, microphoneOff).Headphones);
        }

        /// <summary>What a button shows right after a press, before Discord reacts.</summary>
        [Fact]
        public void ThePressedButtonAloneIsNotBelieved()
        {
            var disagree = HeadphonesState.Unknown(UnknownReason.SignsDisagree);
            Assert.Equal(disagree, Reading(pressed: true, red: false).Headphones);
            Assert.Equal(disagree, Reading(pressed: false, red: true).Headphones);
            Assert.Equal(disagree, Reading(pressed: false, red: true, microphoneOff: true).Headphones);
        }

        [Fact]
        public void WithoutTheRedLookTheMicrophoneIsTheSecondSign()
        {
            Assert.Equal(HeadphonesState.Off, Reading(pressed: true, red: false, microphoneOff: true).Headphones);
        }

        [Fact]
        public void TellsTheMicrophoneAndTheVoiceChannelApartFromTheHeadphones()
        {
            var microphoneOnly = Reading(pressed: false, red: false, microphoneOff: true, inVoice: false);
            Assert.Equal(HeadphonesState.On, microphoneOnly.Headphones);
            Assert.True(microphoneOnly.IsMicrophoneOff);
            Assert.False(microphoneOnly.IsInVoice);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(3)]
        public void AnotherNumberOfButtonsIsUnknown(int count)
        {
            var buttons = Enumerable.Repeat(new ButtonSigns(false, false), count).ToArray();
            Assert.Equal(HeadphonesState.Unknown(UnknownReason.ButtonsNotRecognized), new DiscordReading(buttons, true).Headphones);
        }

        [Fact]
        public void AButtonThatCannotBeReadIsUnknown()
        {
            var notRecognized = HeadphonesState.Unknown(UnknownReason.ButtonsNotRecognized);
            Assert.Equal(notRecognized, Reading(pressed: true, red: true, microphoneOff: null).Headphones);
            Assert.Equal(notRecognized, Reading(pressed: null, red: true).Headphones);
        }

        [Fact]
        public void TheLogLineNamesTheStateOrTheReason()
        {
            Assert.Equal("headphones on, microphone on, in voice", Reading(pressed: false, red: false).ToString());
            Assert.Equal("headphones off, microphone off, not in voice",
                Reading(pressed: true, red: true, microphoneOff: true, inVoice: false).ToString());
            Assert.Equal("headphones unknown: the screen is locked", new DiscordReading(UnknownReason.ScreenLocked).ToString());
        }

        // Only on Windows, see windows/tests-on-one-system.md.

        /// <summary>The reason Windows has instead of the missing permission of the Mac.</summary>
        [Fact]
        public void ADiscordThatRunsAsAdministratorHasAReasonOfItsOwn()
        {
            var reading = new DiscordReading(UnknownReason.DiscordElevated);
            Assert.Equal(HeadphonesState.Unknown(UnknownReason.DiscordElevated), reading.Headphones);
            Assert.Null(reading.IsInVoice);
            Assert.Equal("headphones unknown: Discord runs as administrator, Windows does not let Tysha reach it", reading.ToString());
        }

        /// <summary>The watch writes a line only when the reading changes.</summary>
        [Fact]
        public void TheSameReadingIsEqual()
        {
            Assert.Equal(Reading(pressed: true, red: true), Reading(pressed: true, red: true));
            Assert.NotEqual(Reading(pressed: true, red: true), Reading(pressed: true, red: true, inVoice: false));
            Assert.Equal(new DiscordReading(UnknownReason.ButtonsNotVisible), new DiscordReading(UnknownReason.ButtonsNotVisible));
            Assert.NotEqual(new DiscordReading(UnknownReason.ButtonsNotVisible), new DiscordReading(UnknownReason.ScreenLocked));
        }
    }
}
