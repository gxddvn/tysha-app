using System;
using System.IO;
using System.Linq;
using System.Threading;
using TyshaCore;

namespace Tysha
{
    /// <summary>
    /// The normal run, "--run": joins the microphone, the logic and Discord and works in the background until it is stopped.
    /// The same as the case .run of main.swift. The watchdog starts it and decides by its exit code whether to start it again
    /// (ExitCodes, DM-APP-006).
    /// </summary>
    internal static class Background
    {
        /// <param name="open">How the microphone is seen; the audio sessions of Windows when null. Tysha.exe always passes
        /// null: only the check on GitHub, a program of its own, passes another.</param>
        /// <param name="watching">What the first line of the log says that Tysha watches; Claude's packages and folder when
        /// null.</param>
        /// <param name="withDriver">For the same check: gets the driver once it runs.</param>
        /// <returns>Only when the run cannot start: 0 when another Tysha is running, 1 on a failure. Otherwise the program
        /// ends from the driver, with 0, or with 2 when Windows ends the session.</returns>
        public static int Run(Settings settings, MicrophoneOpener? open = null, string? watching = null,
            Action<DictationDriver>? withDriver = null)
        {
            string folder;
            try
            {
                folder = OwnFolder.Create(settings);
            }
            catch (Exception failure)
            {
                Log.Write($"problem: cannot use the folder of Tysha, {failure.Message}");
                return ExitCodes.Failed;
            }
            Log.UseFile(new LogFile(Path.Combine(folder, $"{settings.Name}.log"), settings.LargestLogBytes));
            try
            {
                // On this thread, which lives as long as the program: the mutex belongs to it.
                OwnFolder.Take(settings);
            }
            catch (OwnFolder.AnotherTyshaIsRunning)
            {
                Log.Write("another Tysha is already running, this one stops");
                // Not a failure: the watchdog would start it again and again.
                return ExitCodes.Stopped;
            }
            catch (Exception failure)
            {
                Log.Write($"problem: cannot use the folder of Tysha, {failure.Message}");
                return ExitCodes.Failed;
            }
            // launchd sends the errors of the Mac to its log; here Tysha writes them there itself.
            AppDomain.CurrentDomain.UnhandledException += (_, failure) => Log.Write($"problem: Tysha failed, {failure.ExceptionObject}");

            Log.Write($"Tysha {TyshaVersion.Value} started, watching {watching ?? Claude(settings)}");
            DictationDriver? started = null;
            var discord = new DiscordHeadphones(settings, problem => Log.Write($"problem: {problem}"),
                onReadyLook: reading => started?.Seen(reading));
            DictationDriver driver;
            try
            {
                driver = new DictationDriver(settings, folder, discord, () => Environment.Exit(StopRequests.ExitCode));
            }
            catch (Exception failure)
            {
                Log.Write($"problem: cannot use the folder of Tysha, {failure.Message}");
                return ExitCodes.Failed;
            }
            started = driver;
            // Before anything slow: a request to stop that comes while Tysha still starts must not be lost. The first menu
            // after Windows has started may take seconds to draw, and taskkill asks only the windows that are there.
            StopRequests.Start(settings, driver);
            // The icon next to the clock and its menu, on a thread of their own. Before the driver starts, so that they hear
            // its first status.
            MenuThread.Start(folder, driver);

            var looked = new ManualResetEventSlim(false);
            var microphone = new MicrophoneThread(
                settings,
                onChange: (change, source) =>
                {
                    Log.Write($"Claude {(change == ListeningChange.Started ? "started" : "stopped")} listening ({source.ToString().ToLowerInvariant()})");
                    driver.Claude(change);
                },
                onVisible: driver.Microphone,
                onProblem: problem => Log.Write($"problem: {problem}"),
                onFirstLook: looked.Set,
                open: open);
            microphone.Start();
            // The first look tells whether a dictation is going on, before the logic puts back what the last run left off.
            // A microphone that does not answer must not keep the headphones off, so not longer than this.
            looked.Wait(TimeSpan.FromSeconds(5));
            driver.Start();
            withDriver?.Invoke(driver);
            // This thread holds the mutex. The driver ends the program.
            Thread.Sleep(Timeout.Infinite);
            return 0;
        }

        /// <summary>Claude's packages and the folder of its old installation, as the first line of the log names
        /// them.</summary>
        private static string Claude(Settings settings) =>
            string.Join(", ", settings.ClaudePackageFamilies.Concat(settings.ClaudeFolders.Select(folder => $"%LOCALAPPDATA%\\{folder}")));
    }
}
