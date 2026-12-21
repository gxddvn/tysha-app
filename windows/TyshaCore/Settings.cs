using System;
using System.Collections.Generic;

namespace TyshaCore
{
    /// <summary>Why a process counts as Claude's, or that it does not.</summary>
    public enum ClaudeMatch
    {
        No,
        /// <summary>Its package is one of Claude's.</summary>
        ByPackage,
        /// <summary>It lies in the folder of one of Claude's packages, but its package could not be read.</summary>
        ByPackageFolder,
        /// <summary>It lies in the folder of the old installation, without a package.</summary>
        ByFolder,
    }

    /// <summary>
    /// Everything that may need changing without touching the logic. The only place for such values, like Settings.swift
    /// on the Mac.
    /// </summary>
    public sealed class Settings
    {
        /// <summary>The program, its folder in %LOCALAPPDATA% and its log are called so.</summary>
        public string Name { get; set; } = "Tysha";

        /// <summary>
        /// Taken while Tysha runs, so that only one runs at a time: two would press the same button twice. Local, because
        /// every user of the computer has a Discord of their own. Windows lets it go when the program ends, even by force.
        /// </summary>
        public string MutexName { get; set; } = @"Local\Tysha";

        /// <summary>Taken by the watchdog, so that one watchdog runs at a time (DM-APP-006).</summary>
        public string WatchdogMutexName { get; set; } = @"Local\Tysha.Watchdog";

        /// <summary>
        /// An event that the installation sets to ask the running Tysha and its watchdog to stop the ordinary way: Tysha puts
        /// the headphones back first, as at taskkill. Both wait for it while they run.
        /// </summary>
        public string StopEventName { get; set; } = @"Local\Tysha.Stop";

        /// <summary>The watchdog starts Tysha again no more often than this, as launchd does on the Mac: one that fails at
        /// once does not run again and again.</summary>
        public double RestartIntervalSeconds { get; set; } = 10.0;

        /// <summary>How long the watchdog waits to hear how the end of the session ended when it has heard nothing itself. If
        /// Windows is still there after this, the session has gone on, and Tysha starts again.</summary>
        public double SessionWaitSeconds { get; set; } = 30.0;

        /// <summary>How long the installation waits for the running Tysha to stop. Usually 0.3 s is enough, but Discord may
        /// be slow to give the headphones back. The same 15 s as on the Mac.</summary>
        public double StopWaitSeconds { get; set; } = 15.0;

        /// <summary>The page of the project, for Settings → Apps.</summary>
        public string ProjectPage { get; set; } = "https://github.com/gxddvn/tysha-app";

        /// <summary>How long Claude must be silent before the dictation counts as over. At the start of a dictation the
        /// microphone may go away for 75 ms, and the shortest pause between two dictations in a row was 0.68 s (on the Mac,
        /// DM-CORE-001).</summary>
        public double PauseSeconds { get; set; } = 1.5;

        /// <summary>How often to look at Discord while the headphones are off because of Tysha, and to try again while its
        /// state is unknown.</summary>
        public double LookIntervalSeconds { get; set; } = 1.0;

        /// <summary>How often to look whether the trouble is over, between dictations and only while there is
        /// trouble.</summary>
        public double CheckIntervalSeconds { get; set; } = 5.0;

        /// <summary>How long to wait after a press that Discord did not confirm: a slow Discord may still carry it
        /// out.</summary>
        public double PressAgainSeconds { get; set; } = 10.0;

        /// <summary>If Tysha has not been running for longer than this, it no longer knows who has turned the headphones
        /// off.</summary>
        public double OldestMarkSeconds { get; set; } = 600.0;

        /// <summary>When the log gets larger, it becomes the old one and a new one begins, so there are at most two of this
        /// size. One dictation takes about 300 bytes.</summary>
        public int LargestLogBytes { get; set; } = 1000000;

        /// <summary>
        /// How long the end of the session waits for the headphones to come back. Windows gives a program 5 s before it lets
        /// the owner close it, and Tysha asks Discord only once then, as on the Mac.
        /// </summary>
        public double QuitSeconds { get; set; } = 4.5;

        /// <summary>
        /// The package family names of Claude: the usual installation, the Microsoft Store and the beta. A name is the
        /// package name and the publisher ID joined by '_'. Seen in the code of Claude and in Anthropic's guide, see
        /// docs/specs/DM-RES-003.md.
        /// </summary>
        public IReadOnlyList<string> ClaudePackageFamilies { get; set; } = new[]
        {
            "Claude_pzs8sxrjxfjjc",
            "AnthropicPBC.Claude_fnn82j28hfe8t",
            "ClaudeNestBeta_pzs8sxrjxfjjc",
        };

        /// <summary>The old installation of Claude, without a package: these folders in %LOCALAPPDATA%.</summary>
        public IReadOnlyList<string> ClaudeFolders { get; set; } = new[] { "AnthropicClaude" };

        /// <summary>How often to look at the microphone in case Windows sent no event.</summary>
        public double PollIntervalSeconds { get; set; } = 1.0;

        /// <summary>
        /// How long a microphone whose sessions cannot be read keeps a dictation from ending. Longer than a device takes to
        /// come back after Windows wakes or its driver restarts; short enough that a microphone that never answers does not
        /// keep the headphones off for good. See ReadFailures.
        /// </summary>
        public double UnreadableMicrophoneSeconds { get; set; } = 10.0;

        public DiscordSettings Discord { get; set; } = new DiscordSettings();

        /// <summary>
        /// Whether a process is Claude's. Every process of Claude counts, not only the main one: on Windows the microphone
        /// is taken by a child process, the Audio Service, and Quick Write may take it with another one. The file name
        /// decides nothing, because Claude Code is also called claude.exe.
        /// </summary>
        /// <param name="packageFamilyName">The package of the process, null when it has none or it could not be read.</param>
        /// <param name="imagePath">The full path of its program, null when it could not be read.</param>
        /// <param name="localAppData">The %LOCALAPPDATA% folder of the user.</param>
        public ClaudeMatch IsClaude(string? packageFamilyName, string? imagePath, string? localAppData)
        {
            if (!string.IsNullOrEmpty(packageFamilyName) && Contains(ClaudePackageFamilies, packageFamilyName!))
                return ClaudeMatch.ByPackage;
            if (string.IsNullOrEmpty(imagePath)) return ClaudeMatch.No;
            var folders = Folders(imagePath!);

            // A package lies in a folder named <name>_<version>_<architecture>_<resource ID>_<publisher ID>.
            foreach (var family in ClaudePackageFamilies)
            {
                var split = family.LastIndexOf('_');
                if (split <= 0 || split == family.Length - 1) continue;
                var start = family.Substring(0, split + 1);
                var end = family.Substring(split);
                foreach (var folder in folders)
                {
                    if (folder.Length > start.Length + end.Length
                        && folder.StartsWith(start, StringComparison.OrdinalIgnoreCase)
                        && folder.EndsWith(end, StringComparison.OrdinalIgnoreCase))
                        return ClaudeMatch.ByPackageFolder;
                }
            }

            if (!string.IsNullOrEmpty(localAppData))
            {
                var root = Folders(localAppData!);
                foreach (var name in ClaudeFolders)
                {
                    if (folders.Count > root.Count && StartsWith(folders, root)
                        && string.Equals(folders[root.Count], name, StringComparison.OrdinalIgnoreCase))
                        return ClaudeMatch.ByFolder;
                }
            }
            return ClaudeMatch.No;
        }

        private static bool Contains(IReadOnlyList<string> names, string name)
        {
            foreach (var each in names)
            {
                if (string.Equals(each, name, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        /// <summary>The parts of a Windows path, without empty ones: C:\a\\b\ gives C:, a, b.</summary>
        private static List<string> Folders(string path)
        {
            var parts = new List<string>();
            foreach (var part in path.Split('\\', '/'))
            {
                if (part.Length > 0) parts.Add(part);
            }
            return parts;
        }

        private static bool StartsWith(List<string> path, List<string> root)
        {
            for (var i = 0; i < root.Count; i++)
            {
                if (!string.Equals(path[i], root[i], StringComparison.OrdinalIgnoreCase)) return false;
            }
            return true;
        }
    }

    /// <summary>
    /// What Tysha knows about Discord, like Settings.Discord in Settings.swift. The classes of its page are those seen on the
    /// Mac in versions 0.0.421 and 0.0.429; Electron gives the same page on Windows (DM-RES-003). Another update may change
    /// any of it. Class names there end with random letters, so only their beginnings are used.
    /// </summary>
    public sealed class DiscordSettings
    {
        /// <summary>
        /// The program of the usual Discord, in %LOCALAPPDATA%\Discord\app-&lt;version&gt;. Like on the Mac, only the usual one:
        /// PTB is DiscordPTB.exe and Canary DiscordCanary.exe. Its helper processes have the same name.
        /// </summary>
        public IReadOnlyList<string> ProgramNames { get; set; } = new[] { "Discord.exe" };

        /// <summary>
        /// The window of the page in Chromium. It moves under a hidden window of Chromium while Discord is hidden or covered, so
        /// Tysha looks for it among all the windows of Discord, not under its main window (DM-RES-003).
        /// </summary>
        public string PageWindowClass { get; set; } = "Chrome_RenderWidgetHostHWND";

        /// <summary>The other windows of Chromium: tried only when Discord has no window of the page at all.</summary>
        public string ChromiumWindowClassPrefix { get; set; } = "Chrome_WidgetWin_";

        /// <summary>What UI Automation calls an element with role="switch" (AriaRole). Chromium gives it to the two buttons.</summary>
        public string SwitchRole { get; set; } = "switch";

        /// <summary>The bottom-left panel: voice connection, microphone and headphones.</summary>
        public string PanelClassPrefix { get; set; } = "panels_";

        /// <summary>The look of a button that has turned something off.</summary>
        public string RedClassPrefix { get; set; } = "redGlow";

        /// <summary>In the panel only while the owner is in a voice channel or is connecting to one.</summary>
        public string VoiceClassPrefix { get; set; } = "rtcConnectionStatus";

        /// <summary>Parts of the window that Tysha never looks into.</summary>
        public IReadOnlyList<string> ChatClassPrefixes { get; set; } = new[] { "chat_", "chatContent", "messagesWrapper" };

        /// <summary>The whole window had about 450 elements on the Mac. A limit in case a window never ends.</summary>
        public int MaximumElements { get; set; } = 5000;

        /// <summary>How long Discord needs to show the real state of a window that is not visible.</summary>
        public double RefreshSeconds { get; set; } = 0.05;

        /// <summary>How long to wait until Discord shows that it has switched. It took 12–50 ms on the Mac.</summary>
        public double ConfirmSeconds { get; set; } = 1.0;

        /// <summary>How long one question to Discord may take, through UI Automation.</summary>
        public double AnswerSeconds { get; set; } = 1.0;

        /// <summary>How long one look may take in all. A slow Discord answers each question in time but may still have many
        /// elements; then it counts as not answering instead of holding the command.</summary>
        public double LookSeconds { get; set; } = 5.0;

        /// <summary>How often to look for a new Discord, or for the buttons of one that has not shown them yet.</summary>
        public double ReadyIntervalSeconds { get; set; } = 2.0;

        /// <summary>A Discord that does not show its buttons for long, on its login screen for example, is asked less and less
        /// often, up to this.</summary>
        public double ReadyMaximumIntervalSeconds { get; set; } = 30.0;

        /// <summary>Whether a program is the usual Discord, by its file name. The folder decides nothing: Discord may be
        /// installed elsewhere.</summary>
        /// <param name="imagePath">The full path of the program, or only its file name; null when it could not be read.</param>
        public bool IsDiscord(string? imagePath)
        {
            if (string.IsNullOrEmpty(imagePath)) return false;
            var path = imagePath!;
            var name = path.Substring(path.LastIndexOfAny(new[] { '\\', '/' }) + 1);
            foreach (var program in ProgramNames)
            {
                if (string.Equals(program, name, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }
    }
}
