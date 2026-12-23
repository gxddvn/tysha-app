namespace TyshaCore
{
    /// <summary>
    /// The colours of the menu, as ARGB: those of MenuLook.swift and docs/specs/DM-APP-004.md, because Windows looks the same.
    /// MenuColorsTests fails when a colour of the Mac is missing here.
    /// </summary>
    public sealed class MenuColors
    {
        public static readonly MenuColors Dark = new MenuColors(
            panel: 0xFF2A2A2E, text: 0xFFF5F5F5, dimText: 0xFFA3A3A3,
            // White 8 % and 16 %.
            smallButton: 0x14FFFFFF, edge: 0x29FFFFFF,
            green: 0xFF32D074, violet: 0xFF9A8CFF, gray: 0xFF9AA3B2, yellow: 0xFFFFB83D, red: 0xFFFF6159);

        public static readonly MenuColors Light = new MenuColors(
            panel: 0xFFF6F6F8, text: 0xFF1C1C1C, dimText: 0xFF6B6B6B,
            // Black 5.5 % and 14 %.
            smallButton: 0x0E000000, edge: 0x24000000,
            green: 0xFF1FA85A, violet: 0xFF6A55E0, gray: 0xFF707A8C, yellow: 0xFFD98200, red: 0xFFDB3A32);

        /// <summary>The words and the drawings on the coloured part, which is the same on both backgrounds.</summary>
        public const uint Ink = 0xFF1B2340;

        /// <summary>The yellow button: "Open Settings" on the Mac, "How to fix" here.</summary>
        public const uint YellowButton = 0xFFF5AE32;

        /// <summary>Next to the clock, the same on a light and a dark taskbar.</summary>
        public const uint IconYellow = 0xFFF5AE32;
        public const uint IconRed = 0xFFF0483E;

        private MenuColors(uint panel, uint text, uint dimText, uint smallButton, uint edge, uint green, uint violet, uint gray,
            uint yellow, uint red)
        {
            Panel = panel;
            Text = text;
            DimText = dimText;
            SmallButton = smallButton;
            Edge = edge;
            Green = green;
            Violet = violet;
            Gray = gray;
            Yellow = yellow;
            Red = red;
        }

        public static MenuColors Of(Theme theme) => theme == Theme.Dark ? Dark : Light;

        public uint Panel { get; }
        public uint Text { get; }
        public uint DimText { get; }
        public uint SmallButton { get; }
        public uint Edge { get; }
        /// <summary>Active, and the button that resumes.</summary>
        public uint Green { get; }
        /// <summary>The sound is off, and the button that pauses.</summary>
        public uint Violet { get; }
        public uint Gray { get; }
        public uint Yellow { get; }
        public uint Red { get; }

        /// <summary>The sign next to the title, in the colours of the light background, as on the Mac.</summary>
        public static uint Sign(Mood mood) => mood switch
        {
            Mood.Active => Light.Green,
            Mood.SoundOff => Light.Violet,
            Mood.Paused => Light.Gray,
            Mood.NoAccess => Light.Yellow,
            _ => Light.Red,
        };

        /// <summary>The coloured part of the menu, from its top to its bottom.</summary>
        public static (uint Top, uint Bottom) Scene(Mood mood) => mood switch
        {
            Mood.Active => (0xFF9BF0D8, 0xFF2FB8A8),
            Mood.SoundOff => (0xFFC3B8FF, 0xFF7B6AE0),
            Mood.Paused => (0xFFD5DCE8, 0xFF98A5BA),
            Mood.NoAccess => (0xFFFFE39A, 0xFFF5AE32),
            _ => (0xFFFFBBA8, 0xFFEE6352),
        };
    }

    /// <summary>Which picture shows a mood. The cats are those of the Mac, in Resources; the rest is in
    /// windows/Tysha/Images.</summary>
    public static class MoodPictures
    {
        public static string Cat(Mood mood) => mood switch
        {
            Mood.Active => "cat-active",
            Mood.SoundOff => "cat-sound-off",
            Mood.Paused => "cat-paused",
            // The same face as the missing permission on the Mac.
            Mood.NoAccess => "cat-no-permission",
            _ => "cat-error",
        };

        /// <summary>Next to the title: every mood has a shape of its own, so nobody has to tell the colours apart.</summary>
        public static string Sign(Mood mood) => mood switch
        {
            Mood.Active => "sign-active",
            Mood.SoundOff => "sign-sound-off",
            Mood.Paused => "sign-paused",
            Mood.NoAccess => "sign-no-access",
            _ => "sign-error",
        };

        /// <summary>Next to the clock: the cat as a silhouette, in windows/Tysha/Images and not from Resources, because it has
        /// only 16 pixels here and 36 on the Mac. The first three are drawn in the colour of the taskbar's own icons; the last two have
        /// colours of their own, because then the owner has to do something.</summary>
        public static string Icon(Mood mood) => mood switch
        {
            Mood.Active => "icon-active",
            Mood.SoundOff => "icon-sound-off",
            Mood.Paused => "icon-paused",
            Mood.NoAccess => "icon-no-access",
            _ => "icon-error",
        };

        public static bool IconHasColours(Mood mood) => mood == Mood.NoAccess || mood == Mood.Error;
    }
}
