using TyshaCore;
using Xunit;

namespace TyshaCore.Tests
{
    /// <summary>Light or dark. A twin of Tests/TyshaCoreTests/ThemeTests.swift.</summary>
    public class ThemeTests
    {
        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("something else")]
        public void WithoutAChoiceItLooksLikeWindows(string? saved)
        {
            var choice = new ThemeChoice(saved);
            foreach (var system in new[] { Theme.Light, Theme.Dark }) Assert.Equal(system, choice.For(system));
        }

        [Theory]
        [InlineData(Theme.Light)]
        [InlineData(Theme.Dark)]
        public void EveryClickChangesWhatIsSeen(Theme system)
        {
            var choice = new ThemeChoice(null);
            choice.Toggle(system);
            Assert.Equal(system.Other(), choice.For(system));
            choice.Toggle(system);
            Assert.Equal(system, choice.For(system));
            Assert.True(choice.Chosen == null, "it follows Windows again");
            Assert.Equal(system.Other(), choice.For(system.Other()));
        }

        /// <summary>Windows may change from light to dark in the evening.</summary>
        [Theory]
        [InlineData(Theme.Light)]
        [InlineData(Theme.Dark)]
        public void TheChoiceStaysWhenWindowsChanges(Theme system)
        {
            var choice = new ThemeChoice(null);
            choice.Toggle(system);
            var chosen = system.Other();
            Assert.Equal(chosen, choice.For(chosen));
            Assert.Equal(chosen, choice.For(system));
            // A click while Windows happens to look the same still changes what is seen.
            choice.Toggle(chosen);
            Assert.Equal(system, choice.For(chosen));
        }

        [Theory]
        [InlineData(Theme.Light)]
        [InlineData(Theme.Dark)]
        public void TheChoiceSurvivesARestart(Theme chosen)
        {
            var choice = new ThemeChoice(chosen.Code());
            foreach (var system in new[] { Theme.Light, Theme.Dark }) Assert.Equal(chosen, choice.For(system));
        }
    }
}
