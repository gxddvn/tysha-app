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

        // Only on Windows, see windows/tests-on-one-system.md: the words for the first try on a real Windows.

        [Fact]
        public void TheMicrophoneCanBeLookedAtOnceOrWatched()
        {
            Assert.Equal(LaunchCommand.MicrophoneState, LaunchCommand.Parse(new[] { "microphone", "state" }));
            Assert.Equal(LaunchCommand.MicrophoneWatch(), LaunchCommand.Parse(new[] { "microphone", "watch" }));
            Assert.Null(LaunchCommand.Parse(new[] { "microphone", "watch" }).Seconds);
        }

        [Theory]
        [InlineData("1", 1)]
        [InlineData("30", 30)]
        [InlineData("86400", 86400)]
        public void WatchingTheMicrophoneMayEndAfterSomeSeconds(string word, int seconds)
        {
            var command = LaunchCommand.Parse(new[] { "microphone", "watch", word });
            Assert.Equal(LaunchCommand.MicrophoneWatch(seconds), command);
            Assert.Equal(seconds, command.Seconds);
        }

        public static readonly TheoryData<string[]> OtherMicrophoneArguments = new TheoryData<string[]>
        {
            new[] { "microphone" }, new[] { "microphone", "off" }, new[] { "microphone", "state", "5" },
            new[] { "microphone", "watch", "0" }, new[] { "microphone", "watch", "-1" }, new[] { "microphone", "watch", "+5" },
            new[] { "microphone", "watch", "5s" }, new[] { "microphone", "watch", "86401" }, new[] { "microphone", "watch", "" },
            new[] { "microphone", "watch", "5", "now" }, new[] { "Microphone", "watch" }, new[] { "watch" },
        };

        [Theory]
        [MemberData(nameof(OtherMicrophoneArguments))]
        public void AnythingElseAboutTheMicrophoneIsUnknown(string[] arguments)
        {
            Assert.Equal(LaunchCommand.Unknown(string.Join(" ", arguments)), LaunchCommand.Parse(arguments));
        }
    }
}
