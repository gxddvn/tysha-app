using TyshaCore;
using Xunit;

namespace TyshaCore.Tests
{
    /// <summary>
    /// Whether a person has opened the file. A twin of LaunchOriginTests.swift: on the Mac launchd tells it by the name of the
    /// process; Windows has no launchd, so the words tell it (DM-APP-006).
    /// </summary>
    public class LaunchOriginTests
    {
        [Fact]
        public void AnAppOpenedByHandIsRecognised()
        {
            // A double click, the Start menu or Settings: Windows passes no words.
            Assert.Equal(LaunchKind.OpenedByHand, LaunchCommand.Parse(new string[0]).Kind);
        }

        /// <summary>Otherwise the Tysha that Windows starts at login would show the windows of the installation, and none
        /// would run.</summary>
        [Fact]
        public void TheAutostartIsNotAnAppOpenedByHand()
        {
            Assert.Equal(LaunchKind.Watchdog, LaunchCommand.Parse(new[] { "--watchdog" }).Kind);
            Assert.Equal(LaunchKind.Run, LaunchCommand.Parse(new[] { "--run" }).Kind);
        }

        [Theory]
        [InlineData("")]
        [InlineData("--Run")]
        [InlineData("run")]
        [InlineData("/watchdog")]
        [InlineData("--watchdog --run")]
        public void NeitherIsAnythingElse(string words)
        {
            var arguments = words.Length == 0 ? new[] { "" } : words.Split(' ');
            Assert.Equal(LaunchKind.Unknown, LaunchCommand.Parse(arguments).Kind);
        }
    }
}
