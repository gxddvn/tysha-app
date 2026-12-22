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

        /// <summary>Zero when the process has no console.</summary>
        [DllImport("kernel32.dll")]
        public static extern IntPtr GetConsoleWindow();

        /// <summary>The console of the process that started this one, for AttachConsole.</summary>
        public const int AttachParentProcess = -1;

        /// <summary>False when the parent has no console: then there is no Ctrl+C to hear either.</summary>
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool AttachConsole(int processId);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetConsoleCtrlHandler(ConsoleControlHandler handler, [MarshalAs(UnmanagedType.Bool)] bool add);

        // The icon next to the clock and its menu (DM-APP-005). None of these shows, moves or activates a window of another
        // program: the menu itself is a popup of WPF that is never activated.

        public const uint NotifyAdd = 0; // NIM_ADD
        public const uint NotifyModify = 1; // NIM_MODIFY
        public const uint NotifyDelete = 2; // NIM_DELETE
        public const uint NotifySetVersion = 4; // NIM_SETVERSION
        public const uint NotifyIconVersion4 = 4; // NOTIFYICON_VERSION_4
        public const uint NotifyMessage = 0x01; // NIF_MESSAGE
        public const uint NotifyIcon = 0x02; // NIF_ICON
        public const uint NotifyTip = 0x04; // NIF_TIP
        public const uint NotifyShowTip = 0x80; // NIF_SHOWTIP
        public const uint IconSelected = 0x0400; // NIN_SELECT: a click with the left button
        public const uint IconKeySelected = 0x0401; // NIN_KEYSELECT: Enter or Space on the icon
        public const uint WmContextMenu = 0x007B; // WM_CONTEXTMENU: a click with the right button
        public const uint WmSettingChange = 0x001A; // WM_SETTINGCHANGE
        public const int SmallIconWidth = 49; // SM_CXSMICON

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "Shell_NotifyIconW")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool Shell_NotifyIcon(uint message, ref NotifyIconData data);

        public const int IconsChanged = 0x08000000; // SHCNE_ASSOCCHANGED: Windows reads the icons of all files again

        /// <summary>Tells Explorer what has changed. Only the installation does.</summary>
        [DllImport("shell32.dll")]
        public static extern void SHChangeNotify(int what, uint flags, IntPtr first, IntPtr second);

        /// <summary>Returns an HRESULT, 0 when the icon is found.</summary>
        [DllImport("shell32.dll")]
        public static extern int Shell_NotifyIconGetRect(ref NotifyIconIdentifier identifier, out Rect place);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "RegisterWindowMessageW")]
        public static extern uint RegisterWindowMessage(string name);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr CreateIconFromResourceEx(byte[] data, uint size, [MarshalAs(UnmanagedType.Bool)] bool isIcon,
            uint version, int width, int height, uint flags);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool DestroyIcon(IntPtr icon);

        [DllImport("user32.dll")]
        public static extern int GetSystemMetrics(int index);

        /// <summary>Windows 10 1607 and later.</summary>
        [DllImport("user32.dll")]
        public static extern uint GetDpiForSystem();

        public const uint MonitorDefaultToNearest = 2; // MONITOR_DEFAULTTONEAREST

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromRect(ref Rect rect, uint flags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetMonitorInfoW")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

        // While the menu is open: a click anywhere else or another active window closes it, as on the Mac. Both only listen.

        public const int MouseHookLowLevel = 14; // WH_MOUSE_LL
        public const uint WmLeftButtonDown = 0x0201;
        public const uint WmLeftButtonUp = 0x0202;
        public const uint WmRightButtonUp = 0x0205;
        public const uint WmRightButtonDown = 0x0204;
        public const uint WmMiddleButtonDown = 0x0207;
        public const uint WmExtraButtonDown = 0x020B;
        public const uint EventForeground = 0x0003; // EVENT_SYSTEM_FOREGROUND
        public const uint WinEventOutOfContext = 0x0000; // WINEVENT_OUTOFCONTEXT
        public const uint WinEventSkipOwnProcess = 0x0002; // WINEVENT_SKIPOWNPROCESS

        public delegate IntPtr HookProcedure(int code, IntPtr message, IntPtr data);

        public delegate void WinEventProcedure(IntPtr hook, uint happened, IntPtr window, int objectId, int childId, uint thread, uint time);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "SetWindowsHookExW")]
        public static extern IntPtr SetWindowsHookEx(int kind, HookProcedure procedure, IntPtr module, uint thread);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool UnhookWindowsHookEx(IntPtr hook);

        /// <summary>Only reads where the pointer is.</summary>
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetCursorPos(out ScreenPoint point);

        [DllImport("user32.dll")]
        public static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);

        [DllImport("user32.dll")]
        public static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, WinEventProcedure procedure, uint process,
            uint thread, uint flags);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool UnhookWinEvent(IntPtr hook);

        [DllImport("advapi32.dll")]
        public static extern int RegNotifyChangeKeyValue(
            SafeRegistryHandle key,
            [MarshalAs(UnmanagedType.Bool)] bool watchSubtree,
            uint filter,
            SafeWaitHandle changed,
            [MarshalAs(UnmanagedType.Bool)] bool asynchronous);

        // The installation, the watchdog and the removal (DM-APP-006).

        public const uint MoveReplaceExisting = 0x1; // MOVEFILE_REPLACE_EXISTING
        public const uint MoveWriteThrough = 0x8; // MOVEFILE_WRITE_THROUGH
        public const uint CreateNoWindow = 0x08000000; // CREATE_NO_WINDOW: a console program without a console window

        /// <summary>Replaces a file with another in one move.</summary>
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "MoveFileExW")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool MoveFileEx(string existing, string replacement, uint flags);

        /// <summary>Process.Start of .NET Framework lets the new process inherit every handle that may be inherited, also the
        /// pipes of whoever started this one, and the watchdog lives long: this inherits none.</summary>
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "CreateProcessW")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool CreateProcess(string application, StringBuilder commandLine, IntPtr processAttributes, IntPtr threadAttributes,
            [MarshalAs(UnmanagedType.Bool)] bool inheritHandles, uint flags, IntPtr environment, string? currentDirectory,
            ref StartupInfo startup, out ProcessInformation information);

        [DllImport("kernel32.dll", SetLastError = true, EntryPoint = "GetExitCodeProcess")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetExitCodeOf(SafeWaitHandle process, out int exitCode);

        /// <summary>Only the copy that a person has opened calls this (OpenedByHand), never the Tysha that turns off the
        /// headphones: ProgramBoundaryTests checks that.</summary>
        [DllImport("comctl32.dll", SetLastError = true)]
        public static extern int TaskDialogIndirect(ref TaskDialogConfig config, out int button, IntPtr radioButton, IntPtr verificationChecked);
    }

    /// <summary>STARTUPINFOW.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct StartupInfo
    {
        public int Size;
        public IntPtr Reserved;
        public IntPtr Desktop;
        public IntPtr Title;
        public int X;
        public int Y;
        public int Width;
        public int Height;
        public int ColumnCount;
        public int RowCount;
        public int FillAttribute;
        public int Flags;
        public short ShowWindow;
        public short Reserved2Size;
        public IntPtr Reserved2;
        public IntPtr StandardInput;
        public IntPtr StandardOutput;
        public IntPtr StandardError;
    }

    /// <summary>PROCESS_INFORMATION.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct ProcessInformation
    {
        public IntPtr Process;
        public IntPtr Thread;
        public int ProcessId;
        public int ThreadId;
    }

    /// <summary>TASKDIALOGCONFIG. Packed to one byte in commctrl.h. The strings are pointers that Dialogs allocates and frees
    /// itself.</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    internal struct TaskDialogConfig
    {
        public uint Size;
        public IntPtr Owner;
        public IntPtr Instance;
        public uint Flags;
        public uint CommonButtons;
        public IntPtr WindowTitle;
        public IntPtr MainIcon;
        public IntPtr MainInstruction;
        public IntPtr Content;
        public uint ButtonCount;
        public IntPtr Buttons;
        public int DefaultButton;
        public uint RadioButtonCount;
        public IntPtr RadioButtons;
        public int DefaultRadioButton;
        public IntPtr VerificationText;
        public IntPtr ExpandedInformation;
        public IntPtr ExpandedControlText;
        public IntPtr CollapsedControlText;
        public IntPtr FooterIcon;
        public IntPtr Footer;
        public IntPtr Callback;
        public IntPtr CallbackData;
        public uint Width;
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

    /// <summary>NOTIFYICONDATAW.</summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct NotifyIconData
    {
        public uint Size;
        public IntPtr Window;
        public uint Id;
        public uint Flags;
        public uint CallbackMessage;
        public IntPtr Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Tip;
        public uint State;
        public uint StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string Info;
        public uint TimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string InfoTitle;
        public uint InfoFlags;
        public Guid Item;
        public IntPtr BalloonIcon;
    }

    /// <summary>NOTIFYICONIDENTIFIER.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct NotifyIconIdentifier
    {
        public uint Size;
        public IntPtr Window;
        public uint Id;
        public Guid Item;
    }

    /// <summary>MONITORINFO.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct MonitorInfo
    {
        public uint Size;
        public Rect Monitor;
        public Rect Work;
        public uint Flags;
    }

    /// <summary>POINT.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct ScreenPoint
    {
        public int X;
        public int Y;
    }

    /// <summary>MSLLHOOKSTRUCT.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct MouseHookData
    {
        public ScreenPoint Point;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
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
