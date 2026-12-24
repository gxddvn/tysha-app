using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using MenuCheck;
using Drawing = System.Drawing;

namespace Measure
{
    /// <summary>
    /// Measure.exe &lt;folder for the results&gt; &lt;starts&gt; &lt;idle seconds&gt; &lt;name&gt;=&lt;Tysha.exe&gt; [&lt;name&gt;=&lt;Tysha.exe&gt; …]
    ///
    /// Every start is made of all versions in turn, so that a machine that gets slower or faster in between is the same for
    /// all. It ends with 1 only when something could not be measured: which numbers are good is for the owner to say.
    /// </summary>
    internal static class Program
    {
        // The same as in Tysha.exe: TrayIcon, StopRequests and Settings. A version in another language must have them too.
        private const string TrayClass = "Tysha.Tray";
        private const string MutexName = @"Local\Tysha";
        private const string WatchdogMutexName = @"Local\Tysha.Watchdog";
        private const string StopEventName = @"Local\Tysha.Stop";
        private const uint TrayMessage = 0x8001;
        private const uint TrayId = 1;
        private const uint IconSelected = 0x0400;

        /// <summary>After the start, before the first memory: whatever Tysha still does then has settled.</summary>
        private static readonly TimeSpan Settling = TimeSpan.FromSeconds(30);

        private const int IdleRounds = 3;

        private static readonly List<string> Lines = new List<string>();

        private sealed class Version
        {
            public Version(string name, string file)
            {
                Name = name;
                File = file;
            }

            public string Name { get; }
            public string File { get; }
            public List<double> Window { get; } = new List<double>();
            public List<double> Icon { get; } = new List<double>();
            public List<double> FirstMenu { get; } = new List<double>();
            public List<double> SecondMenu { get; } = new List<double>();
            /// <summary>What the table says, by the row.</summary>
            public Dictionary<string, string> Idle { get; } = new Dictionary<string, string>();
            /// <summary>Both processes at rest, % of one core, one number a round.</summary>
            public List<double> Processor { get; } = new List<double>();
        }

        private static int Main(string[] arguments)
        {
            if (arguments.Length < 4)
            {
                Console.Error.WriteLine("Measure <folder> <starts> <idle seconds> <name>=<Tysha.exe> [<name>=<Tysha.exe> ...]");
                return 64;
            }
            var folder = arguments[0];
            Directory.CreateDirectory(folder);
            var starts = int.Parse(arguments[1], CultureInfo.InvariantCulture);
            var idle = TimeSpan.FromSeconds(int.Parse(arguments[2], CultureInfo.InvariantCulture));
            var versions = arguments.Skip(3).Select(each => each.Split(new[] { '=' }, 2)).Select(pair => new Version(pair[0], Path.GetFullPath(pair[1]))).ToList();
            var failed = false;
            try
            {
                Native.timeBeginPeriod(1);
                Backdrop.Start();
                var cyclesPerMillisecond = CyclesPerMillisecond();
                Write($"{Environment.ProcessorCount} processors, {cyclesPerMillisecond:0} cycles in 1 ms");
                // What goes wrong with one version does not hide the numbers of the other.
                bool Works(Version version, Action measure)
                {
                    try
                    {
                        measure();
                        return true;
                    }
                    catch (Exception failure)
                    {
                        Write($"{version.Name}: cannot measure, the backdrop is {Backdrop.OfTheScreen:0.00} of the screen: {failure}");
                        StopWhatIsLeft(version);
                        failed = true;
                        return false;
                    }
                }
                var working = versions.ToList();
                for (var round = 1; round <= starts; round++)
                    working.RemoveAll(version => !Works(version, () => Start(version, round)));
                // In turn, and several times: the numbers are so small that one of them says little.
                for (var round = 1; round <= IdleRounds; round++)
                    foreach (var version in versions) Works(version, () => Idle(version, round, idle, cyclesPerMillisecond));
            }
            catch (Exception failure)
            {
                Write($"cannot measure: {failure}");
                failed = true;
            }
            File.WriteAllText(Path.Combine(folder, "measure.md"), Table(versions, starts, idle), new UTF8Encoding(false));
            File.WriteAllLines(Path.Combine(folder, "measure.log"), Lines, new UTF8Encoding(false));
            return failed ? 1 : 0;
        }

        /// <summary>One start of "--run": until its icon is there, then the menu for the first and the second time.</summary>
        private static void Start(Version version, int round)
        {
            NothingRuns();
            var clock = Stopwatch.StartNew();
            using var process = Launch(version.File, "--run");
            var tray = IntPtr.Zero;
            Until(() => (tray = Tray(process.Id)) != IntPtr.Zero, 30, "the window of the icon", process);
            var window = clock.Elapsed.TotalMilliseconds;
            Until(() => IsIconThere(tray), 30, "the icon next to the clock", process);
            var icon = clock.Elapsed.TotalMilliseconds;
            Thread.Sleep(2000);
            var first = OpenMenu(process, tray);
            CloseMenu(process, tray);
            Thread.Sleep(1000);
            var second = OpenMenu(process, tray);
            CloseMenu(process, tray);
            Stop(process);
            version.Window.Add(window);
            version.Icon.Add(icon);
            version.FirstMenu.Add(first);
            version.SecondMenu.Add(second);
            Write($"{version.Name}, start {round}: window of the icon {window:0} ms, icon {icon:0} ms, menu first {first:0} ms, again {second:0} ms");
        }

        /// <summary>The two processes as they run after a login: "--watchdog", which starts "--run" itself.</summary>
        private static void Idle(Version version, int round, TimeSpan time, double cyclesPerMillisecond)
        {
            NothingRuns();
            using var watchdog = Launch(version.File, "--watchdog");
            var tray = IntPtr.Zero;
            Until(() => (tray = Win.FindWindowW(TrayClass, null)) != IntPtr.Zero && IsIconThere(tray), 30, "the icon next to the clock", watchdog);
            using var tysha = Process.GetProcessById((int)Win.ProcessOf(tray));
            if (tysha.Id == watchdog.Id) throw new InvalidOperationException("the watchdog has the icon itself");
            Thread.Sleep(Settling);
            var before = (Watchdog: Native.CostOf(watchdog.Handle), Tysha: Native.CostOf(tysha.Handle));
            var threads = Native.Threads(tysha);
            var clock = Stopwatch.StartNew();
            Thread.Sleep(time);
            var after = (Watchdog: Native.CostOf(watchdog.Handle), Tysha: Native.CostOf(tysha.Handle));
            var elapsed = clock.Elapsed.TotalMilliseconds;
            double Share(Cost from, Cost to) => (to.Cycles - from.Cycles) / cyclesPerMillisecond / elapsed * 100;
            var tyshaShare = Share(before.Tysha, after.Tysha);
            var watchdogShare = Share(before.Watchdog, after.Watchdog);
            version.Processor.Add(tyshaShare + watchdogShare);
            Write(string.Format(CultureInfo.InvariantCulture, "{0}, round {1}: processor while idle {2:0.000} % ({3:0.000} + {4:0.000})",
                version.Name, round, tyshaShare + watchdogShare, tyshaShare, watchdogShare));
            var busiest = Native.Threads(tysha)
                .Select(each => (each.Value.Name, Cycles: each.Value.Cycles - (threads.TryGetValue(each.Key, out var was) ? was.Cycles : 0)))
                .OrderByDescending(each => each.Cycles).Take(4)
                .Select(each => string.Format(CultureInfo.InvariantCulture, "{0} {1:0.000} %", each.Name, each.Cycles / cyclesPerMillisecond / elapsed * 100));
            Write($"  the busiest threads: {string.Join(", ", busiest)}");

            // The memory is one and the same every time, so the last round is enough for the menu.
            if (round == IdleRounds)
            {
                OpenMenu(tysha, tray);
                CloseMenu(tysha, tray);
                Thread.Sleep(Settling);
            }
            var later = (Watchdog: Native.CostOf(watchdog.Handle), Tysha: Native.CostOf(tysha.Handle));

            void Memory(string when, (Cost Watchdog, Cost Tysha) cost)
            {
                void Row(string what, Func<Cost, long> of) =>
                    version.Idle[$"{what}, {when}"] = $"{Mega(of(cost.Tysha) + of(cost.Watchdog))} ({Mega(of(cost.Tysha))} + {Mega(of(cost.Watchdog))})";
                Row("Private working set, MB", each => each.PrivateWorkingSet);
                Row("Private bytes, MB", each => each.PrivateBytes);
                Row("Working set with what is shared, MB", each => each.WorkingSet);
            }
            Memory("menu never opened", after);
            Memory("after the menu", later);
            foreach (var row in version.Idle.Where(_ => round == IdleRounds)) Write($"{version.Name}: {row.Key}: {row.Value}");
            Stop(tysha);
            if (!watchdog.WaitForExit(15000)) throw new InvalidOperationException("the watchdog did not stop within 15 s");
        }

        // Tysha from outside.

        private static Process Launch(string file, string word) =>
            Process.Start(new ProcessStartInfo(file, word) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(file) })!;

        /// <summary>Another Tysha would make this one stop at once.</summary>
        private static void NothingRuns()
        {
            foreach (var name in new[] { MutexName, WatchdogMutexName })
            {
                if (!Mutex.TryOpenExisting(name, out var mutex)) continue;
                mutex.Dispose();
                throw new InvalidOperationException($"another Tysha is running: {name}");
            }
        }

        /// <summary>After a failure: only what runs from the file of this version, or the next one could not start.</summary>
        private static void StopWhatIsLeft(Version version)
        {
            foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(version.File)))
            {
                using (process)
                {
                    try
                    {
                        if (!string.Equals(process.MainModule?.FileName, version.File, StringComparison.OrdinalIgnoreCase)) continue;
                        process.Kill();
                        process.WaitForExit(5000);
                    }
                    catch (Exception failure)
                    {
                        Write($"cannot stop process {process.Id}: {failure.Message}");
                    }
                }
            }
        }

        private static IntPtr Tray(int process)
        {
            var window = Win.FindWindowW(TrayClass, null);
            return window != IntPtr.Zero && Win.ProcessOf(window) == process ? window : IntPtr.Zero;
        }

        private static bool IsIconThere(IntPtr tray) => IconPlace(tray, out _);

        private static bool IconPlace(IntPtr tray, out Win.Rect place)
        {
            var identifier = new Win.NotifyIconIdentifier { Size = (uint)Marshal.SizeOf(typeof(Win.NotifyIconIdentifier)), Window = tray, Id = TrayId };
            return Win.Shell_NotifyIconGetRect(ref identifier, out place) == 0;
        }

        /// <summary>Tells the window of the icon that it was clicked, as Windows does.</summary>
        private static void Click(IntPtr tray)
        {
            var x = Win.GetSystemMetrics(0) - 40;
            var y = Win.GetSystemMetrics(1) - 20;
            if (IconPlace(tray, out var place))
            {
                x = place.CenterX;
                y = place.CenterY;
            }
            Win.PostMessageW(tray, TrayMessage, new IntPtr((y << 16) | (x & 0xFFFF)), new IntPtr((int)(TrayId << 16) | (int)IconSelected));
        }

        /// <summary>Whatever the class of the window: Tysha shows no other one while it runs.</summary>
        private static IntPtr Menu(Process process) =>
            Win.WindowsOf((uint)process.Id).FirstOrDefault(window => Win.IsWindowVisible(window)
                && Win.GetWindowRect(window, out var place) && place.Right - place.Left > 100 && place.Bottom - place.Top > 100);

        /// <returns>Milliseconds from the click until the menu is drawn on the screen.</returns>
        private static double OpenMenu(Process process, IntPtr tray)
        {
            Until(() => Backdrop.IsClear, 5, "the empty screen before the menu", process);
            var clock = Stopwatch.StartNew();
            Click(tray);
            var menu = IntPtr.Zero;
            Until(() => (menu = Menu(process)) != IntPtr.Zero, 15, "the window of the menu", process);
            // The middle of it: the window is larger than the menu by its shadow, through which the backdrop shows.
            Until(() => Win.GetWindowRect(menu, out var place) && Backdrop.Share(Middle(place)) < 0.05, 15, "the menu on the screen", process);
            return clock.Elapsed.TotalMilliseconds;
        }

        private static Drawing.Rectangle Middle(Win.Rect place)
        {
            var width = place.Right - place.Left;
            var height = place.Bottom - place.Top;
            return new Drawing.Rectangle(place.Left + width / 4, place.Top + height / 4, width / 2, height / 2);
        }

        private static void CloseMenu(Process process, IntPtr tray)
        {
            // The icon takes no second click for half a second after it was pressed.
            Thread.Sleep(1000);
            Click(tray);
            Until(() => Menu(process) == IntPtr.Zero, 5, "the menu to close", process);
        }

        /// <summary>As the installation does it.</summary>
        private static void Stop(Process process)
        {
            using (var stop = EventWaitHandle.OpenExisting(StopEventName)) stop.Set();
            if (!process.WaitForExit(15000)) throw new InvalidOperationException("Tysha did not stop within 15 s");
        }

        private static void Until(Func<bool> done, double seconds, string what, Process process)
        {
            var waited = Stopwatch.StartNew();
            while (!done())
            {
                if (process.HasExited) throw new InvalidOperationException($"waited for {what}, but the process ended with {process.ExitCode}");
                if (waited.Elapsed.TotalSeconds > seconds) throw new TimeoutException($"no {what} within {seconds} s");
                Thread.Sleep(1);
            }
        }

        // The numbers.

        /// <summary>Windows counts cycles, a person wants time: this process works for a while and counts both.</summary>
        private static double CyclesPerMillisecond()
        {
            using var own = Process.GetCurrentProcess();
            var best = 0.0;
            for (var attempt = 0; attempt < 5; attempt++)
            {
                var before = Native.Cycles(own.Handle);
                var clock = Stopwatch.StartNew();
                while (clock.ElapsedMilliseconds < 200) { }
                // The largest one: the fewest interruptions by others.
                best = Math.Max(best, (Native.Cycles(own.Handle) - before) / clock.Elapsed.TotalMilliseconds);
            }
            return best;
        }

        private static string Mega(long bytes) => (bytes / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture);

        private static string Spread(List<double> values, string format = "0")
        {
            if (values.Count == 0) return "not measured";
            var sorted = values.OrderBy(each => each).ToList();
            var middle = sorted.Count % 2 == 1 ? sorted[sorted.Count / 2] : (sorted[sorted.Count / 2 - 1] + sorted[sorted.Count / 2]) / 2;
            return string.Format(CultureInfo.InvariantCulture, $"{{0:{format}}} ({{1:{format}}}–{{2:{format}}})", middle, sorted[0], sorted[sorted.Count - 1]);
        }

        private static string Table(List<Version> versions, int starts, TimeSpan idle)
        {
            var table = new StringBuilder();
            void Row(string what, Func<Version, string> of) => table.AppendLine($"| {what} | {string.Join(" | ", versions.Select(of))} |");
            Row("What", each => each.Name);
            Row("---", _ => "---");
            Row("Size of the file, bytes", each => new FileInfo(each.File).Length.ToString(CultureInfo.InvariantCulture));
            Row("From the start to the icon, ms", each => Spread(each.Icon));
            Row("The menu for the first time, ms", each => Spread(each.FirstMenu));
            Row("The menu again, ms", each => Spread(each.SecondMenu));
            foreach (var row in versions.SelectMany(each => each.Idle.Keys).Distinct())
                Row(row, each => each.Idle.TryGetValue(row, out var value) ? value : "not measured");
            Row("Processor while idle, % of one core", each => Spread(each.Processor, "0.000"));
            table.AppendLine().AppendLine($"Times: the middle of {starts} starts (the least–the most). Memory and processor: both processes (--run + --watchdog) "
                + $"with no dictation, no Claude and no Discord; memory as in the last of {IdleRounds} rounds, the processor as the middle of them, {idle.TotalSeconds:0} s each.");
            return table.ToString();
        }

        private static void Write(string line)
        {
            Lines.Add(line);
            Console.WriteLine(line);
        }
    }
}
