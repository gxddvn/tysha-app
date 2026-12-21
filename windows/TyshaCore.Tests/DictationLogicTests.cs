using System;
using System.Collections.Generic;
using TyshaCore;
using Xunit;

namespace TyshaCore.Tests
{
    /// <summary>The unknown states of Discord, as unknownReasons in DictationLogicTests.swift. DiscordElevated stands where
    /// the Mac has notAllowed.</summary>
    internal static class UnknownReasonCases
    {
        public static readonly UnknownReason[] All =
        {
            UnknownReason.DiscordNotRunning, UnknownReason.DiscordElevated, UnknownReason.ScreenLocked,
            UnknownReason.DiscordNotAnswering, UnknownReason.ButtonsNotVisible, UnknownReason.ButtonsNotRecognized,
            UnknownReason.SignsDisagree,
        };
    }

    /// <summary>The rows of the table Behaviour in design.md, in their order. A twin of BehaviourTableTests in
    /// Tests/TyshaCoreTests/DictationLogicTests.swift.</summary>
    public class BehaviourTableTests
    {
        private readonly Simulation mac = new Simulation();

        public BehaviourTableTests()
        {
            mac.LaunchTysha();
        }

        public static readonly TheoryData<UnknownReason> Reasons = ReasonData();

        private static TheoryData<UnknownReason> ReasonData()
        {
            var data = new TheoryData<UnknownReason>();
            foreach (var reason in UnknownReasonCases.All) data.Add(reason);
            return data;
        }

        public static readonly TheoryData<UnknownReason, double> ReasonsAndSeconds = ReasonAndSecondsData();

        private static TheoryData<UnknownReason, double> ReasonAndSecondsData()
        {
            var data = new TheoryData<UnknownReason, double>();
            foreach (var reason in UnknownReasonCases.All)
                foreach (var seconds in new[] { 3.0, 60, 36000 })
                    data.Add(reason, seconds);
            return data;
        }

        [Fact]
        public void ADictationTurnsTheHeadphonesOffAndPutsThemBack()
        {
            mac.ClaudeStarts();
            mac.Wait(0.1);
            Assert.True(mac.Discord.HeadphonesAreOff);
            mac.Wait(20);
            Assert.True(mac.Discord.HeadphonesAreOff);
            mac.ClaudeStops();
            mac.Wait(1.4);
            Assert.True(mac.Discord.HeadphonesAreOff);
            mac.Wait(0.3);
            Assert.False(mac.Discord.HeadphonesAreOff);
            Assert.True(mac.IsAsTheOwnerLeftIt);
            Assert.Equal(2, mac.Discord.PressesByTysha);
        }

        [Fact]
        public void HeadphonesTurnedOffByTheOwnerAreNotTouched()
        {
            mac.Discord.OwnerPressesHeadphones();
            mac.Dictate(10);
            mac.Wait(30);
            Assert.Equal(0, mac.Discord.PressesByTysha);
            Assert.True(mac.Discord.HeadphonesAreOff);
            Assert.True(mac.IsAsTheOwnerLeftIt);
        }

        [Fact]
        public void AMicrophoneTurnedOffByTheOwnerStaysOff()
        {
            mac.Discord.MicrophoneIsOffByHand = true;
            mac.ClaudeStarts();
            mac.Wait(5);
            Assert.True(mac.Discord.HeadphonesAreOff);
            mac.ClaudeStops();
            mac.Wait(5);
            Assert.True(mac.IsAsTheOwnerLeftIt);
            Assert.Equal(HeadphonesState.On, mac.Discord.Reading.Headphones);
            Assert.True(mac.Discord.Reading.IsMicrophoneOff == true);
        }

        [Fact]
        public void OutsideAVoiceChannelNothingIsPressed()
        {
            mac.Discord.IsInVoice = false;
            mac.Dictate(10);
            mac.Wait(30);
            Assert.Equal(0, mac.Discord.PressesByTysha);
            Assert.Equal(DictationPhase.Idle, mac.Phase);
        }

        [Fact]
        public void WithoutDiscordNothingIsPressed()
        {
            mac.Discord.Unknown = UnknownReason.DiscordNotRunning;
            mac.Dictate(10);
            mac.Wait(0.2); // a try may be going on at this very moment
            mac.Discord.Unknown = null;
            mac.Wait(30);
            Assert.Equal(0, mac.Discord.PressesByTysha);
            Assert.Equal(DictationPhase.Idle, mac.Phase);
        }

        [Fact]
        public void AnOwnerWhoTurnsThemOnDuringADictationIsNotArguedWith()
        {
            mac.ClaudeStarts();
            mac.Wait(5);
            mac.Discord.OwnerPressesHeadphones();
            mac.Wait(2);
            Assert.Equal(DictationPhase.HandsOff, mac.Phase);
            Assert.Null(mac.MarkSavedAt);
            mac.Wait(60);
            mac.ClaudeStops();
            mac.Wait(10);
            Assert.Equal(1, mac.Discord.PressesByTysha);
            Assert.True(mac.IsAsTheOwnerLeftIt);

            mac.ClaudeStarts();
            mac.Wait(1);
            Assert.True(mac.Discord.HeadphonesAreOff, "the next dictation is a new one");
        }

        /// <summary>Tysha has seen them on, so "off" is the owner's choice now.</summary>
        [Fact]
        public void AnOwnerWhoTurnsThemOnAndOffAgainKeepsThemOff()
        {
            mac.ClaudeStarts();
            mac.Wait(5);
            mac.Discord.OwnerPressesHeadphones();
            mac.Wait(2);
            mac.Discord.OwnerPressesHeadphones();
            mac.Wait(5);
            mac.ClaudeStops();
            mac.Wait(30);
            Assert.True(mac.Discord.HeadphonesAreOff);
            Assert.True(mac.IsAsTheOwnerLeftIt);
        }

        /// <summary>75 ms is a microphone that blinks at the start, 0.68 s is the shortest pause between two dictations ever
        /// measured.</summary>
        [Theory]
        [InlineData(0.075)]
        [InlineData(0.68)]
        [InlineData(1.4)]
        public void AShortPauseDoesNotBringTheSoundBack(double pause)
        {
            mac.Dictate(5);
            mac.Wait(pause);
            Assert.True(mac.Discord.HeadphonesAreOff);
            mac.ClaudeStarts();
            mac.Wait(5);
            Assert.Equal(1, mac.Discord.PressesByTysha);
            mac.ClaudeStops();
            mac.Wait(5);
            Assert.Equal(2, mac.Discord.PressesByTysha);
            Assert.True(mac.IsAsTheOwnerLeftIt);
        }

        /// <summary>The blink comes while Discord is still switching.</summary>
        [Fact]
        public void AMicrophoneThatBlinksAtTheStartChangesNothing()
        {
            mac.ClaudeStarts();
            mac.Wait(0.02);
            mac.ClaudeStops();
            mac.Wait(0.075);
            mac.ClaudeStarts();
            mac.Wait(10);
            Assert.True(mac.Discord.HeadphonesAreOff);
            Assert.Equal(1, mac.Discord.PressesByTysha);
        }

        [Fact]
        public void AShortPauseDoesNotEndThePeaceWithTheOwner()
        {
            mac.ClaudeStarts();
            mac.Wait(5);
            mac.Discord.OwnerPressesHeadphones();
            mac.Wait(2);
            mac.ClaudeStops();
            mac.Wait(0.68);
            mac.ClaudeStarts();
            mac.Wait(10);
            Assert.Equal(1, mac.Discord.PressesByTysha);
            Assert.False(mac.Discord.HeadphonesAreOff);
        }

        /// <summary>The listener reports the end in the same way, see <c>ListeningTrackerTests</c>.</summary>
        [Fact]
        public void ClaudeThatQuitsInTheMiddleEndsTheDictation()
        {
            var tracker = new ListeningTracker();
            Assert.Equal(ListeningChange.Started, tracker.Update(new bool?[] { true }));
            mac.ClaudeStarts();
            mac.Wait(5);
            Assert.Equal(ListeningChange.Stopped, tracker.Update(new bool?[0]));
            mac.ClaudeStops();
            mac.Wait(5);
            Assert.True(mac.IsAsTheOwnerLeftIt);
        }

        [Fact]
        public void AfterACrashTheNextRunPutsThemBack()
        {
            mac.ClaudeStarts();
            mac.Wait(5);
            mac.KillTysha();
            mac.ClaudeStops();
            mac.Wait(10);
            Assert.True(mac.Discord.HeadphonesAreOff);
            mac.LaunchTysha();
            mac.Wait(0.2);
            Assert.False(mac.Discord.HeadphonesAreOff);
            Assert.True(mac.IsAsTheOwnerLeftIt);
        }

        [Theory]
        [MemberData(nameof(Reasons))]
        public void InAnUnknownStateNothingIsPressedAndItTriesAgain(UnknownReason reason)
        {
            mac.Discord.Unknown = reason;
            mac.ClaudeStarts();
            mac.Wait(20);
            Assert.Equal(0, mac.Discord.PressesByTysha);
            Assert.Null(mac.MarkSavedAt);
            mac.Discord.Unknown = null;
            mac.Wait(1.2);
            Assert.True(mac.Discord.HeadphonesAreOff, "the dictation is still going on");
            mac.ClaudeStops();
            mac.Wait(5);
            Assert.True(mac.IsAsTheOwnerLeftIt);
        }

        [Theory]
        [MemberData(nameof(Reasons))]
        public void AfterTheDictationItIsTooLateToTurnThemOff(UnknownReason reason)
        {
            mac.Discord.Unknown = reason;
            mac.Dictate(5);
            mac.Wait(0.2);
            mac.Discord.Unknown = null;
            mac.Wait(30);
            Assert.Equal(0, mac.Discord.PressesByTysha);
        }

        /// <summary>The screen, the access to Discord or Discord itself goes away in the middle of a dictation, for any
        /// time.</summary>
        [Theory]
        [MemberData(nameof(ReasonsAndSeconds))]
        public void PuttingThemBackIsNeverGivenUp(UnknownReason reason, double seconds)
        {
            mac.ClaudeStarts();
            mac.Wait(5);
            mac.Discord.Unknown = reason;
            mac.ClaudeStops();
            mac.Wait(seconds);
            Assert.True(mac.Discord.HeadphonesAreOff);
            Assert.NotNull(mac.MarkSavedAt);
            mac.Discord.Unknown = null;
            mac.Wait(1.2);
            Assert.True(mac.IsAsTheOwnerLeftIt);
            Assert.Equal(2, mac.Discord.PressesByTysha);
        }

        [Fact]
        public void AnUnknownStateInTheMiddleIsNotTheOwner()
        {
            mac.ClaudeStarts();
            mac.Wait(5);
            mac.Discord.Unknown = UnknownReason.ButtonsNotVisible;
            mac.Wait(5);
            mac.Discord.Unknown = null;
            mac.Wait(5);
            Assert.Equal(DictationPhase.KeepingOff, mac.Phase);
        }
    }

    /// <summary>The cases that the table does not have, see docs/specs/DM-CORE-003.md. A twin of OtherCasesTests in
    /// Tests/TyshaCoreTests/DictationLogicTests.swift.</summary>
    public class OtherCasesTests
    {
        private readonly Simulation mac = new Simulation();

        public OtherCasesTests()
        {
            mac.LaunchTysha();
        }

        public static readonly TheoryData<double> NewDictationPauses = Simulation.MomentData(1.3, 1.8, 0.01);
        public static readonly TheoryData<double> LastLookSeconds = Simulation.MomentData(4, 5.2, 0.05);
        public static readonly TheoryData<double> StopSeconds = Simulation.MomentData(0.0, 0.2, 0.02);
        public static readonly TheoryData<bool, double> CrashMoments = CrashMomentData();
        public static readonly TheoryData<CrashPoint> CrashPointData = CrashPointsData();

        private static TheoryData<bool, double> CrashMomentData()
        {
            var data = new TheoryData<bool, double>();
            foreach (var isOffByTheOwner in new[] { false, true })
                foreach (var moment in Simulation.Moments(0.0, 9.0, 0.05))
                    data.Add(isOffByTheOwner, moment);
            return data;
        }

        private static TheoryData<CrashPoint> CrashPointsData()
        {
            var data = new TheoryData<CrashPoint>();
            foreach (var point in Simulation.CrashPoints) data.Add(point);
            return data;
        }

        [Fact]
        public void AnOwnerWhoEntersAChannelDuringADictationIsNotHeard()
        {
            mac.Discord.IsInVoice = false;
            mac.ClaudeStarts();
            mac.Wait(10);
            mac.Discord.IsInVoice = true;
            mac.Wait(1.2);
            Assert.True(mac.Discord.HeadphonesAreOff);
            mac.ClaudeStops();
            mac.Wait(5);
            Assert.True(mac.IsAsTheOwnerLeftIt);
        }

        [Fact]
        public void AnOwnerWhoLeavesTheChannelGetsTheHeadphonesBack()
        {
            mac.ClaudeStarts();
            mac.Wait(5);
            mac.Discord.IsInVoice = false;
            mac.ClaudeStops();
            mac.Wait(5);
            Assert.True(mac.IsAsTheOwnerLeftIt);
        }

        /// <summary>Nothing could be put back after the first dictation, and the second has started.</summary>
        [Fact]
        public void ANewDictationBeforeTheyAreBackKeepsThemOff()
        {
            mac.ClaudeStarts();
            mac.Wait(5);
            mac.Discord.Unknown = UnknownReason.ScreenLocked;
            mac.ClaudeStops();
            mac.Wait(10);
            mac.ClaudeStarts();
            mac.Discord.Unknown = null;
            mac.Wait(5);
            Assert.True(mac.Discord.HeadphonesAreOff);
            Assert.Equal(DictationPhase.KeepingOff, mac.Phase);
            Assert.Equal(1, mac.Discord.PressesByTysha);
            mac.ClaudeStops();
            mac.Wait(5);
            Assert.True(mac.IsAsTheOwnerLeftIt);
        }

        [Fact]
        public void ANewDictationTurnsThemOffAgainIfTheOwnerHasPutThemBack()
        {
            mac.ClaudeStarts();
            mac.Wait(5);
            mac.Discord.Unknown = UnknownReason.DiscordElevated;
            mac.ClaudeStops();
            mac.Wait(10);
            mac.Discord.OwnerPressesHeadphones();
            mac.Discord.Unknown = null;
            mac.ClaudeStarts();
            mac.Wait(1);
            Assert.True(mac.Discord.HeadphonesAreOff);
            mac.ClaudeStops();
            mac.Wait(5);
            Assert.True(mac.IsAsTheOwnerLeftIt);
        }

        /// <summary>Step by step over the moment when they are being put back.</summary>
        [Theory]
        [MemberData(nameof(NewDictationPauses))]
        public void ANewDictationMayStartAtAnyMoment(double pause)
        {
            mac.Dictate(5);
            mac.Wait(pause);
            mac.ClaudeStarts();
            mac.Wait(1);
            Assert.True(mac.Discord.HeadphonesAreOff);
            Assert.Equal(DictationPhase.KeepingOff, mac.Phase);
            Assert.NotNull(mac.MarkSavedAt);
            mac.ClaudeStops();
            mac.Wait(5);
            Assert.True(mac.IsAsTheOwnerLeftIt);
        }

        /// <summary>The owner turns them on at the last moment of the pause, perhaps while Tysha is looking. That belongs to
        /// the old dictation, and the new one starts from the beginning.</summary>
        [Theory]
        [MemberData(nameof(LastLookSeconds))]
        public void ALastLookAtTheOldDictationDoesNotSpoilTheNewOne(double seconds)
        {
            mac.Dictate(seconds);
            mac.Wait(1.49);
            mac.Discord.OwnerPressesHeadphones();
            mac.Wait(0.03);
            mac.ClaudeStarts();
            mac.Wait(3);
            Assert.True(mac.Discord.HeadphonesAreOff);
            mac.ClaudeStops();
            mac.Wait(5);
            Assert.True(mac.IsAsTheOwnerLeftIt);
        }

        /// <summary>Discord remembers that they are off.</summary>
        [Fact]
        public void ARestartOfDiscordDoesNotLoseThem()
        {
            mac.ClaudeStarts();
            mac.Wait(5);
            mac.Discord.Unknown = UnknownReason.DiscordNotRunning;
            mac.Wait(4);
            mac.Discord.Unknown = UnknownReason.ButtonsNotVisible;
            mac.Discord.IsInVoice = false;
            mac.ClaudeStops();
            mac.Wait(8);
            Assert.Equal(1, mac.Discord.PressesByTysha);
            mac.Discord.Unknown = null;
            mac.Wait(1.2);
            Assert.True(mac.IsAsTheOwnerLeftIt);
        }

        [Fact]
        public void ADiscordThatForgetsAfterARestartIsLeftAlone()
        {
            mac.ClaudeStarts();
            mac.Wait(5);
            mac.ClaudeStops();
            mac.Discord.Unknown = UnknownReason.DiscordNotRunning;
            mac.Wait(5);
            mac.Discord.OwnerPressesHeadphones(); // the same button state as a Discord that starts with sound
            mac.Discord.Unknown = null;
            mac.Wait(5);
            Assert.Equal(1, mac.Discord.PressesByTysha);
            Assert.True(mac.IsAsTheOwnerLeftIt);
        }

        // Tysha stops

        [Fact]
        public void AStoppedTyshaPutsThemBackEvenInTheMiddle()
        {
            mac.ClaudeStarts();
            mac.Wait(5);
            mac.QuitTysha();
            Assert.False(mac.IsRunning);
            Assert.True(mac.IsAsTheOwnerLeftIt);
        }

        /// <summary>The stop comes while the button is being pressed.</summary>
        [Theory]
        [MemberData(nameof(StopSeconds))]
        public void AStopAtTheVeryStartLosesNothing(double seconds)
        {
            mac.ClaudeStarts();
            mac.Wait(seconds);
            mac.QuitTysha();
            Assert.False(mac.IsRunning);
            Assert.True(mac.IsAsTheOwnerLeftIt);
        }

        [Fact]
        public void AStoppedTyshaTouchesNothingThatIsNotItsOwn()
        {
            mac.Discord.OwnerPressesHeadphones();
            mac.ClaudeStarts();
            mac.Wait(5);
            mac.QuitTysha();
            Assert.False(mac.IsRunning);
            Assert.Equal(0, mac.Discord.PressesByTysha);
        }

        /// <summary>At a logout Discord may be gone first.</summary>
        [Fact]
        public void IfItCannotPutThemBackBeforeStoppingTheNextRunDoes()
        {
            mac.ClaudeStarts();
            mac.Wait(5);
            mac.Discord.Unknown = UnknownReason.DiscordNotRunning;
            mac.QuitTysha();
            Assert.False(mac.IsRunning);
            Assert.NotNull(mac.MarkSavedAt);
            mac.ClaudeStops();
            mac.Wait(120);
            mac.LaunchTysha();
            mac.Wait(10);
            mac.Discord.Unknown = null;
            mac.Wait(1.2);
            Assert.True(mac.IsAsTheOwnerLeftIt);
        }

        // Tysha crashes

        /// <summary>Crashes everywhere: at any moment, before and after the mark and the press, and starts again during or
        /// after the dictation.</summary>
        [Theory]
        [MemberData(nameof(CrashMoments))]
        public void ACrashAtAnyMomentLosesNothing(bool headphonesAreOffByTheOwner, double moment)
        {
            foreach (var downtime in new[] { 0.0, 1, 5, 300 })
            {
                var mac = new Simulation();
                if (headphonesAreOffByTheOwner) mac.Discord.OwnerPressesHeadphones();
                mac.LaunchTysha();
                mac.ClaudeStarts();
                mac.Wait(Math.Min(moment, 5));
                if (moment > 5)
                {
                    mac.ClaudeStops();
                    mac.Wait(moment - 5);
                }
                mac.KillTysha();
                mac.Wait(downtime);
                mac.LaunchTysha();
                mac.Wait(3);
                if (moment <= 5)
                {
                    Assert.True(mac.Discord.HeadphonesAreOff, "the dictation is still going on");
                    mac.ClaudeStops();
                    mac.Wait(5);
                }
                Assert.True(mac.IsAsTheOwnerLeftIt, $"down for {downtime} s");
                if (headphonesAreOffByTheOwner) Assert.Equal(0, mac.Discord.PressesByTysha);
            }
        }

        [Theory]
        [MemberData(nameof(CrashPointData))]
        public void ACrashAroundThePressLosesNothing(CrashPoint point)
        {
            mac.CrashAt = point;
            mac.ClaudeStarts();
            mac.Wait(5);
            Assert.False(mac.IsRunning);
            mac.ClaudeStops();
            mac.Wait(5);
            mac.LaunchTysha();
            mac.Wait(5);
            Assert.True(mac.IsAsTheOwnerLeftIt);
        }

        [Theory]
        [MemberData(nameof(CrashPointData))]
        public void ACrashWhilePuttingThemBackLosesNothing(CrashPoint point)
        {
            mac.ClaudeStarts();
            mac.Wait(5);
            mac.CrashAt = point;
            mac.ClaudeStops();
            mac.Wait(5);
            Assert.False(mac.IsRunning);
            mac.LaunchTysha();
            mac.Wait(5);
            Assert.True(mac.IsAsTheOwnerLeftIt);
        }

        [Fact]
        public void HeadphonesThatTheOwnerPutBackAfterACrashAreNotTouched()
        {
            mac.ClaudeStarts();
            mac.Wait(5);
            mac.KillTysha();
            mac.ClaudeStops();
            mac.Discord.OwnerPressesHeadphones();
            mac.LaunchTysha();
            mac.Wait(5);
            Assert.Equal(1, mac.Discord.PressesByTysha);
            Assert.True(mac.IsAsTheOwnerLeftIt);

            mac.Discord.OwnerPressesHeadphones();
            mac.Dictate(5);
            mac.Wait(30);
            Assert.True(mac.Discord.HeadphonesAreOff, "the old mark is gone, so this is the owner's choice");
            Assert.Equal(1, mac.Discord.PressesByTysha);
        }

        /// <summary>Nobody saw it, so only the age of the mark can tell.</summary>
        [Fact]
        public void AfterALongTimeWithoutTyshaTheyBelongToTheOwner()
        {
            mac.ClaudeStarts();
            mac.Wait(5);
            mac.KillTysha();
            mac.ClaudeStops();
            mac.Discord.OwnerPressesHeadphones();
            mac.Discord.OwnerPressesHeadphones();
            mac.Wait(new Settings().OldestMarkSeconds + 2);
            mac.LaunchTysha();
            mac.Wait(30);
            Assert.Equal(1, mac.Discord.PressesByTysha);
            Assert.True(mac.Discord.HeadphonesAreOff);
            Assert.True(mac.IsAsTheOwnerLeftIt);
        }

        /// <summary>The age counts from the last look, not from the press.</summary>
        [Fact]
        public void ALongDictationDoesNotMakeTheMarkOld()
        {
            mac.ClaudeStarts();
            mac.Wait(3600);
            mac.KillTysha();
            mac.ClaudeStops();
            mac.Wait(30);
            mac.LaunchTysha();
            mac.Wait(5);
            Assert.Equal(2, mac.Discord.PressesByTysha);
            Assert.True(mac.IsAsTheOwnerLeftIt);
        }

        [Theory]
        [InlineData(-3600.0, false)]
        [InlineData(-1.0, true)]
        [InlineData(3600.0, false)]
        public void AClockThatWasMovedMakesTheMarkUseless(double seconds, bool isStillGood)
        {
            mac.ClaudeStarts();
            mac.Wait(5);
            mac.KillTysha();
            mac.ClaudeStops();
            mac.ClockJumps(seconds);
            mac.LaunchTysha();
            mac.Wait(5);
            Assert.Equal(!isStillGood, mac.Discord.HeadphonesAreOff);
            Assert.Null(mac.MarkSavedAt);
        }

        // Discord or the disk does not do what it is told

        [Fact]
        public void WithoutAMarkNothingIsPressed()
        {
            mac.DiskIsFull = true;
            mac.ClaudeStarts();
            mac.Wait(5);
            Assert.Equal(0, mac.Discord.PressesByTysha);
            mac.DiskIsFull = false;
            mac.Wait(1.2);
            Assert.True(mac.Discord.HeadphonesAreOff);
        }

        [Fact]
        public void APressThatWasNotConfirmedIsNotRepeatedAtOnce()
        {
            mac.Discord.IsDeaf = true;
            mac.ClaudeStarts();
            mac.Wait(9);
            Assert.Equal(1, mac.Discord.PressesByTysha);
            Assert.NotNull(mac.MarkSavedAt);
            mac.Discord.IsDeaf = false;
            mac.Wait(2);
            Assert.True(mac.Discord.HeadphonesAreOff);
            mac.ClaudeStops();
            mac.Wait(5);
            Assert.True(mac.IsAsTheOwnerLeftIt);
        }

        /// <summary>Discord carries the press out only after the dictation.</summary>
        [Fact]
        public void APressThatWorksLateIsStillUndone()
        {
            mac.Discord.IsDeaf = true;
            mac.Dictate(2);
            mac.Wait(4);
            mac.Discord.IsDeaf = false;
            mac.Discord.PressByTysha();
            Assert.True(mac.Discord.HeadphonesAreOff);
            mac.Wait(10);
            Assert.True(mac.IsAsTheOwnerLeftIt);
        }

        /// <summary>The same, but the next dictation is already going on. Two presses in a row would undo each other.</summary>
        [Fact]
        public void ANewDictationDoesNotPressAgainBeforeDiscordHasSettled()
        {
            mac.Discord.IsDeaf = true;
            mac.Dictate(2);
            mac.Wait(2);
            mac.ClaudeStarts();
            mac.Wait(3);
            Assert.Equal(1, mac.Discord.PressesByTysha);
            mac.Discord.IsDeaf = false;
            mac.Discord.PressByTysha();
            mac.Wait(10);
            Assert.True(mac.Discord.HeadphonesAreOff);
            Assert.Equal(DictationPhase.KeepingOff, mac.Phase);
            mac.ClaudeStops();
            mac.Wait(5);
            Assert.True(mac.IsAsTheOwnerLeftIt);
        }

        /// <summary>Discord is slow when they are being put back, and the next dictation has started.</summary>
        [Fact]
        public void ALatePressBackDoesNotSpoilTheNewDictation()
        {
            mac.ClaudeStarts();
            mac.Wait(5);
            mac.Discord.IsDeaf = true;
            mac.ClaudeStops();
            mac.Wait(3);
            Assert.Equal(2, mac.Discord.PressesByTysha);
            mac.ClaudeStarts();
            mac.Wait(2);
            mac.Discord.IsDeaf = false;
            mac.Discord.PressByTysha();
            Assert.False(mac.Discord.HeadphonesAreOff);
            mac.Wait(10);
            Assert.True(mac.Discord.HeadphonesAreOff);
            Assert.Equal(DictationPhase.KeepingOff, mac.Phase);
            mac.ClaudeStops();
            mac.Wait(5);
            Assert.True(mac.IsAsTheOwnerLeftIt);
        }

        // Everything at once

        /// <summary>Ten thousand random stories. The owner presses only where Tysha can see it: what nobody saw, nobody
        /// knows.</summary>
        [Fact]
        public void WhateverHappensTheOwnerGetsWhatTheyLeft()
        {
            for (var seed = 0; seed < 10_000; seed++)
            {
                var random = new SeededRandom((ulong)seed);
                var mac = new Simulation();
                mac.StepSeconds = random.Element(new[] { 0.1, 0.1, 0.4, 1.2 });
                mac.LaunchTysha();
                var isListening = false;
                for (var step = 0; step < 25; step++)
                {
                    switch (random.Below(10))
                    {
                        case 0:
                        case 1:
                        case 2:
                        case 3:
                            if (isListening) mac.ClaudeStops();
                            else mac.ClaudeStarts();
                            isListening = !isListening;
                            break;
                        case 4:
                            mac.Discord.Unknown = mac.Discord.Unknown == null ? random.Element(UnknownReasonCases.All) : (UnknownReason?)null;
                            break;
                        case 5:
                            mac.Discord.IsInVoice = !mac.Discord.IsInVoice;
                            break;
                        case 6:
                            mac.KillTysha();
                            break;
                        case 7:
                            if (!mac.IsRunning) mac.LaunchTysha();
                            break;
                        default:
                            if (mac.IsRunning && mac.Discord.Unknown == null)
                            {
                                mac.Wait(2.5);
                                mac.Discord.OwnerPressesHeadphones();
                                mac.Wait(2.5);
                            }
                            break;
                    }
                    mac.Wait(random.Element(new[] { 0, 0.03, 0.3, 1.45, 1.55, 4 }));
                }
                if (isListening) mac.ClaudeStops();
                mac.Discord.Unknown = null;
                if (!mac.IsRunning) mac.LaunchTysha();
                mac.Wait(15);
                Assert.True(mac.IsAsTheOwnerLeftIt, $"seed {seed}");
                Assert.True(mac.Phase == DictationPhase.Idle, $"seed {seed}");
            }
        }

        /// <summary>The same with pauses. A second test, so that the stories above stay as they were.</summary>
        [Fact]
        public void WhateverHappensWithPausesTheOwnerGetsWhatTheyLeft()
        {
            for (var seed = 0; seed < 10_000; seed++)
            {
                var random = new SeededRandom((ulong)seed);
                var mac = new Simulation();
                mac.StepSeconds = random.Element(new[] { 0.1, 0.1, 0.4, 1.2 });
                mac.LaunchTysha();
                var isListening = false;
                for (var step = 0; step < 25; step++)
                {
                    switch (random.Below(12))
                    {
                        case 0:
                        case 1:
                        case 2:
                        case 3:
                            if (isListening) mac.ClaudeStops();
                            else mac.ClaudeStarts();
                            isListening = !isListening;
                            break;
                        case 4:
                            mac.Discord.Unknown = mac.Discord.Unknown == null ? random.Element(UnknownReasonCases.All) : (UnknownReason?)null;
                            break;
                        case 5:
                            mac.Discord.IsInVoice = !mac.Discord.IsInVoice;
                            break;
                        case 6:
                            mac.KillTysha();
                            break;
                        case 7:
                            if (!mac.IsRunning) mac.LaunchTysha();
                            break;
                        case 8:
                        case 9:
                        case 10:
                            if (mac.IsPausedOnDisk) mac.ResumeTysha();
                            else mac.PauseTysha();
                            break;
                        default:
                            if (mac.IsRunning && mac.Discord.Unknown == null)
                            {
                                mac.Wait(2.5);
                                mac.Discord.OwnerPressesHeadphones();
                                mac.Wait(2.5);
                                continue;
                            }
                            break;
                    }
                    mac.Wait(random.Element(new[] { 0, 0.03, 0.3, 1.45, 1.55, 4 }));
                    if (mac.IsPausedOnDisk && mac.IsRunning && mac.Discord.Unknown == null)
                    {
                        // At most a step that is going on, a second until the next try, and that try.
                        mac.Wait(1.01 + 2 * mac.StepSeconds);
                        Assert.True(mac.IsAsTheOwnerLeftIt, $"seed {seed}, paused");
                    }
                }
                if (isListening) mac.ClaudeStops();
                mac.Discord.Unknown = null;
                if (!mac.IsRunning) mac.LaunchTysha();
                mac.Wait(15);
                Assert.True(mac.IsAsTheOwnerLeftIt, $"seed {seed}");
                Assert.True(mac.Phase == DictationPhase.Idle, $"seed {seed}");
            }
        }
    }
}
