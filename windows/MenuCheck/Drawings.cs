using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TyshaCore;

namespace MenuCheck
{
    /// <summary>
    /// The menu of Tysha.exe, drawn by its own MenuView in every state, both languages and both themes, at twice the pixels,
    /// as scripts/readme-images.swift draws the Mac: the same three menus in a row, so that each picture can be put next to
    /// its twin in docs/images. Nothing is shown on the screen.
    /// </summary>
    internal static class Drawings
    {
        private static readonly Status Waiting = new Status(StatusMessage.Waiting, false, true);
        private static readonly Status SoundOff = new Status(StatusMessage.KeepsSoundOff, false, true);
        private static readonly Status Paused = new Status(StatusMessage.Sleeps, true, true);
        private static readonly Status NoAccess = new Status(StatusMessage.NeedsAccess, false, false);
        private static readonly Status Broken = new Status(StatusMessage.Failed(Trouble.ButtonsNotVisible), false, true);
        private static readonly Status AsleepWithoutAccess = new Status(StatusMessage.SleepsWithoutAccess, true, false);

        /// <summary>The colours of the taskbar of Windows 11, dark and light.</summary>
        private static readonly Color DarkTaskbar = Color.FromRgb(0x20, 0x20, 0x20);
        private static readonly Color LightTaskbar = Color.FromRgb(0xF3, 0xF3, 0xF3);

        public static int Run(string folder, string macImages)
        {
            Directory.CreateDirectory(folder);
            var written = new List<string>();
            foreach (var language in Languages.All)
            {
                foreach (var theme in new[] { Theme.Light, Theme.Dark })
                {
                    var name = $"{language.Code()}-{theme.Code()}";
                    var menus = Row(language, theme, (Waiting, false, false), (SoundOff, false, false), (Paused, false, false));
                    var problems = Row(language, theme, (NoAccess, false, false), (Broken, false, false), (Broken, true, false));
                    // What only Windows has: how to reach Discord, open, and the list of languages.
                    var windows = Row(language, theme, (NoAccess, true, false), (AsleepWithoutAccess, false, false), (Waiting, false, true));
                    written.Add(Save(menus, folder, $"menu-{name}.png"));
                    written.Add(Save(problems, folder, $"problems-{name}.png"));
                    written.Add(Save(windows, folder, $"windows-only-{name}.png"));
                    written.Add(Save(Compare(Path.Combine(macImages, $"menu-{name}.png"), menus), folder, $"compare-menu-{name}.png"));
                    written.Add(Save(Compare(Path.Combine(macImages, $"problems-{name}.png"), problems), folder, $"compare-problems-{name}.png"));
                }
            }
            written.Add(Save(Icons(macImages), folder, "icons.png"));
            var isWhole = SetupDrawings.Draw(folder, written);
            foreach (var file in written) Console.WriteLine($"{file}: {new FileInfo(file).Length} bytes");
            Console.WriteLine($"drawn: {written.Count} pictures");
            return isWhole ? 0 : 1;
        }

        /// <summary>The real menu, as Tysha.exe builds it, with its shadow.</summary>
        private static FrameworkElement Menu(Language language, Theme theme, Status status, bool showsDetails, bool showsLanguages)
        {
            var model = new Tysha.MenuModel(status, language, theme, new ThemeChoice(null))
            {
                ShowsDetails = showsDetails,
                ShowsLanguages = showsLanguages,
            };
            return new Tysha.MenuView(model).Build();
        }

        /// <summary>Three menus in a row, 28 points apart, as on the Mac.</summary>
        private static BitmapSource Row(Language language, Theme theme, params (Status Status, bool Details, bool Languages)[] menus)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            for (var i = 0; i < menus.Length; i++)
            {
                var menu = Menu(language, theme, menus[i].Status, menus[i].Details, menus[i].Languages);
                // Each menu has room for its shadow around it already.
                row.Children.Add(new Border { Child = menu, Margin = new Thickness(i == 0 ? 0 : 28 - 2 * Tysha.MenuView.ShadowRoom, 0, 0, 0) });
            }
            return Render(row, 2);
        }

        public static BitmapSource Render(FrameworkElement element, double scale)
        {
            element.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            element.Arrange(new Rect(element.DesiredSize));
            element.UpdateLayout();
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth * scale), (int)Math.Ceiling(element.ActualHeight * scale),
                96 * scale, 96 * scale, PixelFormats.Pbgra32);
            bitmap.Render(element);
            bitmap.Freeze();
            return bitmap;
        }

        /// <summary>The picture of the Mac above the one of Windows, pixel for pixel, on grey.</summary>
        private static BitmapSource Compare(string mac, BitmapSource windows)
        {
            var macPicture = File.Exists(mac) ? Load(mac) : null;
            var width = Math.Max(windows.PixelWidth, macPicture?.PixelWidth ?? 0) + 40;
            var visual = new DrawingVisual();
            double y = 20;
            using (var context = visual.RenderOpen())
            {
                var height = 20 + 44 + (macPicture?.PixelHeight ?? 40) + 20 + 44 + windows.PixelHeight + 20;
                context.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x8E, 0x94, 0x9C)), null, new Rect(0, 0, width, height));
                Label(context, "macOS, docs/images/" + Path.GetFileName(mac), 20, y);
                y += 44;
                if (macPicture != null) context.DrawImage(macPicture, new Rect(20, y, macPicture.PixelWidth, macPicture.PixelHeight));
                else Label(context, "no such picture", 20, y);
                y += (macPicture?.PixelHeight ?? 40) + 20;
                Label(context, "Windows, MenuView.cs", 20, y);
                y += 44;
                context.DrawImage(windows, new Rect(20, y, windows.PixelWidth, windows.PixelHeight));
                y += windows.PixelHeight + 20;
            }
            return Bitmap(visual, width, y);
        }

        /// <summary>
        /// Every icon next to the clock at the sizes of Windows: 16 pixels at 100 %, 20 at 125 %, 24 at 150 %, 32 at 200 %,
        /// on a dark and on a light taskbar, then 16 pixels eight times larger to see each pixel; the Mac's at the end.
        /// </summary>
        private static BitmapSource Icons(string macImages)
        {
            var moods = Enum.GetValues(typeof(Mood)).Cast<Mood>().ToList();
            var sizes = new[] { 16, 20, 24, 32 };
            const int cell = 150;
            var visual = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.NearestNeighbor);
            var width = 2 * (sizes.Sum() + 10 * sizes.Length + cell) + 200 + 40;
            var height = 60 + moods.Count * cell;
            using (var context = visual.RenderOpen())
            {
                context.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x8E, 0x94, 0x9C)), null, new Rect(0, 0, width, height));
                Label(context, "dark taskbar", 20, 16);
                Label(context, "light taskbar", 20 + sizes.Sum() + 10 * sizes.Length + cell, 16);
                Label(context, "macOS", width - 200, 16);
                for (var row = 0; row < moods.Count; row++)
                {
                    var mood = moods[row];
                    double x = 20;
                    var top = 60 + row * cell;
                    foreach (var taskbar in new[] { DarkTaskbar, LightTaskbar })
                    {
                        var current = taskbar == DarkTaskbar ? Colors.White : Colors.Black;
                        context.DrawRectangle(new SolidColorBrush(taskbar), null, new Rect(x - 10, top - 10, sizes.Sum() + 10 * sizes.Length + cell - 10, cell - 10));
                        foreach (var size in sizes)
                        {
                            context.DrawImage(Icon(mood, current, size), new Rect(x, top + 50, size, size));
                            x += size + 10;
                        }
                        context.DrawImage(Icon(mood, current, 16), new Rect(x, top, 128, 128));
                        x += cell;
                    }
                    var mac = Path.Combine(macImages, $"icon-{MacName(mood)}.png");
                    if (File.Exists(mac))
                    {
                        var picture = Load(mac);
                        var scale = Math.Min(1, 120.0 / Math.Max(picture.PixelWidth, picture.PixelHeight));
                        context.DrawImage(picture, new Rect(width - 200, top, picture.PixelWidth * scale, picture.PixelHeight * scale));
                    }
                }
            }
            return Bitmap(visual, width, height);
        }

        private static string MacName(Mood mood) => mood switch
        {
            Mood.Active => "active",
            Mood.SoundOff => "sound-off",
            Mood.Paused => "paused",
            Mood.NoAccess => "no-permission",
            _ => "error",
        };

        /// <summary>The same drawing as TrayIcon.Draw in Tysha.exe.</summary>
        private static BitmapSource Icon(Mood mood, Color current, int size)
        {
            var visual = new DrawingVisual();
            using (var context = visual.RenderOpen())
                context.DrawImage(Tysha.Pictures.Image(MoodPictures.Icon(mood), current), new Rect(0, 0, size, size));
            var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            bitmap.Freeze();
            return bitmap;
        }

        private static void Label(DrawingContext context, string text, double x, double y)
        {
            var label = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 24,
                Brushes.White, 1);
            context.DrawText(label, new Point(x, y));
        }

        private static BitmapSource Bitmap(Visual visual, double width, double height)
        {
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(width), (int)Math.Ceiling(height), 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            bitmap.Freeze();
            return bitmap;
        }

        private static BitmapSource Load(string file)
        {
            var decoder = BitmapDecoder.Create(new Uri(Path.GetFullPath(file)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            return decoder.Frames[0];
        }

        public static string Save(BitmapSource picture, string folder, string name)
        {
            var file = Path.Combine(folder, name);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(picture));
            using (var stream = File.Create(file)) encoder.Save(stream);
            return file;
        }
    }
}
