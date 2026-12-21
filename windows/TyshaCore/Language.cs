using System;
using System.Collections.Generic;

namespace TyshaCore
{
    /// <summary>The language of the menu. The log is always in English. The same as Language.swift.</summary>
    public enum Language
    {
        Ukrainian,
        English,
    }

    public static class Languages
    {
        public static readonly IReadOnlyList<Language> All = new[] { Language.Ukrainian, Language.English };

        /// <summary>How the choice is saved, the same as the raw value on the Mac.</summary>
        public static string Code(this Language language) => language == Language.Ukrainian ? "uk" : "en";

        /// <returns>Null when the text names no language of Tysha.</returns>
        public static Language? FromCode(string? code) => code switch
        {
            "uk" => Language.Ukrainian,
            "en" => Language.English,
            _ => null,
        };

        /// <param name="saved">What the owner has chosen in the menu, null when nothing yet.</param>
        /// <param name="preferred">The languages of Windows, such as uk-UA: the list in Settings → Time &amp; language, and the
        /// language of its own words. Ukrainian counts at any place: many people keep Windows itself in English.</param>
        public static Language Choose(string? saved, IEnumerable<string> preferred)
        {
            if (FromCode(saved) is Language chosen) return chosen;
            foreach (var each in preferred)
            {
                if (each == "uk" || each.StartsWith("uk-", StringComparison.Ordinal) || each.StartsWith("uk_", StringComparison.Ordinal))
                    return Language.Ukrainian;
            }
            return Language.English;
        }

        /// <summary>In the language itself, so that everyone finds theirs.</summary>
        public static string Name(this Language language) => language == Language.Ukrainian ? "Українська" : "English";

        /// <summary>The picture of the flag in windows/Tysha/Images. Windows draws flag emoji as two letters, so the Mac's
        /// 🇺🇦 and 🇬🇧 are pictures here (DM-APP-004).</summary>
        public static string Flag(this Language language) => language == Language.Ukrainian ? "flag-ua" : "flag-gb";
    }
}
