using System;
using System.IO;
using System.Text;
using System.Threading;

namespace TyshaCore
{
    /// <summary>
    /// The log of the normal run, kept from growing without end, like LogLimit.swift. On the Mac launchd sends the output of
    /// Tysha to the log and LogLimit only moves the file behind it; Windows has no launchd, so Tysha writes the file itself
    /// (DM-RES-003). Each line opens the file, appends and closes it again: nothing is held open, so the owner may empty or
    /// delete the log at any time, and the old one can always be moved away.
    ///
    /// When the file is larger than the limit, Tysha.log becomes Tysha.old.log in place of the previous old one, and the lines
    /// go on in a new Tysha.log. Not safe for several threads: the program calls it under one lock.
    /// </summary>
    public sealed class LogFile
    {
        private readonly int largestBytes;

        public LogFile(string path, int largestBytes)
        {
            Path = path;
            OldPath = System.IO.Path.ChangeExtension(path, null) + ".old" + System.IO.Path.GetExtension(path);
            this.largestBytes = largestBytes;
        }

        public string Path { get; }
        public string OldPath { get; }

        /// <summary>Appends one line. When a new file cannot be started, the lines stay in the old one.</summary>
        /// <exception cref="IOException">The line could not be written at all.</exception>
        public void Write(string line)
        {
            StartNewFileIfLarge();
            var bytes = new UTF8Encoding(false).GetBytes(line + "\r\n");
            // Another Tysha may be writing its last line, "another Tysha is already running", at the same moment.
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    using (var file = new FileStream(Path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
                        file.Write(bytes, 0, bytes.Length);
                    return;
                }
                catch (IOException) when (attempt < 5 && Directory.Exists(System.IO.Path.GetDirectoryName(Path)))
                {
                    Thread.Sleep(20);
                }
            }
        }

        private void StartNewFileIfLarge()
        {
            try
            {
                var file = new FileInfo(Path);
                if (!file.Exists || file.Length <= largestBytes) return;
                File.Delete(OldPath);
                File.Move(Path, OldPath);
            }
            catch (Exception failure) when (failure is IOException || failure is UnauthorizedAccessException)
            {
                // The next line tries again; until then the lines go on in the same file.
            }
        }
    }
}
