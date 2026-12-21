using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using TyshaCore;

namespace Tysha
{
    /// <summary>
    /// "--watchdog": what Windows starts at login (DM-APP-006). Windows has no launchd, so this small second process does its
    /// part: it starts "Tysha.exe --run", waits until it ends, and decides by its exit code whether to start it again, as
    /// KeepAlive with SuccessfulExit = false does on the Mac. WatchdogLogic decides; this only runs it.
    ///
    /// Its hidden window hears the end of the session as Tysha's does. Tysha stops already when Windows asks whether the
    /// session may end; if another program or the owner cancels that end, Windows tells the watchdog, and it starts Tysha
    /// again. The window is never shown and cannot be activated.
    /// </summary>
    internal sealed class Watchdog
    {
        /// <summary>The class of the window: the check on GitHub finds the watchdog by it.</summary>
        public const string WindowClassName = "Tysha.Watchdog";

        /// <summary>Never released on purpose, as in OwnFolder.</summary>
        private static Mutex? held;

        private readonly Settings settings;
        private readonly string program;
        private readonly WatchdogLogic logic;
        private readonly object gate = new object();
        private readonly AutoResetEvent wake = new AutoResetEvent(false);
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly EventWaitHandle stop;
        /// <summary>Kept, so that the collector does not take what Windows calls.</summary>
        private readonly NativeMethods.WindowProcedure procedure;

        private Watchdog(Settings settings, string program)
        {
            this.settings = settings;
            this.program = program;
            logic = new WatchdogLogic(settings);
            stop = Running.StopEvent(settings);
            procedure = Procedure;
        }

        private double Now => clock.Elapsed.TotalSeconds;

        public static int Run(Settings settings)
        {
            try
            {
                var folder = OwnFolder.Create(settings);
                Log.UseFile(new LogFile(Path.Combine(folder, $"{settings.Name}.log"), settings.LargestLogBytes));
            }
            catch (Exception failure)
            {
                // Tysha itself says the same once it starts, so the watchdog goes on without a log.
                Log.Write($"problem: cannot use the folder of Tysha, {failure.Message}");
            }
            var mutex = new Mutex(false, settings.WatchdogMutexName);
            try
            {
                if (!mutex.WaitOne(TimeSpan.FromMilliseconds(100)))
                {
                    mutex.Dispose();
                    Log.Write("another Tysha is already running, this watchdog stops");
                    return ExitCodes.Stopped;
                }
            }
            catch (AbandonedMutexException)
            {
                // The last watchdog was killed. It is ours now.
            }
            held = mutex;
            AppDomain.CurrentDomain.UnhandledException += (_, failure) => Log.Write($"problem: the watchdog failed, {failure.ExceptionObject}");
            // The program this watchdog runs from: the installed one, when Windows has started it.
            return new Watchdog(settings, Installation.Own).Watch();
        }

        private int Watch()
        {
            StartWindow();
            var isStopSeen = false;
            while (true)
            {
                var startedAt = Now;
                int? code = null;
                try
                {
                    using var tysha = StartedProcess.Start(program, LaunchCommand.RunWord, directory: Path.GetDirectoryName(program));
                    lock (gate) logic.Started();
                    while (true)
                    {
                        var handles = isStopSeen ? new[] { tysha.Ended, wake } : new[] { tysha.Ended, wake, stop };
                        var which = WaitHandle.WaitAny(handles);
                        if (which == 0) break;
                        // Tysha has heard it too and is stopping: only wait for it.
                        if (which == 2) isStopSeen = StopWanted();
                    }
                    // A stop that came together with the end: nothing may start again.
                    if (!isStopSeen && stop.WaitOne(0)) isStopSeen = StopWanted();
                    code = tysha.ExitCode;
                }
                catch (InvalidOperationException failure)
                {
                    lock (gate) logic.Started();
                    Log.Write($"problem: the watchdog cannot start Tysha, {failure.Message}");
                }

                WatchdogStep step;
                // A start that failed counts as a crash: tried again in 10 s.
                lock (gate) step = logic.Ended(code ?? -1, Now - startedAt, Now);
                if (code != null && step.Kind == WatchdogStepKind.StartAgain)
                    Log.Write($"problem: Tysha ended with {code}, the watchdog starts it again{In(step)}");
                var hasWaitedForTheSession = false;
                while (step.Kind != WatchdogStepKind.End && !(step.Kind == WatchdogStepKind.StartAgain && step.At <= Now))
                {
                    hasWaitedForTheSession |= step.Kind == WatchdogStepKind.WaitForTheSession;
                    var milliseconds = (int)Math.Ceiling(Math.Max(0, step.At - Now) * 1000);
                    var handles = isStopSeen ? new WaitHandle[] { wake } : new WaitHandle[] { wake, stop };
                    if (WaitHandle.WaitAny(handles, milliseconds) == 1) isStopSeen = StopWanted();
                    lock (gate) step = logic.Next(Now);
                }
                if (step.Kind == WatchdogStepKind.End) return ExitCodes.Stopped;
                if (hasWaitedForTheSession) Log.Write("the session goes on, the watchdog starts Tysha again");
            }
        }

        private bool StopWanted()
        {
            lock (gate) logic.StopWanted();
            return true;
        }

        /// <summary>When the start is not at once.</summary>
        private string In(WatchdogStep step)
        {
            var seconds = step.At - Now;
            return seconds >= 0.5 ? string.Format(CultureInfo.InvariantCulture, " in {0:0} s", Math.Ceiling(seconds)) : "";
        }

        // The window

        private void StartWindow()
        {
            var ready = new ManualResetEventSlim(false);
            var thread = new Thread(() => RunWindow(ready)) { IsBackground = true, Name = "watchdog window" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            ready.Wait(TimeSpan.FromSeconds(5));
        }

        private void RunWindow(ManualResetEventSlim ready)
        {
            try
            {
                var instance = NativeMethods.GetModuleHandle(null);
                var windowClass = new WindowClass
                {
                    Size = (uint)Marshal.SizeOf(typeof(WindowClass)),
                    Procedure = procedure,
                    Instance = instance,
                    ClassName = WindowClassName,
                };
                if (NativeMethods.RegisterClassEx(ref windowClass) == 0) throw new InvalidOperationException($"RegisterClassEx failed, error {Marshal.GetLastWin32Error()}");
                // Top-level, because Windows tells the end of the session only to those, but hidden and never activated.
                var window = NativeMethods.CreateWindowEx(NativeMethods.ToolWindowStyle | NativeMethods.NoActivateStyle, WindowClassName,
                    settings.Name, NativeMethods.PopupStyle, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, instance, IntPtr.Zero);
                if (window == IntPtr.Zero) throw new InvalidOperationException($"CreateWindowEx failed, error {Marshal.GetLastWin32Error()}");
            }
            catch (Exception failure)
            {
                Log.Write($"problem: the watchdog cannot hear the end of the session, {failure.Message}");
                ready.Set();
                return;
            }
            ready.Set();
            while (NativeMethods.GetMessage(out var message, IntPtr.Zero, 0, 0) > 0) NativeMethods.DispatchMessage(ref message);
        }

        private IntPtr Procedure(IntPtr window, uint message, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                switch (message)
                {
                    case NativeMethods.WmClose:
                        // taskkill without /F: Tysha is asked to stop too, as launchctl bootout does on the Mac.
                        lock (gate) logic.StopWanted();
                        stop.Set();
                        wake.Set();
                        return IntPtr.Zero;
                    case NativeMethods.WmQueryEndSession:
                        // Yes at once: the watchdog has nothing to put back.
                        lock (gate) logic.SessionEnding();
                        wake.Set();
                        return new IntPtr(1);
                    case NativeMethods.WmEndSession:
                        lock (gate) logic.SessionEnded(wParam != IntPtr.Zero, Now);
                        wake.Set();
                        return IntPtr.Zero;
                }
            }
            catch (Exception unexpected)
            {
                // An exception must not cross into Windows.
                Log.Write($"problem: {unexpected.Message}");
            }
            return NativeMethods.DefWindowProc(window, message, wParam, lParam);
        }
    }
}
