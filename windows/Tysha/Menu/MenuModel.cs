using System;
using TyshaCore;

namespace Tysha
{
    /// <summary>What the menu shows and what the owner has opened in it. The same as MenuModel in MenuView.swift. It lives on
    /// the thread of the menu.</summary>
    internal sealed class MenuModel
    {
        private Status status;
        private Language language;
        private Theme systemTheme;
        private bool showsDetails;
        private bool showsLanguages;

        public MenuModel(Status status, Language language, Theme systemTheme, ThemeChoice themeChoice)
        {
            this.status = status;
            this.language = language;
            this.systemTheme = systemTheme;
            ThemeChoice = themeChoice;
        }

        /// <summary>After anything that the menu shows has changed.</summary>
        public event Action? Changed;

        public Status Status
        {
            get => status;
            set
            {
                if (value.Message != status.Message) showsDetails = false;
                status = value;
                Changed?.Invoke();
            }
        }

        public Language Language
        {
            get => language;
            set
            {
                language = value;
                Changed?.Invoke();
            }
        }

        /// <summary>The theme of Windows. The one of the menu itself is <see cref="Theme"/>.</summary>
        public Theme SystemTheme
        {
            get => systemTheme;
            set
            {
                if (value == systemTheme) return;
                systemTheme = value;
                Changed?.Invoke();
            }
        }

        public ThemeChoice ThemeChoice { get; }

        public Theme Theme => ThemeChoice.For(systemTheme);

        public bool ShowsDetails
        {
            get => showsDetails;
            set
            {
                showsDetails = value;
                Changed?.Invoke();
            }
        }

        public bool ShowsLanguages
        {
            get => showsLanguages;
            set
            {
                showsLanguages = value;
                Changed?.Invoke();
            }
        }

        public Texts Texts => new Texts(language);

        /// <summary>The menu has closed: what was opened in it is closed too, without telling anyone.</summary>
        public void Fold()
        {
            showsDetails = false;
            showsLanguages = false;
        }

        public Action OnPause { get; set; } = () => { };
        public Action OnResume { get; set; } = () => { };
        public Action OnQuit { get; set; } = () => { };
        public Action<Language> OnLanguage { get; set; } = _ => { };
        public Action OnTheme { get; set; } = () => { };

        /// <summary>A change of the theme that only <see cref="OnTheme"/> knows about.</summary>
        public void ThemeChanged() => Changed?.Invoke();
    }
}
