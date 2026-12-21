using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using TyshaCore;

namespace Tysha
{
    /// <summary>One window of Discord as the diagnosis writes it: never its title, which names a server or a channel.</summary>
    internal sealed class WindowView
    {
        public WindowView(WindowInfo info, string parentClass, long owner, Rect? rect, bool isForeground, long root)
        {
            Info = info;
            ParentClass = parentClass;
            Owner = owner;
            Rect = rect;
            IsForeground = isForeground;
            Root = root;
        }

        public WindowInfo Info { get; }
        public string ParentClass { get; }
        public long Owner { get; }
        public Rect? Rect { get; }
        public bool IsForeground { get; }
        public long Root { get; }

        public override string ToString()
        {
            var parts = new List<string>
            {
                $"window {Hex(Info.Handle)} {Info.ClassName}",
                $"process {Info.ProcessId}",
                Info.Parent == 0 ? "top-level" : $"in {Hex(Info.Parent)} {ParentClass}",
                Info.IsVisible ? "visible" : "not visible",
            };
            if (Info.IsMinimized) parts.Add("minimized");
            if (Info.IsCloaked) parts.Add("cloaked");
            if (IsForeground) parts.Add("foreground");
            if (Owner != 0) parts.Add($"owner {Hex(Owner)}");
            if (Rect is Rect rect) parts.Add($"at {rect}");
            return string.Join(", ", parts);
        }

        public static string Hex(long handle) => $"0x{handle:X}";
    }

    /// <summary>
    /// What Windows itself says about Discord, before any question to Discord: its processes, its windows, whether Windows
    /// lets Tysha reach it, whether the screen is locked. Looks only: nothing here moves, shows or activates a window.
    /// </summary>
    internal static class DiscordSystem
    {
        /// <summary>The processes of the usual Discord, the main one and its helpers.</summary>
        public static HashSet<int> Processes(DiscordSettings settings)
        {
            var found = new HashSet<int>();
            foreach (var program in settings.ProgramNames)
            {
                foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(program)))
                {
                    using (process) found.Add(process.Id);
                }
            }
            return found;
        }

        /// <summary>Every window of these processes: top-level, child and message-only ones, visible or not.</summary>
        public static List<WindowInfo> Windows(ICollection<int> processes)
        {
            var found = new List<WindowInfo>();
            var seen = new HashSet<long>();
            NativeMethods.WindowCallback child = (window, _) =>
            {
                Add(window, processes, found, seen);
                return true;
            };
            NativeMethods.WindowCallback topLevel = (window, _) =>
            {
                if (Add(window, processes, found, seen)) NativeMethods.EnumChildWindows(window, child, IntPtr.Zero);
                return true;
            };
            NativeMethods.EnumWindows(topLevel, IntPtr.Zero);
            // EnumWindows leaves out the message-only windows; Chromium's hidden window might be one of them.
            var messageOnly = IntPtr.Zero;
            while ((messageOnly = NativeMethods.FindWindowEx(NativeMethods.MessageOnlyParent, messageOnly, null, null)) != IntPtr.Zero)
                topLevel(messageOnly, IntPtr.Zero);
            GC.KeepAlive(child);
            GC.KeepAlive(topLevel);
            return found;
        }

        /// <returns>Whether the window belongs to one of the processes.</returns>
        private static bool Add(IntPtr window, ICollection<int> processes, List<WindowInfo> found, HashSet<long> seen)
        {
            NativeMethods.GetWindowThreadProcessId(window, out var process);
            if (!processes.Contains((int)process)) return false;
            if (!seen.Add(window.ToInt64())) return true;
            var parent = NativeMethods.GetAncestor(window, NativeMethods.GetAncestorParent);
            var root = NativeMethods.GetAncestor(window, NativeMethods.GetAncestorRoot);
            if (root == IntPtr.Zero) root = window;
            // GA_PARENT of a top-level window is the desktop.
            var isTopLevel = root == window;
            found.Add(new WindowInfo(window.ToInt64(), ClassOf(window), (int)process, isTopLevel ? 0 : parent.ToInt64(),
                NativeMethods.IsWindowVisible(window), NativeMethods.IsIconic(root), IsCloaked(root)));
            return true;
        }

        /// <summary>The same windows with what the diagnosis writes about them.</summary>
        public static List<WindowView> Describe(IEnumerable<WindowInfo> windows)
        {
            var foreground = NativeMethods.GetForegroundWindow().ToInt64();
            return windows.Select(info =>
            {
                var handle = new IntPtr(info.Handle);
                Rect? rect = NativeMethods.GetWindowRect(handle, out var bounds) ? bounds : (Rect?)null;
                var root = NativeMethods.GetAncestor(handle, NativeMethods.GetAncestorRoot).ToInt64();
                return new WindowView(info, info.Parent == 0 ? "" : ClassOf(new IntPtr(info.Parent)),
                    NativeMethods.GetWindow(handle, NativeMethods.GetWindowOwner).ToInt64(), rect, info.Handle == foreground,
                    root == 0 ? info.Handle : root);
            }).ToList();
        }

        /// <summary>The window that has the keyboard now, as "0x… class, process …", without its title.</summary>
        public static string Foreground()
        {
            var window = NativeMethods.GetForegroundWindow();
            if (window == IntPtr.Zero) return "none";
            NativeMethods.GetWindowThreadProcessId(window, out var process);
            return $"{WindowView.Hex(window.ToInt64())} {ClassOf(window)}, process {process}";
        }

        public static string ClassOf(IntPtr window)
        {
            var name = new StringBuilder(256);
            return NativeMethods.GetClassName(window, name, name.Capacity) > 0 ? name.ToString() : "";
        }

        /// <summary>Hidden from the screen by Windows, for example on another desktop.</summary>
        private static bool IsCloaked(IntPtr window) =>
            NativeMethods.DwmGetWindowAttribute(window, NativeMethods.CloakedAttribute, out var cloaked, sizeof(int)) == 0 && cloaked != 0;

        /// <summary>The integrity level of a process, the last part of its SID; null with denied = true when Windows does not
        /// let Tysha read it.</summary>
        public static int? Integrity(int processId, out bool denied)
        {
            denied = false;
            using (var process = NativeMethods.OpenProcess(NativeMethods.ProcessQueryLimitedInformation, false, (uint)processId))
            {
                if (process.IsInvalid)
                {
                    denied = Marshal.GetLastWin32Error() == NativeMethods.AccessDenied;
                    return null;
                }
                return Integrity(process, out denied);
            }
        }

        public static int? OwnIntegrity()
        {
            using (var process = NativeMethods.OpenProcess(NativeMethods.ProcessQueryLimitedInformation, false, (uint)Process.GetCurrentProcess().Id))
            {
                return process.IsInvalid ? null : Integrity(process, out _);
            }
        }

        private static int? Integrity(ProcessHandle process, out bool denied)
        {
            denied = false;
            if (!NativeMethods.OpenProcessToken(process, NativeMethods.TokenQuery, out var token))
            {
                denied = Marshal.GetLastWin32Error() == NativeMethods.AccessDenied;
                token.Dispose();
                return null;
            }
            using (token)
            {
                NativeMethods.GetTokenInformation(token, NativeMethods.TokenIntegrityLevel, IntPtr.Zero, 0, out var length);
                if (length <= 0) return null;
                var buffer = Marshal.AllocHGlobal(length);
                try
                {
                    if (!NativeMethods.GetTokenInformation(token, NativeMethods.TokenIntegrityLevel, buffer, length, out _)) return null;
                    // TOKEN_MANDATORY_LABEL starts with the SID pointer of its SID_AND_ATTRIBUTES.
                    var sid = Marshal.ReadIntPtr(buffer);
                    var count = Marshal.ReadByte(NativeMethods.GetSidSubAuthorityCount(sid));
                    if (count == 0) return null;
                    return Marshal.ReadInt32(NativeMethods.GetSidSubAuthority(sid, (uint)(count - 1)));
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                }
            }
        }

        /// <summary>Whether the session of Tysha is locked; false when Windows does not tell, as on the Mac.</summary>
        public static bool IsScreenLocked(out string detail)
        {
            if (!NativeMethods.WTSQuerySessionInformation(IntPtr.Zero, NativeMethods.CurrentSession, NativeMethods.WtsSessionInfoEx,
                    out var buffer, out var bytes))
            {
                detail = $"Windows does not tell, error {Marshal.GetLastWin32Error()}";
                return false;
            }
            try
            {
                // WTSINFOEXW: a DWORD Level, then WTSINFOEX_LEVEL1_W at 8, because it holds 8-byte numbers. In it SessionId,
                // SessionState and SessionFlags, 4 bytes each.
                if (bytes < 20 || Marshal.ReadInt32(buffer) != 1)
                {
                    detail = $"Windows answered in another form, {bytes} bytes";
                    return false;
                }
                var flags = Marshal.ReadInt32(buffer, 16);
                detail = $"session flags {flags}";
                return ScreenLock.IsLocked(flags);
            }
            finally
            {
                NativeMethods.WTSFreeMemory(buffer);
            }
        }
    }
}
