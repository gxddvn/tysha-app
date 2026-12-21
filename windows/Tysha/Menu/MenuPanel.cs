using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using TyshaCore;

namespace Tysha
{
    /// <summary>
    /// The small window next to the icon, the same as MenuPanel.swift.
    ///
    /// It never becomes the active window, and Tysha never becomes the active program: if Claude lost the keyboard in the
    /// middle of a dictation, the dictation could break off. It is a popup of WPF, which Windows itself never activates: its
    /// window has WS_EX_NOACTIVATE and answers a click with MA_NOACTIVATE, it is shown without activation, and nothing in it
    /// can take the focus (MenuButton). That is why it does not listen to the keyboard at all, like the menu of the Mac.
    /// </summary>
    internal sealed class MenuPanel
    {
        private readonly MenuModel model;
        private readonly Popup popup;
        private readonly MenuView view;
        /// <summary>Kept, so that the collector does not take what Windows calls.</summary>
        private readonly NativeMethods.HookProcedure mouseProcedure;
        private readonly NativeMethods.WinEventProcedure foregroundProcedure;
        private IntPtr mouseHook;
        private IntPtr foregroundHook;
        private Box icon;
        private Box menu;
        private bool isRebuilding;
        /// <summary>When the owner last pressed a button of the mouse on the icon: the taskbar becomes the active window
        /// then, and that must not close the menu, which the icon closes itself.</summary>
        private long? iconPressedAt;

        public MenuPanel(MenuModel model)
        {
            this.model = model;
            view = new MenuView(model);
            popup = new Popup
            {
                AllowsTransparency = true,
                Placement = PlacementMode.Absolute,
                // Tysha closes it itself: WPF would wait for the window to lose an activation it never had.
                StaysOpen = true,
                PopupAnimation = PopupAnimation.None,
                Focusable = false,
            };
            mouseProcedure = MouseHappened;
            foregroundProcedure = ForegroundChanged;
            model.Changed += () =>
            {
                // After the click that changed it: the button that was clicked is part of what is built anew.
                if (IsOpen && !isRebuilding)
                {
                    isRebuilding = true;
                    popup.Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() =>
                    {
                        isRebuilding = false;
                        if (IsOpen) Show();
                    }));
                }
            };
        }

        /// <summary>Also when the owner has clicked somewhere else.</summary>
        public event Action? Closed;

        public bool IsOpen => popup.IsOpen;

        /// <summary>The window of the menu, for the check on GitHub; zero while it is closed.</summary>
        public IntPtr Window => popup.Child != null && PresentationSource.FromVisual(popup.Child) is System.Windows.Interop.HwndSource source ? source.Handle : IntPtr.Zero;

        /// <param name="icon">Where the icon is, in pixels of the screen.</param>
        public void Open(Box icon)
        {
            this.icon = icon;
            // Windows may change the active window just after the click that opens the menu, for example when it closes its
            // small window of the icons under the arrow. That must not close the menu again.
            iconPressedAt = Stopwatch.GetTimestamp();
            Show();
            popup.IsOpen = true;
            WatchForTheEnd();
        }

        public void Close()
        {
            if (!IsOpen) return;
            StopWatching();
            popup.IsOpen = false;
            // Only while it is open: a closed menu has nothing to draw.
            popup.Child = null;
            model.Fold();
            Closed?.Invoke();
        }

        /// <summary>Builds the content and keeps the side towards the taskbar in its place, next to the icon.</summary>
        private void Show()
        {
            var content = view.Build();
            var scale = Screens.Scale();
            var size = content.DesiredSize;
            var width = (size.Width - 2 * MenuView.ShadowRoom) * scale;
            var height = (size.Height - 2 * MenuView.ShadowRoom) * scale;
            var (screen, workArea) = Screens.Of(icon);
            // WPF keeps the whole window on the screen, its shadow too, so the placement does the same.
            menu = MenuPlacement.Place(icon, screen, workArea, width, height, scale, MenuView.ShadowRoom);
            popup.Child = content;
            // WPF puts the window so that the menu itself, inside the room of its shadow, starts at the offsets: on GitHub,
            // offsets minus that room left the menu 24 pixels too far left and too high, 29 pixels above the taskbar.
            popup.HorizontalOffset = menu.Left / scale;
            popup.VerticalOffset = menu.Top / scale;
        }

        // A click anywhere else, another program or another desktop.

        private void WatchForTheEnd()
        {
            StopWatching();
            // Windows tells about clicks in other programs without any permission, but only while the thread that asked
            // goes on reading its messages: the thread of the menu does nothing else.
            mouseHook = NativeMethods.SetWindowsHookEx(NativeMethods.MouseHookLowLevel, mouseProcedure, NativeMethods.GetModuleHandle(null), 0);
            if (mouseHook == IntPtr.Zero) Log.Write($"problem: the menu will not close by a click elsewhere, error {Marshal.GetLastWin32Error()}");
            foregroundHook = NativeMethods.SetWinEventHook(NativeMethods.EventForeground, NativeMethods.EventForeground, IntPtr.Zero,
                foregroundProcedure, 0, 0, NativeMethods.WinEventOutOfContext | NativeMethods.WinEventSkipOwnProcess);
        }

        private void StopWatching()
        {
            if (mouseHook != IntPtr.Zero) NativeMethods.UnhookWindowsHookEx(mouseHook);
            if (foregroundHook != IntPtr.Zero) NativeMethods.UnhookWinEvent(foregroundHook);
            mouseHook = IntPtr.Zero;
            foregroundHook = IntPtr.Zero;
        }

        /// <summary>Called by Windows on this thread for every button of the mouse anywhere. It must answer at once, so it only
        /// leaves a note for later.</summary>
        private IntPtr MouseHappened(int code, IntPtr message, IntPtr data)
        {
            try
            {
                var kind = (uint)message.ToInt64();
                if (code >= 0 && (kind == NativeMethods.WmLeftButtonDown || kind == NativeMethods.WmRightButtonDown
                    || kind == NativeMethods.WmMiddleButtonDown || kind == NativeMethods.WmExtraButtonDown))
                {
                    var point = Marshal.PtrToStructure<MouseHookData>(data).Point;
                    if (icon.Contains(point.X, point.Y)) iconPressedAt = Stopwatch.GetTimestamp();
                    if (MenuPlacement.ClosesOnClick(point.X, point.Y, Showing(), icon))
                        popup.Dispatcher.BeginInvoke(DispatcherPriority.Send, new Action(Close));
                }
            }
            catch (Exception unexpected)
            {
                // An exception must not cross into Windows.
                Log.Write($"problem: {unexpected.Message}");
            }
            return NativeMethods.CallNextHookEx(IntPtr.Zero, code, message, data);
        }

        /// <summary>Where the menu is on the screen now, without its shadow. WPF may have moved its window a little from where
        /// it was asked to be, so the window itself says; the placement only if it cannot.</summary>
        private Box Showing()
        {
            var window = Window;
            if (window == IntPtr.Zero || !NativeMethods.GetWindowRect(window, out var rect)) return menu;
            var room = MenuView.ShadowRoom * Screens.Scale();
            return new Box(rect.Left, rect.Top, rect.Right, rect.Bottom).Inflate(-room);
        }

        private void ForegroundChanged(IntPtr hook, uint happened, IntPtr window, int objectId, int childId, uint thread, uint time)
        {
            try
            {
                if (iconPressedAt is long pressed && Stopwatch.GetTimestamp() - pressed < Stopwatch.Frequency / 2) return;
                Close();
            }
            catch (Exception unexpected)
            {
                Log.Write($"problem: {unexpected.Message}");
            }
        }
    }
}
