using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Tysha
{
    public enum DialogIcon
    {
        /// <summary>The cat, the icon of Tysha.exe, as an alert of the Mac shows the icon of its app.</summary>
        Tysha,
        Warning,
        Error,
    }

    /// <summary>
    /// The windows of the installation: a TaskDialog of Windows itself, with buttons of our own words, as NSAlert on the Mac.
    /// MessageBox would say the words of Windows on its buttons, and a window of WPF is not allowed in Tysha.exe
    /// (ProgramBoundaryTests). Needs the version 6 of the common controls, which app.manifest asks for.
    ///
    /// Only OpenedByHand calls this: while a window is open, its thread waits, and the Tysha that turns off the headphones
    /// must never wait for a person.
    /// </summary>
    internal static class Dialogs
    {
        /// <summary>Escape or the cross of the window.</summary>
        public const int Cancelled = -1;

        private const uint AllowCancellation = 0x0008; // TDF_ALLOW_DIALOG_CANCELLATION: Escape and the cross close it
        private const int FirstButton = 100;
        private const int CancelButton = 2; // IDCANCEL

        /// <summary>Shows a window and waits until a button is pressed.</summary>
        /// <param name="window">In the title bar.</param>
        /// <param name="defaultButton">Pressed by Enter. For a removal not the first one, so that Enter does not remove.</param>
        /// <returns>The index of the button, or <see cref="Cancelled"/>.</returns>
        public static int Show(string title, string text, IReadOnlyList<string> buttons, int defaultButton = 0, DialogIcon icon = DialogIcon.Tysha,
            string window = "Tysha")
        {
            var allocated = new List<IntPtr>();
            IntPtr Text(string value)
            {
                var pointer = Marshal.StringToHGlobalUni(value);
                allocated.Add(pointer);
                return pointer;
            }

            // TASKDIALOG_BUTTON, packed: an int and a pointer.
            var buttonSize = 4 + IntPtr.Size;
            var table = Marshal.AllocHGlobal(buttonSize * buttons.Count);
            allocated.Add(table);
            try
            {
                for (var index = 0; index < buttons.Count; index++)
                {
                    Marshal.WriteInt32(table, index * buttonSize, FirstButton + index);
                    Marshal.WriteIntPtr(table, index * buttonSize + 4, Text(buttons[index]));
                }
                var config = new TaskDialogConfig
                {
                    Size = (uint)Marshal.SizeOf(typeof(TaskDialogConfig)),
                    Flags = AllowCancellation,
                    // Where the icon of Tysha is. The icons of Windows are not in a file of ours.
                    Instance = icon == DialogIcon.Tysha ? NativeMethods.GetModuleHandle(null) : IntPtr.Zero,
                    WindowTitle = Text(window),
                    MainIcon = Icon(icon),
                    MainInstruction = Text(title),
                    Content = Text(text),
                    ButtonCount = (uint)buttons.Count,
                    Buttons = table,
                    DefaultButton = FirstButton + defaultButton,
                };
                var result = NativeMethods.TaskDialogIndirect(ref config, out var pressed, IntPtr.Zero, IntPtr.Zero);
                if (result != 0) throw new InvalidOperationException($"TaskDialogIndirect failed, 0x{result:X8}");
                if (pressed == CancelButton) return Cancelled;
                var chosen = pressed - FirstButton;
                return chosen >= 0 && chosen < buttons.Count ? chosen : Cancelled;
            }
            finally
            {
                foreach (var pointer in allocated) Marshal.FreeHGlobal(pointer);
            }
        }

        /// <summary>The icons of TaskDialog, MAKEINTRESOURCE of TD_WARNING_ICON and TD_ERROR_ICON, and our own, which the
        /// compiler puts into Tysha.exe under the number of IDI_APPLICATION.</summary>
        private static IntPtr Icon(DialogIcon icon) => icon switch
        {
            DialogIcon.Warning => new IntPtr(0xFFFF),
            DialogIcon.Error => new IntPtr(0xFFFE),
            _ => new IntPtr(32512),
        };
    }
}
