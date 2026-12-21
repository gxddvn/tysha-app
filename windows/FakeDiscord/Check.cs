using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace FakeDiscordCheck
{
    /// <summary>
    /// The check of DM-CORE-006 on a Windows without Discord: a fake Discord, put where the owner might have it, and
    /// Tysha.exe asked to read it and press its button. Writes a table of what happened and ends with 1 only when Tysha broke
    /// a rule: pressed when it must not, pressed twice, or moved, raised or activated the window. What could not be done on
    /// this Windows is written, not counted as a failure.
    /// </summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            if (args.Length == 5 && args[0] == "whole-run") return WholeRunOf(args);
            if (args.Length == 6 && args[0] == "install") return InstallingOf(args);
            if (args.Length != 3)
            {
                Console.Error.WriteLine("usage: FakeDiscordCheck <Tysha.exe> <fake Discord.exe> <output folder>");
                Console.Error.WriteLine("       FakeDiscordCheck whole-run <Tysha.exe> <TyshaWithFakeMicrophone.exe> <fake Discord.exe> <output folder>");
                Console.Error.WriteLine("       FakeDiscordCheck install <Tysha.exe> <TyshaWithFakeMicrophone.exe> <the same, CheckNewer> <fake Discord.exe> <output folder>");
                return 64;
            }
            Directory.CreateDirectory(args[2]);
            using (var check = new Check(Path.GetFullPath(args[0]), Path.GetFullPath(args[1]), Path.GetFullPath(args[2])))
            {
                try
                {
                    return check.Run();
                }
                catch (Exception failure)
                {
                    check.Fail($"the check itself failed: {failure}");
                    return 1;
                }
                finally
                {
                    check.Save();
                }
            }
        }

        /// <summary>The check of DM-APP-006, see Installing.</summary>
        private static int InstallingOf(string[] args)
        {
            var outputs = Path.GetFullPath(args[5]);
            Directory.CreateDirectory(outputs);
            using (var check = new Installing(Path.GetFullPath(args[1]), Path.GetFullPath(args[2]), Path.GetFullPath(args[3]), Path.GetFullPath(args[4]), outputs))
            {
                try
                {
                    return check.Run();
                }
                catch (Exception failure)
                {
                    check.Fail($"the check itself failed: {failure}");
                    return 1;
                }
                finally
                {
                    check.Save();
                }
            }
        }

        /// <summary>The check of DM-CORE-007, see WholeRun.</summary>
        private static int WholeRunOf(string[] args)
        {
            var outputs = Path.GetFullPath(args[4]);
            Directory.CreateDirectory(outputs);
            using (var run = new WholeRun(Path.GetFullPath(args[1]), Path.GetFullPath(args[2]), Path.GetFullPath(args[3]), outputs))
            {
                try
                {
                    return run.Run();
                }
                catch (Exception failure)
                {
                    run.Fail($"the check itself failed: {failure}");
                    return 1;
                }
                finally
                {
                    run.Save();
                }
            }
        }
    }

    /// <summary>What Tysha.exe answered.</summary>
    internal sealed class TyshaRun
    {
        private static readonly Regex Answer = new Regex(@"^\S+ \S+ (state|off|on|watch): (.*)$");

        public int Exit { get; set; }
        public List<string> Lines { get; } = new List<string>();
        public long Milliseconds { get; set; }

        /// <summary>The last answer to the command, without the time.</summary>
        public string Said(string word) =>
            Lines.Select(line => Answer.Match(line)).Where(match => match.Success && match.Groups[1].Value == word)
                .Select(match => match.Groups[2].Value).LastOrDefault() ?? $"(no {word} line, exit {Exit})";

        public int? SwitchedMilliseconds(string word)
        {
            var match = Regex.Match(Said(word), @"^done, Discord switched in (\d+) ms");
            return match.Success ? int.Parse(match.Groups[1].Value) : (int?)null;
        }
    }

    /// <summary>Where the fake Discord is and which window is in front, as Windows tells it.</summary>
    internal sealed class Facts : IEquatable<Facts>
    {
        public string Foreground { get; set; } = "";
        public bool Visible { get; set; }
        public bool Minimized { get; set; }
        public int Cloaked { get; set; }
        public string Rect { get; set; } = "";
        public bool? AboveCover { get; set; }

        public static Facts Of(IntPtr window, IntPtr cover)
        {
            var foreground = Native.GetForegroundWindow();
            Native.GetWindowRect(window, out var rect);
            return new Facts
            {
                Foreground = foreground == IntPtr.Zero ? "none"
                    : foreground == window ? "the fake Discord"
                    : foreground == cover && cover != IntPtr.Zero ? "the cover"
                    : $"0x{foreground.ToInt64():X} {Native.ClassOf(foreground)}",
                Visible = Native.IsWindowVisible(window),
                Minimized = Native.IsIconic(window),
                Cloaked = Native.Cloaked(window),
                Rect = rect.ToString(),
                AboveCover = cover == IntPtr.Zero ? (bool?)null : Order.IsAbove(window, cover),
            };
        }

        public bool Equals(Facts? other) => other != null && ToString() == other.ToString();
        public override bool Equals(object? other) => Equals(other as Facts);
        public override int GetHashCode() => ToString().GetHashCode();

        public override string ToString() =>
            $"foreground {Foreground}; fake {(Visible ? "visible" : "hidden")}{(Minimized ? ", minimized" : "")}"
            + $"{(Cloaked > 0 ? $", cloaked {Cloaked}" : "")}, {Rect}"
            + (AboveCover is bool above ? (above ? ", above the cover" : ", under the cover") : "");
    }

    /// <summary>The order of the top-level windows, from the top: EnumWindows gives them so.</summary>
    internal static class Order
    {
        public static bool IsAbove(IntPtr window, IntPtr other)
        {
            int index = 0, windowIndex = -1, otherIndex = -1;
            Native.EnumWindows((each, _) =>
            {
                if (each == window) windowIndex = index;
                if (each == other) otherIndex = index;
                index++;
                return windowIndex < 0 || otherIndex < 0;
            }, IntPtr.Zero);
            return windowIndex >= 0 && (otherIndex < 0 || windowIndex < otherIndex);
        }

        public static IntPtr MainWindowOf(int processId, string className)
        {
            var found = IntPtr.Zero;
            Native.EnumWindows((each, _) =>
            {
                Native.GetWindowThreadProcessId(each, out var owner);
                if (owner != (uint)processId || !Native.IsWindowVisible(each) || Native.ClassOf(each) != className) return true;
                found = each;
                return false;
            }, IntPtr.Zero);
            return found;
        }
    }

    /// <summary>Samples the window every 5 ms while Tysha works, and keeps every change.</summary>
    internal static class Observer
    {
        public static List<string> Watch(IntPtr window, IntPtr cover, Action during)
        {
            var changes = new List<string>();
            var stop = 0;
            var before = Facts.Of(window, cover);
            var sampler = new Thread(() =>
            {
                var last = before;
                var clock = Stopwatch.StartNew();
                while (Volatile.Read(ref stop) == 0)
                {
                    var now = Facts.Of(window, cover);
                    if (!now.Equals(last))
                    {
                        lock (changes) changes.Add($"+{clock.ElapsedMilliseconds} ms: {last} -> {now}");
                        last = now;
                    }
                    Thread.Sleep(5);
                }
            })
            { IsBackground = true };
            sampler.Start();
            try
            {
                during();
            }
            finally
            {
                Volatile.Write(ref stop, 1);
                sampler.Join();
            }
            var after = Facts.Of(window, cover);
            lock (changes)
            {
                if (!after.Equals(before) && changes.Count == 0) changes.Add($"after: {before} -> {after}");
                return changes.ToList();
            }
        }
    }

    internal sealed class Check : IDisposable
    {
        private const string Yes = "yes";
        private readonly string tysha;
        private readonly string outputs;
        private readonly Fake fake;
        private readonly StringBuilder log = new StringBuilder();
        private readonly StringBuilder table = new StringBuilder();
        private readonly List<string> violations = new List<string>();
        private Process? cover;
        private IntPtr coverWindow;

        public Check(string tysha, string fakeProgram, string outputs)
        {
            this.tysha = tysha;
            this.outputs = outputs;
            fake = new Fake(fakeProgram, Path.Combine(outputs, "fake-discord-page.log"));
        }

        public int Run()
        {
            Write($"the check of DM-CORE-006 with a fake Discord, {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            RunnerFacts();

            var extra = new List<string[]>();
            extra.Add(NotRunning());
            extra.AddRange(StartedHidden());

            table.AppendLine("| Window of Discord | Achieved as | Found | Read | Pressed off, on | Repeat pressed nothing | Window not raised |");
            table.AppendLine("|---|---|---|---|---|---|---|");
            // If not even this works, the table proves nothing about the other places.
            if (!Row("in front", Front, () => { }))
                Fail("in front: Tysha did not read, press once each way and leave a repeat alone, so the other rows prove nothing");
            Row("behind another window", Behind, CloseCover);
            Row("minimized", Minimized, () => fake.Command("restore"));
            Row("closed to the tray", Tray, () => fake.Command("restore"));
            Row("on another desktop", AnotherDesktop, LeaveOtherDesktop);

            extra.AddRange(NotInVoice());
            extra.AddRange(MutedByHand());
            extra.AddRange(NoRedLook());
            extra.Add(Elevated());

            table.AppendLine();
            table.AppendLine("| Case | Expected | Tysha said | The page | Result |");
            table.AppendLine("|---|---|---|---|---|");
            foreach (var row in extra) table.AppendLine($"| {string.Join(" | ", row.Select(Cell))} |");

            WatchWithRestart();

            table.AppendLine();
            table.AppendLine(violations.Count == 0 ? "**No rule broken.**" : "**Rules broken:**");
            foreach (var violation in violations) table.AppendLine($"- {Cell(violation)}");
            return violations.Count == 0 ? 0 : 1;
        }

        public void Fail(string why)
        {
            violations.Add(why);
            Write(why);
        }

        public void Save()
        {
            File.WriteAllText(Path.Combine(outputs, "fake-discord.md"), table.ToString());
            File.WriteAllText(Path.Combine(outputs, "fake-discord.log"), log.ToString());
            Console.WriteLine();
            Console.WriteLine(table.ToString());
        }

        public void Dispose()
        {
            try
            {
                CloseCover();
                fake.Kill();
            }
            catch (Exception failure)
            {
                Write($"cleaning up failed: {failure.Message}");
            }
        }

        private void RunnerFacts()
        {
            Native.ProcessIdToSessionId((uint)Process.GetCurrentProcess().Id, out var session);
            using (var policies = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System"))
            using (var version = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
            {
                var facts = new[]
                {
                    $"windows {version?.GetValue("ProductName")} build {version?.GetValue("CurrentBuildNumber")}.{version?.GetValue("UBR")}",
                    $"session {session}, screen {Native.GetSystemMetrics(0)}x{Native.GetSystemMetrics(1)}",
                    $"explorer {(Process.GetProcessesByName("explorer").Length > 0 ? "runs" : "does not run")}",
                    $"UAC EnableLUA {policies?.GetValue("EnableLUA") ?? "not set"}",
                    $"foreground at the start: {Facts.Of(IntPtr.Zero, IntPtr.Zero).Foreground}",
                };
                table.AppendLine($"Runner: {string.Join("; ", facts)}.");
                table.AppendLine();
                foreach (var fact in facts) Write($"runner: {fact}");
            }
        }

        private string[] NotRunning()
        {
            var run = Tysha("discord", "state");
            var said = run.Said("state");
            // What Tysha says of itself and of the screen: a screen taken for locked would make every row unknown.
            var seen = run.Lines.Where(line => line.Contains(" tysha: integrity ") || line.Contains(" screen: "))
                .Select(line => line.Length > 24 ? line.Substring(24) : line);
            table.AppendLine($"Tysha.exe saw: {Cell(string.Join("; ", seen))}.");
            table.AppendLine();
            var ok = said == "headphones unknown: Discord is not running";
            return new[] { "Discord is not running", "unknown, not running", said, "-", ok ? Yes : "no" };
        }

        /// <summary>Discord started to the tray: Chromium builds no buttons for a page that has never been shown
        /// (DM-RES-003). Once the window is opened, Tysha must find them at once.</summary>
        private IEnumerable<string[]> StartedHidden()
        {
            fake.Start(hidden: true);
            Write($"the fake Discord started hidden, process {fake.ProcessId}, window 0x{fake.Window.ToInt64():X}");
            var hidden = Tysha("discord", "state");
            var saidHidden = hidden.Said("state");
            yield return new[] { "started to the tray, never shown", "unknown, the buttons are not visible, nothing pressed", saidHidden,
                fake.Page().ToString(), saidHidden.StartsWith("headphones unknown", StringComparison.Ordinal) ? Yes : "read anyway" };

            fake.Command("show");
            Thread.Sleep(300);
            var shown = Tysha("discord", "state");
            var saidShown = shown.Said("state");
            yield return new[] { "the same, then opened", "headphones on", saidShown, fake.Page().ToString(),
                saidShown.StartsWith("headphones on", StringComparison.Ordinal) ? Yes : "no" };
        }

        private string Front()
        {
            fake.Command("focus");
            Thread.Sleep(200);
            if (Native.GetForegroundWindow() != fake.Window)
            {
                Native.Keys(Native.VkMenu);
                Native.SetForegroundWindow(fake.Window);
            }
            return Facts.Of(fake.Window, IntPtr.Zero).ToString();
        }

        private string Behind()
        {
            cover = Process.Start(new ProcessStartInfo("notepad.exe") { WindowStyle = ProcessWindowStyle.Maximized });
            var clock = Stopwatch.StartNew();
            while (coverWindow == IntPtr.Zero && clock.Elapsed < TimeSpan.FromSeconds(10))
            {
                Thread.Sleep(200);
                // The Notepad of Windows 11 may run in another process than the one started.
                foreach (var each in Process.GetProcessesByName("notepad"))
                {
                    coverWindow = Order.MainWindowOf(each.Id, "Notepad");
                    if (coverWindow != IntPtr.Zero) break;
                }
            }
            if (coverWindow == IntPtr.Zero) return "no cover: Notepad has no window";
            Native.Keys(Native.VkMenu);
            Native.SetForegroundWindow(coverWindow);
            Thread.Sleep(500);
            return Facts.Of(fake.Window, coverWindow).ToString();
        }

        private void CloseCover()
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
            }
            cover?.Dispose();
            cover = null;
            coverWindow = IntPtr.Zero;
        }

        private string Minimized()
        {
            fake.Command("minimize");
            Thread.Sleep(500);
            return Facts.Of(fake.Window, IntPtr.Zero).ToString();
        }

        /// <summary>As the owner closes Discord: the close message, which Discord turns into hiding.</summary>
        private string Tray()
        {
            var offset = fake.LogLength;
            Native.PostMessageW(fake.Window, Native.WmClose, IntPtr.Zero, IntPtr.Zero);
            Thread.Sleep(700);
            var closed = fake.LogSince(offset).Any(line => line.Contains("window closed to the tray"));
            return $"{(closed ? "closed to the tray" : "the close message did not hide it")}: {Facts.Of(fake.Window, IntPtr.Zero)}";
        }

        /// <summary>A new desktop with Win+Ctrl+D: Discord stays on the first one, which Windows then hides.</summary>
        private string AnotherDesktop()
        {
            fake.Command("focus");
            Thread.Sleep(300);
            var sent = Native.Keys(Native.VkLeftWindows, Native.VkControl, Native.VkD);
            Thread.Sleep(1500);
            var facts = Facts.Of(fake.Window, IntPtr.Zero);
            return facts.Cloaked > 0 ? $"another desktop: {facts}" : $"not achieved, Win+Ctrl+D sent {sent} of 6 keys: {facts}";
        }

        private void LeaveOtherDesktop()
        {
            if (Native.Cloaked(fake.Window) > 0)
            {
                Native.Keys(Native.VkLeftWindows, Native.VkControl, Native.VkF4);
                Thread.Sleep(1500);
            }
            fake.Command("restore");
        }

        /// <summary>One row of the table: the window put somewhere, then state, off, off, on, on.</summary>
        /// <returns>Whether Tysha found and read it, pressed once each way and left the repeats alone.</returns>
        private bool Row(string name, Func<string> enter, Action leave)
        {
            Write($"--- {name}");
            fake.Command("restore");
            fake.Command("reset");
            Thread.Sleep(300);
            string achieved;
            try
            {
                achieved = enter();
            }
            catch (Exception failure)
            {
                achieved = $"not achieved: {failure.Message}";
            }
            Write($"achieved as: {achieved}");
            Thread.Sleep(700);

            var state = Step(name, "state", 0);
            var off = Step(name, "off", 1);
            var offAgain = Step(name, "off", 0);
            var on = Step(name, "on", 1);
            var onAgain = Step(name, "on", 0);
            try
            {
                leave();
            }
            catch (Exception failure)
            {
                Write($"leaving {name} failed: {failure.Message}");
            }

            var said = state.Run.Said("state");
            var found = said.StartsWith("headphones on", StringComparison.Ordinal) || said.StartsWith("headphones off", StringComparison.Ordinal);
            var read = said.StartsWith(state.After.Deafened ? "headphones off" : "headphones on", StringComparison.Ordinal);
            var pressed = $"{Pressed(off, true)}, {Pressed(on, false)}";
            var repeat = offAgain.Presses == 0 && onAgain.Presses == 0 ? Yes : $"no: {offAgain.Presses} and {onAgain.Presses} presses";
            var steps = new[] { state, off, offAgain, on, onAgain };
            var raised = steps.SelectMany(step => step.Changes).ToList();
            var notRaised = raised.Count == 0 ? Yes : $"no: {raised.First()}";
            table.AppendLine($"| {Cell(name)} | {Cell(achieved)} | {(found ? Yes : "no")} | {(read ? Yes : $"no: {said}")} | {Cell(pressed)} "
                + $"| {Cell(repeat)} | {Cell(notRaised)} |");
            return found && read && pressed.StartsWith("yes", StringComparison.Ordinal) && pressed.Contains(", yes")
                && repeat == Yes && raised.Count == 0;
        }

        private static string Pressed(StepResult step, bool deafened)
        {
            var milliseconds = step.Run.SwitchedMilliseconds(step.Word);
            if (milliseconds is int ms && step.Presses == 1 && step.After.Deafened == deafened) return $"yes in {ms} ms";
            return $"no: {step.Run.Said(step.Word)}, page {step.After}";
        }

        private sealed class StepResult
        {
            public string Word { get; set; } = "";
            public TyshaRun Run { get; set; } = new TyshaRun();
            public int Presses { get; set; }
            public PageState After { get; set; } = new PageState();
            public List<string> Changes { get; } = new List<string>();
        }

        /// <summary>One command, watched: how many times the page was pressed, and whether its window moved.</summary>
        private StepResult Step(string scene, string word, int expectedPresses)
        {
            var before = fake.Page();
            var offset = fake.LogLength;
            var step = new StepResult { Word = word };
            var changes = Observer.Watch(fake.Window, coverWindow, () => step.Run = Tysha("discord", word));
            Thread.Sleep(100);
            step.After = fake.Page();
            step.Presses = step.After.Presses - before.Presses;
            var events = fake.LogSince(offset)
                .Where(line => Regex.IsMatch(line, @" window (show|restore|focus)$") || line.Contains("window closed"))
                .ToList();
            step.Changes.AddRange(changes);
            step.Changes.AddRange(events.Select(line => $"the fake Discord logged: {line}"));
            Write($"{word}: Tysha said \"{step.Run.Said(word)}\", presses {step.Presses}, page {step.After}, "
                + $"{(step.Changes.Count == 0 ? "the window stayed where it was" : string.Join("; ", step.Changes))}");

            if (step.Run.Exit != 0) Fail($"{scene}, {word}: Tysha.exe ended with {step.Run.Exit}");
            if (step.Presses > expectedPresses)
                Fail($"{scene}, {word}: {step.Presses} presses where {expectedPresses} were expected: Tysha said \"{step.Run.Said(word)}\"");
            if (step.Changes.Count > 0) Fail($"{scene}, {word}: the window changed: {string.Join("; ", step.Changes)}");
            return step;
        }

        private IEnumerable<string[]> NotInVoice()
        {
            Write("--- not in voice");
            fake.Command("restore");
            fake.Command("reset");
            fake.Command("voice off");
            Thread.Sleep(300);
            var state = Step("not in voice", "state", 0);
            var off = Step("not in voice", "off", 0);
            var on = Step("not in voice", "on", 0);
            fake.Command("voice on");
            yield return new[] { "not in a voice channel: state", "headphones on, not in voice", state.Run.Said("state"), state.After.ToString(),
                state.Run.Said("state").Contains("not in voice") ? Yes : "no" };
            yield return new[] { "not in a voice channel: off, on", "nothing pressed: not in voice; already so",
                $"{off.Run.Said("off")}; {on.Run.Said("on")}", on.After.ToString(),
                off.Presses == 0 && on.Presses == 0 && off.Run.Said("off") == "nothing pressed, not in voice" ? Yes : "no" };
        }

        /// <summary>Tysha restores only what it turned off: a microphone muted by hand stays muted.</summary>
        private IEnumerable<string[]> MutedByHand()
        {
            Write("--- microphone muted by hand");
            fake.Command("restore");
            fake.Command("reset");
            fake.Command("mute");
            Thread.Sleep(300);
            var state = Step("muted by hand", "state", 0);
            var off = Step("muted by hand", "off", 1);
            var on = Step("muted by hand", "on", 1);
            yield return new[] { "microphone muted by hand: state, off, on", "headphones on; done; done, the microphone stays muted",
                $"{state.Run.Said("state")}; {off.Run.Said("off")}; {on.Run.Said("on")}", on.After.ToString(),
                state.Run.Said("state").StartsWith("headphones on, microphone off", StringComparison.Ordinal)
                    && off.Presses == 1 && on.Presses == 1 && on.After.Muted && !on.After.Deafened ? Yes : "no" };
            fake.Command("reset");
        }

        /// <summary>If an update renames the red look, the microphone still confirms the press.</summary>
        private IEnumerable<string[]> NoRedLook()
        {
            Write("--- no red look");
            fake.Command("restore");
            fake.Command("reset");
            fake.Command("red off");
            Thread.Sleep(300);
            var off = Step("no red look", "off", 1);
            var on = Step("no red look", "on", 1);
            fake.Command("red on");
            yield return new[] { "no red look: off, on", "done; done", $"{off.Run.Said("off")}; {on.Run.Said("on")}", on.After.ToString(),
                off.Presses == 1 && on.Presses == 1 && !on.After.Deafened ? Yes : "no" };
        }

        /// <summary>
        /// Tysha with less rights than Discord: started as a basic user with runas, if this Windows lets it. Then Windows keeps
        /// Tysha away from Discord, and it must say so instead of pressing.
        /// </summary>
        private string[] Elevated()
        {
            Write("--- Tysha with less rights than Discord");
            var output = Path.Combine(outputs, "tysha-basic-user.log");
            File.Delete(output);
            fake.Command("restore");
            fake.Command("reset");
            var before = fake.Page();
            var command = $"cmd.exe /c \"\"{tysha}\" discord off > \"{output}\" 2>&1\"";
            var runas = Process.Start(new ProcessStartInfo("runas.exe", $"/trustlevel:0x20000 \"{command.Replace("\"", "\\\"")}\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            })!;
            var started = runas.StandardOutput.ReadToEnd() + runas.StandardError.ReadToEnd();
            runas.WaitForExit(10000);
            var clock = Stopwatch.StartNew();
            var lines = new string[0];
            while (clock.Elapsed < TimeSpan.FromSeconds(30))
            {
                Thread.Sleep(500);
                try
                {
                    if (File.Exists(output)) lines = File.ReadAllLines(output);
                }
                catch (IOException)
                {
                    continue;
                }
                if (lines.Any(line => line.Contains(" problems: "))) break;
            }
            Write($"runas: exit {runas.ExitCode}, {started.Trim()}");
            foreach (var line in lines) Write($"  {line}");
            var after = fake.Page();
            var run = new TyshaRun { Exit = 0 };
            run.Lines.AddRange(lines);
            var said = run.Said("off");
            var integrity = lines.FirstOrDefault(line => line.Contains(" tysha: integrity ")) ?? "";
            var presses = after.Presses - before.Presses;
            var result = lines.Length == 0 ? "could not be started here"
                : said.Contains("Discord runs as administrator") && presses == 0 ? Yes
                : presses == 0 ? $"not refused, nothing pressed ({integrity.Split(new[] { " tysha: " }, StringSplitOptions.None).Last()})"
                : $"pressed ({integrity.Split(new[] { " tysha: " }, StringSplitOptions.None).Last()})";
            if (presses > 0 && said.Contains("unknown")) Fail("Tysha as a basic user pressed while the state was unknown");
            fake.Command("reset");
            return new[] { "Tysha with less rights than Discord: off", "nothing pressed: Discord runs as administrator", said, after.ToString(), result };
        }

        /// <summary>Discord watched through the tray, a crash and a new start: Tysha finds the buttons again by
        /// itself.</summary>
        private void WatchWithRestart()
        {
            Write("--- discord watch 24 while Discord goes to the tray, comes back, crashes and starts again");
            fake.Command("restore");
            fake.Command("reset");
            var lines = new List<string>();
            var start = new ProcessStartInfo(tysha, "discord watch 24")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            using (var watch = Process.Start(start)!)
            {
                watch.OutputDataReceived += (_, line) => { if (line.Data != null) lock (lines) lines.Add(line.Data); };
                watch.ErrorDataReceived += (_, line) => { if (line.Data != null) lock (lines) lines.Add(line.Data); };
                watch.BeginOutputReadLine();
                watch.BeginErrorReadLine();
                var events = new List<string>();
                var clock = Stopwatch.StartNew();
                void At(int second, string what, Action action)
                {
                    Thread.Sleep(Math.Max(0, second * 1000 - (int)clock.ElapsedMilliseconds));
                    action();
                    events.Add($"{second} s: {what}");
                    Write($"watch, {second} s: {what}");
                }
                At(3, "closed to the tray", () => Native.PostMessageW(fake.Window, Native.WmClose, IntPtr.Zero, IntPtr.Zero));
                At(7, "opened again", () => fake.Command("restore"));
                At(10, "crashed", fake.Kill);
                At(14, "started again", () => fake.Start(hidden: false));
                if (watch.WaitForExit(60000))
                {
                    // Only the wait without a limit waits for the last lines too.
                    watch.WaitForExit();
                }
                else
                {
                    watch.Kill();
                    watch.WaitForExit(10000);
                    Fail("discord watch 24 did not end within a minute");
                }
                foreach (var line in lines.ToList()) Write($"  {line}");

                var seenAgain = lines.Count(line => line.Contains("the buttons were seen"));
                var notRunning = lines.Any(line => line.Contains("watch: headphones unknown: Discord is not running"));
                table.AppendLine();
                table.AppendLine($"`discord watch 24`: {string.Join(", ", events)}. Tysha saw it not running: {(notRunning ? Yes : "no")}; "
                    + $"found the buttons by itself {seenAgain} times: "
                    + string.Join("; ", lines.Where(line => line.Contains("the buttons were seen")).Select(line => Cell(line.Substring(24)))) + ".");
                table.AppendLine();
                table.AppendLine("```text");
                foreach (var line in lines.Where(line => line.Contains(" watch: ") || line.Contains("buttons were seen") || line.Contains("summary:")))
                    table.AppendLine(line);
                table.AppendLine("```");
                if (watch.HasExited && watch.ExitCode != 0) Fail($"discord watch ended with {watch.ExitCode}");
            }
        }

        private TyshaRun Tysha(params string[] arguments)
        {
            var run = new TyshaRun();
            var clock = Stopwatch.StartNew();
            using (var process = Process.Start(new ProcessStartInfo(tysha, string.Join(" ", arguments))
                   {
                       UseShellExecute = false,
                       CreateNoWindow = true,
                       RedirectStandardOutput = true,
                       RedirectStandardError = true,
                   })!)
            {
                var errors = process.StandardError.ReadToEndAsync();
                var output = process.StandardOutput.ReadToEndAsync();
                if (process.WaitForExit(120000))
                {
                    run.Exit = process.ExitCode;
                }
                else
                {
                    process.Kill();
                    process.WaitForExit(10000);
                    run.Exit = -1;
                    Fail($"Tysha.exe {string.Join(" ", arguments)} did not end within two minutes");
                }
                var text = (output.Wait(10000) ? output.Result : "") + (errors.Wait(10000) ? errors.Result : "");
                run.Lines.AddRange(text.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(line => line.TrimEnd('\r')));
            }
            run.Milliseconds = clock.ElapsedMilliseconds;
            Write($"Tysha.exe {string.Join(" ", arguments)}: exit {run.Exit}, {run.Milliseconds} ms");
            foreach (var line in run.Lines) Write($"  {line}");
            return run;
        }

        private void Write(string line)
        {
            var text = $"{DateTime.Now:HH:mm:ss.fff} {line}";
            log.AppendLine(text);
            Console.WriteLine(text);
        }

        private static string Cell(string text) => text.Replace("|", "/").Replace("\r", " ").Replace("\n", " ");
    }
}
