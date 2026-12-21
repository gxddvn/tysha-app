namespace TyshaCore
{
    /// <summary>Whether the menu is light or dark. The same as Theme.swift.</summary>
    public enum Theme
    {
        Light,
        Dark,
    }

    public static class Themes
    {
        public static Theme Other(this Theme theme) => theme == Theme.Light ? Theme.Dark : Theme.Light;

        /// <summary>How the choice is saved, the same as the raw value on the Mac.</summary>
        public static string Code(this Theme theme) => theme == Theme.Light ? "light" : "dark";

        public static Theme? FromCode(string? code) => code switch
        {
            "light" => Theme.Light,
            "dark" => Theme.Dark,
            _ => null,
        };
    }

    /// <summary>What the owner has chosen with the small button in the menu. Until then the menu looks like Windows. The
    /// same as ThemeChoice in Theme.swift.</summary>
    public sealed class ThemeChoice
    {
        /// <param name="saved">What an earlier run has saved, null when the owner has not chosen.</param>
        public ThemeChoice(string? saved)
        {
            Chosen = Themes.FromCode(saved);
        }

        /// <summary>Null: as Windows, also when that changes in the evening.</summary>
        public Theme? Chosen { get; private set; }

        public Theme For(Theme system) => Chosen ?? system;

        /// <summary>Changes what the owner sees. Back at the theme of Windows the menu follows Windows again: the button has
        /// only two pictures, and otherwise there would be no way back.</summary>
        public void Toggle(Theme system)
        {
            var next = For(system).Other();
            Chosen = next == system ? (Theme?)null : next;
        }
    }
}
