using System;
using System.Collections.Generic;
using TyshaCore;
using Xunit;

namespace TyshaCore.Tests
{
    /// <summary>
    /// One command from the look to Discord's answer, on a made-up Discord with a clock of its own. Only on Windows: on the
    /// Mac these steps live next to Accessibility and were checked on the real Discord (DM-CORE-002); here they are apart from
    /// Windows, see windows/tests-on-one-system.md.
    /// </summary>
    public class HeadphonesSwitchTests
    {
        private sealed class Clock : IClock
        {
            public double Seconds { get; private set; } = 100;
            public void Sleep(double seconds) => Seconds += seconds;
        }

        /// <summary>Discord as DM-RES-002 saw it: the value of a pressed button changes at once, Discord itself a little later,
        /// and a window that is not visible shows its state one change late until it is asked to catch up.</summary>
        private sealed class FakeDiscord : IDiscordWay
        {
            private readonly Clock clock;
            private double? switchesAt;
            private bool? valueAhead;
            private ButtonSigns? shown;

            public FakeDiscord(Clock clock)
            {
                this.clock = clock;
            }

            public bool IsOff { get; set; }
            public bool IsMicrophoneOffByHand { get; set; }
            public bool IsInVoice { get; set; } = true;
            public bool ShowsRed { get; set; } = true;
            public bool IsHidden { get; set; }
            public bool IgnoresPresses { get; set; }
            public bool StopsAnsweringAfterAPress { get; set; }
            public double SwitchSeconds { get; set; } = 0.025;
            public UnknownReason? Unknown { get; set; }

            public int Presses { get; private set; }
            public int Looks { get; private set; }
            public int LooksLetGo { get; private set; }
            public List<string> Steps { get; } = new List<string>();

            public DiscordLook Look()
            {
                Update();
                Looks++;
                Action release = () => LooksLetGo++;
                if (Unknown is UnknownReason reason) return new DiscordLook(new DiscordReading(reason), null, release);
                if (Presses > 0 && StopsAnsweringAfterAPress)
                    return new DiscordLook(new DiscordReading(UnknownReason.DiscordNotAnswering), null, release);
                var signs = new[] { new ButtonSigns(IsMicrophoneOffByHand || IsOff, false), Truth() };
                return new DiscordLook(new DiscordReading(signs, IsInVoice), new Button(this), release);
            }

            private ButtonSigns Truth() => new ButtonSigns(valueAhead ?? IsOff, IsOff && ShowsRed);

            private void Update()
            {
                if (switchesAt is double at && clock.Seconds >= at)
                {
                    IsOff = !IsOff;
                    switchesAt = null;
                    valueAhead = null;
                }
            }

            private sealed class Button : IHeadphonesButton
            {
                private readonly FakeDiscord discord;

                public Button(FakeDiscord discord)
                {
                    this.discord = discord;
                }

                public void Press()
                {
                    discord.Steps.Add("press");
                    discord.Presses++;
                    discord.valueAhead = !discord.IsOff;
                    if (!discord.IgnoresPresses) discord.switchesAt = discord.clock.Seconds + discord.SwitchSeconds;
                }

                public void CatchUp()
                {
                    discord.Update();
                    discord.shown = discord.Truth();
                }

                public ButtonSigns Read()
                {
                    discord.Update();
                    if (discord.StopsAnsweringAfterAPress) throw new TimeoutException();
                    // Not visible: the state of the last catch-up, not the state of now.
                    if (discord.IsHidden) return discord.shown ?? new ButtonSigns(false, false);
                    return discord.Truth();
                }
            }
        }

        private readonly Clock clock = new Clock();
        private readonly DiscordSettings settings = new DiscordSettings();
        private readonly FakeDiscord discord;

        public HeadphonesSwitchTests()
        {
            discord = new FakeDiscord(clock);
        }

        private HeadphonesResult Run(HeadphonesCommand command, Action? beforePress = null) =>
            HeadphonesSwitch.CarryOut(command, discord, settings, clock, beforePress ?? (() => { }));

        [Fact]
        public void TurnsOffAndBackWithOnePressEach()
        {
            var off = Run(HeadphonesCommand.TurnOff);
            Assert.Equal(HeadphonesResultKind.Switched, off.Kind);
            Assert.True(discord.IsOff);
            var on = Run(HeadphonesCommand.TurnOn);
            Assert.Equal(HeadphonesResultKind.Switched, on.Kind);
            Assert.False(discord.IsOff);
            Assert.Equal(2, discord.Presses);
        }

        [Fact]
        public void ThePressIsSeenWithinMilliseconds()
        {
            var result = Run(HeadphonesCommand.TurnOff);
            Assert.InRange(result.Milliseconds, 25, 40);
        }

        [Fact]
        public void ARepeatedCommandPressesNothing()
        {
            Run(HeadphonesCommand.TurnOff);
            Assert.Equal(HeadphonesResult.LeftAlone(LeaveAloneReason.AlreadySo), Run(HeadphonesCommand.TurnOff));
            Run(HeadphonesCommand.TurnOn);
            Assert.Equal(HeadphonesResult.LeftAlone(LeaveAloneReason.AlreadySo), Run(HeadphonesCommand.TurnOn));
            Assert.Equal(2, discord.Presses);
        }

        public static readonly TheoryData<UnknownReason> EveryReason = new TheoryData<UnknownReason>();

        static HeadphonesSwitchTests()
        {
            foreach (UnknownReason reason in Enum.GetValues(typeof(UnknownReason))) EveryReason.Add(reason);
        }

        [Theory]
        [MemberData(nameof(EveryReason))]
        public void NothingIsPressedWhileTheStateIsUnknown(UnknownReason reason)
        {
            discord.Unknown = reason;
            var marked = false;
            foreach (var command in new[] { HeadphonesCommand.TurnOff, HeadphonesCommand.TurnOn })
            {
                Assert.Equal(HeadphonesResult.LeftAlone(LeaveAloneReason.Unknown(reason)), Run(command, () => marked = true));
            }
            Assert.Equal(0, discord.Presses);
            Assert.False(marked);
        }

        [Fact]
        public void OutsideAVoiceChannelOnlyTurningOnPresses()
        {
            discord.IsInVoice = false;
            Assert.Equal(HeadphonesResult.LeftAlone(LeaveAloneReason.NotInVoice), Run(HeadphonesCommand.TurnOff));
            discord.IsOff = true;
            Assert.Equal(HeadphonesResultKind.Switched, Run(HeadphonesCommand.TurnOn).Kind);
        }

        /// <summary>DM-CORE-007 writes the mark on the disk here: if Tysha stopped right after the press, the next run must
        /// know that the headphones are its doing.</summary>
        [Fact]
        public void TheMarkComesBeforeThePressAndNoMarkMeansNoPress()
        {
            Run(HeadphonesCommand.TurnOff, () => discord.Steps.Add("mark"));
            Assert.Equal(new[] { "mark", "press" }, discord.Steps);

            discord.IsOff = false;
            var result = Run(HeadphonesCommand.TurnOff, () => throw new UnauthorizedAccessException());
            Assert.Equal(HeadphonesResult.LeftAlone(LeaveAloneReason.MarkNotSaved), result);
            Assert.Equal(1, discord.Presses);
        }

        /// <summary>The value of the button changes at once by itself: that alone must not count as done.</summary>
        [Fact]
        public void TheButtonAloneDoesNotConfirmAPress()
        {
            discord.IgnoresPresses = true;
            var started = clock.Seconds;
            var result = Run(HeadphonesCommand.TurnOff);
            Assert.Equal(HeadphonesResult.NotConfirmed(HeadphonesState.Unknown(UnknownReason.SignsDisagree)), result);
            Assert.True(clock.Seconds - started >= settings.ConfirmSeconds);
            Assert.Equal(1, discord.Presses);
        }

        /// <summary>If an update renames the red look, a fresh look with the microphone off still tells the truth.</summary>
        [Fact]
        public void WithoutTheRedLookAFreshLookStillConfirms()
        {
            discord.ShowsRed = false;
            var result = Run(HeadphonesCommand.TurnOff);
            Assert.Equal(HeadphonesResultKind.Switched, result.Kind);
            Assert.True(result.Milliseconds >= 1000);
        }

        [Fact]
        public void ASlowDiscordIsNotPressedAgain()
        {
            discord.SwitchSeconds = 3;
            var result = Run(HeadphonesCommand.TurnOff);
            Assert.Equal(HeadphonesResultKind.NotConfirmed, result.Kind);
            Assert.Equal(1, discord.Presses);
        }

        [Fact]
        public void ADiscordThatStopsAnsweringAfterThePressIsNotConfirmed()
        {
            discord.StopsAnsweringAfterAPress = true;
            var result = Run(HeadphonesCommand.TurnOff);
            Assert.Equal(HeadphonesResult.NotConfirmed(HeadphonesState.Unknown(UnknownReason.DiscordNotAnswering)), result);
        }

        /// <summary>A window that is not visible shows the change only after it is asked to catch up (DM-RES-002).</summary>
        [Fact]
        public void AHiddenDiscordIsAskedToCatchUp()
        {
            discord.IsHidden = true;
            var result = Run(HeadphonesCommand.TurnOff);
            Assert.Equal(HeadphonesResultKind.Switched, result.Kind);
            Assert.InRange(result.Milliseconds, 25, 50);
        }

        [Fact]
        public void EveryLookLetsGoOfDiscord()
        {
            // Without the red look: the press is followed by a fresh look.
            discord.ShowsRed = false;
            Run(HeadphonesCommand.TurnOff);
            Run(HeadphonesCommand.TurnOn);
            discord.Unknown = UnknownReason.ButtonsNotVisible;
            Run(HeadphonesCommand.TurnOn);
            Assert.True(discord.Looks >= 4);
            Assert.Equal(discord.Looks, discord.LooksLetGo);
        }
    }
}
