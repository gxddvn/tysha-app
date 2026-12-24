using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Automation;
using Microsoft.Win32;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace MenuCheck
{
    /// <summary>
    /// The real Tysha.exe next to a window that stands in for Claude, on the runner's own desktop. The menu opens, the check
    /// clicks its buttons as the owner would, and after every step Claude must still be the active window with the keyboard
    /// in its text field: a dictation of Claude needs exactly that. Ends with 1 only if Tysha broke such a rule; what Windows
    /// itself does, such as where it puts a new icon, is written down as a fact.
    /// </summary>
    internal sealed class Live
    {
        /// <summary>The same as TrayIcon.WindowClassName, CallbackMessage and Id in Tysha.exe.</summary>
        private const string TrayClass = "Tysha.Tray";
        private const uint TrayMessage = 0x8001;
        private const uint TrayId = 1;
        private const uint IconSelected = 0x0400;

        private static readonly TyshaCore.Texts Ukrainian = new TyshaCore.Texts(TyshaCore.Language.Ukrainian);
        private static readonly TyshaCore.Texts English = new TyshaCore.Texts(TyshaCore.Language.English);

        private readonly string tysha;
        private readonly string folder;
        private readonly string own = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tysha");
        private readonly List<string> lines = new List<string>();
        private readonly List<string[]> table = new List<string[]>();
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private int failures;
        private int shots;
        private StandIn? claude;
        private Process? process;
        private IntPtr tray;
        private Win.Rect? taskbar;

        private Live(string tysha, string folder)
        {
            this.tysha = Path.GetFullPath(tysha);
            this.folder = folder;
        }

        public static int Run(string tysha, string folder)
        {
            Directory.CreateDirectory(folder);
            var live = new Live(tysha, folder);
            try
            {
                live.Check();
            }
            catch (Exception failure)
            {
                live.Write($"the check itself failed: {failure}");
                live.failures++;
            }
            finally
            {
                live.Finish();
            }
            return live.failures == 0 ? 0 : 1;
        }

        private void Check()
        {
            Runner();
            Clean();
            claude = StandIn.Start();
            if (!Front()) Rule("the stand-in for Claude is active with the keyboard in its field", Describe(Win.GetForegroundWindow()), false);
            else Fact("the stand-in for Claude is active with the keyboard in its field", "yes");

            StartTysha();
            if (tray == IntPtr.Zero) return;
            Thread.Sleep(2000);
            Rule("Tysha starts and leaves Claude active with the keyboard", Keyboard(), KeepsKeyboard());
            Icon();
            ClickOnTheIcon();
            OpenInFrontOfClaude();
            ClickInside();
            ClickOutside();
            Quit();
        }

        private void Runner()
        {
            using (var version = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                Fact("Windows", $"{version?.GetValue("ProductName")} build {version?.GetValue("CurrentBuild")}.{version?.GetValue("UBR")}");
            Fact("screen", $"{Win.GetSystemMetrics(0)}x{Win.GetSystemMetrics(1)}, {Win.GetDpiForSystem()} dpi");
            var shell = Win.FindWindowW("Shell_TrayWnd", null);
            if (shell != IntPtr.Zero && Win.GetWindowRect(shell, out var rect)) taskbar = rect;
            Fact("taskbar", taskbar?.ToString() ?? "none");
            using (var theme = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                Fact("theme", $"AppsUseLightTheme {theme?.GetValue("AppsUseLightTheme") ?? "none"}, SystemUsesLightTheme {theme?.GetValue("SystemUsesLightTheme") ?? "none"}");
            using (var profile = Registry.CurrentUser.OpenSubKey(@"Control Panel\International\User Profile"))
                Fact("languages", string.Join(", ", (profile?.GetValue("Languages") as string[]) ?? new string[0]) + $"; UI {System.Globalization.CultureInfo.CurrentUICulture.Name}");
        }

        /// <summary>Only on this throwaway runner: the menu starts as on a first run.</summary>
        private void Clean()
        {
            foreach (var name in new[] { "preferences.ini", "paused" })
            {
                var file = Path.Combine(own, name);
                if (!File.Exists(file)) continue;
                File.Delete(file);
                Write($"removed {file} of an earlier step");
            }
            if (File.Exists(Path.Combine(own, "headphones-off"))) Write("a mark headphones-off of an earlier step is there");
        }

        private void StartTysha()
        {
            // The normal run, which the watchdog starts since DM-APP-006.
            var start = new ProcessStartInfo(tysha, "--run")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            process = Process.Start(start)!;
            process.OutputDataReceived += (_, line) => { if (line.Data != null) Write($"Tysha.exe: {line.Data}"); };
            process.ErrorDataReceived += (_, line) => { if (line.Data != null) Write($"Tysha.exe: {line.Data}"); };
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            var waited = Stopwatch.StartNew();
            while (tray == IntPtr.Zero && waited.Elapsed < TimeSpan.FromSeconds(20) && !process.HasExited)
            {
                Thread.Sleep(200);
                var found = Win.FindWindowW(TrayClass, null);
                if (found != IntPtr.Zero && Win.ProcessOf(found) == process.Id) tray = found;
            }
            Rule("Tysha.exe starts with its icon next to the clock", tray != IntPtr.Zero ? $"window {Hex(tray)} after {waited.ElapsedMilliseconds} ms" : "no window " + TrayClass,
                tray != IntPtr.Zero);
        }

        /// <summary>Where Windows has put the icon. A new icon may go under the arrow: then this asks Windows to show it, as the
        /// owner would in Settings → Personalization → Taskbar.</summary>
        private void Icon()
        {
            var place = IconPlace();
            Fact("the icon, as Windows put it", Where(place));
            if (place == null || !OnTheTaskbar(place.Value))
            {
                FromTheArrow();
                Fact("the icon is promoted to the taskbar in the registry", Promote());
                var waited = Stopwatch.StartNew();
                while (waited.Elapsed < TimeSpan.FromSeconds(5) && !((place = IconPlace()) is Win.Rect shown && OnTheTaskbar(shown))) Thread.Sleep(250);
                Fact("the icon after that", Where(place));
            }
            Screen("taskbar", taskbar);
        }

        /// <summary>A new icon lives under the arrow ^ next to the clock. The owner opens that small window and clicks the icon
        /// there; Windows then closes the small window, which changes the active window. The menu must stay open.</summary>
        private void FromTheArrow()
        {
            var arrowButton = Arrow();
            if (arrowButton == null)
            {
                Fact("a click on the icon under the arrow", "not tried: no button for the hidden icons on the taskbar");
                return;
            }
            var (button, arrow) = arrowButton.Value;
            Front();
            Win.Tap(arrow.CenterX, arrow.CenterY);
            Thread.Sleep(1000);
            var told = IconPlace();
            var place = InTheHiddenIcons(out var seen);
            Fact("the window of hidden icons", seen);
            Fact("the icon in it", $"arrow «{button.Current.Name}» {arrow}; Windows says {Where(told)}; the window shows {(place is Win.Rect found ? found.ToString() : "no icon of Tysha")}");
            Screen("hidden-icons", null);
            if (place == null && told is Win.Rect said && !arrow.Overlaps(said)) place = said;
            if (place == null)
            {
                Fact("a click on the icon under the arrow", "not tried: the icon was not found in the window of hidden icons");
                Win.Click(claude!.FieldPlace.CenterX, claude.FieldPlace.CenterY);
                return;
            }
            Win.Tap(place.Value.CenterX, place.Value.CenterY);
            Thread.Sleep(1200);
            var menu = Menu();
            Fact("the active window after the click under the arrow", Describe(Win.GetForegroundWindow()));
            Rule("a click on the icon under the arrow opens the menu, and it stays open", menu != IntPtr.Zero ? $"menu {Rect(menu)}" : "no menu after 1.2 s",
                menu != IntPtr.Zero);
            Screen("click-under-the-arrow", null);
            Win.Click(claude!.FieldPlace.CenterX, claude.FieldPlace.CenterY);
            Rule("a click in Claude closes the menu", WaitForMenu(false) == IntPtr.Zero ? "closed" : "still open", WaitForMenu(false) == IntPtr.Zero);
        }

        private Win.Rect? IconPlace()
        {
            var identifier = new Win.NotifyIconIdentifier { Size = (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(Win.NotifyIconIdentifier)), Window = tray, Id = TrayId };
            return Win.Shell_NotifyIconGetRect(ref identifier, out var place) == 0 ? place : (Win.Rect?)null;
        }

        /// <summary>On the taskbar itself. For an icon under the arrow ^ Windows may give the place of the arrow.</summary>
        private bool OnTheTaskbar(Win.Rect place) =>
            taskbar is Win.Rect bar && bar.Contains(place.CenterX, place.CenterY) && !(Arrow()?.Place is Win.Rect arrow && arrow.Overlaps(place));

        private string Where(Win.Rect? place)
        {
            if (!(place is Win.Rect shown)) return "Windows does not say";
            if (OnTheTaskbar(shown)) return $"{shown}, on the taskbar";
            if (Arrow()?.Place is Win.Rect arrow && arrow.Overlaps(shown)) return $"{shown}, the place of the arrow ^: the icon is under it";
            return $"{shown}, not on the taskbar";
        }

        /// <summary>The button ^ of the hidden icons on the taskbar.</summary>
        private (AutomationElement Button, Win.Rect Place)? Arrow()
        {
            var shell = Win.FindWindowW("Shell_TrayWnd", null);
            if (shell == IntPtr.Zero) return null;
            var button = AutomationElement.FromHandle(shell)
                .FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button))
                .Cast<AutomationElement>()
                .FirstOrDefault(each => each.Current.Name.IndexOf("hidden icons", StringComparison.OrdinalIgnoreCase) >= 0);
            if (button == null) return null;
            var where = button.Current.BoundingRectangle;
            return (button, new Win.Rect { Left = (int)where.Left, Top = (int)where.Top, Right = (int)where.Right, Bottom = (int)where.Bottom });
        }

        /// <summary>Tysha's icon in the small window of the hidden icons, by its tooltip, which starts with a title of Tysha.</summary>
        private Win.Rect? InTheHiddenIcons(out string seen)
        {
            seen = "no window of the hidden icons";
            var titles = new[] { Ukrainian, English }
                .SelectMany(texts => Enum.GetValues(typeof(TyshaCore.Mood)).Cast<TyshaCore.Mood>().Select(mood => texts.Title(mood) + ". "))
                .ToList();
            foreach (var window in Win.WindowsOf(Win.ProcessOf(Win.FindWindowW("Shell_TrayWnd", null))))
            {
                if (!Win.IsWindowVisible(window) || !Win.ClassOf(window).Contains("Overflow")) continue;
                var buttons = AutomationElement.FromHandle(window)
                    .FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button))
                    .Cast<AutomationElement>().ToList();
                seen = $"{Win.ClassOf(window)}: " + string.Join("; ", buttons.Select(button => $"«{button.Current.Name}» {Rect(button)}"));
                var icon = buttons.FirstOrDefault(button => titles.Any(title => button.Current.Name.StartsWith(title, StringComparison.Ordinal)));
                if (icon == null) continue;
                var where = icon.Current.BoundingRectangle;
                return new Win.Rect { Left = (int)where.Left, Top = (int)where.Top, Right = (int)where.Right, Bottom = (int)where.Bottom };
            }
            return null;
        }

        private string Promote()
        {
            using var settings = Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings", writable: true);
            if (settings == null) return "no NotifyIconSettings";
            foreach (var name in settings.GetSubKeyNames())
            {
                using var icon = settings.OpenSubKey(name, writable: true);
                var path = icon?.GetValue("ExecutablePath") as string;
                if (icon == null || path == null || !path.EndsWith("\\Tysha.exe", StringComparison.OrdinalIgnoreCase)) continue;
                var before = icon.GetValue("IsPromoted");
                icon.SetValue("IsPromoted", 1, RegistryValueKind.DWord);
                return $"{name}: {path}, IsPromoted {before ?? "none"} → 1";
            }
            return "Tysha.exe is not in NotifyIconSettings";
        }

        /// <summary>A real click on the icon, as the owner does it. Windows itself makes the taskbar active then, for any icon
        /// next to the clock: written down, but only Tysha's own window must never be active.</summary>
        private void ClickOnTheIcon()
        {
            var place = IconPlace();
            if (place == null || !OnTheTaskbar(place.Value))
            {
                Fact("a real click on the icon", "not tried: the icon is not on the taskbar");
                return;
            }
            Front();
            Win.Tap(place.Value.CenterX, place.Value.CenterY);
            var menu = WaitForMenu(true);
            var foreground = Win.GetForegroundWindow();
            Fact("the active window after the click", Describe(foreground));
            Rule("the active window after the click is not Tysha's", Describe(foreground), process != null && Win.ProcessOf(foreground) != process.Id);
            // Not only for a moment: what Windows does after the click must not close it again.
            Thread.Sleep(1000);
            Rule("a real click on the icon opens the menu, and it stays open", menu != IntPtr.Zero && Menu() != IntPtr.Zero ? $"menu {Rect(menu)}" : "no menu after 1 s",
                menu != IntPtr.Zero && Menu() != IntPtr.Zero);
            if (Menu() is var shown && shown != IntPtr.Zero) Placement(shown, place.Value);
            Screen("click-on-the-icon", null);
            Win.Tap(place.Value.CenterX, place.Value.CenterY);
            var closed = WaitForMenu(false) == IntPtr.Zero;
            Thread.Sleep(500);
            Rule("a second click on the icon closes the menu", closed && Menu() == IntPtr.Zero ? "closed" : "open", closed && Menu() == IntPtr.Zero);
            Win.Tap(place.Value.CenterX, place.Value.CenterY);
            Thread.Sleep(1000);
            Rule("a third click opens it again", Menu() != IntPtr.Zero ? "open" : "closed", Menu() != IntPtr.Zero);
            Win.Click(claude!.FieldPlace.CenterX, claude.FieldPlace.CenterY);
            Rule("a click in Claude closes the menu", WaitForMenu(false) == IntPtr.Zero ? "closed" : "still open", WaitForMenu(false) == IntPtr.Zero);
            Fact("the active window after that", Describe(Win.GetForegroundWindow()));
        }

        /// <summary>The menu itself, without the room of its shadow, where <see cref="TyshaCore.MenuPlacement"/> puts it: as on
        /// the Mac under the menu bar, 5 points from the taskbar and in the middle above the icon.</summary>
        private void Placement(IntPtr window, Win.Rect icon)
        {
            if (!Win.GetWindowRect(window, out var whole)) return;
            var scale = Win.GetDpiForSystem() / 96.0;
            var room = Tysha.MenuView.ShadowRoom * scale;
            var menu = new TyshaCore.Box(whole.Left + room, whole.Top + room, whole.Right - room, whole.Bottom - room);
            var screen = new TyshaCore.Box(0, 0, Win.GetSystemMetrics(0), Win.GetSystemMetrics(1));
            var work = Forms.Screen.PrimaryScreen.WorkingArea;
            var expected = TyshaCore.MenuPlacement.Place(new TyshaCore.Box(icon.Left, icon.Top, icon.Right, icon.Bottom), screen,
                new TyshaCore.Box(work.Left, work.Top, work.Right, work.Bottom), menu.Width, menu.Height, scale, Tysha.MenuView.ShadowRoom);
            string Show(TyshaCore.Box box) => $"{box.Left},{box.Top} {box.Width}x{box.Height}";
            Rule("the menu is where it belongs: 5 points above the taskbar, in the middle above the icon",
                $"menu {Show(menu)}, expected {Show(expected)}, {work.Bottom - menu.Bottom} pixels above the taskbar",
                Math.Abs(menu.Left - expected.Left) <= 1 && Math.Abs(menu.Top - expected.Top) <= 1);
        }

        /// <summary>The menu opened while Claude stays active: as if the owner had clicked the icon, without the taskbar.</summary>
        private void OpenInFrontOfClaude()
        {
            Front();
            var menu = Open();
            Rule("the menu opens in front of Claude", menu != IntPtr.Zero ? $"menu {Rect(menu)}" : "no menu", menu != IntPtr.Zero);
            if (menu == IntPtr.Zero) return;
            var style = Win.Style(menu);
            Rule("the window of the menu cannot be activated (WS_EX_NOACTIVATE)", $"0x{style:X8}", (style & Win.NoActivate) != 0);
            Fact("the window of the menu", $"{Win.ClassOf(menu)}, tool window {(style & Win.ToolWindow) != 0}, topmost {(style & Win.Topmost) != 0}, layered {(style & Win.Layered) != 0}");
            Rule("Claude keeps the keyboard when the menu opens", Keyboard(), KeepsKeyboard());
            var buttons = Buttons(menu);
            Fact("buttons", string.Join("; ", buttons.Select(button => $"{button.Current.Name} {Rect(button)}")));
            Fact("words", string.Join(" | ", Words(menu)));
            var focusable = buttons.Where(button => button.Current.IsKeyboardFocusable).Select(button => button.Current.Name).ToList();
            Rule("no button of the menu can take the keyboard", focusable.Count == 0 ? $"none of {buttons.Count}" : string.Join(", ", focusable),
                focusable.Count == 0 && buttons.Count >= 4);
            Screen("open-in-front-of-claude", null);
            Typing("after the menu opened");
        }

        /// <summary>Every button as the owner clicks it. After each one the menu must stay open and Claude keep the
        /// keyboard.</summary>
        private void ClickInside()
        {
            var pause = new[] { Ukrainian.Pause, English.Pause };
            var resume = new[] { Ukrainian.Resume, English.Resume };
            var first = Press("pause", pause.Concat(resume).ToArray());
            if (first != null)
            {
                var paused = pause.Contains(first);
                Rule("the log says so", LastLine(), LogHas(paused ? "paused by the owner" : "resumed by the owner"));
                var second = Press("resume", paused ? resume : pause);
                if (second != null) Rule("the log says so", LastLine(), LogHas(paused ? "resumed by the owner" : "paused by the owner"));
            }

            var details = new[] { Ukrainian.ShowDetails, English.ShowDetails, Ukrainian.HowToFix, English.HowToFix };
            if (Find(details) != null)
            {
                Press("details", details);
                Rule("the details are open", "", Find(Ukrainian.HideDetails, English.HideDetails) != null);
                Press("hide details", Ukrainian.HideDetails, English.HideDetails);
            }
            else Fact("details", "this status has none");

            var hints = new[]
            {
                Ukrainian.ThemeHint(TyshaCore.Theme.Light, false), English.ThemeHint(TyshaCore.Theme.Light, false),
                Ukrainian.ThemeHint(TyshaCore.Theme.Dark, false), English.ThemeHint(TyshaCore.Theme.Dark, false),
            };
            bool IsTheme(string name) => hints.Any(hint => name.StartsWith(hint, StringComparison.Ordinal));
            var before = PressWhere("theme", IsTheme);
            if (before != null)
            {
                var after = FindWhere(IsTheme)?.Current.Name ?? "no theme button";
                Rule("the menu changes its theme", $"«{before}» → «{after}»", after != before && after != "no theme button");
                Rule("the theme is saved", Preferences(), Preferences().Contains("theme="));
            }

            var languageButton = Press("language", Ukrainian.ChooseLanguage, English.ChooseLanguage);
            if (languageButton != null)
            {
                var wasEnglish = languageButton == English.ChooseLanguage;
                var other = wasEnglish ? TyshaCore.Language.Ukrainian : TyshaCore.Language.English;
                Rule("the list of languages is open", "", Find(TyshaCore.Languages.Name(TyshaCore.Language.Ukrainian)) != null
                    && Find(TyshaCore.Languages.Name(TyshaCore.Language.English)) != null);
                Press("choose " + TyshaCore.Languages.Code(other), TyshaCore.Languages.Name(other));
                var texts = new TyshaCore.Texts(other);
                Rule("the menu speaks the chosen language", Find(texts.Pause, texts.Resume)?.Current.Name ?? "no pause button",
                    Find(texts.Pause, texts.Resume) != null);
                Rule("the language is saved", Preferences(), Preferences().Contains("language=" + TyshaCore.Languages.Code(other)));
            }
            Typing("after the clicks in the menu");
        }

        private void ClickOutside()
        {
            Win.Click(claude!.FieldPlace.CenterX, claude.FieldPlace.CenterY);
            var closed = WaitForMenu(false) == IntPtr.Zero;
            Rule("a click in Claude closes the menu", closed ? "closed" : "still open", closed);
            Rule("Claude has the keyboard", Keyboard(), KeepsKeyboard());
        }

        private void Quit()
        {
            Front();
            var menu = Open();
            if (menu == IntPtr.Zero)
            {
                Rule("the menu opens for Quit", "no menu", false);
                return;
            }
            Press("quit", Ukrainian.Quit, English.Quit);
            var ended = process!.WaitForExit(15000);
            Rule("Quit ends Tysha with 0", ended ? $"exit {process.ExitCode}" : "still running after 15 s", ended && process.ExitCode == 0);
            Rule("the log says the owner quit", LastLine(), LogHas("the owner quits Tysha from the menu") && LastLine().EndsWith(" Tysha stopped", StringComparison.Ordinal));
            Rule("the icon is gone", IconPlace() is Win.Rect left ? $"still at {left}" : "gone", IconPlace() == null);
            Rule("Claude keeps the keyboard after Quit", Keyboard(), KeepsKeyboard());
            Screen("after-quit", taskbar);
        }

        // The menu.

        /// <summary>Tells the icon's window that it was clicked, as Windows does after a click on the icon.</summary>
        private IntPtr Open()
        {
            var place = IconPlace();
            var x = place?.CenterX ?? Win.GetSystemMetrics(0) - 40;
            var y = place?.CenterY ?? Win.GetSystemMetrics(1) - 20;
            Win.PostMessageW(tray, TrayMessage, new IntPtr((y << 16) | (x & 0xFFFF)), new IntPtr((int)(TrayId << 16) | (int)IconSelected));
            return WaitForMenu(true);
        }

        /// <summary>The visible window of the menu in Tysha's process, or zero: of WPF in C#, of its own class in Rust
        /// (DM-TECH-004).</summary>
        private IntPtr Menu() => process == null || process.HasExited
            ? IntPtr.Zero
            : Win.WindowsOf((uint)process.Id).FirstOrDefault(window => Win.IsWindowVisible(window)
                && (Win.ClassOf(window).StartsWith("HwndWrapper", StringComparison.Ordinal) || Win.ClassOf(window) == "Tysha.Menu"));

        private IntPtr WaitForMenu(bool open)
        {
            var waited = Stopwatch.StartNew();
            while (waited.Elapsed < TimeSpan.FromSeconds(3))
            {
                var menu = Menu();
                if ((menu != IntPtr.Zero) == open) return menu;
                Thread.Sleep(100);
            }
            return Menu();
        }

        private static List<AutomationElement> Buttons(IntPtr menu) =>
            AutomationElement.FromHandle(menu)
                .FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button))
                .Cast<AutomationElement>().ToList();

        private static IEnumerable<string> Words(IntPtr menu) =>
            AutomationElement.FromHandle(menu)
                .FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text))
                .Cast<AutomationElement>().Select(text => text.Current.Name).Where(text => text.Length > 0);

        private AutomationElement? Find(params string[] names) => FindWhere(names.Contains);

        private AutomationElement? FindWhere(Func<string, bool> name)
        {
            var menu = Menu();
            return menu == IntPtr.Zero ? null : Buttons(menu).FirstOrDefault(button => name(button.Current.Name));
        }

        private string? Press(string step, params string[] names) => PressWhere(step, names.Contains);

        /// <summary>A real click in the middle of a button. Returns its name, or null if the menu has no such button.</summary>
        private string? PressWhere(string step, Func<string, bool> name)
        {
            var button = FindWhere(name);
            if (button == null)
            {
                Rule($"click {step}", "no such button", false);
                return null;
            }
            var label = button.Current.Name;
            var place = button.Current.BoundingRectangle;
            var x = (int)(place.Left + place.Width / 2);
            var y = (int)(place.Top + place.Height / 2);
            Win.SetCursorPos(x, y);
            Thread.Sleep(200);
            Fact($"{step}: under the pointer at {x},{y}", UnderThePointer(x, y));
            Win.Click(x, y);
            Thread.Sleep(700);
            var menu = Menu();
            if (menu != IntPtr.Zero) Fact($"{step}: the menu after it", $"{Rect(menu)}; " + string.Join("; ", Buttons(menu).Select(each => each.Current.Name)));
            var isQuit = label == Ukrainian.Quit || label == English.Quit;
            if (!isQuit) Rule($"click {step} ({label}): the menu stays open", Menu() != IntPtr.Zero ? "open" : "closed", Menu() != IntPtr.Zero);
            Rule($"click {step} ({label}): Claude keeps the keyboard", Keyboard(), KeepsKeyboard());
            if (!isQuit) Screen(step.Replace(' ', '-'), null);
            return label;
        }

        /// <summary>What a click at this point reaches: the window of Windows, and the element of WPF in it.</summary>
        private string UnderThePointer(int x, int y)
        {
            var window = Win.WindowFromPoint(new Win.Point { X = x, Y = y });
            string element;
            try
            {
                var found = AutomationElement.FromPoint(new System.Windows.Point(x, y));
                element = $"«{found.Current.Name}» {found.Current.ControlType.ProgrammaticName.Replace("ControlType.", "")} {Rect(found)}";
            }
            catch (Exception failure)
            {
                element = $"none ({failure.GetType().Name})";
            }
            var menu = Menu();
            return $"window {Describe(window)}{(window == menu && menu != IntPtr.Zero ? " (the menu)" : "")}; element {element}";
        }

        // Claude.

        private bool Front()
        {
            var waited = Stopwatch.StartNew();
            while (waited.Elapsed < TimeSpan.FromSeconds(5))
            {
                if (Win.GetForegroundWindow() != claude!.Window)
                {
                    Win.Type(Win.VkMenu);
                    Win.SetForegroundWindow(claude.Window);
                    Thread.Sleep(300);
                    continue;
                }
                if (Focus() != claude.Field)
                {
                    Win.Click(claude.FieldPlace.CenterX, claude.FieldPlace.CenterY);
                    Thread.Sleep(300);
                    continue;
                }
                // From here on any loss counts, even for a moment.
                claude.Forget();
                return true;
            }
            return false;
        }

        private IntPtr Focus()
        {
            var info = new Win.GuiThreadInfo { Size = (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(Win.GuiThreadInfo)) };
            return Win.GetGUIThreadInfo(claude!.Thread, ref info) ? info.Focus : IntPtr.Zero;
        }

        /// <summary>Claude is active with the keyboard now, and has not lost either since it was made active: a dictation
        /// would break at the moment of the loss, even if it came back.</summary>
        private bool KeepsKeyboard() => Win.GetForegroundWindow() == claude!.Window && Focus() == claude.Field && claude.Losses == 0;

        private string Keyboard()
        {
            var foreground = Win.GetForegroundWindow();
            return $"active: {Describe(foreground)}; keyboard in Claude's field: {(Focus() == claude!.Field ? "yes" : "no")}; lost since: {claude.Losses}";
        }

        /// <summary>Two letters typed: they must land in Claude's field.</summary>
        private void Typing(string when)
        {
            claude!.Clear();
            Win.Type(0x54, 0x59);
            Thread.Sleep(400);
            var text = claude.Text;
            Rule($"typing {when} goes to Claude", $"«{text}»", text.Equals("ty", StringComparison.OrdinalIgnoreCase));
        }

        // What is seen.

        private string Describe(IntPtr window)
        {
            if (window == IntPtr.Zero) return "none";
            var owner = Win.ProcessOf(window);
            string name;
            try
            {
                name = Process.GetProcessById((int)owner).ProcessName;
            }
            catch (ArgumentException)
            {
                name = "?";
            }
            var who = window == claude?.Window ? "the stand-in for Claude" : $"{Win.ClassOf(window)} of {name}";
            return $"{Hex(window)} {who}";
        }

        private static string Hex(IntPtr window) => $"0x{window.ToInt64():X}";

        private static string Rect(IntPtr window) => Win.GetWindowRect(window, out var rect) ? rect.ToString() : "?";

        private static string Rect(AutomationElement element)
        {
            var place = element.Current.BoundingRectangle;
            return $"{place.Left},{place.Top} {place.Width}x{place.Height}";
        }

        private string Log()
        {
            var file = Path.Combine(own, "Tysha.log");
            if (!File.Exists(file)) return "";
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            return reader.ReadToEnd();
        }

        private bool LogHas(string text)
        {
            var waited = Stopwatch.StartNew();
            while (!Log().Contains(text) && waited.Elapsed < TimeSpan.FromSeconds(3)) Thread.Sleep(100);
            return Log().Contains(text);
        }

        private string LastLine() => Log().TrimEnd().Split('\n').Last().TrimEnd('\r');

        private string Preferences()
        {
            var file = Path.Combine(own, "preferences.ini");
            var waited = Stopwatch.StartNew();
            while (!File.Exists(file) && waited.Elapsed < TimeSpan.FromSeconds(2)) Thread.Sleep(100);
            return File.Exists(file)
                ? string.Join(" ", File.ReadAllLines(file).Where(line => !line.StartsWith(";", StringComparison.Ordinal)))
                : "no preferences.ini";
        }

        private void Screen(string name, Win.Rect? part)
        {
            var width = Win.GetSystemMetrics(0);
            var height = Win.GetSystemMetrics(1);
            var area = part is Win.Rect inside
                ? new Drawing.Rectangle(inside.Left, inside.Top, inside.Right - inside.Left, inside.Bottom - inside.Top)
                : new Drawing.Rectangle(0, 0, width, height);
            if (area.Width <= 0 || area.Height <= 0) return;
            var file = Path.Combine(folder, $"{++shots:D2}-{name}.png");
            using (var bitmap = new Drawing.Bitmap(area.Width, area.Height))
            {
                using (var graphics = Drawing.Graphics.FromImage(bitmap))
                    graphics.CopyFromScreen(area.Left, area.Top, 0, 0, area.Size);
                bitmap.Save(file, Drawing.Imaging.ImageFormat.Png);
            }
            Write($"picture: {Path.GetFileName(file)}");
        }

        // The results.

        private void Rule(string what, string seen, bool kept)
        {
            if (!kept) failures++;
            table.Add(new[] { what, seen, kept ? "yes" : "**NO**" });
            Write($"{(kept ? "ok" : "FAILED")}: {what}: {seen}");
        }

        private void Fact(string what, string seen)
        {
            table.Add(new[] { what, seen, "a fact of Windows" });
            Write($"fact: {what}: {seen}");
        }

        private void Write(string text)
        {
            var line = $"{clock.Elapsed.TotalSeconds,7:F2} {text}";
            lock (lines) lines.Add(line);
            Console.WriteLine(line);
        }

        private void Finish()
        {
            if (process != null && !process.HasExited)
            {
                Write("Tysha.exe is still running: stopped by the check");
                process.Kill();
                process.WaitForExit(5000);
            }
            claude?.Close();
            var markdown = new StringBuilder();
            markdown.AppendLine("| What | Seen | Kept |").AppendLine("|---|---|---|");
            foreach (var row in table) markdown.AppendLine("| " + string.Join(" | ", row.Select(cell => cell.Replace("|", "\\|").Replace("\n", " "))) + " |");
            markdown.AppendLine().AppendLine(failures == 0 ? "Every rule kept." : $"Rules broken: {failures}.");
            File.WriteAllText(Path.Combine(folder, "menu.md"), markdown.ToString(), new UTF8Encoding(false));
            lock (lines) File.WriteAllLines(Path.Combine(folder, "menu.log"), lines, new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(folder, "Tysha.log"), Log(), new UTF8Encoding(false));
        }

        /// <summary>A plain window with a text field, in place of Claude, on a thread of its own.</summary>
        private sealed class StandIn
        {
            private readonly Forms.Form form;
            private readonly Forms.TextBox box;

            private StandIn(Forms.Form form, Forms.TextBox field)
            {
                this.form = form;
                box = field;
                Window = form.Handle;
                Field = box.Handle;
                Thread = Win.GetWindowThreadProcessId(Window, out _);
                Win.GetWindowRect(Field, out var place);
                FieldPlace = place;
                form.Deactivate += (_, __) => Interlocked.Increment(ref losses);
                box.LostFocus += (_, __) => Interlocked.Increment(ref losses);
            }

            private int losses;

            public IntPtr Window { get; }
            public IntPtr Field { get; }

            /// <summary>How often the window stopped being active or the field lost the keyboard since <see cref="Forget"/>.</summary>
            public int Losses => Volatile.Read(ref losses);

            public void Forget() => Interlocked.Exchange(ref losses, 0);
            public uint Thread { get; }
            public Win.Rect FieldPlace { get; }

            public string Text => (string)form.Invoke(new Func<string>(() => box.Text));

            public void Clear() => form.Invoke(new Action(box.Clear));

            public void Close() => form.BeginInvoke(new Action(form.Close));

            public static StandIn Start()
            {
                StandIn? made = null;
                var ready = new ManualResetEventSlim();
                var thread = new Thread(() =>
                {
                    var form = new Forms.Form
                    {
                        Text = "Claude (a stand-in)",
                        StartPosition = Forms.FormStartPosition.Manual,
                        Location = new Drawing.Point(40, 40),
                        Size = new Drawing.Size(560, 400),
                    };
                    var field = new Forms.TextBox { Multiline = true, Dock = Forms.DockStyle.Fill, Font = new Drawing.Font("Segoe UI", 14) };
                    form.Controls.Add(field);
                    form.Shown += (_, __) =>
                    {
                        made = new StandIn(form, field);
                        ready.Set();
                    };
                    Forms.Application.Run(form);
                })
                {
                    IsBackground = true,
                    Name = "claude",
                };
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
                if (!ready.Wait(TimeSpan.FromSeconds(10)) || made == null) throw new InvalidOperationException("the stand-in for Claude did not open");
                return made;
            }
        }
    }
}
