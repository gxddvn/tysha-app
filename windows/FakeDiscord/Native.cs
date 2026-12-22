using System;
using System.Runtime.InteropServices;
using System.Text;

namespace FakeDiscordCheck
{
    /// <summary>
    /// The functions of Windows that the check uses to put the fake Discord where the owner might have it. The check may
    /// raise windows and press keys: Tysha.exe may not, see ProgramBoundaryTests.
    /// </summary>
    internal static class Native
    {
        public const uint WmClose = 0x0010;
        public const int DwmwaCloaked = 14;
        public const uint InputKeyboard = 1;
        public const uint KeyUp = 0x0002;
        public const uint ExtendedKey = 0x0001;
        public const ushort VkReturn = 0x0D;
        public const ushort VkEscape = 0x1B;
        public const ushort VkControl = 0x11;
        public const ushort VkMenu = 0x12;
        public const ushort VkLeftWindows = 0x5B;
        public const ushort VkD = 0x44;
        public const ushort VkF4 = 0x73;

        public delegate bool WindowCallback(IntPtr window, IntPtr parameter);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool EnumWindows(WindowCallback callback, IntPtr parameter);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassNameW(IntPtr window, StringBuilder name, int size);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsWindowVisible(IntPtr window);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsIconic(IntPtr window);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetForegroundWindow(IntPtr window);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetWindowRect(IntPtr window, out Rect rect);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool PostMessageW(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint SendInput(uint count, Input[] inputs, int size);

        [DllImport("user32.dll")]
        public static extern int GetSystemMetrics(int index);

        [DllImport("dwmapi.dll")]
        public static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool ProcessIdToSessionId(uint processId, out uint sessionId);

        public static string ClassOf(IntPtr window)
        {
            var name = new StringBuilder(256);
            return GetClassNameW(window, name, name.Capacity) > 0 ? name.ToString() : "";
        }

        public static int Cloaked(IntPtr window) =>
            DwmGetWindowAttribute(window, DwmwaCloaked, out var cloaked, sizeof(int)) == 0 ? cloaked : -1;

        /// <summary>Presses the keys together and lets them go in the other order.</summary>
        public static uint Keys(params ushort[] keys)
        {
            var inputs = new Input[keys.Length * 2];
            for (var i = 0; i < keys.Length; i++)
            {
                inputs[i] = Key(keys[i], false);
                inputs[inputs.Length - 1 - i] = Key(keys[i], true);
            }
            return SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(Input)));
        }

        private static Input Key(ushort key, bool up) => new Input
        {
            Type = InputKeyboard,
            Data = new InputUnion
            {
                Keyboard = new KeyboardInput
                {
                    VirtualKey = key,
                    Flags = (up ? KeyUp : 0) | (key == VkLeftWindows ? ExtendedKey : 0),
                },
            },
        };

        [StructLayout(LayoutKind.Sequential)]
        public struct Rect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;

            public override string ToString() => $"{Left},{Top} {Right - Left}x{Bottom - Top}";
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct Input
        {
            public uint Type;
            public InputUnion Data;
        }

        /// <summary>The mouse member is there only to give the union its size.</summary>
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
