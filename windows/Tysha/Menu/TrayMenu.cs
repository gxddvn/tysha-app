using System;
using TyshaCore;

namespace Tysha
{
    /// <summary>
    /// The icon next to the clock with its menu, the same as MenuBarIcon.swift. It only shows what it is told and passes on
    /// what the owner chooses. It lives on the thread of the menu.
    /// </summary>
    internal sealed class TrayMenu
    {
        private readonly Preferences preferences;
        private readonly MenuModel model;
        private readonly MenuPanel menu;
        private readonly TrayIcon icon;
        private Theme taskbar;
        /// <summary>The language in the file when it was last read, null when there is none.</summary>
        private string? savedLanguage;

        public TrayMenu(string folder, Status status, Action onPause, Action onResume, Action onQuit)
        {
            preferences = new Preferences(folder);
            var saved = preferences.Read();
            saved.TryGetValue(Preferences.LanguageKey, out savedLanguage);
            saved.TryGetValue(Preferences.ThemeKey, out var theme);
            model = new MenuModel(status, Languages.Choose(savedLanguage, SystemLook.Languages()), SystemLook.AppsTheme(), new ThemeChoice(theme))
            {
                OnPause = onPause,
                OnResume = onResume,
            };
            menu = new MenuPanel(model);
            icon = new TrayIcon();
            model.OnQuit = () =>
            {
                menu.Close();
                onQuit();
            };
            model.OnLanguage = Choose;
            model.OnTheme = ToggleTheme;
            icon.Clicked += Clicked;
            icon.ThemeChanged += () =>
            {
                model.SystemTheme = SystemLook.AppsTheme();
                ShowIcon();
            };
            taskbar = SystemLook.TaskbarTheme();
            ShowIcon();
        }

        public void Show(Status status)
        {
            model.Status = status;
            ShowIcon();
        }

        /// <summary>For the end of the program, from any thread.</summary>
        public void Remove() => icon.Remove();

        /// <summary>The window of the open menu, zero while it is closed.</summary>
        public IntPtr MenuWindow => menu.Window;

        private void ShowIcon()
        {
            taskbar = SystemLook.TaskbarTheme();
            var texts = model.Texts;
            icon.Show(model.Status.Mood, taskbar, $"{texts.Title(model.Status.Mood)}. {texts.Text(model.Status.Message)}");
        }

        private void Choose(Language language)
        {
            model.Language = language;
            Save(Preferences.LanguageKey, language.Code());
            savedLanguage = SavedLanguage();
            ShowIcon();
        }

        private string? SavedLanguage()
        {
            preferences.Read().TryGetValue(Preferences.LanguageKey, out var language);
            return language;
        }

        /// <summary>A copy of Tysha that a person has opened has a choice of the language too, and writes it into the same
        /// file (OpenedByHand). Only a change counts: a choice made here that could not be saved must stay.</summary>
        private void HearLanguage()
        {
            var language = SavedLanguage();
            if (language == savedLanguage) return;
            savedLanguage = language;
            if (Languages.FromCode(language) is Language chosen && chosen != model.Language)
            {
                model.Language = chosen;
                ShowIcon();
            }
        }

        /// <summary>The menu only: the icon is as light or dark as the taskbar.</summary>
        private void ToggleTheme()
        {
            model.ThemeChoice.Toggle(model.SystemTheme);
            model.ThemeChanged();
            Save(Preferences.ThemeKey, model.ThemeChoice.Chosen?.Code());
        }

        private void Save(string key, string? value)
        {
            try
            {
                preferences.Save(key, value);
            }
            catch (Exception failure)
            {
                // As on the Mac, only in the log: the choice still works until Tysha ends.
                Log.Write($"problem: cannot save the {key} of the menu, {failure.Message}");
            }
        }

        private void Clicked(int x, int y)
        {
            if (menu.IsOpen)
            {
                menu.Close();
                return;
            }
            // Windows may have changed it while the menu was closed and nobody listened.
            model.SystemTheme = SystemLook.AppsTheme();
            HearLanguage();
            // Windows tells where the icon is; while it is hidden under the arrow, where it was clicked. Then a square as large as
            // an icon around that point, so that the next click on the icon is still taken for one and closes the menu.
            var where = icon.Where() ?? new Box(x, y, x, y).Inflate(12 * Screens.Scale());
            menu.Open(where);
        }
    }
}
