using System;
using System.IO;
using System.Text;

namespace TyshaCore
{
    /// <summary>
    /// A file that is there exactly while the headphones are off because of Tysha, so that the next run can put them back
    /// after a crash. Its date is the last moment when Tysha saw them off. The same as TurnedOffMark.swift, in
    /// %LOCALAPPDATA%\Tysha instead of Application Support.
    /// </summary>
    public sealed class TurnedOffMark
    {
        public TurnedOffMark(string folder)
        {
            File = Path.Combine(folder, "headphones-off");
        }

        public string File { get; }

        /// <summary>Creates it or renews its date.</summary>
        public void Save() => Marks.Write(File, "Tysha has turned the headphones in Discord off and has not put them back yet.\n");

        public void Remove() => Marks.Remove(File);

        /// <summary>Null when there is no mark.</summary>
        /// <exception cref="Exception">It is there but cannot be read: then it must stay.</exception>
        public double? AgeSeconds() => AgeSeconds(DateTime.UtcNow);

        public double? AgeSeconds(DateTime nowUtc)
        {
            try
            {
                // Throws when the file is not there, unlike File.GetLastWriteTimeUtc, and so tells "none" from "unreadable".
                System.IO.File.GetAttributes(File);
            }
            catch (FileNotFoundException)
            {
                return null;
            }
            catch (DirectoryNotFoundException)
            {
                return null;
            }
            return (nowUtc - System.IO.File.GetLastWriteTimeUtc(File)).TotalSeconds;
        }
    }

    /// <summary>A file that is there exactly while the owner keeps Tysha paused, so that a restart does not end the pause in
    /// silence. The same as PauseMark.swift.</summary>
    public sealed class PauseMark
    {
        public PauseMark(string folder)
        {
            File = Path.Combine(folder, "paused");
        }

        public string File { get; }

        public bool IsThere => System.IO.File.Exists(File);

        public void Save() => Marks.Write(File, "The owner has paused Tysha and has not resumed it yet.\n");

        public void Remove() => Marks.Remove(File);
    }

    internal static class Marks
    {
        public static void Write(string file, string text)
        {
            System.IO.File.WriteAllText(file, text, new UTF8Encoding(false));
            // Writing the same bytes again may leave the date as it was on some file systems: the date is what counts.
            System.IO.File.SetLastWriteTimeUtc(file, DateTime.UtcNow);
        }

        /// <summary>Not being there is what was wanted.</summary>
        public static void Remove(string file)
        {
            try
            {
                System.IO.File.Delete(file);
            }
            catch (DirectoryNotFoundException)
            {
                // Then the file is not there either.
            }
        }
    }
}
