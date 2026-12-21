using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Win32;
using TyshaCore;

namespace Tysha
{
    /// <summary>
    /// "discord state", "discord off", "discord on" and "discord watch": one action with Discord by hand, like DiscordCheck.swift,
    /// and what Tysha sees of Discord's windows, for the first try on a real Windows in DM-QA-002. Only "off" and "on" press,
    /// and only the headphones button. Never writes a title, a label other than those of the two switches, or a text.
    /// </summary>
    internal sealed class DiscordDiagnosis
    {
        private readonly Settings settings = new Settings();
        private readonly object gate = new object();
        private string lastPanel = "";
        private string lastLook = "";
        private int problems;

        public static int Run(LaunchCommand command) => new DiscordDiagnosis().Start(command);

        private int Start(LaunchCommand command)
        {
            var what = command.Discord ?? DiscordCheckCommand.State;
            var word = what.ToString().ToLowerInvariant();
            if (what == DiscordCheckCommand.Watch)
            {
                var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), settings.Name);
                var file = Path.Combine(folder, $"discord-{DateTime.Now:yyyy-MM-dd-HHmmss}.log");
                Log.CopyTo(file);
                Log.Write($"Tysha {TyshaVersion.Value} discord watch: only looks and writes, presses nothing");
                Log.Write($"a copy of these lines: {file}");
                Log.Write(command.Seconds is int seconds ? $"watching for {seconds} s" : "watching until Ctrl+C");
            }
            else
            {
                var presses = what == DiscordCheckCommand.State ? "only looks and writes, presses nothing" : "presses the headphones button";
                Log.Write($"Tysha {TyshaVersion.Value} discord {word}: {presses}");
            }
            WriteSystem();

            using (var discord = new DiscordHeadphones(settings, Problem, way => way.OnPanel = DescribePanel))
            {
                switch (what)
                {
                    case DiscordCheckCommand.State:
                        Log.Write($"state: {ReadWhenReady(discord)}");
                        break;
                    case DiscordCheckCommand.Off:
                    case DiscordCheckCommand.On:
                        Switch(discord, what);
                        break;
                    default:
                        Watch(discord, command.Seconds);
                        break;
                }
            }
            Log.Write($"problems: {problems}");
            Log.Close();
            return 0;
        }

        private void Switch(DiscordHeadphones discord, DiscordCheckCommand what)
        {
            ReadWhenReady(discord);
            var foreground = DiscordSystem.Foreground();
            var windows = Placement();
            var result = what == DiscordCheckCommand.Off ? discord.TurnOff() : discord.TurnOn();
            Log.Write($"{what.ToString().ToLowerInvariant()}: {result}");

            var foregroundAfter = DiscordSystem.Foreground();
            Log.Write(foregroundAfter == foreground
                ? $"the foreground window stayed the same: {foreground}"
                : $"problem: the foreground window changed from {foreground} to {foregroundAfter}");
            var windowsAfter = Placement();
            if (windowsAfter.SequenceEqual(windows))
            {
                Log.Write("the windows of Discord stayed the same");
            }
            else
            {
                Log.Write("problem: the windows of Discord changed");
                foreach (var line in windows.Except(windowsAfter)) Log.Write($"  before: {line}");
                foreach (var line in windowsAfter.Except(windows)) Log.Write($"  after:  {line}");
            }
        }

        private void Watch(DiscordHeadphones discord, int? seconds)
        {
            var stop = new ManualResetEvent(false);
            Console.CancelKeyPress += (_, press) =>
            {
                press.Cancel = true;
                stop.Set();
            };
            discord.KeepReady();

            var clock = Stopwatch.StartNew();
            var deadline = seconds is int limit ? TimeSpan.FromSeconds(limit) : (TimeSpan?)null;
            var byState = new Dictionary<string, double>();
            DiscordReading? last = null;
            var lastTime = 0.0;
            var lastPlacement = new List<string>();
            double? discordSince = null;
            var buttonsSeen = false;
            var looks = 0;
            var changes = 0;
            while (true)
            {
                var (reading, report) = Look(discord);
                looks++;
                var now = clock.Elapsed.TotalSeconds;
                if (last != null) Add(byState, last.Headphones.ToString(), now - lastTime);
                lastTime = now;
                if (reading != last)
                {
                    Log.Write($"watch: {reading}");
                    if (last != null) changes++;
                }
                last = reading;

                var running = reading.Headphones.Reason != UnknownReason.DiscordNotRunning;
                if (!running)
                {
                    discordSince = null;
                    buttonsSeen = false;
                }
                else if (discordSince == null)
                {
                    discordSince = now;
                }
                var known = reading.Headphones.Kind != HeadphonesStateKind.Unknown;
                if (known && !buttonsSeen && discordSince is double since)
                {
                    Log.Write($"the buttons were seen {now - since:0.00} s after this Discord was first seen");
                    buttonsSeen = true;
                }

                var placement = Placement(report.Windows);
                if (!placement.SequenceEqual(lastPlacement))
                {
                    Log.Write(placement.Count == 0 ? "windows of Discord: none" : "windows of Discord:");
                    foreach (var line in placement) Log.Write($"  {line}");
                    lastPlacement = placement;
                }

                var wait = TimeSpan.FromSeconds(settings.PollIntervalSeconds);
                if (deadline is TimeSpan end)
                {
                    var left = end - clock.Elapsed;
                    if (left <= TimeSpan.Zero) break;
                    if (left < wait) wait = left;
                }
                if (stop.WaitOne(wait)) break;
            }

            if (last != null) Add(byState, last.Headphones.ToString(), clock.Elapsed.TotalSeconds - lastTime);
            Log.Write($"summary: watched {clock.Elapsed.TotalSeconds:0.0} s; looks {looks}; changes of the state {changes}");
            Log.Write("summary: time by state: " + string.Join("; ", byState.Select(pair => $"{pair.Key} {pair.Value:0.0} s")));
        }

        /// <summary>Discord that has just been asked for its buttons shows them within a second (DM-RES-003), and its
        /// first answers may be slow while it builds them.</summary>
        private DiscordReading ReadWhenReady(DiscordHeadphones discord)
        {
            var (reading, _) = Look(discord);
            var silent = 0;
            for (var i = 0; i < 32; i++)
            {
                var reason = reading.Headphones.Reason;
                if (reason == UnknownReason.DiscordNotAnswering) silent++;
                if (reason != UnknownReason.ButtonsNotVisible && (reason != UnknownReason.DiscordNotAnswering || silent > 4)) break;
                Thread.Sleep(250);
                (reading, _) = Look(discord);
            }
            return reading;
        }

        /// <summary>One look, with what it did written when that changes.</summary>
        private (DiscordReading, LookReport) Look(DiscordHeadphones discord)
        {
            var (reading, report, uia) = discord.Call(way =>
            {
                using (var look = way.Look())
                {
                    var session = way.Session;
                    var about = session == null ? null : $"UI Automation: automatic focus {(session.AutoSetFocusOff ? "off" : "ON")}, {session.Timeouts}";
                    return (look.Reading, way.LastReport, about);
                }
            });
            if (uia != null) Once(uia);

            var parts = new List<string> { reading.ToString() };
            if (report.Processes.Count > 0) parts.Add($"processes {string.Join(" ", report.Processes.OrderBy(id => id))}");
            if (report.Lock != null) parts.Add(report.Lock);
            if (report.Reach != null) parts.Add(report.Reach);
            if (report.Tries.Count > 0) parts.Add("pages: " + string.Join("; ", report.Tries));
            if (report.Problem != null) parts.Add(report.Problem);
            var line = string.Join(", ", parts);
            // The same look without its cost: written once until something changes.
            if (line != lastLook)
            {
                Log.Write($"look: {line}, {report.Questions} questions, {report.Elements} elements, {report.Milliseconds} ms");
                lastLook = line;
            }
            return (reading, report);
        }

        private readonly HashSet<string> said = new HashSet<string>();

        private void Once(string line)
        {
            if (said.Add(line)) Log.Write(line);
        }

        /// <summary>On the thread of Discord, while the elements are alive.</summary>
        private void DescribePanel(DiscordPanel<UiaElement> panel)
        {
            var lines = new List<string>
            {
                $"panel: {panel.Element.Describe(withLabel: false)}, {panel.Switches.Count} switches, {(panel.IsInVoice ? "in voice" : "not in voice")}",
            };
            for (var i = 0; i < panel.Switches.Count; i++)
                lines.Add($"  switch {i + 1}: {panel.Switches[i].Describe(withLabel: true)}");
            var text = string.Join("\n", lines);
            lock (gate)
            {
                if (text == lastPanel) return;
                lastPanel = text;
            }
            foreach (var line in lines) Log.Write(line);
        }

        /// <summary>Where Discord's windows are: the top-level ones of Chromium and every window of the page.</summary>
        private List<string> Placement() =>
            Placement(DiscordSystem.Windows(DiscordSystem.Processes(settings.Discord)));

        private List<string> Placement(IEnumerable<WindowInfo> windows) =>
            DiscordSystem.Describe(windows.Where(window =>
                    window.ClassName == settings.Discord.PageWindowClass
                    || (window.Parent == 0 && window.ClassName.StartsWith(settings.Discord.ChromiumWindowClassPrefix, StringComparison.Ordinal))))
                .Select(view => view.ToString())
                .ToList();

        private void WriteSystem()
        {
            using (var version = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
            {
                Log.Write($"windows: {version?.GetValue("ProductName")} {version?.GetValue("DisplayVersion")}, "
                    + $"build {version?.GetValue("CurrentBuildNumber")}.{version?.GetValue("UBR")}, "
                    + $"{(Environment.Is64BitProcess ? "64" : "32")}-bit process");
            }
            var own = DiscordSystem.OwnIntegrity();
            Log.Write($"tysha: integrity {(own is int ownLevel ? IntegrityLevels.Name(ownLevel) : "unknown")}");
            DiscordSystem.IsScreenLocked(out var lockDetail);
            Log.Write($"screen: {lockDetail}");
            Log.Write($"discord is known by {string.Join(", ", settings.Discord.ProgramNames)}; "
                + $"its page by the window {settings.Discord.PageWindowClass}");

            var processes = DiscordSystem.Processes(settings.Discord);
            if (processes.Count == 0) Log.Write("discord processes: none");
            using (var identify = new ClaudeProcesses(settings))
            {
                foreach (var id in processes.OrderBy(id => id))
                {
                    var process = identify.Identify((uint)id);
                    var level = DiscordSystem.Integrity(id, out var denied);
                    var integrity = denied ? "does not tell its integrity" : $"integrity {(level is int known ? IntegrityLevels.Name(known) : "unknown")}";
                    var version = process.Path == null ? "" : $", version {FileVersion(process.Path)}";
                    Log.Write($"discord process {id}: path {process.Path ?? "unknown"}{version}, {integrity}, "
                        + (DiscordAccess.CanReach(own, level, denied) ? "Tysha can reach it" : "Windows keeps Tysha away from it"));
                }
            }
            var windows = DiscordSystem.Describe(DiscordSystem.Windows(processes));
            Log.Write($"windows of discord: {windows.Count}");
            foreach (var window in windows) Log.Write($"  {window}");
            Log.Write($"the foreground window: {DiscordSystem.Foreground()}");
        }

        private static string FileVersion(string path)
        {
            try
            {
                return FileVersionInfo.GetVersionInfo(path).ProductVersion ?? "unknown";
            }
            catch (Exception)
            {
                return "unknown";
            }
        }

        private void Problem(string problem)
        {
            lock (gate) problems++;
            Log.Write($"problem: {problem}");
        }

        private static void Add(Dictionary<string, double> byState, string state, double seconds) =>
            byState[state] = (byState.TryGetValue(state, out var sum) ? sum : 0) + seconds;
    }
}
