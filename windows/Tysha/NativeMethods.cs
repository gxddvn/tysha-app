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

        [DllImport("advapi32.dll")]
        public static extern int RegNotifyChangeKeyValue(
            SafeRegistryHandle key,
            [MarshalAs(UnmanagedType.Bool)] bool watchSubtree,
            uint filter,
            SafeWaitHandle changed,
            [MarshalAs(UnmanagedType.Bool)] bool asynchronous);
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
