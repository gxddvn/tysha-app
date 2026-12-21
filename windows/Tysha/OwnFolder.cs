using System;
using System.IO;
using System.Threading;
using TyshaCore;

namespace Tysha
{
    /// <summary>
    /// The folder of Tysha in %LOCALAPPDATA%, with its marks and its log, and the right to use it: one Tysha at a time, because
    /// two would press the same button twice. The same as OwnFolder.swift, with a named mutex instead of flock (DM-RES-003).
    /// </summary>
    internal static class OwnFolder
    {
        internal sealed class AnotherTyshaIsRunning : Exception
        {
            public AnotherTyshaIsRunning() : base("another Tysha is already running")
            {
            }
        }

        /// <summary>Never released on purpose: Windows does it when the program ends, even by force. Kept here, so that the
        /// collector does not close it.</summary>
        private static Mutex? held;

        public static string Place(Settings settings) =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), settings.Name);

        /// <summary>Creates the folder.</summary>
        public static string Create(Settings settings)
        {
            var folder = Place(settings);
            Directory.CreateDirectory(folder);
            return folder;
        }

        /// <summary>
        /// Takes the mutex and holds it until the program ends. Call it on a thread that lives as long as the program: a
        /// mutex belongs to its thread, and one whose thread has ended counts as abandoned.
        /// </summary>
        /// <exception cref="AnotherTyshaIsRunning">Another one has it.</exception>
        public static void Take(Settings settings)
        {
            var mutex = new Mutex(false, settings.MutexName);
            try
            {
                // A little more than at once: another one may be just ending.
                if (!mutex.WaitOne(TimeSpan.FromMilliseconds(100)))
                {
                    mutex.Dispose();
                    throw new AnotherTyshaIsRunning();
                }
            }
            catch (AbandonedMutexException)
            {
                // The last one crashed while something else still kept the mutex open. It is ours now; its mark tells what
                // it left.
            }
            held = mutex;
        }
    }
}
