using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Security.Principal;
using System.Threading;
using Microsoft.Win32;
using TyshaCore;

namespace Tysha
{
    /// <summary>
    /// "microphone state" and "microphone watch": what Tysha sees of the microphone, for the first try on a real Windows in
    /// DM-QA-002. Only looks and writes; presses nothing and changes nothing. The same listener as the normal run, so what it
    /// sees is what Tysha will see.
    /// </summary>
    internal sealed class MicrophoneDiagnosis
    {
        private readonly Settings settings = new Settings();
        private readonly object gate = new object();
        private readonly Dictionary<LookSource, int> looks = new Dictionary<LookSource, int>();
        private readonly Dictionary<LookSource, int> changes = new Dictionary<LookSource, int>();
        private readonly HashSet<string> sessionsSeen = new HashSet<string>();
        private readonly HashSet<string> claudeSessionsSeen = new HashSet<string>();
        private readonly HashSet<string> sharedSessionsSeen = new HashSet<string>();
        private readonly HashSet<string> devicesSeen = new HashSet<string>();
        private readonly Dictionary<uint, string> claudeListeners = new Dictionary<uint, string>();
        private readonly HashSet<uint> describedProcesses = new HashSet<uint>();
        private readonly ManualResetEvent firstLook = new ManualResetEvent(false);
        private int events;
        private int problems;
        private bool isListening;
        private string lastSessions = "";

        public static int Run(LaunchCommand command) => new MicrophoneDiagnosis().Start(command);

        private int Start(LaunchCommand command)
        {
            var watch = command.Microphone == MicrophoneCheckCommand.Watch;
            if (watch)
            {
                var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), settings.Name);
                var file = Path.Combine(folder, $"microphone-{DateTime.Now:yyyy-MM-dd-HHmmss}.log");
                Log.CopyTo(file);
                Log.Write($"Tysha {TyshaVersion.Value} microphone watch: only looks and writes, presses nothing");
                Log.Write($"a copy of these lines: {file}");
                Log.Write(command.Seconds is int seconds ? $"watching for {seconds} s" : "watching until Ctrl+C");
            }
            else
            {
                Log.Write($"Tysha {TyshaVersion.Value} microphone state: only looks and writes, presses nothing");
            }

            WriteSystem();
            WriteClaudeProcesses();

            var registry = new ConsentStore(settings);
            registry.Start(watch);

            var stop = new ManualResetEvent(false);
            Console.CancelKeyPress += (_, press) =>
            {
                press.Cancel = true;
                stop.Set();
            };

            var clock = Stopwatch.StartNew();
            var thread = new MicrophoneThread(
                settings,
                onChange: Changed,
                onVisible: visible => Log.Write(visible ? "the microphone is visible again" : "problem: the microphone is not visible"),
                onProblem: Problem,
                onEvent: (time, what) =>
                {
                    lock (gate) events++;
                    Log.Write(time, $"event: {what}");
                },
                afterLook: Looked,
                watchEverySession: true);
            thread.Start();

            if (!firstLook.WaitOne(TimeSpan.FromSeconds(30))) Problem("the first look took longer than 30 s");
            if (watch)
            {
                var handles = new List<WaitHandle> { stop };
                if (registry.Changed != null) handles.Add(registry.Changed);
                var deadline = command.Seconds is int seconds ? TimeSpan.FromSeconds(seconds) : (TimeSpan?)null;
                while (true)
                {
                    var wait = deadline is TimeSpan end ? end - clock.Elapsed : Timeout.InfiniteTimeSpan;
                    if (deadline != null && wait < TimeSpan.Zero) break;
                    var which = WaitHandle.WaitAny(handles.ToArray(), wait);
                    if (which == WaitHandle.WaitTimeout || which == 0) break;
                    registry.Look();
                }
            }

            thread.Dispose();
            if (watch)
            {
                WriteSummary(clock.Elapsed);
                registry.WriteSummary();
            }
            else
            {
                Log.Write($"Claude is listening: {(isListening ? "yes" : "no")}");
            }
            registry.Dispose();
            Log.Close();
            return 0;
        }

        private void Changed(ListeningChange change, LookSource why)
        {
            lock (gate)
            {
                changes[why] = changes.TryGetValue(why, out var count) ? count + 1 : 1;
                isListening = change == ListeningChange.Started;
            }
            Log.Write($"Claude {(change == ListeningChange.Started ? "started" : "stopped")} listening ({why.ToString().ToLowerInvariant()})");
        }

        private void Problem(string problem)
        {
            lock (gate) problems++;
            Log.Write($"problem: {problem}");
        }

        /// <summary>On the microphone thread, after each look.</summary>
        private void Looked(AudioSessions sessions, LookSource why)
        {
            try
            {
                WriteLook(sessions, why);
            }
            finally
            {
                firstLook.Set();
            }
        }

        private void WriteLook(AudioSessions sessions, LookSource why)
        {
            lock (gate) looks[why] = looks.TryGetValue(why, out var count) ? count + 1 : 1;

            if (why == LookSource.Launch)
            {
                try
                {
                    foreach (var line in sessions.DescribeCaptureDevices()) Log.Write(line);
                }
                catch (MicrophoneUnreadableException failure)
                {
                    Problem($"cannot describe the capture devices: {failure.Message}");
                }
            }

            var lines = new List<string>();
            foreach (var view in sessions.LastLook)
            {
                lock (gate)
                {
                    devicesSeen.Add(view.Device);
                    sessionsSeen.Add(view.Instance);
                    if (view.IsClaude) claudeSessionsSeen.Add(view.Instance);
                    if (view.IsShared) sharedSessionsSeen.Add(view.Instance);
                }
                if (view.Process is ProcessInfo process && describedProcesses.Add(process.Id))
                    Log.Write($"{process}, {Details(process.Id, full: true)}");

                var state = view.State?.ToString().ToLowerInvariant() ?? "unknown";
                var owner = view.ProcessId is uint id ? $"process {id}" : "unknown process";
                var notes = new List<string> { view.IsClaude ? "claude" : "not claude" };
                if (view.IsShared) notes.Add("shared, the process created it");
                if (view.FromEvent) notes.Add("known from an event only");
                if (view.Problem != null) notes.Add(view.Problem);
                lines.Add($"\"{view.Device}\": {owner} {state}, {string.Join(", ", notes)}");

                if (view.IsClaude && view.State == SessionState.Active && view.ProcessId is uint listener)
                {
                    bool isNew;
                    lock (gate) isNew = !claudeListeners.ContainsKey(listener);
                    // WMI outside the lock: events from Windows take it too.
                    var details = isNew ? Details(listener, full: false) : null;
                    lock (gate)
                    {
                        if (details != null) claudeListeners[listener] = details;
                    }
                }
            }

            var devices = sessions.Devices;
            var now = $"active capture devices: {(devices.Count == 0 ? "none" : string.Join(", ", devices.Select(name => $"\"{name}\"")))}"
                + (lines.Count == 0 ? "; no sessions" : "; sessions: " + string.Join("; ", lines));
            if (now != lastSessions)
            {
                Log.Write(now);
                lastSessions = now;
            }
        }

        private void WriteSystem()
        {
            using (var version = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
            {
                Log.Write($"windows: {version?.GetValue("ProductName")} {version?.GetValue("EditionID")} {version?.GetValue("DisplayVersion")}, "
                    + $"build {version?.GetValue("CurrentBuildNumber")}.{version?.GetValue("UBR")}");
            }
            using (var framework = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full"))
            {
                Log.Write($"processor {Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE")}, "
                    + $"{(Environment.Is64BitProcess ? "64" : "32")}-bit process on {(Environment.Is64BitOperatingSystem ? "64" : "32")}-bit Windows, "
                    + $".NET Framework release {framework?.GetValue("Release") ?? "unknown"}");
            }

            using (var identity = WindowsIdentity.GetCurrent())
            {
                var elevated = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
                using (var processes = new ClaudeProcesses(settings))
                {
                    var self = processes.Identify((uint)Process.GetCurrentProcess().Id);
                    Log.Write($"tysha: {self}, {Details(self.Id, full: false)}, {(elevated ? "elevated" : "not elevated")}");
                }
            }
            Log.Write($"claude is known by its package {string.Join(", ", settings.ClaudePackageFamilies)}, "
                + $"by the folder of such a package, or by %LOCALAPPDATA%\\{string.Join(", ", settings.ClaudeFolders)}");
        }

        /// <summary>Every claude.exe now, also Claude Code, which must not count.</summary>
        private void WriteClaudeProcesses()
        {
            try
            {
                using (var processes = new ClaudeProcesses(settings))
                using (var searcher = new ManagementObjectSearcher(
                    "SELECT ProcessId, ParentProcessId, CommandLine FROM Win32_Process WHERE Name = 'claude.exe'"))
                using (var found = searcher.Get())
                {
                    var count = 0;
                    foreach (var each in found.Cast<ManagementObject>())
                    {
                        using (each)
                        {
                            var id = (uint)each["ProcessId"];
                            var kind = ChromiumProcess.Kind(each["CommandLine"] as string) ?? "command line unknown";
                            Log.Write($"claude.exe now: {processes.Identify(id)}, parent {each["ParentProcessId"]}, {kind}");
                            count++;
                        }
                    }
                    if (count == 0) Log.Write("claude.exe now: none");
                }
            }
            catch (Exception failure)
            {
                Problem($"cannot list the processes called claude.exe: {AudioSessions.Describe(failure)}");
            }
        }

        /// <summary>The parent and the command line, from WMI. Slow, so only once per process.</summary>
        private static string Details(uint id, bool full)
        {
            try
            {
                using (var searcher = new ManagementObjectSearcher(
                    $"SELECT ParentProcessId, CommandLine FROM Win32_Process WHERE ProcessId = {id}"))
                using (var found = searcher.Get())
                {
                    foreach (var each in found.Cast<ManagementObject>())
                    {
                        using (each)
                        {
                            var commandLine = each["CommandLine"] as string;
                            var kind = ChromiumProcess.Kind(commandLine) ?? "unknown";
                            return full
                                ? $"parent {each["ParentProcessId"]}, kind {kind}, command line {commandLine ?? "unknown"}"
                                : $"parent {each["ParentProcessId"]}, kind {kind}";
                        }
                    }
                }
                return "it ended before WMI could tell more";
            }
            catch (Exception failure)
            {
                return $"WMI cannot tell more: {AudioSessions.Describe(failure)}";
            }
        }

        private void WriteSummary(TimeSpan elapsed)
        {
            lock (gate)
            {
                int Count(Dictionary<LookSource, int> counts, LookSource source) => counts.TryGetValue(source, out var n) ? n : 0;
                Log.Write($"summary: watched {elapsed.TotalSeconds:0.0} s; looks {looks.Values.Sum()}: "
                    + $"launch {Count(looks, LookSource.Launch)}, event {Count(looks, LookSource.Event)}, poll {Count(looks, LookSource.Poll)}");
                Log.Write($"summary: events from Windows {events}");
                Log.Write($"summary: changes {changes.Values.Sum()}: after an event {Count(changes, LookSource.Event)}, "
                    + $"at launch {Count(changes, LookSource.Launch)}, found only by the poll {Count(changes, LookSource.Poll)}");
                Log.Write($"summary: devices with sessions {devicesSeen.Count}; sessions seen {sessionsSeen.Count}, "
                    + $"Claude's {claudeSessionsSeen.Count}, shared {sharedSessionsSeen.Count}");
                Log.Write("summary: Claude's processes that held a microphone: "
                    + (claudeListeners.Count == 0 ? "none" : string.Join("; ", claudeListeners.Select(pair => $"{pair.Key} ({pair.Value})"))));
                Log.Write($"summary: problems {problems}");
            }
        }
    }
}
