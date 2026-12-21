using System;
using System.IO;
using TyshaCore;
using Xunit;

namespace TyshaCore.Tests
{
    /// <summary>The pause that the owner chooses in the menu, see docs/specs/DM-APP-003.md. A twin of PauseTests in
    /// Tests/TyshaCoreTests/PauseTests.swift.</summary>
    public class PauseTests
    {
        private readonly Simulation mac = new Simulation();

        public PauseTests()
        {
            mac.LaunchTysha();
        }

        public static readonly TheoryData<double> PauseMoments = Simulation.MomentData(0.0, 7, 0.05);
        public static readonly TheoryData<double> ResumePauses = Simulation.MomentData(0.0, 0.5, 0.05);
        public static readonly TheoryData<double> QuitSeconds = Simulation.MomentData(0.0, 0.4, 0.02);
        public static readonly TheoryData<UnknownReason, double> ReasonsAndSeconds = ReasonAndSecondsData();

        private static TheoryData<UnknownReason, double> ReasonAndSecondsData()
        {
            var data = new TheoryData<UnknownReason, double>();
            foreach (var reason in new[] { UnknownReason.ScreenLocked, UnknownReason.DiscordElevated, UnknownReason.DiscordNotRunning })
                foreach (var seconds in new[] { 3.0, 3600 })
                    data.Add(reason, seconds);
            return data;
        }

        [Fact]
        public void APausedTyshaTurnsNothingOff()
        {
            mac.PauseTysha();
            for (var round = 0; round < 3; round++)
            {
                mac.Dictate(10);
                mac.Wait(10);
            }
            Assert.Equal(0, mac.Discord.PressesByTysha);
            Assert.True(mac.IsAsTheOwnerLeftIt);
        }

        [Fact]
        public void AfterThePauseTheNextDictationTurnsThemOff()
        {
            mac.PauseTysha();
            mac.Dictate(10);
            mac.Wait(10);
            mac.ResumeTysha();
            mac.Wait(60);
            Assert.True(mac.Discord.PressesByTysha == 0, "nobody is dictating");
            mac.ClaudeStarts();
            mac.Wait(0.1);
            Assert.True(mac.Discord.HeadphonesAreOff);
            mac.ClaudeStops();
            mac.Wait(5);
            Assert.True(mac.IsAsTheOwnerLeftIt);
        }

        /// <summary>Every moment of a dictation: while the button is being pressed, while they are off, in the silence after it
        /// and while they are being put back.</summary>
        [Theory]
        [MemberData(nameof(PauseMoments))]
        public void APauseAtAnyMomentPutsThemBackAtOnce(double moment)
        {
            mac.ClaudeStarts();
            mac.Wait(Math.Min(moment, 5));
            if (moment > 5)
            {
                mac.ClaudeStops();
                mac.Wait(moment - 5);
            }
            mac.PauseTysha();
            mac.Wait(0.21); // a step that is going on, and one more
            Assert.True(mac.IsAsTheOwnerLeftIt);
            var presses = mac.Discord.PressesByTysha;
            mac.Wait(5);
            mac.ClaudeStops();
            mac.Wait(5);
            Assert.Equal(presses, mac.Discord.PressesByTysha);
            Assert.Equal(DictationPhase.Idle, mac.Phase);
        }

        [Fact]
        public void APauseDoesNotTouchWhatTheOwnerHasTurnedOff()
        {
            mac.Discord.OwnerPressesHeadphones();
            mac.ClaudeStarts();
            mac.Wait(5);
            mac.PauseTysha();
            mac.Wait(5);
            mac.ResumeTysha();
            mac.Wait(5);
            mac.ClaudeStops();
            mac.Wait(5);
            Assert.Equal(0, mac.Discord.PressesByTysha);
            Assert.True(mac.IsAsTheOwnerLeftIt);
        }

        [Theory]
        [MemberData(nameof(ReasonsAndSeconds))]
        public void APauseNeverGivesUpPuttingThemBack(UnknownReason reason, double seconds)
        {
            mac.ClaudeStarts();
            mac.Wait(5);
            mac.Discord.Unknown = reason;
            mac.PauseTysha();
            mac.Wait(seconds);
            Assert.True(mac.Discord.HeadphonesAreOff);
            Assert.NotNull(mac.MarkSavedAt);
            mac.Discord.Unknown = null;
            mac.Wait(1.2);
            Assert.True(mac.IsAsTheOwnerLeftIt, "the dictation is still going on");
        }

        /// <summary>The press has gone out, and Discord carries it out only after the pause.</summary>
        [Fact]
        public void APressThatWorksLateIsStillUndoneInAPause()
        {
            mac.Discord.IsDeaf = true;
            mac.ClaudeStarts();
            mac.Wait(0.05);
            mac.PauseTysha();
            mac.Wait(3);
            mac.Discord.IsDeaf = false;
            mac.Discord.PressByTysha();
            Assert.True(mac.Discord.HeadphonesAreOff);
            mac.Wait(10);
            Assert.True(mac.IsAsTheOwnerLeftIt);
        }

        [Theory]
        [MemberData(nameof(ResumePauses))]
        public void ResumingInTheMiddleOfADictationTurnsThemOff(double pause)
        {
            mac.ClaudeStarts();
            mac.Wait(5);
            mac.PauseTysha();
            mac.Wait(pause);
            mac.ResumeTysha();
            mac.Wait(0.4);
            Assert.True(mac.Discord.HeadphonesAreOff);
            Assert.Equal(DictationPhase.KeepingOff, mac.Phase);
            mac.ClaudeStops();
            mac.Wait(5);
            Assert.True(mac.IsAsTheOwnerLeftIt);
        }

        [Fact]
        public void ADictationThatHasBegunInAPauseIsTurnedOffWhenResumed()
        {
            mac.PauseTysha();
            mac.ClaudeStarts();
            mac.Wait(5);
            Assert.False(mac.Discord.HeadphonesAreOff);
            mac.ResumeTysha();
            mac.Wait(0.1);
            Assert.True(mac.Discord.HeadphonesAreOff);
            mac.ClaudeStops();
            mac.Wait(5);
            Assert.True(mac.IsAsTheOwnerLeftIt);
        }

        /// <summary>Resuming must not do what a pause between two phrases does not do either.</summary>
        [Fact]
        public void ResumingInTheSilenceAfterADictationWaitsForTheNextOne()
        {
            mac.PauseTysha();
            mac.Dictate(5);
            mac.Wait(0.3);
            mac.ResumeTysha();
            mac.Wait(0.3);
            Assert.Equal(0, mac.Discord.PressesByTysha);
            mac.ClaudeStarts();
            mac.Wait(0.1);
            Assert.True(mac.Discord.HeadphonesAreOff);
        }

        [Fact]
        public void ChoosingTheSameTwiceChangesNothing()
        {
            mac.ClaudeStarts();
            mac.Wait(5);
            mac.ResumeTysha();
            mac.Wait(5);
            Assert.Equal(1, mac.Discord.PressesByTysha);
            mac.PauseTysha();
            mac.Wait(1);
            mac.PauseTysha();
            mac.Wait(5);
            Assert.Equal(2, mac.Discord.PressesByTysha);
            Assert.True(mac.IsAsTheOwnerLeftIt);
        }

        // Tysha stops or crashes

        [Fact]
        public void ARestartDoesNotEndThePause()
        {
            mac.PauseTysha();
            mac.KillTysha();
            mac.Wait(3600);
            mac.LaunchTysha();
            Assert.True(mac.Logic?.IsPaused == true);
            mac.Dictate(5);
            mac.Wait(5);
            Assert.Equal(0, mac.Discord.PressesByTysha);
            mac.ResumeTysha();
            mac.QuitTysha();
            mac.LaunchTysha();
            Assert.True(mac.Logic?.IsPaused == false);
        }

        /// <summary>The pause could not put them back before the crash.</summary>
        [Fact]
        public void AfterACrashAPausedRunStillPutsThemBack()
        {
            mac.ClaudeStarts();
            mac.Wait(5);
            mac.Discord.Unknown = UnknownReason.ButtonsNotVisible;
            mac.PauseTysha();
            mac.Wait(3);
            mac.KillTysha();
            mac.Discord.Unknown = null;
            mac.Wait(5);
            mac.LaunchTysha();
            mac.Wait(0.2);
            Assert.True(mac.IsAsTheOwnerLeftIt, "the dictation is still going on");
            mac.Wait(10);
            Assert.Equal(2, mac.Discord.PressesByTysha);
        }

        [Theory]
        [MemberData(nameof(QuitSeconds))]
        public void QuittingRightAfterAPauseLosesNothing(double seconds)
        {
            mac.ClaudeStarts();
            mac.Wait(5);
            mac.PauseTysha();
            mac.Wait(seconds);
            mac.QuitTysha();
            Assert.False(mac.IsRunning);
            Assert.True(mac.IsAsTheOwnerLeftIt);
        }
    }

    public class PauseMarkTests : IDisposable
    {
        private readonly string folder = Path.Combine(Path.GetTempPath(), "tysha-tests-" + Guid.NewGuid());

        public PauseMarkTests()
        {
            Directory.CreateDirectory(folder);
        }

        public void Dispose()
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }

        [Fact]
        public void IsThereOnlyBetweenSavingAndRemoving()
        {
            var mark = new PauseMark(folder);

            Assert.False(mark.IsThere);
            mark.Save();
            mark.Save();
            Assert.True(new PauseMark(folder).IsThere, "the next run sees it");
            Assert.NotEqual(new TurnedOffMark(folder).File, mark.File);
            mark.Remove();
            Assert.False(mark.IsThere);
            mark.Remove();
        }

        [Fact]
        public void SaysWhenItCannotBeSaved()
        {
            var mark = new PauseMark(Path.Combine(folder, "nowhere", "at", "all"));
            Assert.ThrowsAny<Exception>(() => mark.Save());
        }
    }
}
