using System;
using System.Globalization;
using System.IO;
using System.Text;
using TyshaCore;

namespace Tysha
{
    /// <summary>
    /// Writes one line with the local time to standard output, like Log.swift, and from any thread. The normal run also writes
    /// it to its log, %LOCALAPPDATA%\Tysha\Tysha.log, which keeps itself small (LogFile): Windows has no launchd to send the
    /// output there. The diagnosis keeps a copy of its own in a file, in UTF-8: a console of Windows may not show every letter
    /// of a path.
    /// </summary>
    internal static class Log
    {
        private static readonly object Gate = new object();
        private static StreamWriter? copy;
        private static LogFile? file;

        public static void CopyTo(string path)
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                copy = new StreamWriter(path, append: true, new UTF8Encoding(false));
            }
        }

        /// <summary>For the normal run: every line from now on goes to this file too.</summary>
        public static void UseFile(LogFile log)
        {
            lock (Gate) file = log;
        }

        public static void Write(string text) => Write(DateTime.Now, text);

        /// <param name="time">When it happened, if that was earlier than now.</param>
        public static void Write(DateTime time, string text)
        {
            // The invariant culture: the time separator of some cultures is not a colon, and scripts/log-summary.py reads
            // the time as the Mac writes it.
            var line = $"{time.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)} {text}";
            lock (Gate)
            {
                try
                {
                    Console.Out.WriteLine(line);
                    Console.Out.Flush();
                }
                catch (IOException)
                {
                    // Nobody reads the output: the file still gets it.
                }
                try
                {
                    file?.Write(line);
                }
                catch (Exception failure) when (failure is IOException || failure is UnauthorizedAccessException)
                {
                    // A full disk, for example. There is nowhere else to tell it but the output.
                }
                if (copy == null) return;
                copy.WriteLine(line);
                copy.Flush();
            }
        }

        public static void Close()
        {
            lock (Gate)
            {
                copy?.Dispose();
                copy = null;
            }
        }
    }
}
