using System;
using System.Collections.Generic;
using System.Linq;

namespace TyshaCore
{
    /// <summary>What Tysha may know about one window of Windows: never its title, which names a server or a channel.</summary>
    public sealed class WindowInfo
    {
        public WindowInfo(long handle, string className, int processId, long parent, bool isVisible, bool isMinimized, bool isCloaked)
        {
            Handle = handle;
            ClassName = className;
            ProcessId = processId;
            Parent = parent;
            IsVisible = isVisible;
            IsMinimized = isMinimized;
            IsCloaked = isCloaked;
        }

        public long Handle { get; }
        public string ClassName { get; }
        public int ProcessId { get; }

        /// <summary>0 for a top-level window.</summary>
        public long Parent { get; }

        /// <summary>The window and all its parents are visible.</summary>
        public bool IsVisible { get; }

        public bool IsMinimized { get; }

        /// <summary>Windows keeps it from the screen, for example because it is on another desktop.</summary>
        public bool IsCloaked { get; }
    }

    public static class DiscordWindows
    {
        /// <summary>
        /// Where to look for the panel, best first. The window of the page belongs to Discord's main window only while that
        /// is visible; when Discord is hidden or minimized, Chromium moves it under a hidden window of its own (DM-RES-003),
        /// so every window of the page counts, wherever it is. The one where the panel was found last time comes first.
        /// Only when Discord has no window of the page at all, its other Chromium windows are tried, top-level ones only.
        /// </summary>
        /// <param name="windows">Every window of Discord's processes, top-level and child, in the order Windows gave
        /// them.</param>
        /// <param name="lastFound">The window where the panel was found last time, if any.</param>
        public static IReadOnlyList<WindowInfo> PlacesToLook(IEnumerable<WindowInfo> windows, DiscordSettings settings, long? lastFound)
        {
            var all = windows.ToList();
            var pages = all.Where(window => string.Equals(window.ClassName, settings.PageWindowClass, StringComparison.Ordinal)).ToList();
            if (pages.Count == 0)
            {
                pages = all.Where(window => window.Parent == 0
                    && window.ClassName.StartsWith(settings.ChromiumWindowClassPrefix, StringComparison.Ordinal)).ToList();
            }

            var unique = new List<WindowInfo>();
            var seen = new HashSet<long>();
            foreach (var window in pages.Where(window => window.Handle == lastFound).Concat(pages))
            {
                if (seen.Add(window.Handle)) unique.Add(window);
            }
            return unique;
        }
    }

    /// <summary>Windows' integrity levels, the last part of their SIDs.</summary>
    public static class IntegrityLevels
    {
        public const int Untrusted = 0x0000;
        public const int Low = 0x1000;
        public const int Medium = 0x2000;
        public const int MediumPlus = 0x2100;
        public const int High = 0x3000;
        public const int System = 0x4000;

        public static string Name(int level) => level switch
        {
            Untrusted => "untrusted",
            Low => "low",
            Medium => "medium",
            MediumPlus => "medium plus",
            High => "high",
            System => "system",
            _ => $"0x{level:X4}",
        };
    }

    /// <summary>
    /// Whether Windows lets Tysha reach Discord. A program cannot reach the windows of one that runs at a higher integrity
    /// level, as Discord does when it was started as administrator and Tysha was not. UI Automation then gives only the
    /// window, never the page, so without this Tysha would only say that the buttons are not visible (DM-RES-003).
    /// </summary>
    public static class DiscordAccess
    {
        /// <param name="tyshaLevel">The integrity level of Tysha, null when unknown.</param>
        /// <param name="discordLevel">The integrity level of Discord, null when unknown.</param>
        /// <param name="discordTokenDenied">Windows refused to tell the level of Discord. It does so for a process that runs
        /// as administrator when Tysha does not, since the token of such a process belongs to the administrators.</param>
        public static bool CanReach(int? tyshaLevel, int? discordLevel, bool discordTokenDenied)
        {
            if (discordLevel is int discord) return !(tyshaLevel is int own) || discord <= own;
            // Only a program that runs as administrator itself reaches one whose level it may not read.
            if (discordTokenDenied) return tyshaLevel is int level && level >= IntegrityLevels.High;
            // Nothing is known: try, and the reading will tell.
            return true;
        }
    }

    public static class ScreenLock
    {
        /// <summary>
        /// The SessionFlags of WTSINFOEX_LEVEL1: WTS_SESSIONSTATE_LOCK is 0, WTS_SESSIONSTATE_UNLOCK is 1, anything else is
        /// unknown and does not count as locked. Windows 7 had the first two the other way round; Tysha needs Windows 10.
        /// </summary>
        public static bool IsLocked(int sessionFlags) => sessionFlags == 0;
    }
}
