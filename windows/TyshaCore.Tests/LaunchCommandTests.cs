using TyshaCore;
using Xunit;

namespace TyshaCore.Tests
{
    public class LaunchCommandTests
    {
        [Fact]
        public void NoArgumentsStartTheNormalRun()
        {
            Assert.Equal(LaunchCommand.Run, LaunchCommand.Parse(new string[0]));
        }

        [Fact]
        public void VersionFlagPrintsTheVersion()
        {
            Assert.Equal(LaunchCommand.PrintVersion, LaunchCommand.Parse(new[] { "--version" }));
        }

        public static readonly TheoryData<string[]> OtherArguments = new TheoryData<string[]>
        {
            new[] { "--verison" }, new[] { "--version", "extra" }, new[] { "" }, new[] { "discord" },
            new[] { "discord", "toggle" }, new[] { "discord", "off", "now" }, new[] { "off" }, new[] { "--uninstall", "now" },
        };

        [Theory]
        [MemberData(nameof(OtherArguments))]
        public void AnythingElseIsUnknownAndNeverStartsTheRun(string[] arguments)
        {
            Assert.Equal(LaunchCommand.Unknown(string.Join(" ", arguments)), LaunchCommand.Parse(arguments));
        }
    }
}
