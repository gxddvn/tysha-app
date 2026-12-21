using System;
using System.IO;
using System.Text;

namespace Tysha
{
    /// <summary>
    /// Writes one line with the local time to standard output, like Log.swift, and from any thread. The diagnosis also keeps
    /// a copy in a file, in UTF-8: a console of Windows may not show every letter of a path.
    /// </summary>
    internal static class Log
    {
        private static readonly object Gate = new object();
        private static StreamWriter? copy;

        public static void CopyTo(string path)
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                copy = new StreamWriter(path, append: true, new UTF8Encoding(false));
            }
        }

        public static void Write(string text) => Write(DateTime.Now, text);

        /// <param name="time">When it happened, if that was earlier than now.</param>
        public static void Write(DateTime time, string text)
        {
            var line = $"{time:yyyy-MM-dd HH:mm:ss.fff} {text}";
            lock (Gate)
            {
                Console.Out.WriteLine(line);
                Console.Out.Flush();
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
