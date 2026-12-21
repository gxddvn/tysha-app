using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Threading;

namespace Tysha
{
    /// <summary>
    /// The shortcut in the Start menu, through IShellLink of Windows itself. It opens the installed Tysha without arguments,
    /// as a person would: it starts Tysha, or tells that it runs (DM-APP-006).
    /// </summary>
    internal static class Shortcut
    {
        private static readonly Guid ShellLinkClass = new Guid("00021401-0000-0000-C000-000000000046");

        /// <summary>Writes the shortcut, also over an old one.</summary>
        public static void Write(string shortcut, string program, string description)
        {
            Exception? failure = null;
            // The shell objects want a single-threaded apartment.
            var thread = new Thread(() =>
            {
                try
                {
                    var link = (IShellLinkW)Activator.CreateInstance(Type.GetTypeFromCLSID(ShellLinkClass, true)!)!;
                    try
                    {
                        Check(link.SetPath(program));
                        Check(link.SetWorkingDirectory(System.IO.Path.GetDirectoryName(program)!));
                        Check(link.SetDescription(description));
                        Check(link.SetIconLocation(program, 0));
                        ((IPersistFile)link).Save(shortcut, true);
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(link);
                    }
                }
                catch (Exception caught)
                {
                    failure = caught;
                }
            })
            { Name = "shortcut" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (failure != null) throw failure;
        }

        private static void Check(int result)
        {
            if (result < 0) Marshal.ThrowExceptionForHR(result);
        }

        /// <summary>IShellLinkW, every method in the order of its table.</summary>
        [ComImport]
        [Guid("000214F9-0000-0000-C000-000000000046")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellLinkW
        {
            [PreserveSig]
            int GetPath([MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int size, IntPtr findData, uint flags);

            [PreserveSig]
            int GetIDList(out IntPtr list);

            [PreserveSig]
            int SetIDList(IntPtr list);

            [PreserveSig]
            int GetDescription([MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int size);

            [PreserveSig]
            int SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);

            [PreserveSig]
            int GetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] StringBuilder directory, int size);

            [PreserveSig]
            int SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string directory);

            [PreserveSig]
            int GetArguments([MarshalAs(UnmanagedType.LPWStr)] StringBuilder arguments, int size);

            [PreserveSig]
            int SetArguments([MarshalAs(UnmanagedType.LPWStr)] string arguments);

            [PreserveSig]
            int GetHotkey(out short hotkey);

            [PreserveSig]
            int SetHotkey(short hotkey);

            [PreserveSig]
            int GetShowCmd(out int command);

            [PreserveSig]
            int SetShowCmd(int command);

            [PreserveSig]
            int GetIconLocation([MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int size, out int icon);

            [PreserveSig]
            int SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int icon);

            [PreserveSig]
            int SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);

            [PreserveSig]
            int Resolve(IntPtr window, uint flags);

            [PreserveSig]
            int SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
        }
    }
}
