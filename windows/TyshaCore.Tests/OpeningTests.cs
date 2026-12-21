using TyshaCore;
using Xunit;

namespace TyshaCore.Tests
{
    /// <summary>What a copy opened by hand does. A twin of OpeningTests.swift.</summary>
    public class OpeningTests
    {
        private static Opening Decide(string version, string? installed, bool startsAtLogin = true, bool isRunning = true) =>
            Opening.Decide(version, installed, startsAtLogin, isRunning);

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void WithoutAnInstalledOneItOffersToInstall(bool isRunning)
        {
            Assert.Equal(Opening.Install, Decide("1.0.0", null, startsAtLogin: false, isRunning: isRunning));
        }

        /// <summary>The autostart may have stayed after someone has deleted the program.</summary>
        [Fact]
        public void TheJobAloneIsNotAnInstallation()
        {
            Assert.Equal(Opening.Install, Decide("1.0.0", null));
        }

        /// <summary>Someone has copied the program into its place by hand: it would not start at login.</summary>
        [Fact]
        public void TheAppAloneIsNotAnInstallation()
        {
            Assert.Equal(Opening.Install, Decide("1.0.0", "1.0.0", startsAtLogin: false));
        }

        [Theory]
        [InlineData("1.0.1", "1.0.0", true)]
        [InlineData("1.10.0", "1.9.0", true)]
        [InlineData("2.0.0", "1.99.99", true)]
        [InlineData("1.0.0", "0.1.0", true)]
        [InlineData("1.0.1", "1.0.0", false)]
        [InlineData("1.10.0", "1.9.0", false)]
        [InlineData("2.0.0", "1.99.99", false)]
        [InlineData("1.0.0", "0.1.0", false)]
        // The newer build of the check on GitHub (DM-APP-006).
        [InlineData("0.1.0.1", "0.1.0", true)]
        public void ANewerOneOffersToUpdate(string newer, string older, bool isRunning)
        {
            Assert.Equal(Opening.Update(older), Decide(newer, older, isRunning: isRunning));
        }

        [Theory]
        [InlineData("1.0.0", "1.0.0")]
        [InlineData("1.9.0", "1.10.0")]
        [InlineData("0.1.0", "1.0.0")]
        [InlineData("0.1.0", "0.1.0.1")]
        public void TheSameOrAnOlderOneChangesNothing(string opened, string installed)
        {
            Assert.Equal(Opening.StartInstalled, Decide(opened, installed, isRunning: false));
            Assert.Equal(Opening.TellItRuns(installed), Decide(opened, installed, isRunning: true));
        }
    }
}
