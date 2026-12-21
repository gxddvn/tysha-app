using System;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;
using TyshaCore;

namespace Tysha
{
    /// <summary>
    /// Whether Tysha runs, how to ask it to stop, and how to start it: for the installation, the watchdog and Tysha itself
    /// (DM-APP-006).
    /// </summary>
    internal static class Running
    {
        /// <summary>Whether Tysha or its watchdog runs. The mutexes are only opened, never taken: a Tysha that is just
        /// starting must not think that another one is there.</summary>
        public static bool IsAny(Settings settings) => IsTysha(settings) || Exists(settings.WatchdogMutexName);

        /// <summary>Tysha itself, not only its watchdog.</summary>
        public static bool IsTysha(Settings settings) => Exists(settings.MutexName);

        /// <summary>Set by whoever wants Tysha and its watchdog to stop, as launchctl bootout on the Mac: the installation and
        /// the removal, and the watchdog when it is asked to stop. Tysha then does what it does on taskkill. A message to its
        /// window would do the same, but Tysha.exe must not be able to post one (ProgramBoundaryTests).</summary>
        public static EventWaitHandle StopEvent(Settings settings) =>
            new EventWaitHandle(false, EventResetMode.ManualReset, settings.StopEventName);

        private static bool Exists(string name)
        {
            try
            {
                if (!Mutex.TryOpenExisting(name, out var mutex)) return false;
                mutex.Dispose();
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                return true;
            }
        }
    }

    /// <summary>A program started by Tysha. It inherits no handle of this process, see NativeMethods.CreateProcess, and gets
    /// its environment.</summary>
    internal sealed class StartedProcess : IDisposable
    {
        private readonly SafeWaitHandle handle;

        private StartedProcess(SafeWaitHandle handle, int id)
        {
            this.handle = handle;
            Id = id;
            Ended = new ManualResetEvent(false) { SafeWaitHandle = handle };
        }

        public int Id { get; }

        /// <summary>Signalled when the process has ended.</summary>
        public WaitHandle Ended { get; }

        public int ExitCode => NativeMethods.GetExitCodeOf(handle, out var code) ? code : -1;

        /// <param name="program">The full path.</param>
        /// <param name="arguments">Already quoted where needed.</param>
        /// <param name="withoutWindow">For a console program, which would otherwise get a console window.</param>
        /// <param name="directory">The current folder of the new process; this one's when null.</param>
        /// <exception cref="InvalidOperationException">Windows has not started it.</exception>
        public static StartedProcess Start(string program, string arguments, bool withoutWindow = false, string? directory = null)
        {
            var startup = new StartupInfo { Size = System.Runtime.InteropServices.Marshal.SizeOf(typeof(StartupInfo)) };
            var line = new StringBuilder($"\"{program}\" {arguments}".TrimEnd());
            var flags = withoutWindow ? NativeMethods.CreateNoWindow : 0;
            if (!NativeMethods.CreateProcess(program, line, IntPtr.Zero, IntPtr.Zero, false, flags, IntPtr.Zero, directory, ref startup, out var started))
                throw new InvalidOperationException($"cannot start {program}, error {System.Runtime.InteropServices.Marshal.GetLastWin32Error()}");
            NativeMethods.CloseHandle(started.Thread);
            return new StartedProcess(new SafeWaitHandle(started.Process, true), started.ProcessId);
        }

        public void Dispose() => Ended.Dispose();
    }
}
