using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using TyshaCore;

namespace Tysha
{
    /// <summary>What Windows has chosen for its own look and words: the menu follows it until the owner chooses
    /// otherwise.</summary>
    internal static class SystemLook
    {
        private const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

        /// <summary>Light or dark for programs: Settings → Personalization → Colours. Light when Windows does not
        /// say.</summary>
        public static Theme AppsTheme() => Read(Personalize, "AppsUseLightTheme") is int light && light == 0 ? Theme.Dark : Theme.Light;

        /// <summary>Light or dark for the taskbar, which may differ from programs. Dark when Windows does not say: older
        /// versions of Windows 10 had only a dark one.</summary>
        public static Theme TaskbarTheme() => Read(Personalize, "SystemUsesLightTheme") is int light && light != 0 ? Theme.Light : Theme.Dark;

        /// <summary>The languages of the owner in Settings → Time &amp; language, and the language of the words of Windows. The
        /// first run takes Ukrainian if it is among them anywhere, as on the Mac.</summary>
        public static IEnumerable<string> Languages()
        {
            var languages = new List<string>();
            if (Read(@"Control Panel\International\User Profile", "Languages") is string[] list) languages.AddRange(list);
            languages.Add(CultureInfo.CurrentUICulture.Name);
            languages.Add(CultureInfo.InstalledUICulture.Name);
            return languages;
        }

        private static object? Read(string key, string name)
        {
            try
            {
                using var opened = Registry.CurrentUser.OpenSubKey(key);
                return opened?.GetValue(name);
            }
            catch (Exception failure) when (failure is System.Security.SecurityException || failure is UnauthorizedAccessException || failure is System.IO.IOException)
            {
                return null;
            }
        }
    }

    /// <summary>The screens, in pixels. Tysha is aware of the scale of the system (app.manifest), so these are the pixels of
    /// the screen on a computer with one screen.</summary>
    internal static class Screens
    {
        /// <summary>Pixels for one unit of WPF: 1.5 at 150 %.</summary>
        public static double Scale()
        {
            try
            {
                var dpi = NativeMethods.GetDpiForSystem();
                return dpi > 0 ? dpi / 96.0 : 1;
            }
            catch (EntryPointNotFoundException)
            {
                // Windows 10 before 1607.
                return 1;
            }
        }

        /// <summary>The whole screen of the icon and the same screen without the taskbar.</summary>
        public static (Box Screen, Box WorkArea) Of(Box icon)
        {
            var rect = new Rect { Left = (int)icon.Left, Top = (int)icon.Top, Right = (int)Math.Max(icon.Right, icon.Left + 1), Bottom = (int)Math.Max(icon.Bottom, icon.Top + 1) };
            var monitor = NativeMethods.MonitorFromRect(ref rect, NativeMethods.MonitorDefaultToNearest);
            var info = new MonitorInfo { Size = (uint)Marshal.SizeOf(typeof(MonitorInfo)) };
            if (monitor == IntPtr.Zero || !NativeMethods.GetMonitorInfo(monitor, ref info))
            {
                var whole = new Box(0, 0, 1920, 1080);
                return (whole, whole);
            }
            return (Box(info.Monitor), Box(info.Work));
        }

        private static Box Box(Rect rect) => new Box(rect.Left, rect.Top, rect.Right, rect.Bottom);
    }
}
