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

        /// <summary>The words of the Mac without "allow": Windows asks for no permission.</summary>
        [Theory]
        [InlineData("state", DiscordCheckCommand.State)]
        [InlineData("off", DiscordCheckCommand.Off)]
        [InlineData("on", DiscordCheckCommand.On)]
        [InlineData("watch", DiscordCheckCommand.Watch)]
        public void DiscordTakesOneKnownWord(string word, DiscordCheckCommand command)
        {
            var parsed = LaunchCommand.Parse(new[] { "discord", word });
            Assert.Equal(LaunchCommand.DiscordCheck(command), parsed);
            Assert.Equal(LaunchKind.Discord, parsed.Kind);
            Assert.Null(parsed.Seconds);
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

        [Theory]
        [InlineData("1", 1)]
        [InlineData("20", 20)]
        [InlineData("86400", 86400)]
        public void WatchingDiscordMayEndAfterSomeSeconds(string word, int seconds)
        {
            var command = LaunchCommand.Parse(new[] { "discord", "watch", word });
            Assert.Equal(LaunchCommand.DiscordWatch(seconds), command);
            Assert.Equal(seconds, command.Seconds);
            Assert.NotEqual(LaunchCommand.MicrophoneWatch(seconds), command);
        }

        public static readonly TheoryData<string[]> OtherDiscordArguments = new TheoryData<string[]>
        {
            new[] { "discord", "allow" }, new[] { "discord", "Off" }, new[] { "discord", "state", "5" }, new[] { "discord", "off", "5" },
            new[] { "discord", "watch", "0" }, new[] { "discord", "watch", "5s" }, new[] { "discord", "watch", "86401" },
            new[] { "discord", "watch", "5", "now" }, new[] { "Discord", "state" }, new[] { "state" },
        };

        [Theory]
        [MemberData(nameof(OtherDiscordArguments))]
        public void AnythingElseAboutDiscordIsUnknown(string[] arguments)
        {
            Assert.Equal(LaunchCommand.Unknown(string.Join(" ", arguments)), LaunchCommand.Parse(arguments));
        }
    }
}
