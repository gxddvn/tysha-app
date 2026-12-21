using System;
using System.Collections.Generic;
using System.Threading;
using Microsoft.Win32;
using TyshaCore;

namespace Tysha
{
    /// <summary>
    /// The other way to see the microphone, only for the diagnosis: Windows keeps, for each app, when it last started and
    /// stopped using the microphone, and LastUsedTimeStop is 0 while it uses it. Microsoft does not describe it, and it shows
    /// apps rather than processes (DM-RES-003). The diagnosis writes every change next to the sessions, so that one try on a
    /// real Windows shows whether this way would be needed and fast enough. See docs/specs/DM-CORE-005.md.
    /// </summary>
    internal sealed class ConsentStore : IDisposable
    {
        private const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone";
        private const string NonPackaged = "NonPackaged";

        private readonly Settings settings;
        private readonly string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        private RegistryKey? key;
        private AutoResetEvent? changed;
        private Dictionary<string, KeyValuePair<long?, long?>> last = new Dictionary<string, KeyValuePair<long?, long?>>();

        public ConsentStore(Settings settings)
        {
            this.settings = settings;
        }

        /// <summary>Signalled when something below the key has changed; null when it is not watched.</summary>
        public WaitHandle? Changed => changed;

        public int ClaudeChanges { get; private set; }

        public void Start(bool watch)
        {
            try
            {
                key = Registry.CurrentUser.OpenSubKey(KeyPath);
            }
            catch (Exception failure)
            {
                Log.Write($"registry: cannot open HKCU\\{KeyPath}: {failure.GetType().Name}: {failure.Message}");
                return;
            }
            if (key == null)
            {
                Log.Write($"registry: no HKCU\\{KeyPath}");
                return;
            }

            if (watch)
            {
                // Before reading, so that no change between the two is missed.
                changed = new AutoResetEvent(false);
                Arm();
            }
            last = ReadAll();
            var claude = 0;
            foreach (var pair in last)
            {
                if (!IsClaude(pair.Key)) continue;
                claude++;
                Log.Write($"registry: {pair.Key} (claude) {Describe(pair.Value)}");
            }
            Log.Write($"registry: {last.Count} apps have used the microphone, {claude} of them Claude");
        }

        /// <summary>After <see cref="Changed"/>: writes what changed and watches again, because Windows tells only once.</summary>
        public void Look()
        {
            if (key == null) return;
            Arm();
            var now = ReadAll();
            foreach (var pair in now)
            {
                if (last.TryGetValue(pair.Key, out var before) && before.Key == pair.Value.Key && before.Value == pair.Value.Value) continue;
                var claude = IsClaude(pair.Key);
                if (claude) ClaudeChanges++;
                Log.Write($"registry: {pair.Key}{(claude ? " (claude)" : "")} {Describe(pair.Value)}");
            }
            last = now;
        }

        public void WriteSummary()
        {
            Log.Write(key == null ? "summary: the registry was not watched" : $"summary: registry changes of Claude's keys {ClaudeChanges}");
        }

        public void Dispose()
        {
            key?.Dispose();
            changed?.Dispose();
        }

        private void Arm()
        {
            var result = NativeMethods.RegNotifyChangeKeyValue(key!.Handle, true,
                NativeMethods.NotifyChangeName | NativeMethods.NotifyChangeLastSet, changed!.SafeWaitHandle, true);
            if (result != 0) Log.Write($"problem: registry changes cannot be watched, Windows error {result}");
        }

        private bool IsClaude(string name) =>
            name.IndexOf('\\') >= 0
                ? settings.IsClaude(null, name, localAppData) != ClaudeMatch.No
                : settings.IsClaude(name, null, localAppData) != ClaudeMatch.No;

        /// <summary>Apps with a package by their package name; others by their path, which Windows writes with # for \.</summary>
        private Dictionary<string, KeyValuePair<long?, long?>> ReadAll()
        {
            var all = new Dictionary<string, KeyValuePair<long?, long?>>(StringComparer.OrdinalIgnoreCase);
            foreach (var name in key!.GetSubKeyNames())
            {
                if (string.Equals(name, NonPackaged, StringComparison.OrdinalIgnoreCase))
                {
                    using (var other = key.OpenSubKey(name))
                    {
                        if (other == null) continue;
                        foreach (var path in other.GetSubKeyNames()) all[path.Replace('#', '\\')] = Times(other, path);
                    }
                }
                else
                {
                    all[name] = Times(key, name);
                }
            }
            return all;
        }

        private static KeyValuePair<long?, long?> Times(RegistryKey parent, string name)
        {
            using (var app = parent.OpenSubKey(name))
            {
                return new KeyValuePair<long?, long?>(app?.GetValue("LastUsedTimeStart") as long?, app?.GetValue("LastUsedTimeStop") as long?);
            }
        }

        private static string Describe(KeyValuePair<long?, long?> times)
        {
            string Time(long? value) => value is long time && time > 0 ? DateTime.FromFileTime(time).ToString("yyyy-MM-dd HH:mm:ss.fff") : $"{value?.ToString() ?? "none"}";
            var inUse = times.Value == 0 ? ", in use now" : "";
            return $"last started {Time(times.Key)}, last stopped {Time(times.Value)}{inUse}";
        }
    }
}
