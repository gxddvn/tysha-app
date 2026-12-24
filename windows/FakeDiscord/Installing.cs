using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Automation;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using TyshaCore;

namespace FakeDiscordCheck
{
    /// <summary>
    /// The check of DM-APP-006 on windows-latest: what the friend does with the downloaded Tysha.exe, from the first window
    /// to the removal through Settings → Apps. It opens the files as a person would and presses the buttons of their windows
    /// through UI Automation, as a screen reader does. GitHub cannot log off or log in: that would end the runner itself. So
    /// the autostart is the command that Windows reads from the key Run, started as Windows starts it, and the end of the
    /// session is the messages that Windows sends. Ends with 1 only when something is not as the spec says.
    ///
    /// A newer version to update with is TyshaWithFakeMicrophone.exe of the configuration CheckNewer: the version with .1 at
    /// the end. What needs a dictation installs TyshaWithFakeMicrophone.exe of the version itself, whose microphone is a
    /// file in the folder named by TYSHA_CHECK_CONTROL. This check sets that variable for itself, and every program it
    /// starts inherits it, also through the installation and the watchdog.
    /// </summary>
    internal sealed class Installing : IDisposable
    {
        private const string Yes = "yes";
        private const string ControlVariable = "TYSHA_CHECK_CONTROL";
        /// <summary>The windows of WPF: the one of the installation, and the menu next to the clock.</summary>
        private static readonly string[] PageClasses = { "HwndWrapper", "Tysha.Setup", "Tysha.Menu" };
        private const string WatchdogClass = "Tysha.Watchdog";
        private const string TyshaClass = "Tysha.StopRequests";
        private const string TrayClass = "Tysha.Tray";
        private const uint WmQueryEndSession = 0x0011;
        private const uint WmEndSession = 0x0016;
        private const uint TrayMessage = 0x8001;
        /// <summary>The icon 1 was clicked, NIN_SELECT.</summary>
        private static readonly IntPtr IconSelected = new IntPtr((1 << 16) | 0x0400);
        private static readonly IntPtr EndSessionLogoff = new IntPtr(unchecked((int)0x80000000));
        private static readonly Texts Ukrainian = new Texts(Language.Ukrainian);
        private static readonly Texts English = new Texts(Language.English);
        /// <summary>As the files say: the C# version and the Rust one have numbers of their own.</summary>
        private readonly string released;
        private readonly string newerVersion;

        private readonly string tysha;
        private readonly string older;
        private readonly string newer;
        private readonly string outputs;
        private readonly string downloaded;
        private readonly string control;
        private readonly string listening;
        private readonly Settings settings = new Settings();
        private readonly Places places;
        private readonly string mark;
        private readonly Fake fake;
        private readonly StringBuilder log = new StringBuilder();
        private readonly StringBuilder table = new StringBuilder();
        private readonly List<string> violations = new List<string>();
        private readonly List<Spawned> spawned = new List<Spawned>();
        private long savedLog;
        private int screens;
        /// <summary>What the first window speaks, before anybody has chosen, and what the check then chooses.</summary>
        private Language windowsLanguage = Language.English;

        /// <param name="tysha">Tysha.exe as the friend downloads it.</param>
        /// <param name="older">TyshaWithFakeMicrophone.exe of the same version as Tysha.exe.</param>
        /// <param name="newer">TyshaWithFakeMicrophone.exe of the configuration CheckNewer.</param>
        public Installing(string tysha, string older, string newer, string fakeProgram, string outputs)
        {
            this.tysha = tysha;
            this.older = older;
            this.newer = newer;
            this.outputs = outputs;
            released = VersionOf(tysha);
            newerVersion = VersionOf(newer);
            downloaded = Path.Combine(outputs, "Downloads", "Tysha-Setup.exe");
            control = Path.Combine(outputs, "control");
            listening = Path.Combine(control, "claude-listening");
            places = new Places(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.Programs), settings);
            mark = new TurnedOffMark(places.Folder).File;
            fake = new Fake(fakeProgram, Path.Combine(outputs, "install-page.log"));
        }

        public int Run()
        {
            Write($"the check of DM-APP-006, installation, autostart and removal, {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            Environment.SetEnvironmentVariable(ControlVariable, control);
            Directory.CreateDirectory(control);
            if (File.Exists(listening)) File.Delete(listening);
            StopLeftovers();
            foreach (var file in new[] { mark, new PauseMark(places.Folder).File, PreferencesFile })
            {
                if (!File.Exists(file)) continue;
                Write($"removed what an earlier step left: {file}");
                File.Delete(file);
            }
            if (File.Exists(places.Program) || Registry.CurrentUser.OpenSubKey(places.UninstallKey) != null)
                Fail("Tysha is installed before the check: it must start on a clean Windows");

            // The downloaded file: a copy of Tysha.exe alone, without Tysha.exe.config, with the mark of a download.
            Directory.CreateDirectory(Path.GetDirectoryName(downloaded)!);
            File.Copy(tysha, downloaded, overwrite: true);
            Zone.Mark(downloaded);

            table.AppendLine("| Case | Expected | Seen | Result |");
            table.AppendLine("|---|---|---|---|");
            Cases();
            SaveLog();
            table.AppendLine();
            table.AppendLine(violations.Count == 0 ? "**Everything as expected.**" : "**Not as expected:**");
            foreach (var violation in violations) table.AppendLine($"- {Cell(violation)}");
            return violations.Count == 0 ? 0 : 1;
        }

        private void Cases()
        {
            Case("1. the downloaded Tysha-Setup.exe, opened", "Install? → the other language, nothing saved yet → Install → All set in that language, with the arrow ^", () =>
            {
                var seen = new List<string> { $"the download is marked: {(Zone.Has(downloaded) ? Yes : "no")}" };
                var opened = Spawn(downloaded, "");
                var ok = Zone.Has(downloaded);
                var first = See(opened, seen, t => t.InstallTitle, t => new[] { t.Install, t.Cancel });
                if (first == null) return (string.Join("; ", seen), false);
                windowsLanguage = first.Texts.Language;
                var other = Other(windowsLanguage);
                Press(first, other.Name(), seen);
                var second = See(opened, seen, t => t.InstallTitle, t => new[] { t.Install, t.Cancel }, language: other);
                if (second == null) return (string.Join("; ", seen), false);
                var noTrace = !File.Exists(PreferencesFile);
                seen.Add($"nothing saved before the installation: {(noTrace ? Yes : "NO")}");
                Press(second, second.Texts.Install, seen);
                ok &= first.IsAsExpected & second.IsAsExpected & noTrace
                    & Ask(opened, seen, t => t.InstalledTitle, t => new[] { t.Fine }, press: 0, alsoText: _ => "^", language: other)
                    & Ended(opened, seen, 0) & IsSaved(other, seen);
                return (string.Join("; ", seen), ok);
            });

            Case("2. in its place", "the program without the mark, Run, Settings → Apps, the shortcut, each with the cat, the watchdog, Tysha and its icon; its menu speaks the chosen language", () =>
            {
                var seen = new List<string>();
                var ok = InItsPlace(seen, tysha, released) && Runs(seen) && MenuSpeaks(Other(windowsLanguage), seen);
                return (string.Join("; ", seen), ok);
            });

            Case("3. the same file opened again", "Tysha is running → the first language again → Enter presses OK and changes nothing else; the running menu speaks it", () =>
            {
                var seen = new List<string>();
                var before = Pid(TyshaClass);
                var opened = Spawn(downloaded, "");
                var first = See(opened, seen, t => t.RunningTitle(released), t => new[] { t.Fine, t.Remove }, language: Other(windowsLanguage));
                if (first == null) return (string.Join("; ", seen), false);
                Press(first, windowsLanguage.Name(), seen);
                var second = See(opened, seen, t => t.RunningTitle(released), t => new[] { t.Fine, t.Remove }, language: windowsLanguage);
                if (second == null) return (string.Join("; ", seen), false);
                var ok = first.IsAsExpected & second.IsAsExpected & PressKey(second, "Enter", seen, Native.VkReturn) & Ended(opened, seen, 0)
                    & IsSaved(windowsLanguage, seen) & MenuSpeaks(windowsLanguage, seen);
                var after = Pid(TyshaClass);
                seen.Add($"Tysha pid {before} → {after}");
                return (string.Join("; ", seen), ok && before != 0 && before == after);
            });

            Case("4. the autostart", "taskkill of the watchdog stops both with 0; the command of Run starts both again", () =>
            {
                var seen = new List<string>();
                var offset = LogLength;
                var ok = StopByWatchdog(seen) && LogHas(offset, "^Tysha stopped$", seen);
                ok &= Autostart(seen);
                return (string.Join("; ", seen), ok);
            });

            Case("5. a second watchdog", "ends at once with 0, the first goes on", () =>
            {
                var seen = new List<string>();
                var first = Pid(WatchdogClass);
                var offset = LogLength;
                var second = Spawn(places.Program, LaunchCommand.WatchdogWord);
                var ok = Ended(second, seen, 0) & LogHas(offset, "^another Tysha is already running, this watchdog stops$", seen);
                seen.Add($"the first watchdog runs: {(IsRunning(first) ? Yes : "no")}");
                return (string.Join("; ", seen), ok && IsRunning(first) && Pid(WatchdogClass) == first);
            });

            Case("6. a crash: taskkill /F of Tysha", "the watchdog starts it again", () =>
            {
                var seen = new List<string>();
                var offset = LogLength;
                var old = Watch(Pid(TyshaClass));
                if (old == null) return ("Tysha is not running", false);
                var killed = Stopwatch.StartNew();
                seen.Add($"taskkill /F: {Taskkill($"/F /PID {old.Id}")}");
                var ok = ExitedWith(old, 1, seen);
                var again = WaitUntil(() => Pid(TyshaClass) is int pid && pid != 0 && pid != old.Id, 25);
                seen.Add(again ? $"started again after {killed.ElapsedMilliseconds} ms, pid {Pid(TyshaClass)}" : "not started again within 25 s");
                ok &= again & LogHas(offset, @"^problem: Tysha ended with 1, the watchdog starts it again", seen) & LogHas(offset, @"^Tysha \S+ started, ", seen);
                return (string.Join("; ", seen), ok);
            });

            Case("7. the end of the session, cancelled", "Tysha ends with 2; WM_ENDSESSION(FALSE) to the watchdog starts it again", () =>
            {
                var seen = new List<string>();
                var offset = LogLength;
                var tyshaWindow = Window(TyshaClass);
                var watchdogWindow = Window(WatchdogClass);
                var old = Watch(Pid(TyshaClass));
                if (old == null || tyshaWindow == IntPtr.Zero || watchdogWindow == IntPtr.Zero) return ("the windows of Tysha and its watchdog were not found", false);
                Native.PostMessageW(watchdogWindow, WmQueryEndSession, IntPtr.Zero, EndSessionLogoff);
                Native.PostMessageW(tyshaWindow, WmQueryEndSession, IntPtr.Zero, EndSessionLogoff);
                var ok = ExitedWith(old, 2, seen);
                Thread.Sleep(1000);
                var waits = Pid(TyshaClass) == 0;
                seen.Add($"waits for the session: {(waits ? Yes : "no")}");
                var cancelled = Stopwatch.StartNew();
                Native.PostMessageW(watchdogWindow, WmEndSession, IntPtr.Zero, EndSessionLogoff);
                var again = WaitUntil(() => Pid(TyshaClass) != 0, 10);
                seen.Add(again ? $"started again {cancelled.ElapsedMilliseconds} ms after the cancel" : "not started again within 10 s");
                ok &= waits & again & LogHas(offset, "^the session goes on, the watchdog starts Tysha again$", seen);
                return (string.Join("; ", seen), ok);
            });

            Case("8. the end of the session told only to Tysha", "Tysha ends with 2; the watchdog starts it again after 30 s", () =>
            {
                var seen = new List<string>();
                var tyshaWindow = Window(TyshaClass);
                var old = Watch(Pid(TyshaClass));
                if (old == null || tyshaWindow == IntPtr.Zero) return ("the window of Tysha was not found", false);
                var clock = Stopwatch.StartNew();
                Native.PostMessageW(tyshaWindow, WmQueryEndSession, IntPtr.Zero, EndSessionLogoff);
                var ok = ExitedWith(old, 2, seen);
                var again = WaitUntil(() => Pid(TyshaClass) != 0, 45);
                var seconds = clock.Elapsed.TotalSeconds;
                seen.Add(again ? $"started again {seconds:0.0} s after the message" : "not started again within 45 s");
                return (string.Join("; ", seen), ok && again && seconds > 25);
            });

            Case("9. the end of the session, real", "Tysha ends with 2; WM_ENDSESSION(TRUE) ends the watchdog with 0", () =>
            {
                var seen = new List<string>();
                var tyshaWindow = Window(TyshaClass);
                var watchdogWindow = Window(WatchdogClass);
                var old = Watch(Pid(TyshaClass));
                var watchdog = Watch(Pid(WatchdogClass));
                if (old == null || watchdog == null || tyshaWindow == IntPtr.Zero || watchdogWindow == IntPtr.Zero) return ("the windows of Tysha and its watchdog were not found", false);
                Native.PostMessageW(watchdogWindow, WmQueryEndSession, IntPtr.Zero, EndSessionLogoff);
                Native.PostMessageW(tyshaWindow, WmQueryEndSession, IntPtr.Zero, EndSessionLogoff);
                var ok = ExitedWith(old, 2, seen);
                Native.PostMessageW(watchdogWindow, WmEndSession, new IntPtr(1), EndSessionLogoff);
                ok &= ExitedWith(watchdog, 0, seen);
                Thread.Sleep(3000);
                var none = Pid(TyshaClass) == 0;
                seen.Add($"nothing started again: {(none ? Yes : "no")}");
                ok &= none & Autostart(seen);
                return (string.Join("; ", seen), ok);
            });

            Case("10. taskkill of Tysha, as Quit in the menu", "Tysha ends with 0, the watchdog ends with 0 and starts nothing", () =>
            {
                var seen = new List<string>();
                var old = Watch(Pid(TyshaClass));
                var watchdog = Watch(Pid(WatchdogClass));
                if (old == null || watchdog == null) return ("Tysha and its watchdog are not running", false);
                seen.Add($"taskkill: {Taskkill($"/PID {old.Id}")}");
                var ok = ExitedWith(old, 0, seen) & ExitedWith(watchdog, 0, seen);
                Thread.Sleep(2000);
                var none = Pid(TyshaClass) == 0;
                seen.Add($"nothing started again: {(none ? Yes : "no")}");
                ok &= none & Autostart(seen);
                return (string.Join("; ", seen), ok);
            });

            Case("11. an update", $"Update? {released} → {newerVersion} → Updated, also when something tries to close the window meanwhile; the newer one runs in its place", () =>
            {
                var seen = new List<string>();
                var offset = LogLength;
                var opened = Spawn(newer, "");
                var page = See(opened, seen, t => t.UpdateTitle, t => new[] { t.Update, t.Cancel }, alsoText: _ => newerVersion);
                if (page == null) return (string.Join("; ", seen), false);
                Press(page, page.Texts.Update, seen);
                Thread.Sleep(300);
                Native.PostMessageW(page.Window, Native.WmClose, IntPtr.Zero, IntPtr.Zero);
                seen.Add("asked the window to close while it works");
                var ok = page.IsAsExpected
                    & Ask(opened, seen, t => t.UpdatedTitle, t => new[] { t.Fine }, press: 0)
                    & Ended(opened, seen, 0);
                ok &= InItsPlace(seen, newer, newerVersion) & Runs(seen) & LogHas(offset, $@"^Tysha {Regex.Escape(newerVersion)} started, watching the fake microphone", seen);
                return (string.Join("; ", seen), ok);
            });

            Case("12. an update in the middle of a dictation", "the old one puts them back and stops, the new one turns them off again, back after the dictation", () =>
            {
                var seen = new List<string>();
                fake.Start(hidden: false);
                fake.Command("reset");
                var pageOffset = fake.LogLength;
                var install = Spawn(older, LaunchCommand.InstallWord);
                var ok = Ended(install, seen, 0, seconds: 60);
                seen.Add($"installed {Version()}");
                ok &= Version() == released;
                var offset = LogLength;
                Listen(true);
                ok &= LogHas(offset, "^turn off: done", seen, 15);
                var before = fake.Page();
                seen.Add($"in the dictation: {before}, mark {(File.Exists(mark) ? "there" : "missing")}");
                ok &= before.Deafened && File.Exists(mark);

                // The person opens the new file from a window of their own, Explorer or the browser, never from Discord.
                var cover = Cover(seen);
                ok &= cover != IntPtr.Zero;
                offset = LogLength;
                var opened = Spawn(newer, "");
                ok &= Ask(opened, seen, t => t.UpdateTitle, t => new[] { t.Update, t.Cancel }, press: 0)
                    & Ask(opened, seen, t => t.UpdatedTitle, t => new[] { t.Fine }, press: 0)
                    & Ended(opened, seen, 0);
                var front = Native.GetForegroundWindow();
                seen.Add($"in front after the windows: {(front == cover ? "Notepad" : front == fake.Window ? "the fake Discord" : Native.ClassOf(front))}");
                ok &= InOrder(offset, seen, "^turn on: done", "^Tysha stopped$", $@"^Tysha {Regex.Escape(newerVersion)} started, ", "^turn off: done");
                var during = fake.Page();
                seen.Add($"after the update: {during}, mark {(File.Exists(mark) ? "there" : "missing")}");
                ok &= during.Deafened && File.Exists(mark);

                offset = LogLength;
                Listen(false);
                ok &= LogHas(offset, "^turn on: done", seen, 15);
                var after = fake.Page();
                var gone = WaitUntil(() => !File.Exists(mark), 3);
                seen.Add($"after the dictation: {after}, mark {(gone ? "gone" : "left")}; Tysha pressed {after.Presses - before.Presses} more times");
                ok &= !after.Deafened && gone && after.Presses == before.Presses + 3;
                var events = fake.LogSince(pageOffset).Where(line => Regex.IsMatch(line, @" window (show|restore|focus|hide|minimize)$")).ToList();
                seen.Add(events.Count == 0 ? "the window of the fake Discord: no event" : "the window of the fake Discord: " + string.Join(", ", events.Take(4)));
                ok &= events.Count == 0;
                // Only now: when Notepad goes, Windows gives the activation to the fake Discord, as on the run before.
                CloseCover();
                return (string.Join("; ", seen), ok);
            });

            Case("13. the older one opened over the newer", $"Tysha {newerVersion} is running → OK changes nothing", () =>
            {
                var seen = new List<string>();
                var before = Pid(TyshaClass);
                var opened = Spawn(older, "");
                var ok = Ask(opened, seen, t => t.RunningTitle(newerVersion), t => new[] { t.Fine, t.Remove }, press: 0) & Ended(opened, seen, 0);
                seen.Add($"installed {Version()}, Tysha pid {before} → {Pid(TyshaClass)}");
                return (string.Join("; ", seen), ok && Version() == newerVersion && before != 0 && Pid(TyshaClass) == before);
            });

            Case("14. Settings → Apps → Uninstall, then Cancel", "Remove? → Cancel changes nothing", () =>
            {
                var seen = new List<string>();
                var before = Pid(TyshaClass);
                var opened = Uninstall(seen, "UninstallString");
                if (opened == null) return (string.Join("; ", seen), false);
                var ok = Ask(opened, seen, t => t.RemoveTitle, t => new[] { t.RemoveNow, t.Cancel }, press: 1) & Ended(opened, seen, 0);
                ok &= File.Exists(places.Program) && Pid(TyshaClass) == before && before != 0;
                seen.Add($"still installed: {(File.Exists(places.Program) ? Yes : "no")}");
                return (string.Join("; ", seen), ok);
            });

            Case("15. Settings → Apps → Uninstall, then a key", "Remove? → Enter, Escape and Alt+F4 all change nothing", () =>
            {
                var seen = new List<string>();
                var before = Pid(TyshaClass);
                var ok = before != 0;
                foreach (var (name, keys) in new[]
                {
                    ("Enter", new[] { Native.VkReturn }), ("Escape", new[] { Native.VkEscape }), ("Alt+F4", new[] { Native.VkMenu, Native.VkF4 }),
                })
                {
                    var opened = Uninstall(seen, "UninstallString");
                    if (opened == null) return (string.Join("; ", seen), false);
                    var page = See(opened, seen, t => t.RemoveTitle, t => new[] { t.RemoveNow, t.Cancel });
                    if (page == null) return (string.Join("; ", seen), false);
                    ok &= page.IsAsExpected & PressKey(page, name, seen, keys) & Ended(opened, seen, 0);
                }
                var still = File.Exists(places.Program) && Pid(TyshaClass) == before;
                seen.Add($"still installed and running: {(still ? Yes : "NO")}");
                return (string.Join("; ", seen), ok && still);
            });

            Case("16. Settings → Apps → Uninstall", "Remove? → Remove → removed, and another language there saves nothing; nothing of Tysha left, also not its program", () =>
            {
                var seen = new List<string>();
                // As if the friend had switched the autostart in Settings → Apps → Startup: then Windows keeps a value of its own.
                using (var approved = Registry.CurrentUser.CreateSubKey(Places.StartupApprovedKey))
                    approved.SetValue(places.ValueName, new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, RegistryValueKind.Binary);
                seen.Add($"Windows remembers the icon in {IconKeys().Count} keys");
                SaveLog();
                var opened = Uninstall(seen, "UninstallString");
                if (opened == null) return (string.Join("; ", seen), false);
                var ok = Ask(opened, seen, t => t.RemoveTitle, t => new[] { t.RemoveNow, t.Cancel }, press: 0);
                var removed = See(opened, seen, t => t.RemovedTitle, t => new[] { t.Fine }, alsoText: t => t.RemovedText(false));
                if (removed == null) return (string.Join("; ", seen), false);
                var other = Other(removed.Texts.Language);
                Press(removed, other.Name(), seen);
                ok &= removed.IsAsExpected
                    & Ask(opened, seen, t => t.RemovedTitle, t => new[] { t.Fine }, press: 0, alsoText: t => t.RemovedText(false), language: other)
                    & Ended(opened, seen, 0);
                ok &= Gone(seen);
                var page = fake.Page();
                seen.Add($"page: {page}");
                return (string.Join("; ", seen), ok && !page.Deafened);
            });

            Case("17. the removal with the headphones off and Discord closed", "asks to turn them on by hand; nothing left", () =>
            {
                var seen = new List<string>();
                var install = Spawn(older, LaunchCommand.InstallWord);
                var ok = Ended(install, seen, 0, seconds: 60);
                var offset = LogLength;
                Listen(true);
                ok &= LogHas(offset, "^turn off: done", seen, 15);
                fake.Kill();
                seen.Add($"Discord closed, mark {(File.Exists(mark) ? "there" : "missing")}");
                ok &= File.Exists(mark);
                SaveLog();
                var opened = Spawn(places.Program, LaunchCommand.RemoveWord);
                ok &= Ask(opened, seen, t => t.RemoveTitle, t => new[] { t.RemoveNow, t.Cancel }, press: 0)
                    & Ask(opened, seen, t => t.RemovedTitle, t => new[] { t.Fine }, press: 0, alsoText: t => t.RemovedText(true))
                    & Ended(opened, seen, 0);
                Listen(false);
                ok &= Gone(seen);
                return (string.Join("; ", seen), ok);
            });

            Case("18. --install and the quiet uninstall of Settings", "installed; QuietUninstallString removes everything", () =>
            {
                var seen = new List<string>();
                var install = Spawn(tysha, LaunchCommand.InstallWord);
                var ok = Ended(install, seen, 0, seconds: 60) & InItsPlace(seen, tysha, released);
                SaveLog();
                var quiet = Uninstall(seen, "QuietUninstallString");
                if (quiet == null) return (string.Join("; ", seen), false);
                ok &= Ended(quiet, seen, 0, seconds: 30) & Gone(seen);
                return (string.Join("; ", seen), ok);
            });
        }

        // What is installed

        private bool InItsPlace(List<string> seen, string source, string version)
        {
            var ok = true;
            void Rule(string what, bool isSo)
            {
                seen.Add($"{what}: {(isSo ? Yes : "NO")}");
                ok &= isSo;
            }

            Rule("the program", File.Exists(places.Program) && File.ReadAllBytes(places.Program).SequenceEqual(File.ReadAllBytes(source)));
            Rule("without the mark of a download", File.Exists(places.Program) && !Zone.Has(places.Program));
            Rule($"version {version} in its properties", Version() == version);
            using (var run = Registry.CurrentUser.OpenSubKey(Places.RunKey))
                Rule("Run", run?.GetValue(places.ValueName) as string == places.RunCommand);
            using (var key = Registry.CurrentUser.OpenSubKey(places.UninstallKey))
            {
                var expected = places.UninstallValues(version, new FileInfo(places.Program).Length, DateTime.Today);
                var wrong = expected.Where(value => !Equals(key?.GetValue(value.Name), value.Value)).Select(value => $"{value.Name}={key?.GetValue(value.Name)}").ToList();
                Rule($"Settings → Apps, {expected.Count} values", key != null && wrong.Count == 0);
                if (wrong.Count > 0) seen.Add("wrong: " + string.Join(", ", wrong));
            }
            Rule("the shortcut to the program", ShortcutTarget(places.Shortcut) is string target && string.Equals(target, places.Program, StringComparison.OrdinalIgnoreCase));
            Rule("the shortcut with the cat", IsTheCat(places.Shortcut));
            Rule("the program with the cat", IsTheCat(places.Program));
            using (var key = Registry.CurrentUser.OpenSubKey(places.UninstallKey))
                Rule("Settings → Apps with the cat", key?.GetValue("DisplayIcon") is string file && IsTheCat(file));
            return ok;
        }

        private bool Runs(List<string> seen)
        {
            var running = WaitUntil(() => Pid(TyshaClass) != 0 && Pid(TrayClass) != 0, 20);
            var watchdog = Pid(WatchdogClass);
            var own = Pid(TyshaClass);
            var tray = Pid(TrayClass);
            var paths = new[] { watchdog, own }.Select(PathOf).ToList();
            seen.Add($"watchdog pid {watchdog}, Tysha pid {own}, icon of pid {tray}, both from {string.Join(", ", paths.Distinct())}");
            return running && watchdog != 0 && own != 0 && tray == own && paths.All(path => string.Equals(path, places.Program, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Everything that Tysha leaves anywhere: none of it may be there after the removal.</summary>
        private bool Gone(List<string> seen)
        {
            var clock = Stopwatch.StartNew();
            // The program goes a few seconds after its process, see Installation.RemoveProgramAfterThisProcess.
            var programGone = WaitUntil(() => !File.Exists(places.Program) && !Directory.Exists(places.ProgramFolder), 20);
            seen.Add(programGone ? $"the program gone after {clock.ElapsedMilliseconds} ms" : "the program still there after 20 s");
            var left = places.Files.Where(place => File.Exists(place) || Directory.Exists(place)).ToList();
            using (var run = Registry.CurrentUser.OpenSubKey(Places.RunKey))
                if (run?.GetValue(places.ValueName) != null) left.Add("Run");
            using (var approved = Registry.CurrentUser.OpenSubKey(Places.StartupApprovedKey))
                if (approved?.GetValue(places.ValueName) != null) left.Add("StartupApproved");
            using (var key = Registry.CurrentUser.OpenSubKey(places.UninstallKey))
                if (key != null) left.Add("Settings → Apps");
            left.AddRange(IconKeys());
            var processes = new[] { WatchdogClass, TyshaClass, TrayClass }.Where(name => Pid(name) != 0).ToList();
            left.AddRange(processes.Select(name => $"a window {name}"));
            seen.Add(left.Count == 0 ? "nothing left" : "left: " + string.Join(", ", left));
            return programGone && left.Count == 0;
        }

        private List<string> IconKeys()
        {
            var found = new List<string>();
            using var icons = Registry.CurrentUser.OpenSubKey(Places.NotifyIconSettingsKey);
            if (icons == null) return found;
            foreach (var name in icons.GetSubKeyNames())
            {
                using var icon = icons.OpenSubKey(name);
                if (places.IsTheProgram(icon?.GetValue("ExecutablePath") as string)) found.Add($"NotifyIconSettings\\{name}");
            }
            return found;
        }

        private static string VersionOf(string program) =>
            FileVersionInfo.GetVersionInfo(program).ProductVersion ?? throw new InvalidOperationException($"{program} has no version");

        private string? Version()
        {
            try
            {
                return File.Exists(places.Program) ? FileVersionInfo.GetVersionInfo(places.Program).ProductVersion : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>Whether Windows shows the cat for a file: its icon, drawn by the shell as in Explorer, has the green of the
        /// tile near its left edge and the dark fur in the middle. The empty icon of a program has neither.</summary>
        private bool IsTheCat(string file)
        {
            var isIt = false;
            // The shell objects want a single-threaded apartment.
            var thread = new Thread(() => isIt = ShowsTheCat(file)) { Name = "icon" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            return isIt;
        }

        private bool ShowsTheCat(string file)
        {
            var info = new ShellFileInfo();
            if (SHGetFileInfoW(file, 0, ref info, (uint)Marshal.SizeOf(typeof(ShellFileInfo)), 0x100) == IntPtr.Zero || info.Icon == IntPtr.Zero) // SHGFI_ICON
            {
                Write($"no icon for {file}");
                return false;
            }
            try
            {
                using var icon = System.Drawing.Icon.FromHandle(info.Icon);
                using var picture = icon.ToBitmap();
                var tile = picture.GetPixel(picture.Width / 16, picture.Height / 2);
                var fur = picture.GetPixel(picture.Width / 2, picture.Height * 2 / 5);
                Write($"the icon of {file}: {picture.Width} px, tile {tile.Name}, fur {fur.Name}");
                return tile.A > 200 && tile.G > tile.R + 40 && fur.A > 200 && fur.R < 90 && fur.G < 100 && fur.B > fur.R;
            }
            finally
            {
                DestroyIcon(info.Icon);
            }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct ShellFileInfo
        {
            public IntPtr Icon;
            public int Index;
            public uint Attributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string DisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
            public string TypeName;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SHGetFileInfoW(string path, uint attributes, ref ShellFileInfo info, uint size, uint flags);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DestroyIcon(IntPtr icon);

        /// <summary>Through the shell of Windows, as Explorer reads it.</summary>
        private static string? ShortcutTarget(string shortcut)
        {
            if (!File.Exists(shortcut)) return null;
            var shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true)!)!;
            var link = shell.GetType().InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { shortcut })!;
            return (string?)link.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, link, null);
        }

        // Starting and stopping

        /// <summary>The command of Run, started as Windows starts it after the login.</summary>
        private bool Autostart(List<string> seen)
        {
            using var run = Registry.CurrentUser.OpenSubKey(Places.RunKey);
            var command = run?.GetValue(places.ValueName) as string;
            var match = command == null ? null : Regex.Match(command, "^\"([^\"]+)\" ?(.*)$");
            if (match == null || !match.Success)
            {
                seen.Add($"no command in Run: {command}");
                return false;
            }
            Spawn(match.Groups[1].Value, match.Groups[2].Value);
            var started = WaitUntil(() => Pid(TyshaClass) != 0 && Pid(WatchdogClass) != 0, 20);
            seen.Add(started ? $"the command of Run started the watchdog {Pid(WatchdogClass)} and Tysha {Pid(TyshaClass)}" : "the command of Run started nothing within 20 s");
            return started;
        }

        /// <summary>taskkill without /F of the watchdog: it stops Tysha the ordinary way, and both end with 0.</summary>
        private bool StopByWatchdog(List<string> seen)
        {
            var watchdog = Watch(Pid(WatchdogClass));
            var own = Watch(Pid(TyshaClass));
            if (watchdog == null || own == null)
            {
                seen.Add("Tysha and its watchdog are not running");
                return false;
            }
            seen.Add($"taskkill of the watchdog: {Taskkill($"/PID {watchdog.Id}")}");
            return ExitedWith(own, 0, seen) & ExitedWith(watchdog, 0, seen);
        }

        /// <summary>What Settings → Apps runs.</summary>
        private Spawned? Uninstall(List<string> seen, string value)
        {
            using var key = Registry.CurrentUser.OpenSubKey(places.UninstallKey);
            var command = key?.GetValue(value) as string;
            var match = command == null ? null : Regex.Match(command, "^\"([^\"]+)\" ?(.*)$");
            if (match == null || !match.Success)
            {
                seen.Add($"no {value}: {command}");
                return null;
            }
            seen.Add($"{value}: {command}");
            return Spawn(match.Groups[1].Value, match.Groups[2].Value);
        }

        private Spawned Spawn(string program, string arguments)
        {
            var process = Spawned.Start(program, arguments);
            spawned.Add(process);
            Write($"started {program} {arguments}, pid {process.Id}");
            return process;
        }

        private bool Ended(Spawned process, List<string> seen, int code, int seconds = 15)
        {
            var ended = process.WaitForExit(seconds * 1000);
            seen.Add(ended ? $"pid {process.Id} ended with {process.ExitCode}" : $"pid {process.Id} did not end within {seconds} s");
            return ended && process.ExitCode == code;
        }

        private static bool ExitedWith(Process process, int code, List<string> seen)
        {
            var ended = process.WaitForExit(15000);
            seen.Add(ended ? $"pid {process.Id} ended with {process.ExitCode}" : $"pid {process.Id} did not end within 15 s");
            return ended && process.ExitCode == code;
        }

        /// <summary>A process this check has not started, opened while it runs so that its exit code can be read.</summary>
        private static Process? Watch(int pid)
        {
            if (pid == 0) return null;
            try
            {
                var process = Process.GetProcessById(pid);
                _ = process.Handle;
                return process;
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        private static bool IsRunning(int pid)
        {
            using var process = Watch(pid);
            return process != null && !process.HasExited;
        }

        private static string PathOf(int pid)
        {
            try
            {
                using var process = Process.GetProcessById(pid);
                return process.MainModule!.FileName!;
            }
            catch (Exception)
            {
                return "?";
            }
        }

        /// <summary>Whatever an earlier step left running.</summary>
        private void StopLeftovers()
        {
            foreach (var name in new[] { "Tysha", "TyshaWithFakeMicrophone" })
            {
                foreach (var process in Process.GetProcessesByName(name))
                {
                    Write($"an earlier step left {name} running, pid {process.Id}: killed");
                    try
                    {
                        process.Kill();
                        process.WaitForExit(5000);
                    }
                    catch (Exception failure)
                    {
                        Write($"cannot kill it: {failure.Message}");
                    }
                }
            }
        }

        private static string Taskkill(string arguments)
        {
            using var kill = Process.Start(new ProcessStartInfo("taskkill.exe", arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            })!;
            var text = kill.StandardOutput.ReadToEnd() + kill.StandardError.ReadToEnd();
            kill.WaitForExit(15000);
            return text.Trim().Replace("\r", " ").Replace("\n", " ");
        }

        // The windows of Tysha

        private static IntPtr Window(string windowClass) => Windows(windowClass).FirstOrDefault().Window;

        private static int Pid(string windowClass) => (int)Windows(windowClass).FirstOrDefault().Pid;

        private static List<(IntPtr Window, uint Pid)> Windows(string windowClass)
        {
            var found = new List<(IntPtr, uint)>();
            Native.EnumWindows((each, _) =>
            {
                if (Native.ClassOf(each) != windowClass) return true;
                Native.GetWindowThreadProcessId(each, out var owner);
                found.Add((each, owner));
                return true;
            }, IntPtr.Zero);
            return found;
        }

        /// <summary>A page of the window of the installation, as UI Automation sees it.</summary>
        private sealed class Page
        {
            public Page(IntPtr window, Texts texts, List<AutomationElement> buttons, bool isAsExpected)
            {
                Window = window;
                Texts = texts;
                Buttons = buttons;
                IsAsExpected = isAsExpected;
            }

            public IntPtr Window { get; }
            /// <summary>In the language of the page.</summary>
            public Texts Texts { get; }
            public List<AutomationElement> Buttons { get; }
            /// <summary>The title and the text; the buttons are, or there would be no page.</summary>
            public bool IsAsExpected { get; }
        }

        private static bool IsAlwaysThere(string button) =>
            button == Ukrainian.Close || button == English.Close || Languages.All.Any(language => language.Name() == button);

        /// <summary>
        /// Waits until the window of the process shows a page with these buttons, in either language or in the given one, and
        /// checks its title. The languages and the cross are on every page and are not counted.
        /// </summary>
        private Page? See(Spawned process, List<string> seen, Func<Texts, string> title, Func<Texts, string[]> buttons, Func<Texts, string>? alsoText = null,
            Language? language = null)
        {
            var clock = Stopwatch.StartNew();
            var last = "no window";
            while (clock.Elapsed.TotalSeconds < 60 && !process.HasExited)
            {
                var window = PageWindow(process.Id);
                if (window != IntPtr.Zero)
                {
                    try
                    {
                        var root = AutomationElement.FromHandle(window);
                        var all = root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button))
                            .Cast<AutomationElement>().ToList();
                        var names = all.Select(button => button.Current.Name).Where(name => !IsAlwaysThere(name)).ToList();
                        var texts = root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text))
                            .Cast<AutomationElement>().Select(text => text.Current.Name.Replace('\u00A0', ' ')).Where(text => text.Length > 0).ToList();
                        var now = $"[{string.Join(" | ", names)}] {string.Join(" / ", texts)}";
                        if (now != last) Write($"the window: {now}");
                        last = now;
                        var spoken = new[] { Ukrainian, English }.Where(each => language == null || each.Language == language)
                            .FirstOrDefault(each => names.OrderBy(name => name, StringComparer.Ordinal).SequenceEqual(buttons(each).OrderBy(name => name, StringComparer.Ordinal)));
                        if (spoken != null)
                        {
                            var expected = title(spoken);
                            var also = alsoText?.Invoke(spoken);
                            var titleSeen = texts.Contains(expected);
                            var alsoSeen = also == null || texts.Any(text => text.Contains(also));
                            seen.Add($"page «{expected}» [{string.Join(" | ", names)}] after {clock.ElapsedMilliseconds} ms");
                            if (!titleSeen) seen.Add($"but its title is not there: {now}");
                            if (!alsoSeen) seen.Add($"but «{also}» is not there: {now}");
                            Thread.Sleep(200);
                            Screen(window);
                            return new Page(window, spoken, all, titleSeen && alsoSeen);
                        }
                    }
                    catch (ElementNotAvailableException)
                    {
                        // The page is just changing.
                    }
                }
                Thread.Sleep(100);
            }
            seen.Add(process.HasExited ? $"no such page, the process ended with {process.ExitCode}" : $"no page with [{string.Join(" | ", buttons(English))}] within 60 s");
            seen.Add($"last seen: {last}");
            return null;
        }

        private static IntPtr PageWindow(int process)
        {
            var found = IntPtr.Zero;
            Native.EnumWindows((each, _) =>
            {
                Native.GetWindowThreadProcessId(each, out var owner);
                if (owner != process || !Native.IsWindowVisible(each) || !PageClasses.Any(page => Native.ClassOf(each).StartsWith(page, StringComparison.Ordinal))) return true;
                found = each;
                return false;
            }, IntPtr.Zero);
            return found;
        }

        /// <summary>Presses a button of the page as a screen reader does.</summary>
        private void Press(Page page, string name, List<string> seen)
        {
            var button = page.Buttons.First(each => each.Current.Name == name);
            var invoking = System.Threading.Tasks.Task.Run(() => ((InvokePattern)button.GetCurrentPattern(InvokePattern.Pattern)).Invoke());
            try
            {
                if (!invoking.Wait(TimeSpan.FromSeconds(10))) Write("the press has not come back within 10 s, the check goes on");
            }
            catch (AggregateException failure) when (failure.InnerException is ElementNotAvailableException)
            {
                // The page went away while the press was answered.
            }
            seen.Add($"pressed «{name}»");
        }

        /// <summary>Presses a key while the window of the page has the keyboard.</summary>
        private bool PressKey(Page page, string name, List<string> seen, params ushort[] keys)
        {
            if (Native.GetForegroundWindow() != page.Window)
            {
                Write("the window is not in front, the check brings it there");
                Native.Keys(Native.VkMenu);
                Native.SetForegroundWindow(page.Window);
                Thread.Sleep(500);
            }
            var isInFront = Native.GetForegroundWindow() == page.Window;
            Native.Keys(keys);
            seen.Add($"pressed the key {name}{(isInFront ? "" : ", but the window was not in front")}");
            return isInFront;
        }

        /// <summary>Waits for a page, checks it, and presses one of its buttons.</summary>
        private bool Ask(Spawned process, List<string> seen, Func<Texts, string> title, Func<Texts, string[]> buttons, int press, Func<Texts, string>? alsoText = null,
            Language? language = null)
        {
            var page = See(process, seen, title, buttons, alsoText, language);
            if (page == null) return false;
            Press(page, buttons(page.Texts)[press], seen);
            return page.IsAsExpected;
        }

        /// <summary>What the window really looks like, for the artifact of the run.</summary>
        private void Screen(IntPtr window)
        {
            if (!Native.GetWindowRect(window, out var place) || place.Right <= place.Left || place.Bottom <= place.Top) return;
            var folder = Path.Combine(outputs, "screens");
            Directory.CreateDirectory(folder);
            using var picture = new System.Drawing.Bitmap(place.Right - place.Left, place.Bottom - place.Top);
            using (var graphics = System.Drawing.Graphics.FromImage(picture)) graphics.CopyFromScreen(place.Left, place.Top, 0, 0, picture.Size);
            picture.Save(Path.Combine(folder, $"{++screens:D2}.png"), System.Drawing.Imaging.ImageFormat.Png);
        }

        // The language

        private static Language Other(Language language) => language == Language.Ukrainian ? Language.English : Language.Ukrainian;

        private string PreferencesFile => new Preferences(places.Folder).File;

        private bool IsSaved(Language language, List<string> seen)
        {
            new Preferences(places.Folder).Read().TryGetValue(Preferences.LanguageKey, out var saved);
            seen.Add($"saved language: {saved ?? "none"}");
            return saved == language.Code();
        }

        /// <summary>Opens the menu of the installed Tysha, as a click on its icon does, reads its words and closes it.</summary>
        private bool MenuSpeaks(Language language, List<string> seen)
        {
            var tray = Window(TrayClass);
            var pid = Pid(TyshaClass);
            var where = new IntPtr(((Native.GetSystemMetrics(1) - 20) << 16) | (Native.GetSystemMetrics(0) - 40));
            void Click() => Native.PostMessageW(tray, TrayMessage, where, IconSelected);
            Click();
            var quit = new Texts(language).Quit;
            List<string> names = new List<string>();
            WaitUntil(() =>
            {
                var menu = PageWindow(pid);
                if (menu == IntPtr.Zero) return false;
                try
                {
                    names = AutomationElement.FromHandle(menu).FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button))
                        .Cast<AutomationElement>().Select(button => button.Current.Name).ToList();
                }
                catch (ElementNotAvailableException)
                {
                    return false;
                }
                return names.Count > 0;
            }, 10);
            seen.Add($"the menu: [{string.Join(" | ", names)}]");
            // Tysha takes two clicks within 150 ms for one.
            Thread.Sleep(300);
            Click();
            var closed = WaitUntil(() => PageWindow(pid) == IntPtr.Zero, 5);
            if (!closed) seen.Add("the menu did not close");
            return names.Contains(quit) && closed;
        }

        // The microphone

        private void Listen(bool isListening)
        {
            if (isListening) File.WriteAllText(listening, "");
            else if (File.Exists(listening)) File.Delete(listening);
            Write(isListening ? "Claude starts listening" : "Claude stops listening");
        }

        // The log of Tysha. The removal deletes it, so what is there is saved before.

        private long LogLength => File.Exists(places.Log) ? new FileInfo(places.Log).Length : 0;

        private List<string> LogSince(long offset)
        {
            if (!File.Exists(places.Log)) return new List<string>();
            using var file = new FileStream(places.Log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            // A log that is shorter than the offset was removed and begun again.
            file.Seek(offset <= file.Length ? offset : 0, SeekOrigin.Begin);
            using var text = new StreamReader(file, Encoding.UTF8);
            return text.ReadToEnd().Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(line => line.TrimEnd('\r')).ToList();
        }

        private bool LogHas(long offset, string pattern, List<string> seen, double seconds = 10)
        {
            string? line = null;
            WaitUntil(() => (line = LogSince(offset).FirstOrDefault(each => Regex.IsMatch(Text(each), pattern))) != null, seconds);
            seen.Add(line == null ? $"no line {pattern}" : $"«{Text(line)}»");
            return line != null;
        }

        private bool InOrder(long offset, List<string> seen, params string[] patterns)
        {
            WaitUntil(() => Order(offset, patterns) == patterns.Length, 15);
            var found = Order(offset, patterns);
            seen.Add(found == patterns.Length ? "in the log in order: " + string.Join(", ", patterns) : $"not in the log in order: {patterns[found]}");
            return found == patterns.Length;
        }

        /// <summary>How many of the patterns follow each other in the log.</summary>
        private int Order(long offset, string[] patterns)
        {
            var next = 0;
            foreach (var line in LogSince(offset))
                if (next < patterns.Length && Regex.IsMatch(Text(line), patterns[next])) next++;
            return next;
        }

        private void SaveLog()
        {
            var lines = LogSince(savedLog);
            File.AppendAllLines(Path.Combine(outputs, "Tysha.log"), lines, new UTF8Encoding(false));
            savedLog = LogLength;
        }

        private static string Text(string line) => line.Length > 24 ? line.Substring(24) : line;

        // The table

        private void Case(string name, string expected, Func<(string Seen, bool Ok)> run)
        {
            Write($"case: {name}");
            string seen;
            bool ok;
            try
            {
                (seen, ok) = run();
            }
            catch (Exception failure)
            {
                (seen, ok) = ($"the check failed: {failure.Message}", false);
                Write(failure.ToString());
            }
            Write($"{name}: {seen} => {(ok ? Yes : "NO")}");
            table.AppendLine($"| {Cell(name)} | {Cell(expected)} | {Cell(seen)} | {(ok ? Yes : "**no**")} |");
            if (!ok) violations.Add($"{name}: expected {expected}, seen {seen}");
        }

        public void Fail(string why)
        {
            violations.Add(why);
            Write(why);
        }

        public void Save()
        {
            File.WriteAllText(Path.Combine(outputs, "install.md"), table.ToString());
            File.WriteAllText(Path.Combine(outputs, "install.log"), log.ToString());
            Console.WriteLine();
            Console.WriteLine(table.ToString());
        }

        public void Dispose()
        {
            foreach (var each in spawned) each.Kill();
            StopLeftovers();
            try
            {
                fake.Kill();
            }
            catch (Exception failure)
            {
                Write($"cleaning up failed: {failure.Message}");
            }
        }

        /// <summary>
        /// Notepad in front, as the window a person opens the downloaded Tysha.exe from. When the windows of the installation
        /// close, Windows gives the activation to the window under them: on the first run here that was the fake Discord, the
        /// only other window of the runner, and its page counted two focus events that were the doing of Windows, not of
        /// Tysha. With Notepad there, any event of Discord's window is Tysha's.
        /// </summary>
        private static IntPtr Cover(List<string> seen)
        {
            Process.Start(new ProcessStartInfo("notepad.exe"))?.Dispose();
            var window = IntPtr.Zero;
            // The Notepad of Windows 11 may run in another process than the one started.
            WaitUntil(() => (window = Process.GetProcessesByName("notepad").Select(each => FakeDiscordCheck.Order.MainWindowOf(each.Id, "Notepad"))
                .FirstOrDefault(each => each != IntPtr.Zero)) != IntPtr.Zero, 10);
            if (window == IntPtr.Zero)
            {
                seen.Add("no Notepad to open it from");
                return IntPtr.Zero;
            }
            Native.Keys(Native.VkMenu);
            Native.SetForegroundWindow(window);
            Thread.Sleep(500);
            seen.Add($"opened from Notepad, in front: {(Native.GetForegroundWindow() == window ? "yes" : "no")}");
            return window;
        }

        private static void CloseCover()
        {
            foreach (var each in Process.GetProcessesByName("notepad"))
            {
                try
                {
                    each.Kill();
                }
                catch (Exception)
                {
                    // Gone already.
                }
                each.Dispose();
            }
        }

        private static bool WaitUntil(Func<bool> isSo, double seconds)
        {
            var clock = Stopwatch.StartNew();
            while (clock.Elapsed.TotalSeconds < seconds)
            {
                if (isSo()) return true;
                Thread.Sleep(100);
            }
            return isSo();
        }

        private void Write(string line)
        {
            var text = $"{DateTime.Now:HH:mm:ss.fff} {line}";
            log.AppendLine(text);
            Console.WriteLine(text);
        }

        private static string Cell(string text) => text.Replace("|", "/").Replace("\r", " ").Replace("\n", " ");
    }

    /// <summary>The mark "downloaded from the internet": the stream Zone.Identifier that browsers add to a file.</summary>
    internal static class Zone
    {
        private const uint GenericWrite = 0x40000000;
        private const uint CreateAlways = 2;
        private const uint InvalidAttributes = 0xFFFFFFFF;

        public static void Mark(string file)
        {
            using var handle = CreateFileW(file + ":Zone.Identifier", GenericWrite, 0, IntPtr.Zero, CreateAlways, 0, IntPtr.Zero);
            if (handle.IsInvalid) throw new IOException($"cannot mark {file}, error {Marshal.GetLastWin32Error()}");
            using var stream = new FileStream(handle, FileAccess.Write);
            var text = Encoding.ASCII.GetBytes("[ZoneTransfer]\r\nZoneId=3\r\n");
            stream.Write(text, 0, text.Length);
        }

        public static bool Has(string file) => GetFileAttributesW(file + ":Zone.Identifier") != InvalidAttributes;

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern uint GetFileAttributesW(string name);
    }

    /// <summary>
    /// A program started by the check that inherits none of its handles, as Tysha.exe starts its own: Process.Start lets the
    /// new process inherit the pipes of this check, and a watchdog that kept them would keep the step of GitHub waiting.
    /// </summary>
    internal sealed class Spawned
    {
        private readonly SafeWaitHandle handle;
        private readonly ManualResetEvent ended;

        private Spawned(SafeWaitHandle handle, int id)
        {
            this.handle = handle;
            Id = id;
            ended = new ManualResetEvent(false) { SafeWaitHandle = handle };
        }

        public int Id { get; }
        public bool HasExited => ended.WaitOne(0);
        public int? ExitCode => HasExited && GetExitCodeProcess(handle, out var code) ? code : (int?)null;

        public bool WaitForExit(int milliseconds) => ended.WaitOne(milliseconds);

        public void Kill()
        {
            if (!HasExited) TerminateProcess(handle, 1);
        }

        public static Spawned Start(string program, string arguments)
        {
            var startup = new StartupInfo { Size = Marshal.SizeOf(typeof(StartupInfo)) };
            var line = new StringBuilder($"\"{program}\" {arguments}".TrimEnd());
            if (!CreateProcessW(program, line, IntPtr.Zero, IntPtr.Zero, false, 0, IntPtr.Zero, Path.GetDirectoryName(program), ref startup, out var started))
                throw new InvalidOperationException($"cannot start {program}, error {Marshal.GetLastWin32Error()}");
            CloseHandle(started.Thread);
            return new Spawned(new SafeWaitHandle(started.Process, true), started.ProcessId);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct StartupInfo
        {
            public int Size;
            public IntPtr Reserved;
            public IntPtr Desktop;
            public IntPtr Title;
            public int X;
            public int Y;
            public int Width;
            public int Height;
            public int ColumnCount;
            public int RowCount;
            public int FillAttribute;
            public int Flags;
            public short ShowWindow;
            public short Reserved2Size;
            public IntPtr Reserved2;
            public IntPtr StandardInput;
            public IntPtr StandardOutput;
            public IntPtr StandardError;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ProcessInformation
        {
            public IntPtr Process;
            public IntPtr Thread;
            public int ProcessId;
            public int ThreadId;
        }

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CreateProcessW(string application, StringBuilder commandLine, IntPtr processAttributes, IntPtr threadAttributes,
            [MarshalAs(UnmanagedType.Bool)] bool inheritHandles, uint flags, IntPtr environment, string? currentDirectory,
            ref StartupInfo startup, out ProcessInformation information);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetExitCodeProcess(SafeWaitHandle process, out int exitCode);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool TerminateProcess(SafeWaitHandle process, int exitCode);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CloseHandle(IntPtr handle);
    }
}
