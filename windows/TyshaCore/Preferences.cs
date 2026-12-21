using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace TyshaCore
{
    /// <summary>
    /// What the owner has chosen in the menu: the language and the theme. On the Mac they lie in the preferences of the app
    /// under the keys "language" and "theme"; on Windows in the folder of Tysha, %LOCALAPPDATA%\Tysha\preferences.ini, next
    /// to its marks and its log, so that removing Tysha removes them too (DM-APP-006). A key that is not there means that the
    /// owner has not chosen: the menu then follows Windows.
    /// </summary>
    public sealed class Preferences
    {
        public const string FileName = "preferences.ini";
        public const string LanguageKey = "language";
        public const string ThemeKey = "theme";

        public Preferences(string folder)
        {
            File = Path.Combine(folder, FileName);
        }

        public string File { get; }

        /// <summary>Nothing for a file that is not there or cannot be read: the owner then sees what Windows has.</summary>
        public IReadOnlyDictionary<string, string> Read()
        {
            try
            {
                return Parse(System.IO.File.ReadAllText(File, Encoding.UTF8));
            }
            catch (Exception failure) when (failure is IOException || failure is UnauthorizedAccessException)
            {
                return new Dictionary<string, string>();
            }
        }

        /// <summary>Changes one key and keeps the others. Null removes it.</summary>
        /// <exception cref="Exception">The file cannot be written: the choice then lasts only until Tysha ends.</exception>
        public void Save(string key, string? value)
        {
            var values = new Dictionary<string, string>();
            foreach (var pair in Read()) values[pair.Key] = pair.Value;
            if (value == null) values.Remove(key);
            else values[key] = value;
            Directory.CreateDirectory(Path.GetDirectoryName(File)!);
            Marks.Write(File, Format(values));
        }

        /// <summary>Lines of key=value. Anything else is left out, so that a damaged file only loses what it has lost.</summary>
        public static IReadOnlyDictionary<string, string> Parse(string text)
        {
            var values = new Dictionary<string, string>();
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.Trim();
                var equals = line.IndexOf('=');
                if (line.Length == 0 || line[0] == ';' || line[0] == '#' || equals <= 0) continue;
                values[line.Substring(0, equals).Trim()] = line.Substring(equals + 1).Trim();
            }
            return values;
        }

        /// <summary>The keys in a fixed order, so that the file does not change when nothing has.</summary>
        public static string Format(IReadOnlyDictionary<string, string> values)
        {
            var keys = new List<string>(values.Keys);
            keys.Sort(StringComparer.Ordinal);
            var text = new StringBuilder("; What the owner has chosen in the menu of Tysha. Without a line Tysha follows Windows.\r\n");
            foreach (var key in keys) text.Append(key).Append('=').Append(values[key]).Append("\r\n");
            return text.ToString();
        }
    }
}
