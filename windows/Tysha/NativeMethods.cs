using System;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Tysha
{
    /// <summary>
    /// The functions of Windows that Tysha calls, declared here because the program takes nothing from outside Windows and
    /// .NET Framework (ADR-006).
    /// </summary>
    internal static class NativeMethods
    {
        /// <summary>Enough to read the path, the package and the start of a process, also of an elevated one.</summary>
        public const uint ProcessQueryLimitedInformation = 0x1000;
        public const int StillActive = 259;
        public const int InsufficientBuffer = 122;
        public const int NoPackage = 15700; // APPMODEL_ERROR_NO_PACKAGE
        public const uint NotifyChangeName = 0x1;
        public const uint NotifyChangeLastSet = 0x4;

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern ProcessHandle OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, uint processId);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool CloseHandle(IntPtr handle);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "QueryFullProcessImageNameW")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool QueryFullProcessImageName(ProcessHandle process, uint flags, StringBuilder name, ref uint size);

        /// <summary>Windows 8 and later. Returns an error code itself instead of setting the last error.</summary>
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetPackageFamilyName(ProcessHandle process, ref uint length, StringBuilder name);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetProcessTimes(ProcessHandle process, out long creation, out long exit, out long kernel, out long user);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetExitCodeProcess(ProcessHandle process, out int exitCode);

        [DllImport("ole32.dll")]
        public static extern int PropVariantClear(ref PropVariant value);

        // Windows of other programs: only looked at, never moved, shown or activated (see ProgramBoundaryTests).

        public const uint GetAncestorParent = 1; // GA_PARENT
        public const uint GetAncestorRoot = 2; // GA_ROOT
        public const uint GetWindowOwner = 4; // GW_OWNER
        public const int CloakedAttribute = 14; // DWMWA_CLOAKED
        public static readonly IntPtr MessageOnlyParent = new IntPtr(-3); // HWND_MESSAGE

        public delegate bool WindowCallback(IntPtr window, IntPtr parameter);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool EnumWindows(WindowCallback callback, IntPtr parameter);

        /// <summary>Every child, grandchild and further of a window.</summary>
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool EnumChildWindows(IntPtr parent, WindowCallback callback, IntPtr parameter);

        /// <summary>Here only to go through the message-only windows, which EnumWindows leaves out.</summary>
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "FindWindowExW")]
        public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter, string? className, string? windowName);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetClassNameW")]
        public static extern int GetClassName(IntPtr window, StringBuilder name, int capacity);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

        [DllImport("user32.dll")]
        public static extern IntPtr GetAncestor(IntPtr window, uint flags);

        [DllImport("user32.dll")]
        public static extern IntPtr GetWindow(IntPtr window, uint command);

        /// <summary>Whether the window and all its parents are visible.</summary>
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsWindowVisible(IntPtr window);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsIconic(IntPtr window);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetWindowRect(IntPtr window, out Rect rect);

        [DllImport("dwmapi.dll")]
        public static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);

        // The integrity level of a process: whether Windows lets Tysha reach its windows.

        public const uint TokenQuery = 0x0008;
        public const int TokenIntegrityLevel = 25;
        public const int AccessDenied = 5;

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool OpenProcessToken(ProcessHandle process, uint access, out TokenHandle token);

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetTokenInformation(TokenHandle token, int informationClass, IntPtr information, int length, out int returned);

        [DllImport("advapi32.dll")]
        public static extern IntPtr GetSidSubAuthorityCount(IntPtr sid);

        [DllImport("advapi32.dll")]
        public static extern IntPtr GetSidSubAuthority(IntPtr sid, uint index);

        // Whether the screen is locked.

        public const int WtsSessionInfoEx = 25; // WTSSessionInfoEx
        public const uint CurrentSession = 0xFFFFFFFF; // WTS_CURRENT_SESSION

        [DllImport("wtsapi32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "WTSQuerySessionInformationW")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool WTSQuerySessionInformation(IntPtr server, uint sessionId, int informationClass, out IntPtr buffer, out int bytes);

        [DllImport("wtsapi32.dll")]
        public static extern void WTSFreeMemory(IntPtr memory);

        [DllImport("advapi32.dll")]
        public static extern int RegNotifyChangeKeyValue(
            SafeRegistryHandle key,
            [MarshalAs(UnmanagedType.Bool)] bool watchSubtree,
            uint filter,
            SafeWaitHandle changed,
            [MarshalAs(UnmanagedType.Bool)] bool asynchronous);
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;

        public override string ToString() => $"{Left},{Top} {Right - Left}x{Bottom - Top}";
    }

    internal sealed class TokenHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public TokenHandle() : base(true)
        {
        }

        protected override bool ReleaseHandle() => NativeMethods.CloseHandle(handle);
    }

    /// <summary>
    /// A handle of another process. While it is open, Windows does not give the number of the process to a new one, so a
    /// process identified once stays identified until it ends.
    /// </summary>
    internal sealed class ProcessHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public ProcessHandle() : base(true)
        {
        }

        protected override bool ReleaseHandle() => NativeMethods.CloseHandle(handle);
    }
}
