using System;
using System.IO;
using System.Threading;
using TyshaCore;

namespace Tysha
{
    /// <summary>
    /// Tysha as Tysha.exe is, with the same words (Launch), but with a microphone that the check controls: Claude listens
    /// while the file claude-listening is in the folder named by the variable TYSHA_CHECK_CONTROL of the environment. A
    /// variable and not a word, because the installation, the watchdog and the normal run pass their environment on, and so
    /// a fake Tysha installed by the check of DM-APP-006 still has its fake microphone after an update. The file pause asks
    /// for the pause of the menu: while it is there, Tysha is paused. Everything else, the logic, the marks, the log, the
    /// single run, Discord, the stop, the installation and the watchdog, is the code of Tysha.exe.
    /// </summary>
    internal static class FakeMicrophoneProgram
    {
        public const string ControlVariable = "TYSHA_CHECK_CONTROL";

        private static int Main(string[] args)
        {
            var named = Environment.GetEnvironmentVariable(ControlVariable);
            if (string.IsNullOrEmpty(named))
            {
                Console.Error.WriteLine($"TyshaWithFakeMicrophone: set {ControlVariable} to the control folder");
                return 64;
            }
            var control = Path.GetFullPath(named);
            Directory.CreateDirectory(control);
            return Launch.Run(
                args,
                open: (onEvent, _) => new FolderMicrophone(Path.Combine(control, "claude-listening"), onEvent),
                watching: $"the fake microphone of the check in {control}",
                withDriver: driver => FollowPause(Path.Combine(control, "pause"), driver));
        }

        /// <summary>The file mirrors the wish of the owner: a pause that an earlier run left on the disk is kept while the file
        /// is there, and ends when it goes.</summary>
        private static void FollowPause(string file, DictationDriver driver)
        {
            var isPausedOnDisk = new PauseMark(OwnFolder.Place(new Settings())).IsThere;
            new Thread(() =>
            {
                var isPaused = isPausedOnDisk;
                while (true)
                {
                    var wanted = File.Exists(file);
                    if (wanted != isPaused)
                    {
                        isPaused = wanted;
                        if (isPaused) driver.Pause();
                        else driver.Resume();
                    }
                    Thread.Sleep(20);
                }
            })
            { IsBackground = true, Name = "fake pause" }.Start();
        }
    }

    /// <summary>One Claude process, which listens while the file is there. A change wakes the thread of the microphone like
    /// an event of Windows would; it looks once a second anyway.</summary>
    internal sealed class FolderMicrophone : IMicrophoneSource, IDisposable
    {
        private readonly string file;
        private volatile bool isDisposed;

        public FolderMicrophone(string file, Action<string> onEvent)
        {
            this.file = file;
            new Thread(() =>
            {
                var was = File.Exists(file);
                while (!isDisposed)
                {
                    var now = File.Exists(file);
                    if (now != was) onEvent(now ? "the fake microphone is taken" : "the fake microphone is let go");
                    was = now;
                    Thread.Sleep(10);
                }
            })
            { IsBackground = true, Name = "fake microphone" }.Start();
        }

        public MicrophoneReading Read() => new MicrophoneReading(File.Exists(file) ? new bool?[] { true } : new bool?[0]);

        public void Dispose() => isDisposed = true;
    }
}
