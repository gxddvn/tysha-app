using System;
using System.Collections.Generic;
using System.Globalization;

namespace TyshaCore
{
    public enum LaunchKind
    {
        /// <summary>No arguments: a person has opened the file, the downloaded one or the installed one. Shows the windows of
        /// the installation, or starts the installed Tysha. The same as an app opened by hand on the Mac (LaunchOrigin).</summary>
        OpenedByHand,
        /// <summary>"--run": the normal background run. The watchdog starts it so; on the Mac launchd runs it without
        /// arguments.</summary>
        Run,
        /// <summary>"--watchdog": what Windows starts at login. Runs Tysha and starts it again after a crash, as launchd does
        /// on the Mac (DM-APP-006).</summary>
        Watchdog,
        /// <summary>"--install" and "--uninstall": what the windows do, without the windows. Prints and ends with a status, as
        /// for scripts/tysha.sh on the Mac.</summary>
        Install,
        Uninstall,
        /// <summary>"--remove": the windows of the removal. Settings → Apps → Uninstall runs it.</summary>
        Remove,
        PrintVersion,
        /// <summary>For the first try on a real Windows: what Tysha sees of the microphone. Presses nothing.</summary>
        Microphone,
        /// <summary>One action with Discord by hand, without the microphone, like "discord ..." on the Mac.</summary>
        Discord,
        /// <summary>An argument the program does not know. It must not start the background run by mistake.</summary>
        Unknown,
    }

    public enum MicrophoneCheckCommand
    {
        /// <summary>One look at the devices, the sessions and Claude's processes.</summary>
        State,
        /// <summary>Writes every event and every change until stopped, or for some seconds.</summary>
        Watch,
    }

    /// <summary>The words after "discord", as on the Mac without "allow": Windows asks for no permission.</summary>
    public enum DiscordCheckCommand
    {
        /// <summary>Reads the state once, and writes what Tysha sees of Discord's windows. Presses nothing.</summary>
        State,
        Off,
        On,
        /// <summary>Writes every change of the state until stopped, or for some seconds. Presses nothing.</summary>
        Watch,
    }

    /// <summary>
    /// What the program was asked to do when it was started. The same as LaunchCommand.swift with LaunchOrigin.swift, but
    /// Windows has no launchd to tell a person's double click from the start at login, so here the words tell it: nothing
    /// for a person, "--watchdog" for the autostart, "--run" for the background run (DM-APP-006). The words for the
    /// microphone follow its words for Discord: "discord state" and "discord watch" there, "microphone state" and
    /// "microphone watch" here. Both watches may end after some seconds, which GitHub needs.
    /// </summary>
    public sealed class LaunchCommand : IEquatable<LaunchCommand>
    {
        /// <summary>A day: longer than any try, short enough to catch a mistyped number.</summary>
        public const int LongestWatchSeconds = 86400;

        public static readonly LaunchCommand OpenedByHand = new LaunchCommand(LaunchKind.OpenedByHand);
        public static readonly LaunchCommand Run = new LaunchCommand(LaunchKind.Run);
        public static readonly LaunchCommand Watchdog = new LaunchCommand(LaunchKind.Watchdog);
        public static readonly LaunchCommand Install = new LaunchCommand(LaunchKind.Install);
        public static readonly LaunchCommand Uninstall = new LaunchCommand(LaunchKind.Uninstall);
        public static readonly LaunchCommand Remove = new LaunchCommand(LaunchKind.Remove);

        /// <summary>The words of the run, the watchdog and the installation. Places writes the watchdog into the autostart of
        /// Windows, and the last two into Settings → Apps.</summary>
        public const string RunWord = "--run";
        public const string WatchdogWord = "--watchdog";
        public const string InstallWord = "--install";
        public const string UninstallWord = "--uninstall";
        public const string RemoveWord = "--remove";
        public static readonly LaunchCommand PrintVersion = new LaunchCommand(LaunchKind.PrintVersion);
        public static readonly LaunchCommand MicrophoneState =
            new LaunchCommand(LaunchKind.Microphone, microphone: MicrophoneCheckCommand.State);

        public LaunchKind Kind { get; }

        /// <summary>For <see cref="LaunchKind.Unknown"/>: the arguments as they were given, joined by spaces.</summary>
        public string Arguments { get; }

        /// <summary>For <see cref="LaunchKind.Microphone"/>.</summary>
        public MicrophoneCheckCommand? Microphone { get; }

        /// <summary>For <see cref="LaunchKind.Discord"/>.</summary>
        public DiscordCheckCommand? Discord { get; }

        /// <summary>For <see cref="MicrophoneCheckCommand.Watch"/> and <see cref="DiscordCheckCommand.Watch"/>: how long to
        /// watch; null until stopped.</summary>
        public int? Seconds { get; }

        private LaunchCommand(LaunchKind kind, string arguments = "", MicrophoneCheckCommand? microphone = null, int? seconds = null,
            DiscordCheckCommand? discord = null)
        {
            Kind = kind;
            Arguments = arguments;
            Microphone = microphone;
            Discord = discord;
            Seconds = seconds;
        }

        public static LaunchCommand Unknown(string arguments) => new LaunchCommand(LaunchKind.Unknown, arguments);

        public static LaunchCommand MicrophoneWatch(int? seconds = null) =>
            new LaunchCommand(LaunchKind.Microphone, microphone: MicrophoneCheckCommand.Watch, seconds: seconds);

        /// <summary>Not for <see cref="DiscordCheckCommand.Watch"/> with seconds: that is <see cref="DiscordWatch"/>.</summary>
        public static LaunchCommand DiscordCheck(DiscordCheckCommand command) => new LaunchCommand(LaunchKind.Discord, discord: command);

        public static LaunchCommand DiscordWatch(int? seconds = null) =>
            new LaunchCommand(LaunchKind.Discord, discord: DiscordCheckCommand.Watch, seconds: seconds);

        /// <param name="arguments">The command line without the program name.</param>
        public static LaunchCommand Parse(IReadOnlyList<string> arguments)
        {
            if (arguments.Count == 0) return OpenedByHand;
            if (arguments.Count == 1)
            {
                switch (arguments[0])
                {
                    case RunWord: return Run;
                    case WatchdogWord: return Watchdog;
                    case InstallWord: return Install;
                    case UninstallWord: return Uninstall;
                    case RemoveWord: return Remove;
                    case "--version": return PrintVersion;
                }
            }
            if (arguments.Count >= 2 && arguments[0] == "microphone")
            {
                if (arguments.Count == 2 && arguments[1] == "state") return MicrophoneState;
                if (arguments.Count == 2 && arguments[1] == "watch") return MicrophoneWatch();
                if (arguments.Count == 3 && arguments[1] == "watch" && ParseSeconds(arguments[2]) is int seconds)
                    return MicrophoneWatch(seconds);
            }
            if (arguments.Count >= 2 && arguments[0] == "discord")
            {
                if (arguments.Count == 2 && DiscordWord(arguments[1]) is DiscordCheckCommand command) return DiscordCheck(command);
                if (arguments.Count == 3 && arguments[1] == "watch" && ParseSeconds(arguments[2]) is int seconds)
                    return DiscordWatch(seconds);
            }
            return Unknown(string.Join(" ", arguments));
        }

        /// <summary>Only the words themselves, in small letters, as on the Mac.</summary>
        private static DiscordCheckCommand? DiscordWord(string word) => word switch
        {
            "state" => DiscordCheckCommand.State,
            "off" => DiscordCheckCommand.Off,
            "on" => DiscordCheckCommand.On,
            "watch" => DiscordCheckCommand.Watch,
            _ => null,
        };

        /// <summary>Only plain digits: "5s", "+5" or "1e3" are a typo rather than a number.</summary>
        private static int? ParseSeconds(string word)
        {
            if (word.Length == 0 || word.Length > 5) return null;
            foreach (var c in word)
            {
                if (c < '0' || c > '9') return null;
            }
            var seconds = int.Parse(word, NumberStyles.None, CultureInfo.InvariantCulture);
            return seconds >= 1 && seconds <= LongestWatchSeconds ? seconds : (int?)null;
        }

        public bool Equals(LaunchCommand? other) =>
            other is not null && Kind == other.Kind && string.Equals(Arguments, other.Arguments, StringComparison.Ordinal)
            && Microphone == other.Microphone && Discord == other.Discord && Seconds == other.Seconds;

        public override bool Equals(object? obj) => Equals(obj as LaunchCommand);

        public override int GetHashCode() =>
            ((((int)Kind * 397) ^ StringComparer.Ordinal.GetHashCode(Arguments)) * 397)
            ^ ((Microphone.HasValue ? (int)Microphone.Value + 1 : 0) * 31) ^ ((Discord.HasValue ? (int)Discord.Value + 1 : 0) * 131)
            ^ (Seconds ?? 0);

        public override string ToString() => Kind switch
        {
            LaunchKind.Unknown => $"Unknown({Arguments})",
            LaunchKind.Microphone => Seconds is int seconds ? $"Microphone({Microphone}, {seconds} s)" : $"Microphone({Microphone})",
            LaunchKind.Discord => Seconds is int seconds ? $"Discord({Discord}, {seconds} s)" : $"Discord({Discord})",
            _ => Kind.ToString(),
        };
    }
}
