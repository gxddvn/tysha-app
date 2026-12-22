using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace FakeDiscordCheck
{
    /// <summary>
    /// The check of DM-CORE-007 on a Windows without a microphone and without Discord: the whole run of Tysha, from a dictation
    /// to the headphones that come back, a pause, a stop, the end of the session and a crash, against the fake Discord.
    ///
    /// The microphone is a file. Tysha.exe has no way to be given a fake microphone, so most cases run
    /// TyshaWithFakeMicrophone.exe: every file of Tysha.exe but its Program.cs, see windows/FakeMicrophone. What needs no
    /// dictation runs the real Tysha.exe: the headphones that a crashed run left off, one run at a time, taskkill, an old
    /// mark. Both share the folder of Tysha in %LOCALAPPDATA%, its marks and its log, as two versions of the program would.
    ///
    /// Ends with 1 when Tysha broke a rule or did not do what it should; the table says which.
    /// </summary>
    internal sealed class WholeRun : IDisposable
    {
        private const string Yes = "yes";
        private const string StopWindowClass = "Tysha.StopRequests";
        private const string TrayClass = "Tysha.Tray";
        private const uint WmQueryEndSession = 0x0011;
        private const uint WmEndSession = 0x0016;
        private static readonly IntPtr EndSessionLogoff = new IntPtr(unchecked((int)0x80000000));

        private readonly string tysha;
        private readonly string withFakeMicrophone;
        private readonly string outputs;
        private readonly string control;
        private readonly string listening;
        private readonly string pauseWanted;
        private readonly string folder;
        private readonly string mark;
        private readonly string pausedMark;
        private readonly string logPath;
        private readonly Fake fake;
        private readonly StringBuilder log = new StringBuilder();
        private readonly StringBuilder table = new StringBuilder();
        private readonly List<string> violations = new List<string>();
        private readonly List<TyshaProcess> started = new List<TyshaProcess>();
        private TyshaProcess? running;
        private int ownerPresses;

        public WholeRun(string tysha, string withFakeMicrophone, string fakeProgram, string outputs)
        {
            this.tysha = tysha;
            this.withFakeMicrophone = withFakeMicrophone;
            this.outputs = outputs;
            control = Path.Combine(outputs, "control");
            listening = Path.Combine(control, "claude-listening");
            pauseWanted = Path.Combine(control, "pause");
            folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tysha");
            mark = Path.Combine(folder, "headphones-off");
            pausedMark = Path.Combine(folder, "paused");
            logPath = Path.Combine(folder, "Tysha.log");
            fake = new Fake(fakeProgram, Path.Combine(outputs, "whole-run-page.log"));
        }

        public int Run()
        {
            Write($"the check of DM-CORE-007, the whole run, {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            Directory.CreateDirectory(control);
            Directory.CreateDirectory(folder);
            foreach (var file in new[] { listening, pauseWanted, mark, pausedMark })
            {
                if (!File.Exists(file)) continue;
                Write($"removed what an earlier step left: {file}");
                File.Delete(file);
            }

            fake.Start(hidden: false);
            fake.Command("reset");
            fake.Command("focus");
            Thread.Sleep(500);
            var pageOffset = fake.LogLength;
            var logStart = LogLength;

            table.AppendLine("| Case | Expected | Seen | Result |");
            table.AppendLine("|---|---|---|---|");
            var changes = Observer.Watch(fake.Window, IntPtr.Zero, Cases);

            var events = fake.LogSince(pageOffset).Where(line => Regex.IsMatch(line, @" window (show|restore|focus|hide|minimize)$")).ToList();
            var still = changes.Count == 0 && events.Count == 0;
            Row("the window of the fake Discord all along", "never moved, shown or activated",
                still ? "the same every 5 ms, no window event" : string.Join("; ", changes.Concat(events).Take(6)), still);

            File.WriteAllLines(Path.Combine(outputs, "Tysha.log"), LogSince(logStart), new UTF8Encoding(false));
            table.AppendLine();
            table.AppendLine(violations.Count == 0 ? "**Everything as expected.**" : "**Not as expected:**");
            foreach (var violation in violations) table.AppendLine($"- {Cell(violation)}");
            return violations.Count == 0 ? 0 : 1;
        }

        private void Cases()
        {
            Case("Tysha starts and waits", "started, nothing pressed, no mark", () =>
            {
                var offset = LogLength;
                running = StartTysha(fakeMicrophone: true);
                var line = WaitFor(offset, @"Tysha \S+ started, watching ", 30);
                Thread.Sleep(3000);
                return (Short(line) + $"; {Presses()}", line != null && TyshaPresses == 0 && !File.Exists(mark));
            });

            Case("a dictation", "off at once, the mark is there", () =>
            {
                var before = Page().Presses;
                var offset = LogLength;
                var start = Listen(true);
                var line = WaitFor(offset, "^turn off: ", 10);
                var page = Page();
                return ($"{Short(line)}, {Since(start, line)}; page: {page}; mark {(File.Exists(mark) ? "there" : "missing")}",
                    line?.Contains("turn off: done") == true && page.Deafened && page.Presses == before + 1 && File.Exists(mark));
            });

            Case("the dictation goes on", "nothing pressed, the mark renewed", () =>
            {
                var before = Page().Presses;
                var date = File.GetLastWriteTimeUtc(mark);
                Thread.Sleep(2500);
                var renewed = File.GetLastWriteTimeUtc(mark) > date;
                var page = Page();
                return ($"page: {page}; mark renewed: {(renewed ? Yes : "no")}", page.Deafened && page.Presses == before && renewed);
            });

            Case("the dictation ends", "back after the pause of 1.5 s, the mark gone", () =>
            {
                var offset = LogLength;
                var end = Listen(false);
                var line = WaitFor(offset, "^turn on: ", 10);
                var waited = Milliseconds(end, line);
                var page = Page();
                var gone = Gone(mark);
                return ($"{Short(line)}, {Since(end, line)}; page: {page}; mark {(gone ? "gone" : "left")}",
                    line?.Contains("turn on: done") == true && waited >= 1400 && !page.Deafened && gone);
            });

            Case("two dictations 0.7 s apart", "one press at the start and one at the end", () =>
            {
                var before = Page().Presses;
                var offset = LogLength;
                Listen(true);
                var off = WaitFor(offset, "^turn off: ", 10);
                Listen(false);
                Thread.Sleep(700);
                Listen(true);
                Thread.Sleep(3000);
                var middle = Page().Presses - before;
                var turnedOnBetween = LogSince(offset).Any(each => Text(each).StartsWith("turn on: ", StringComparison.Ordinal));
                Listen(false);
                var on = WaitFor(offset, "^turn on: ", 10);
                var page = Page();
                return ($"presses during: {middle}, after: {page.Presses - before}; turned on between: {(turnedOnBetween ? Yes : "no")}; page: {page}",
                    off != null && on != null && middle == 1 && !turnedOnBetween && page.Presses - before == 2 && !page.Deafened);
            });

            Case("the owner has turned them off", "nothing pressed, they stay off", () =>
            {
                OwnerPress();
                var before = TyshaPresses;
                var offset = LogLength;
                Listen(true);
                var line = WaitFor(offset, "^turn off: ", 10);
                Thread.Sleep(2000);
                Listen(false);
                Thread.Sleep(3000);
                var page = Page();
                var ok = line?.Contains("nothing pressed, already so. The owner's choice") == true && page.Deafened && TyshaPresses == before
                    && !File.Exists(mark);
                OwnerPress();
                return ($"{Short(line)}; page: {page}; Tysha pressed {TyshaPresses - before}", ok);
            });

            Case("the owner turns them on in a dictation", "Tysha does not argue", () =>
            {
                var before = TyshaPresses;
                var offset = LogLength;
                Listen(true);
                WaitFor(offset, "^turn off: ", 10);
                OwnerPress();
                var look = WaitFor(offset, "^look: headphones on", 5);
                Thread.Sleep(2000);
                Listen(false);
                Thread.Sleep(3000);
                var page = Page();
                return ($"{Short(look)}; page: {page}; Tysha pressed {TyshaPresses - before}",
                    look?.Contains("The owner's choice") == true && !page.Deafened && TyshaPresses - before == 1 && !File.Exists(mark));
            });

            Case("a pause", "nothing pressed while paused, the pause on the disk", () =>
            {
                var before = TyshaPresses;
                var offset = LogLength;
                File.WriteAllText(pauseWanted, "");
                var paused = WaitFor(offset, "^paused by the owner", 5);
                var onDisk = File.Exists(pausedMark);
                Listen(true);
                Thread.Sleep(3000);
                Listen(false);
                Thread.Sleep(2000);
                File.Delete(pauseWanted);
                var resumed = WaitFor(offset, "^resumed by the owner", 5);
                Thread.Sleep(300);
                return ($"{Short(paused)}; on the disk: {(onDisk ? Yes : "no")}; {Short(resumed)}; Tysha pressed {TyshaPresses - before}; "
                    + $"pause on the disk after: {(File.Exists(pausedMark) ? Yes : "no")}",
                    paused != null && onDisk && resumed != null && TyshaPresses == before && !File.Exists(pausedMark));
            });

            Case("a pause in the middle of a dictation", "back at once; resumed, off again", () =>
            {
                var offset = LogLength;
                Listen(true);
                var off = WaitFor(offset, "^turn off: done", 10);
                var pauseOffset = LogLength;
                File.WriteAllText(pauseWanted, "");
                var back = WaitFor(pauseOffset, "^turn on: ", 5);
                var pagePaused = Page();
                var resumeOffset = LogLength;
                File.Delete(pauseWanted);
                var offAgain = WaitFor(resumeOffset, "^turn off: ", 5);
                var pageResumed = Page();
                var endOffset = LogLength;
                Listen(false);
                var end = WaitFor(endOffset, "^turn on: ", 10);
                return ($"paused: {Short(back)}, page {(pagePaused.Deafened ? "off" : "on")}; resumed: {Short(offAgain)}, page {(pageResumed.Deafened ? "off" : "on")}; "
                    + $"end: {Short(end)}",
                    off != null && back?.Contains("done") == true && !pagePaused.Deafened && offAgain?.Contains("done") == true
                    && pageResumed.Deafened && end?.Contains("done") == true && !Page().Deafened);
            });

            Case("a restart in a pause", "still paused, nothing pressed", () =>
            {
                var offset = LogLength;
                File.WriteAllText(pauseWanted, "");
                WaitFor(offset, "^paused by the owner", 5);
                var stopped = Close(running!);
                var before = TyshaPresses;
                var restartOffset = LogLength;
                running = StartTysha(fakeMicrophone: true);
                var still = WaitFor(restartOffset, "^still paused by the owner since an earlier run", 30);
                Listen(true);
                Thread.Sleep(3000);
                Listen(false);
                Thread.Sleep(2000);
                var pressed = TyshaPresses - before;
                File.Delete(pauseWanted);
                var resumed = WaitFor(restartOffset, "^resumed by the owner", 5);
                return ($"stop: {stopped}; {Short(still)}; Tysha pressed {pressed}; {Short(resumed)}",
                    stopped.StartsWith("exit 0", StringComparison.Ordinal) && still != null && pressed == 0 && resumed != null && !File.Exists(pausedMark));
            });

            Case("taskkill in the middle of a dictation", "back before the end, exit 0, no mark", () =>
            {
                var offset = LogLength;
                Listen(true);
                var off = WaitFor(offset, "^turn off: done", 10);
                var stopped = Close(running!);
                var lines = LogSince(offset).Select(Text).ToList();
                var page = Page();
                Listen(false);
                var ok = off != null && stopped.StartsWith("exit 0", StringComparison.Ordinal) && lines.Any(each => each.StartsWith("turn on: done", StringComparison.Ordinal))
                    && lines.LastOrDefault() == "Tysha stopped" && !page.Deafened && !File.Exists(mark);
                return ($"{stopped}; last lines: {string.Join(" / ", lines.Skip(Math.Max(0, lines.Count - 2)))}; page: {page}", ok);
            });

            Case("the end of the session in the middle of a dictation, WM_QUERYENDSESSION", "back before the end, exit 2, no mark",
                () => EndOfSession(WmQueryEndSession, IntPtr.Zero));

            Case("the end of the session told only by WM_ENDSESSION", "back before the end, exit 2, no mark",
                () => EndOfSession(WmEndSession, new IntPtr(1)));

            Case("a crash in the middle of a dictation", "they stay off, the mark stays", () =>
            {
                var offset = LogLength;
                running = StartTysha(fakeMicrophone: true);
                WaitFor(offset, @"Tysha \S+ started", 30);
                Listen(true);
                var off = WaitFor(offset, "^turn off: done", 10);
                Kill(running);
                Listen(false);
                Thread.Sleep(2000);
                var page = Page();
                return ($"{Short(off)}; killed with taskkill /F; page: {page}; mark {(File.Exists(mark) ? "there" : "missing")}",
                    off != null && page.Deafened && File.Exists(mark));
            });

            Case("the real Tysha.exe after the crash", "puts them back, removes the mark", () =>
            {
                var before = TyshaPresses;
                var offset = LogLength;
                running = StartTysha(fakeMicrophone: false);
                var seen = WaitFor(offset, "^the last run turned the headphones off", 30);
                var on = WaitFor(offset, "^turn on: ", 15);
                var page = Page();
                var gone = Gone(mark);
                return ($"{Short(seen)}; {Short(on)}; page: {page}; mark {(gone ? "gone" : "left")}",
                    seen?.EndsWith("will put them back", StringComparison.Ordinal) == true && on?.Contains("turn on: done") == true
                    && !page.Deafened && gone && TyshaPresses - before == 1);
            });

            Case("a second Tysha.exe", "ends at once with 0, the first goes on", () =>
            {
                var offset = LogLength;
                var second = StartTysha(fakeMicrophone: false);
                var ended = second.WaitForExit(15000);
                var line = WaitFor(offset, "^another Tysha is already running", 5);
                return ($"{(ended ? $"exit {second.ExitCode}" : "did not end")}; {Short(line)}; the first runs: {(running!.HasExited ? "no" : Yes)}",
                    ended && second.ExitCode == 0 && line != null && !running.HasExited);
            });

            Case("taskkill of the real Tysha.exe", "exit 0, nothing pressed", () =>
            {
                var before = TyshaPresses;
                var offset = LogLength;
                // From the top: taskkill asks only one of them, and Tysha must hear it whichever it is.
                var windows = string.Join(", ", WindowsOf(running!));
                var stopped = Close(running!);
                var last = LogSince(offset).Select(Text).LastOrDefault();
                return ($"its windows: {windows}; {stopped}; last line: {last}", stopped.StartsWith("exit 0", StringComparison.Ordinal) && last == "Tysha stopped" && TyshaPresses == before);
            });

            Case("taskkill while Tysha.exe still starts", "it can hear the request before it draws its icon; exit 0", () =>
            {
                var offset = LogLength;
                var starting = StartTysha(fakeMicrophone: false);
                var clock = Stopwatch.StartNew();
                List<string> windows;
                do windows = WindowsOf(starting);
                while (!windows.Contains(TrayClass) && !starting.HasExited && clock.Elapsed.TotalSeconds < 30);
                var after = clock.ElapsedMilliseconds;
                var hears = windows.Contains(StopWindowClass);
                var stopped = Close(starting);
                var last = LogSince(offset).Select(Text).LastOrDefault();
                return ($"the window of the icon after {after} ms, the one that hears requests is there: {(hears ? Yes : "no")}; {stopped}; last line: {last}",
                    windows.Contains(TrayClass) && hears && stopped.StartsWith("exit 0", StringComparison.Ordinal) && last == "Tysha stopped");
            });

            Case("a mark older than 10 minutes", "the owner's choice now: nothing pressed, the mark removed", () =>
            {
                OwnerPress();
                File.WriteAllText(mark, "left by the check\n");
                File.SetLastWriteTimeUtc(mark, DateTime.UtcNow.AddMinutes(-11));
                var before = TyshaPresses;
                var offset = LogLength;
                running = StartTysha(fakeMicrophone: false);
                var seen = WaitFor(offset, "^the last run turned the headphones off", 30);
                Thread.Sleep(3000);
                var page = Page();
                var ok = seen?.EndsWith("too long ago, leaving them as they are", StringComparison.Ordinal) == true && page.Deafened
                    && TyshaPresses == before && !File.Exists(mark);
                var stopped = Close(running);
                OwnerPress();
                return ($"{Short(seen)}; page: {page}; stop: {stopped}", ok && stopped.StartsWith("exit 0", StringComparison.Ordinal));
            });
        }

        /// <summary>A dictation, then a message of the end of the session to the hidden window of Tysha, as Windows sends it
        /// when the owner logs off. Posted: the check must not wait for the answer.</summary>
        private (string Seen, bool Ok) EndOfSession(uint message, IntPtr wParam)
        {
            var offset = LogLength;
            running = StartTysha(fakeMicrophone: true);
            WaitFor(offset, @"Tysha \S+ started", 30);
            Listen(true);
            var off = WaitFor(offset, "^turn off: done", 10);
            var window = StopWindow(running);
            if (window == IntPtr.Zero) return ("the hidden window of Tysha was not found", false);
            var clock = Stopwatch.StartNew();
            Native.PostMessageW(window, message, wParam, EndSessionLogoff);
            var ended = running.WaitForExit(15000);
            var lines = LogSince(offset).Select(Text).ToList();
            var page = Page();
            Listen(false);
            // 2 and not 0: the watchdog starts Tysha again if the end of the session is cancelled (DM-APP-006).
            var ok = off != null && ended && running.ExitCode == 2 && lines.Any(each => each.StartsWith("turn on: done", StringComparison.Ordinal))
                && lines.LastOrDefault() == "Tysha stopped" && !page.Deafened && !File.Exists(mark);
            return ($"window 0x{window.ToInt64():X}; ended in {clock.ElapsedMilliseconds} ms, exit {running.ExitCode}; page: {page}", ok);
        }

        /// <summary>The mark goes right after the line of the log that says the headphones are back.</summary>
        private static bool Gone(string file)
        {
            var clock = Stopwatch.StartNew();
            while (File.Exists(file) && clock.ElapsedMilliseconds < 2000) Thread.Sleep(20);
            return !File.Exists(file);
        }

        public void Fail(string why)
        {
            violations.Add(why);
            Write(why);
        }

        public void Save()
        {
            File.WriteAllText(Path.Combine(outputs, "whole-run.md"), table.ToString());
            File.WriteAllText(Path.Combine(outputs, "whole-run.log"), log.ToString());
            Console.WriteLine();
            Console.WriteLine(table.ToString());
        }

        public void Dispose()
        {
            foreach (var each in started)
            {
                try
                {
                    if (!each.HasExited) each.Kill();
                }
                catch (Exception failure)
                {
                    Write($"cleaning up failed: {failure.Message}");
                }
            }
            try
            {
                fake.Kill();
            }
            catch (Exception failure)
            {
                Write($"cleaning up failed: {failure.Message}");
            }
        }

        // The cases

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
            }
            Row(name, expected, seen, ok);
        }

        private void Row(string name, string expected, string seen, bool ok)
        {
            Write($"{name}: {seen} => {(ok ? Yes : "NO")}");
            table.AppendLine($"| {Cell(name)} | {Cell(expected)} | {Cell(seen)} | {(ok ? Yes : "**no**")} |");
            if (!ok) violations.Add($"{name}: expected {expected}, seen {seen}");
        }

        // Tysha

        private TyshaProcess StartTysha(bool fakeMicrophone)
        {
            // "--run", which the watchdog starts since DM-APP-006. The fake microphone gets its folder in the environment.
            var process = fakeMicrophone ? TyshaProcess.Start(withFakeMicrophone, "--run", control) : TyshaProcess.Start(tysha, "--run");
            started.Add(process);
            Write($"started {(fakeMicrophone ? "TyshaWithFakeMicrophone.exe" : "Tysha.exe")}, pid {process.Id}");
            return process;
        }

        /// <summary>taskkill without /F: Windows asks the windows of the program to close.</summary>
        private string Close(TyshaProcess process)
        {
            var said = Taskkill($"/PID {process.Id}");
            var ended = process.WaitForExit(15000);
            var result = ended ? $"exit {process.ExitCode} ({said})" : $"did not end within 15 s ({said})";
            Write($"taskkill /PID {process.Id}: {result}");
            if (!ended) process.Kill();
            return result;
        }

        private void Kill(TyshaProcess process)
        {
            Write($"taskkill /F /PID {process.Id}: {Taskkill($"/F /PID {process.Id}")}");
            process.WaitForExit(15000);
        }

        private static string Taskkill(string arguments)
        {
            using (var kill = Process.Start(new ProcessStartInfo("taskkill.exe", arguments)
                   {
                       UseShellExecute = false,
                       CreateNoWindow = true,
                       RedirectStandardOutput = true,
                       RedirectStandardError = true,
                   })!)
            {
                var text = kill.StandardOutput.ReadToEnd() + kill.StandardError.ReadToEnd();
                kill.WaitForExit(15000);
                return text.Trim().Replace("\r", " ").Replace("\n", " ");
            }
        }

        /// <summary>The classes of its top-level windows, the hidden ones too.</summary>
        private static List<string> WindowsOf(TyshaProcess process)
        {
            var classes = new List<string>();
            Native.EnumWindows((each, _) =>
            {
                Native.GetWindowThreadProcessId(each, out var owner);
                if (owner == (uint)process.Id) classes.Add(Native.ClassOf(each));
                return true;
            }, IntPtr.Zero);
            return classes;
        }

        private static IntPtr StopWindow(TyshaProcess process)
        {
            for (var attempt = 0; attempt < 50; attempt++)
            {
                var found = IntPtr.Zero;
                Native.EnumWindows((each, _) =>
                {
                    Native.GetWindowThreadProcessId(each, out var owner);
                    if (owner != (uint)process.Id || Native.ClassOf(each) != StopWindowClass) return true;
                    found = each;
                    return false;
                }, IntPtr.Zero);
                if (found != IntPtr.Zero) return found;
                Thread.Sleep(100);
            }
            return IntPtr.Zero;
        }

        // The microphone and the owner

        private DateTime Listen(bool isListening)
        {
            if (isListening) File.WriteAllText(listening, "");
            else File.Delete(listening);
            var now = DateTime.Now;
            Write(isListening ? "Claude starts listening" : "Claude stops listening");
            return now;
        }

        private void OwnerPress()
        {
            fake.Command("press");
            ownerPresses++;
            Thread.Sleep(200);
            Write($"the owner pressed the headphones: {fake.Page()}");
        }

        private PageState Page() => fake.Page();

        private int TyshaPresses => Page().Presses - ownerPresses;

        private string Presses() => $"Tysha pressed {TyshaPresses}";

        // The log of Tysha

        private long LogLength => File.Exists(logPath) ? new FileInfo(logPath).Length : 0;

        private List<string> LogSince(long offset)
        {
            if (!File.Exists(logPath)) return new List<string>();
            using (var file = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                file.Seek(Math.Min(offset, file.Length), SeekOrigin.Begin);
                using (var text = new StreamReader(file, Encoding.UTF8))
                    return text.ReadToEnd().Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(line => line.TrimEnd('\r')).ToList();
            }
        }

        /// <summary>The first line from the offset on whose text, without the time, matches.</summary>
        private string? WaitFor(long offset, string pattern, double seconds)
        {
            var clock = Stopwatch.StartNew();
            while (true)
            {
                var line = LogSince(offset).FirstOrDefault(each => Regex.IsMatch(Text(each), pattern));
                if (line != null || clock.Elapsed.TotalSeconds > seconds) return line;
                Thread.Sleep(20);
            }
        }

        private static string Text(string line) => line.Length > 24 ? line.Substring(24) : line;

        private static string Short(string? line) => line == null ? "(no such line)" : Text(line);

        private static DateTime? TimeOf(string? line) =>
            line != null && line.Length >= 23
            && DateTime.TryParseExact(line.Substring(0, 23), "yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
                ? time
                : (DateTime?)null;

        private static long? Milliseconds(DateTime from, string? line) =>
            TimeOf(line) is DateTime time ? (long)(time - from).TotalMilliseconds : (long?)null;

        private static string Since(DateTime from, string? line) =>
            Milliseconds(from, line) is long milliseconds ? $"{milliseconds} ms after" : "no time";

        private void Write(string line)
        {
            var text = $"{DateTime.Now:HH:mm:ss.fff} {line}";
            log.AppendLine(text);
            Console.WriteLine(text);
        }

        private static string Cell(string text) => text.Replace("|", "/").Replace("\r", " ").Replace("\n", " ");
    }

    /// <summary>A Tysha that runs in the background. Its output is read all along: a full pipe would stop it.</summary>
    internal sealed class TyshaProcess
    {
        private readonly Process process;

        private TyshaProcess(Process process)
        {
            this.process = process;
        }

        /// <param name="control">The folder of the fake microphone, for TyshaWithFakeMicrophone.exe.</param>
        public static TyshaProcess Start(string program, string arguments, string? control = null)
        {
            var start = new ProcessStartInfo(program, arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            if (control != null) start.EnvironmentVariables["TYSHA_CHECK_CONTROL"] = control;
            var process = Process.Start(start)!;
            process.OutputDataReceived += (_, _) => { };
            process.ErrorDataReceived += (_, _) => { };
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            return new TyshaProcess(process);
        }

        public int Id => process.Id;
        public bool HasExited => process.HasExited;
        public int? ExitCode => process.HasExited ? process.ExitCode : (int?)null;

        public bool WaitForExit(int milliseconds) => process.WaitForExit(milliseconds);

        public void Kill()
        {
            process.Kill();
            process.WaitForExit(15000);
        }
    }
}
