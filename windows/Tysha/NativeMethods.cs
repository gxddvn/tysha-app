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

        // The hidden window that hears requests to stop: the end of the session and taskkill. It is never shown.

        public const uint WmClose = 0x0010; // WM_CLOSE
        public const uint WmQueryEndSession = 0x0011; // WM_QUERYENDSESSION
        public const uint WmEndSession = 0x0016; // WM_ENDSESSION
        public const uint PopupStyle = 0x80000000; // WS_POPUP, and no WS_VISIBLE
        public const uint ToolWindowStyle = 0x00000080; // WS_EX_TOOLWINDOW: never on the taskbar
        public const uint NoActivateStyle = 0x08000000; // WS_EX_NOACTIVATE

        public delegate IntPtr WindowProcedure(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "RegisterClassExW")]
        public static extern ushort RegisterClassEx(ref WindowClass windowClass);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "CreateWindowExW")]
        public static extern IntPtr CreateWindowEx(uint extendedStyle, string className, string windowName, uint style, int x, int y,
            int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr parameter);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "DefWindowProcW")]
        public static extern IntPtr DefWindowProc(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetMessageW")]
        public static extern int GetMessage(out WindowMessage message, IntPtr window, uint first, uint last);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "DispatchMessageW")]
        public static extern IntPtr DispatchMessage(ref WindowMessage message);

        /// <summary>What Windows shows next to Tysha if the end of the session has to wait for it.</summary>
        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool ShutdownBlockReasonCreate(IntPtr window, string reason);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetModuleHandleW")]
        public static extern IntPtr GetModuleHandle(string? module);

        public const uint ControlC = 0; // CTRL_C_EVENT
        public const uint ControlBreak = 1; // CTRL_BREAK_EVENT
        public const uint ConsoleClosed = 2; // CTRL_CLOSE_EVENT: the window of the console was closed

        [return: MarshalAs(UnmanagedType.Bool)]
        public delegate bool ConsoleControlHandler(uint type);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetConsoleCtrlHandler(ConsoleControlHandler handler, [MarshalAs(UnmanagedType.Bool)] bool add);

        [DllImport("advapi32.dll")]
        public static extern int RegNotifyChangeKeyValue(
            SafeRegistryHandle key,
            [MarshalAs(UnmanagedType.Bool)] bool watchSubtree,
            uint filter,
            SafeWaitHandle changed,
            [MarshalAs(UnmanagedType.Bool)] bool asynchronous);
    }

    /// <summary>WNDCLASSEXW.</summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct WindowClass
    {
        public uint Size;
        public uint Style;
        public NativeMethods.WindowProcedure Procedure;
        public int ClassExtra;
        public int WindowExtra;
        public IntPtr Instance;
        public IntPtr Icon;
        public IntPtr Cursor;
        public IntPtr Background;
        public string? MenuName;
        public string ClassName;
        public IntPtr SmallIcon;
    }

    /// <summary>MSG.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct WindowMessage
    {
        public IntPtr Window;
        public uint Message;
        public IntPtr WParam;
        public IntPtr LParam;
        public uint Time;
        public int X;
        public int Y;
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
