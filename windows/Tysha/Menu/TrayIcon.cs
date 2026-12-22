using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TyshaCore;

namespace Tysha
{
    /// <summary>
    /// The icon next to the clock, through Shell_NotifyIcon of Windows. Its messages come to a hidden window of its own on the
    /// thread of the menu; the window is never shown and cannot be activated. A click only tells <see cref="Clicked"/>: what
    /// opens is the business of the menu.
    /// </summary>
    internal sealed class TrayIcon : IDisposable
    {
        /// <summary>The class of the hidden window: the check on GitHub finds the icon of Tysha by it.</summary>
        public const string WindowClassName = "Tysha.Tray";
        /// <summary>WM_APP + 1: how Windows tells about the icon. The check on GitHub sends it too, to open the menu without
        /// the taskbar.</summary>
        public const uint CallbackMessage = 0x8001;
        public const uint Id = 1;

        private readonly NativeMethods.WindowProcedure procedure;
        private readonly uint taskbarCreated;
        private IntPtr window;
        private IntPtr picture;
        private string tip = "Tysha";
        private bool isAdded;
        /// <summary>For good, from the end of the program: a status that comes later must not add the icon again.</summary>
        private volatile bool isRemoved;
        /// <summary>Whether Windows speaks to the icon as Windows Vista and later do. If not, it sends plain clicks.</summary>
        private bool isVersion4;
        private int? lastClick;

        public TrayIcon()
        {
            procedure = Procedure;
            // Explorer sends it to every window when it starts again, for example after a crash: then the icon is gone.
            taskbarCreated = NativeMethods.RegisterWindowMessage("TaskbarCreated");
            var instance = NativeMethods.GetModuleHandle(null);
            var windowClass = new WindowClass
            {
                Size = (uint)Marshal.SizeOf(typeof(WindowClass)),
                Procedure = procedure,
                Instance = instance,
                ClassName = WindowClassName,
            };
            if (NativeMethods.RegisterClassEx(ref windowClass) == 0) throw new InvalidOperationException($"RegisterClassEx failed, error {Marshal.GetLastWin32Error()}");
            // Top-level, because only those hear that explorer has started again, but hidden and never activated.
            window = NativeMethods.CreateWindowEx(NativeMethods.ToolWindowStyle | NativeMethods.NoActivateStyle, WindowClassName, "Tysha",
                NativeMethods.PopupStyle, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, instance, IntPtr.Zero);
            if (window == IntPtr.Zero) throw new InvalidOperationException($"CreateWindowEx failed, error {Marshal.GetLastWin32Error()}");
        }

        /// <summary>A click with any button, or Enter on the icon. The point is where the icon is, in pixels.</summary>
        public event Action<int, int>? Clicked;

        /// <summary>The theme of Windows has changed, light or dark.</summary>
        public event Action? ThemeChanged;

        /// <param name="mood">Its picture.</param>
        /// <param name="taskbar">The theme of the taskbar: the icon is white on a dark one and black on a light one, like the
        /// icons of Windows itself.</param>
        /// <param name="tooltip">What Windows shows when the pointer rests on it.</param>
        public void Show(Mood mood, Theme taskbar, string tooltip)
        {
            if (isRemoved) return;
            var old = picture;
            picture = Draw(mood, taskbar);
            // At most 127 letters.
            tip = tooltip.Length > 127 ? tooltip.Substring(0, 126) + "…" : tooltip;
            if (!isAdded) Add();
            else if (!Notify(NativeMethods.NotifyModify, Data())) Add();
            if (old != IntPtr.Zero) NativeMethods.DestroyIcon(old);
        }

        /// <summary>Where the icon is now, in pixels; null when Windows does not say, for example while it is hidden under the
        /// arrow.</summary>
        public Box? Where()
        {
            var identifier = new NotifyIconIdentifier
            {
                Size = (uint)Marshal.SizeOf(typeof(NotifyIconIdentifier)),
                Window = window,
                Id = Id,
            };
            if (NativeMethods.Shell_NotifyIconGetRect(ref identifier, out var rect) != 0) return null;
            return new Box(rect.Left, rect.Top, rect.Right, rect.Bottom);
        }

        /// <summary>Takes the icon away, so that none is left next to the clock when Tysha ends. Safe from any thread and more
        /// than once.</summary>
        public void Remove()
        {
            isRemoved = true;
            if (!isAdded) return;
            isAdded = false;
            Notify(NativeMethods.NotifyDelete, Data());
        }

        public void Dispose()
        {
            Remove();
            if (picture != IntPtr.Zero) NativeMethods.DestroyIcon(picture);
            picture = IntPtr.Zero;
        }

        private void Add()
        {
            if (isRemoved) return;
            // An icon of a run that crashed may still be there under the same window and number only if the window is the same,
            // which it never is; a failure here means explorer is not there yet, and TaskbarCreated will come.
            isAdded = Notify(NativeMethods.NotifyAdd, Data());
            if (!isAdded)
            {
                Log.Write("problem: the icon next to the clock could not be added, waiting for the taskbar");
                return;
            }
            var version = Data();
            version.TimeoutOrVersion = NativeMethods.NotifyIconVersion4;
            isVersion4 = Notify(NativeMethods.NotifySetVersion, version);
            if (!isVersion4) Log.Write("problem: Windows speaks to the icon next to the clock in the old way, a click is taken from the mouse");
        }

        private NotifyIconData Data() => new NotifyIconData
        {
            Size = (uint)Marshal.SizeOf(typeof(NotifyIconData)),
            Window = window,
            Id = Id,
            Flags = NativeMethods.NotifyMessage | NativeMethods.NotifyIcon | NativeMethods.NotifyTip | NativeMethods.NotifyShowTip,
            CallbackMessage = CallbackMessage,
            Icon = picture,
            Tip = tip,
        };

        private static bool Notify(uint what, NotifyIconData data) => NativeMethods.Shell_NotifyIcon(what, ref data);

        /// <summary>At the size of a small icon of Windows, for its scale: 16 pixels at 100 %, 24 at 150 %.</summary>
        private static IntPtr Draw(Mood mood, Theme taskbar)
        {
            var size = NativeMethods.GetSystemMetrics(NativeMethods.SmallIconWidth);
            if (size <= 0) size = 16;
            var current = taskbar == Theme.Dark ? Colors.White : Colors.Black;
            var visual = new DrawingVisual();
            using (var context = visual.RenderOpen())
                context.DrawImage(Pictures.Image(MoodPictures.Icon(mood), current), new System.Windows.Rect(0, 0, size, size));
            var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var png = new MemoryStream();
            encoder.Save(png);
            var bytes = png.ToArray();
            // Windows reads PNG as the data of an icon since Vista.
            var icon = NativeMethods.CreateIconFromResourceEx(bytes, (uint)bytes.Length, true, 0x00030000, size, size, 0);
            if (icon == IntPtr.Zero) throw new InvalidOperationException($"CreateIconFromResourceEx failed, error {Marshal.GetLastWin32Error()}");
            return icon;
        }

        private IntPtr Procedure(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (message == CallbackMessage)
                {
                    var happened = (uint)(lParam.ToInt64() & 0xFFFF);
                    var isClick = isVersion4
                        ? happened == NativeMethods.IconSelected || happened == NativeMethods.IconKeySelected || happened == NativeMethods.WmContextMenu
                        : happened == NativeMethods.WmLeftButtonUp || happened == NativeMethods.WmRightButtonUp;
                    if (isClick)
                    {
                        // Windows may tell one press of Enter twice, or a click and then Enter: one is enough.
                        var now = Environment.TickCount;
                        if (lastClick is int last && unchecked(now - last) < 150) return IntPtr.Zero;
                        lastClick = now;
                        // The point is where the icon is; the old way does not tell it, so the pointer does.
                        var anchor = wParam.ToInt64();
                        if (isVersion4) Clicked?.Invoke((short)(anchor & 0xFFFF), (short)((anchor >> 16) & 0xFFFF));
                        else if (NativeMethods.GetCursorPos(out var pointer)) Clicked?.Invoke(pointer.X, pointer.Y);
                    }
                    return IntPtr.Zero;
                }
                // taskkill asks every window of Tysha to close. StopRequests answers it; the default would only destroy this
                // window, and the icon would go while Tysha still puts the headphones back.
                if (message == NativeMethods.WmClose) return IntPtr.Zero;
                if (message == taskbarCreated)
                {
                    Log.Write("the taskbar has started again, adding the icon next to the clock again");
                    isAdded = false;
                    Add();
                    return IntPtr.Zero;
                }
                if (message == NativeMethods.WmSettingChange && lParam != IntPtr.Zero
                    && Marshal.PtrToStringUni(lParam) == "ImmersiveColorSet")
                {
                    ThemeChanged?.Invoke();
                }
            }
            catch (Exception unexpected)
            {
                // An exception must not cross into Windows.
                Log.Write($"problem: {unexpected.Message}");
            }
            return NativeMethods.DefWindowProc(hwnd, message, wParam, lParam);
        }
    }
}
