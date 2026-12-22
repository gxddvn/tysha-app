using System;
using System.Runtime.InteropServices;
using System.Threading;
using TyshaCore;

namespace Tysha
{
    /// <summary>
    /// Lets Tysha put everything back before it ends, like StopSignals.swift: on taskkill without /F, when the owner logs off
    /// or turns the computer off, when the installation or the watchdog sets the stop event (Running.StopEvent), and on
    /// Ctrl+C or a closed console if one is there. Windows tells the first two only to a window, so Tysha has one of its own,
    /// on a thread of its own. The window is never shown and cannot be activated: it only hears messages.
    ///
    /// taskkill asks only one window of a program, and which one is its own business: on GitHub every request was lost
    /// while the hidden windows of the menu were newer than this one. So a request to close any window of Tysha is one to
    /// stop: this thread and the thread of the menu (MenuThread) both pass it on.
    ///
    /// The end of the session ends Tysha with 2 instead of 0: if another program or the owner cancels that end, the watchdog
    /// starts Tysha again (DM-APP-006).
    ///
    /// At the end of the session Windows waits for every program about 5 s before it offers the owner to close it. Tysha uses
    /// that time for its one try, as the Mac does when launchd stops it (DM-RES-003). taskkill /F and a crash give no time at
    /// all: then the mark on the disk lets the next run put the headphones back.
    /// </summary>
    internal sealed class StopRequests
    {
        /// <summary>The class of the window: DM-APP-006 and the check on GitHub find the running Tysha by it.</summary>
        public const string WindowClassName = "Tysha.StopRequests";

        private readonly Settings settings;
        private readonly DictationDriver driver;
        /// <summary>Kept, so that the collector does not take what Windows calls.</summary>
        private readonly NativeMethods.WindowProcedure procedure;
        private readonly NativeMethods.ConsoleControlHandler console;
        private int requests;
        private static volatile bool isEndOfSession;

        /// <summary>How the program ends after the one try: 2 when Windows ends the session, otherwise 0.</summary>
        public static int ExitCode => isEndOfSession ? ExitCodes.EndOfSession : ExitCodes.Stopped;

        private StopRequests(Settings settings, DictationDriver driver)
        {
            this.settings = settings;
            this.driver = driver;
            procedure = Procedure;
            console = ConsoleControl;
        }

        public static StopRequests Start(Settings settings, DictationDriver driver)
        {
            var requests = new StopRequests(settings, driver);
            // Tysha.exe has no console of its own since DM-APP-006; only a check may give it one.
            if (NativeMethods.GetConsoleWindow() != IntPtr.Zero && !NativeMethods.SetConsoleCtrlHandler(requests.console, true))
                Log.Write($"problem: cannot hear Ctrl+C and the closing of the console, error {Marshal.GetLastWin32Error()}");
            try
            {
                var stop = Running.StopEvent(settings);
                new Thread(() =>
                {
                    stop.WaitOne();
                    requests.Stop();
                })
                { IsBackground = true, Name = "stop event" }.Start();
            }
            catch (Exception failure)
            {
                Log.Write($"problem: cannot hear the installation, {failure.Message}");
            }
            var ready = new ManualResetEventSlim(false);
            var thread = new Thread(() => requests.Run(ready)) { IsBackground = true, Name = "stop requests" };
            // A window wants a single-threaded apartment.
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            ready.Wait(TimeSpan.FromSeconds(5));
            return requests;
        }

        private void Run(ManualResetEventSlim ready)
        {
            IntPtr window;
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
                window = NativeMethods.CreateWindowEx(NativeMethods.ToolWindowStyle | NativeMethods.NoActivateStyle, WindowClassName,
                    settings.Name, NativeMethods.PopupStyle, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, instance, IntPtr.Zero);
                if (window == IntPtr.Zero) throw new InvalidOperationException($"CreateWindowEx failed, error {Marshal.GetLastWin32Error()}");
            }
            catch (Exception failure)
            {
                Log.Write($"problem: cannot hear the end of the session, the next run will put the headphones back, {failure.Message}");
                ready.Set();
                return;
            }
            ready.Set();
            while (NativeMethods.GetMessage(out var message, IntPtr.Zero, 0, 0) > 0)
            {
                // Also for a window that Windows itself has made on this thread, for example that of the input method.
                if (message.Message == NativeMethods.WmClose) Stop();
                else NativeMethods.DispatchMessage(ref message);
            }
        }

        private IntPtr Procedure(IntPtr window, uint message, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                switch (message)
                {
                    case NativeMethods.WmClose:
                        // taskkill without /F. Not DefWindowProc: that would destroy the window, and Tysha would no longer
                        // hear the end of the session.
                        Stop();
                        return IntPtr.Zero;
                    case NativeMethods.WmQueryEndSession:
                        // Now, while Discord is still there: at WM_ENDSESSION it may be ending too.
                        isEndOfSession = true;
                        NativeMethods.ShutdownBlockReasonCreate(window, "Tysha is turning the headphones in Discord back on");
                        Stop();
                        driver.Stopped.WaitOne(TimeSpan.FromSeconds(settings.QuitSeconds));
                        return new IntPtr(1);
                    case NativeMethods.WmEndSession:
                        if (wParam != IntPtr.Zero)
                        {
                            isEndOfSession = true;
                            Stop();
                            driver.Stopped.WaitOne(TimeSpan.FromSeconds(settings.QuitSeconds));
                        }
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

        /// <summary>Called by Windows on a thread of its own. After a closed console it ends the program about 5 s later
        /// whatever the answer, so the one try has that time.</summary>
        private bool ConsoleControl(uint type)
        {
            try
            {
                switch (type)
                {
                    case NativeMethods.ControlC:
                    case NativeMethods.ControlBreak:
                        Stop();
                        return true;
                    case NativeMethods.ConsoleClosed:
                        Stop();
                        driver.Stopped.WaitOne(TimeSpan.FromSeconds(settings.QuitSeconds));
                        return true;
                }
            }
            catch (Exception unexpected)
            {
                // An exception must not cross into Windows.
                Log.Write($"problem: {unexpected.Message}");
            }
            return false;
        }

        /// <summary>The first request starts the one try; later ones only wait for it. The log does not say which request it
        /// was, the same as on the Mac.</summary>
        public void Stop()
        {
            if (Interlocked.Increment(ref requests) != 1) return;
            driver.Quit();
        }
    }
}
