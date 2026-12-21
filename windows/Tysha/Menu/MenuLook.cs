using System;
using System.Windows;
using System.Windows.Media;
using TyshaCore;

namespace Tysha
{
    /// <summary>The colours of MenuColors as WPF has them, and the font. The same as MenuLook.swift.</summary>
    internal sealed class Look
    {
        /// <summary>
        /// Segoe UI in place of SF Pro Rounded, which only Apple's systems may have. Not Segoe UI Variable of Windows 11, which
        /// docs/specs/DM-APP-004.md names: WPF on .NET Framework reads only its default weight and would make the bold words
        /// thicker by itself. Segoe UI has every weight as a font of its own, on Windows 10 and 11.
        /// </summary>
        public static readonly FontFamily Font = new FontFamily("Segoe UI");

        public Look(Theme theme)
        {
            Theme = theme;
            Colors = MenuColors.Of(theme);
        }

        public Theme Theme { get; }
        public MenuColors Colors { get; }

        public static Color Color(uint argb) =>
            System.Windows.Media.Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);

        /// <param name="brightness">Added to each of red, green and blue, as brightness() in SwiftUI: a little lighter under
        /// the pointer, darker while pressed.</param>
        public static Color Color(uint argb, double brightness)
        {
            var color = Color(argb);
            if (brightness == 0) return color;
            byte Part(byte value) => (byte)Math.Max(0, Math.Min(255, Math.Round(value + brightness * 255)));
            return System.Windows.Media.Color.FromArgb(color.A, Part(color.R), Part(color.G), Part(color.B));
        }

        public static SolidColorBrush Brush(uint argb, double brightness = 0)
        {
            var brush = new SolidColorBrush(Color(argb, brightness));
            brush.Freeze();
            return brush;
        }

        /// <summary>A colour at some opacity, such as white 45 %.</summary>
        public static uint WithOpacity(uint rgb, double opacity) =>
            ((uint)Math.Round(opacity * 255) << 24) | (rgb & 0xFFFFFF);

        public const uint White = 0xFFFFFFFF;
        public const uint Black = 0xFF000000;
    }

    /// <summary>The look of a button of the menu at this moment.</summary>
    internal enum ButtonState
    {
        Normal,
        Hovered,
        Pressed,
    }

    internal static class ButtonStates
    {
        /// <summary>As MenuButtonStyle of MenuView.swift: macOS gives a plain button no sign at all.</summary>
        public static double Brightness(this ButtonState state) =>
            state == ButtonState.Pressed ? -0.1 : state == ButtonState.Hovered ? 0.06 : 0;
    }
}
