using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TyshaCore;

namespace MenuCheck
{
    /// <summary>
    /// Every page of the window that installs, updates and removes Tysha, drawn by its own SetupView (DM-APP-006). It also
    /// measures them: every word and button must lie inside its part of the window, and every page but a problem with a long
    /// reason must have the height of the design. The measures go to setup.txt.
    /// </summary>
    internal static class SetupDrawings
    {
        private static readonly (string Name, Func<Texts, SetupPage> Page)[] Pages =
        {
            ("install", SetupPage.Install),
            ("installing", SetupPage.Installing),
            ("installed", SetupPage.Installed),
            ("update", texts => SetupPage.Update(texts, "1.0.0", "1.0.1")),
            ("updating", SetupPage.Updating),
            ("updated", texts => SetupPage.Updated(texts, "1.0.1")),
            ("running", texts => SetupPage.Running(texts, "1.0.1")),
            ("remove", SetupPage.Remove),
            ("removing", SetupPage.Removing),
            ("removed", texts => SetupPage.Removed(texts, leavesHeadphonesOff: false)),
            ("removed-by-hand", texts => SetupPage.Removed(texts, leavesHeadphonesOff: true)),
            ("does-not-stop", texts => SetupPage.Problem(texts, new InstallationProblem(InstallationProblemKind.DoesNotStop))),
            ("does-not-start", texts => SetupPage.Problem(texts, new InstallationProblem(InstallationProblemKind.DoesNotStart))),
            ("long-reason", texts => SetupPage.Problem(texts, new InstallationProblem(InstallationProblemKind.Other, string.Join(" ",
                Enumerable.Repeat("The process cannot access the file 'C:\\Users\\Someone\\AppData\\Local\\Programs\\Tysha\\Tysha.exe' because it is being used by another process.", 5))))),
        };

        /// <returns>Whether everything fits.</returns>
        public static bool Draw(string folder, List<string> written)
        {
            var report = new StringBuilder();
            var isWhole = true;
            foreach (var language in Languages.All)
            {
                foreach (var theme in new[] { Theme.Light, Theme.Dark })
                {
                    var sheet = new WrapPanel { Width = 3 * (Tysha.SetupView.Width + 2 * Tysha.SetupView.ShadowRoom), Background = new SolidColorBrush(Color.FromRgb(0xDC, 0xE4, 0xEE)) };
                    foreach (var (name, page) in Pages)
                    {
                        var drawn = Page(page, language, theme);
                        var wrong = Measure(drawn, name == "long-reason", out var size);
                        // The themes have the same measures: one is enough to read.
                        if (theme == Theme.Light || wrong.Count > 0) report.AppendLine($"{language.Code()} {theme.Code()} {name}: {size}{string.Concat(wrong.Select(each => "; WRONG: " + each))}");
                        isWhole &= wrong.Count == 0;
                        sheet.Children.Add(Page(page, language, theme));
                    }
                    written.Add(Drawings.Save(Drawings.Render(sheet, 1), folder, $"setup-{language.Code()}-{theme.Code()}.png"));
                }
            }
            report.AppendLine(isWhole ? "every page fits" : "not every page fits");
            File.WriteAllText(Path.Combine(folder, "setup.txt"), report.ToString());
            written.Add(Path.Combine(folder, "setup.txt"));
            written.Add(Preview(folder));
            Console.WriteLine(report);
            return isWhole;
        }

        private static FrameworkElement Page(Func<Texts, SetupPage> page, Language language, Theme theme)
        {
            var texts = new Texts(language);
            return new Tysha.SetupView(page(texts), texts, theme).Build();
        }

        private static List<string> Measure(FrameworkElement page, bool mayBeHigher, out string size)
        {
            var wrong = new List<string>();
            var host = new Grid { Children = { page } };
            host.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            host.Arrange(new Rect(host.DesiredSize));
            host.UpdateLayout();
            size = $"{page.ActualWidth:0.#} x {page.ActualHeight:0.#}";
            if (Math.Abs(page.ActualWidth - Tysha.SetupView.Width) > 0.5) wrong.Add("the width");
            if (!mayBeHigher && Math.Abs(page.ActualHeight - Tysha.SetupView.LeastHeight) > 0.5) wrong.Add("the height");
            var buttons = new List<string>();
            foreach (var element in Inside(page))
            {
                if (!(element is TextBlock) && !(element is Tysha.SetupButton)) continue;
                var place = element.TransformToAncestor(page).TransformBounds(new Rect(element.RenderSize));
                var text = element is TextBlock words ? words.Text : System.Windows.Automation.AutomationProperties.GetName(element);
                // Left of the edge between the two parts, or right of it: nothing lies on it or sticks out.
                var isLeft = place.Left >= 0 && place.Right <= 256;
                var isRight = place.Left >= 256 && place.Right <= page.ActualWidth;
                if (!(isLeft || isRight) || place.Top < 0 || place.Bottom > page.ActualHeight) wrong.Add($"«{text}» at {place}");
                if (element is TextBlock line && line.LineHeight >= 22) buttons.Add($"{Math.Round(line.ActualHeight / line.LineHeight)}");
            }
            size += $", lines {string.Join("+", buttons)}";
            return wrong;
        }

        private static IEnumerable<FrameworkElement> Inside(DependencyObject parent)
        {
            for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
            {
                var child = VisualTreeHelper.GetChild(parent, index);
                if (child is FrameworkElement element) yield return element;
                foreach (var each in Inside(child)) yield return each;
            }
        }

        /// <summary>Four pages, small enough for the notices of the run, which anyone can read: the artifact with all of them
        /// opens only for a signed-in user of GitHub.</summary>
        private static string Preview(string folder)
        {
            var sheet = new WrapPanel { Width = 2 * (Tysha.SetupView.Width + 2 * Tysha.SetupView.ShadowRoom), Background = new SolidColorBrush(Color.FromRgb(0xDC, 0xE4, 0xEE)) };
            sheet.Children.Add(Page(SetupPage.Install, Language.Ukrainian, Theme.Light));
            sheet.Children.Add(Page(SetupPage.Installed, Language.English, Theme.Dark));
            sheet.Children.Add(Page(SetupPage.Remove, Language.Ukrainian, Theme.Dark));
            sheet.Children.Add(Page(texts => SetupPage.Running(texts, "1.0.1"), Language.Ukrainian, Theme.Light));
            var picture = Drawings.Render(sheet, 0.6);
            var file = Path.Combine(folder, "setup-preview.jpg");
            // GitHub shows ten notices of a step: one is the measures, nine carry 3900 letters of base64 each.
            for (var quality = 80; ; quality -= 5)
            {
                var encoder = new JpegBitmapEncoder { QualityLevel = quality };
                encoder.Frames.Add(BitmapFrame.Create(picture));
                using (var stream = File.Create(file)) encoder.Save(stream);
                if (new FileInfo(file).Length <= 26000 || quality <= 5) return file;
            }
        }
    }
}
