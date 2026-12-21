using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace MenuCheck
{
    /// <summary>What the check asks of Windows. The check may press and click, Tysha.exe may not.</summary>
    internal static class Win
    {
        public const int ExStyle = -20; // GWL_EXSTYLE
        public const long NoActivate = 0x08000000;
        public const long ToolWindow = 0x00000080;
        public const long Topmost = 0x00000008;
        public const long Layered = 0x00080000;
        public const uint MouseLeftDown = 0x0002;
        public const uint MouseLeftUp = 0x0004;
        public const uint InputMouse = 0;
        public const uint InputKeyboard = 1;
        public const uint KeyUp = 0x0002;
        public const ushort VkMenu = 0x12;

        public delegate bool WindowCallback(IntPtr window, IntPtr parameter);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool EnumWindows(WindowCallback callback, IntPtr parameter);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindowW(string? className, string? windowName);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassNameW(IntPtr window, StringBuilder name, int size);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsWindowVisible(IntPtr window);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsWindow(IntPtr window);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetForegroundWindow(IntPtr window);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetWindowRect(IntPtr window, out Rect rect);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        public static extern IntPtr GetWindowLongPtr(IntPtr window, int index);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool PostMessageW(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint SendInput(uint count, Input[] inputs, int size);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetCursorPos(int x, int y);

        [DllImport("user32.dll")]
        public static extern int GetSystemMetrics(int index);

        /// <summary>The window a click at this point goes to.</summary>
        [DllImport("user32.dll")]
        public static extern IntPtr WindowFromPoint(Point point);

        [DllImport("user32.dll")]
        public static extern uint GetDpiForSystem();

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);

        [DllImport("shell32.dll")]
        public static extern int Shell_NotifyIconGetRect(ref NotifyIconIdentifier identifier, out Rect place);

        public static string ClassOf(IntPtr window)
        {
            var name = new StringBuilder(256);
            return GetClassNameW(window, name, name.Capacity) > 0 ? name.ToString() : "";
        }

        public static uint ProcessOf(IntPtr window)
        {
            GetWindowThreadProcessId(window, out var process);
            return process;
        }

        public static List<IntPtr> WindowsOf(uint process)
        {
            var found = new List<IntPtr>();
            EnumWindows((window, _) =>
            {
                if (ProcessOf(window) == process) found.Add(window);
                return true;
            }, IntPtr.Zero);
            return found;
        }

        public static long Style(IntPtr window) => GetWindowLongPtr(window, ExStyle).ToInt64();

        public static void Click(int x, int y)
        {
            SetCursorPos(x, y);
            var inputs = new[] { Mouse(MouseLeftDown), Mouse(MouseLeftUp) };
            SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(Input)));
        }

        /// <summary>As a person does it: the pointer comes first and rests a moment, then a quick tap, the button down and up at
        /// once, as a touchpad sends it.</summary>
        public static void Tap(int x, int y)
        {
            SetCursorPos(x, y);
            System.Threading.Thread.Sleep(200);
            Click(x, y);
        }

        /// <summary>Presses the keys one after another.</summary>
        public static void Type(params ushort[] keys)
        {
            var inputs = new List<Input>();
            foreach (var key in keys)
            {
                inputs.Add(Key(key, false));
                inputs.Add(Key(key, true));
            }
            SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf(typeof(Input)));
        }

        private static Input Mouse(uint flags) => new Input { Type = InputMouse, Data = new InputUnion { Mouse = new MouseInput { Flags = flags } } };

        private static Input Key(ushort key, bool up) =>
            new Input { Type = InputKeyboard, Data = new InputUnion { Keyboard = new KeyboardInput { VirtualKey = key, Flags = up ? KeyUp : 0 } } };

        [StructLayout(LayoutKind.Sequential)]
        public struct Rect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;

            public int CenterX => (Left + Right) / 2;
            public int CenterY => (Top + Bottom) / 2;

            public bool Contains(int x, int y) => x >= Left && x < Right && y >= Top && y < Bottom;

            public bool Overlaps(Rect other) => Left < other.Right && other.Left < Right && Top < other.Bottom && other.Top < Bottom;

            public override string ToString() => $"{Left},{Top} {Right - Left}x{Bottom - Top}";
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct Point
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct NotifyIconIdentifier
        {
            public uint Size;
            public IntPtr Window;
            public uint Id;
            public Guid Item;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct GuiThreadInfo
        {
            public uint Size;
            public uint Flags;
            public IntPtr Active;
            public IntPtr Focus;
            public IntPtr Capture;
            public IntPtr MenuOwner;
            public IntPtr MoveSize;
            public IntPtr Caret;
            public Rect CaretPlace;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct Input
        {
            public uint Type;
            public InputUnion Data;
        }

        [StructLayout(LayoutKind.Explicit)]
        public struct InputUnion
        {
            [FieldOffset(0)] public MouseInput Mouse;
            [FieldOffset(0)] public KeyboardInput Keyboard;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MouseInput
        {
            public int X;
            public int Y;
            public uint Data;
            public uint Flags;
            public uint Time;
            public IntPtr ExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct KeyboardInput
        {
            public ushort VirtualKey;
            public ushort ScanCode;
            public uint Flags;
            public uint Time;
            public IntPtr ExtraInfo;
        }
    }
}
