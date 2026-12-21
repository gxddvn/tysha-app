using System;
using System.Collections.Generic;
using System.IO;
using TyshaCore;
using Xunit;

namespace TyshaCore.Tests
{
    /// <summary>What the owner has chosen in the menu, in %LOCALAPPDATA%\Tysha\preferences.ini. Windows only: the Mac keeps
    /// it in its defaults, ~/Library/Preferences/dev.tysha.app.plist.</summary>
    public class PreferencesTests : IDisposable
    {
        private readonly string folder = Path.Combine(Path.GetTempPath(), "tysha-preferences-" + Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }

        [Fact]
        public void NothingChosenIsAnEmptyFile()
        {
            Assert.Empty(new Preferences(folder).Read());
        }

        [Fact]
        public void AChoiceSurvivesARestartAndCanBeTakenBack()
        {
            var preferences = new Preferences(folder);
            preferences.Save(Preferences.LanguageKey, Language.English.Code());
            preferences.Save(Preferences.ThemeKey, Theme.Dark.Code());
            var again = new Preferences(folder).Read();
            Assert.Equal(Language.English, Languages.FromCode(again[Preferences.LanguageKey]));
            Assert.Equal(Theme.Dark, Themes.FromCode(again[Preferences.ThemeKey]));
            // Back at the theme of Windows: the menu follows Windows again.
            preferences.Save(Preferences.ThemeKey, null);
            Assert.False(new Preferences(folder).Read().ContainsKey(Preferences.ThemeKey));
            Assert.Equal("en", new Preferences(folder).Read()[Preferences.LanguageKey]);
        }

        [Fact]
        public void TheFileCanBeReadByAPerson()
        {
            var text = Preferences.Format(new Dictionary<string, string> { ["theme"] = "light", ["language"] = "uk" });
            Assert.StartsWith(";", text);
            Assert.Contains("\r\nlanguage=uk\r\ntheme=light\r\n", text);
            Assert.Equal(new Dictionary<string, string> { ["language"] = "uk", ["theme"] = "light" }, Preferences.Parse(text));
        }

        [Fact]
        public void WhatIsNotUnderstoodIsLeftOut()
        {
            var read = Preferences.Parse("# a note\r\n; another\r\nnonsense\r\n = nothing\r\n language = en \r\ntheme=\r\n");
            Assert.Equal(new Dictionary<string, string> { ["language"] = "en", ["theme"] = "" }, read);
            Assert.Null(Themes.FromCode(read["theme"]));
        }

        [Fact]
        public void TheCodesOfTheChoicesComeBack()
        {
            foreach (var language in Languages.All) Assert.Equal(language, Languages.FromCode(language.Code()));
            foreach (var theme in new[] { Theme.Light, Theme.Dark }) Assert.Equal(theme, Themes.FromCode(theme.Code()));
            Assert.Null(Languages.FromCode("de"));
            Assert.Null(Themes.FromCode("blue"));
        }
    }
}
