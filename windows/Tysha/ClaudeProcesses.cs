using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using TyshaCore;

namespace Tysha
{
    /// <summary>What Tysha knows about one process.</summary>
    internal sealed class ProcessInfo
    {
        public ProcessInfo(uint id)
        {
            Id = id;
        }

        public uint Id { get; }
        public string? Path { get; set; }
        public string? Package { get; set; }
        public DateTime? Started { get; set; }
        public ClaudeMatch Match { get; set; }
        /// <summary>The error of Windows when the process could not be opened; then nothing else is known.</summary>
        public int? OpenError { get; set; }
        public ProcessHandle? Handle { get; set; }

        public bool IsClaude => Match != ClaudeMatch.No;

        public override string ToString()
        {
            if (Id == 0) return "process 0, the system";
            if (OpenError is int error) return $"process {Id}, cannot be opened: Windows error {error}";
            var started = Started is DateTime time ? time.ToString("yyyy-MM-dd HH:mm:ss.fff") : "unknown";
            var claude = Match switch
            {
                ClaudeMatch.ByPackage => "claude by package",
                ClaudeMatch.ByPackageFolder => "claude by the folder of its package",
                ClaudeMatch.ByFolder => "claude by the folder of the old installation",
                _ => "not claude",
            };
            return $"process {Id}, {claude}, path {Path ?? "unknown"}, package {Package ?? "none"}, started {started}";
        }
    }

    /// <summary>
    /// Tells whose a process is. Asks Windows once per process: the open handle keeps its number from going to another
    /// process, until <see cref="ForgetEnded"/> sees that it has ended. A process that could not be opened is asked again
    /// next time, like a process without a name on the Mac.
    /// </summary>
    internal sealed class ClaudeProcesses : IDisposable
    {
        private readonly Settings settings;
        private readonly string? localAppData;
        private readonly Dictionary<uint, ProcessInfo> known = new Dictionary<uint, ProcessInfo>();

        public ClaudeProcesses(Settings settings)
        {
            this.settings = settings;
            var folder = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            localAppData = string.IsNullOrEmpty(folder) ? null : folder;
        }

        public ProcessInfo Identify(uint id)
        {
            if (known.TryGetValue(id, out var info)) return info;
            info = Read(id);
            if (info.Handle != null || id == 0) known[id] = info;
            return info;
        }

        /// <returns>The processes that have ended since the last time.</returns>
        public List<uint> ForgetEnded()
        {
            var ended = new List<uint>();
            foreach (var pair in known)
            {
                var handle = pair.Value.Handle;
                if (handle == null) continue;
                // If Windows cannot tell, it is still alive: forgetting it would only make Tysha ask again. A process that ended
                // with the code 259 looks alive too; its handle then waits until Tysha ends, and nothing worse.
                if (!NativeMethods.GetExitCodeProcess(handle, out var code) || code == NativeMethods.StillActive) continue;
                ended.Add(pair.Key);
            }
            foreach (var id in ended)
            {
                known[id].Handle?.Dispose();
                known.Remove(id);
            }
            return ended;
        }

        public void Dispose()
        {
            foreach (var info in known.Values) info.Handle?.Dispose();
            known.Clear();
        }

        private ProcessInfo Read(uint id)
        {
            var info = new ProcessInfo(id);
            if (id == 0) return info;

            var handle = NativeMethods.OpenProcess(NativeMethods.ProcessQueryLimitedInformation, false, id);
            if (handle.IsInvalid)
            {
                info.OpenError = Marshal.GetLastWin32Error();
                handle.Dispose();
                return info;
            }
            info.Handle = handle;

            // Most paths fit in 1024 characters, the longest in 32767.
            foreach (var capacity in new[] { 1024, 32768 })
            {
                var path = new StringBuilder(capacity);
                var size = (uint)capacity;
                if (NativeMethods.QueryFullProcessImageName(handle, 0, path, ref size))
                {
                    info.Path = path.ToString(0, (int)size);
                    break;
                }
                if (Marshal.GetLastWin32Error() != NativeMethods.InsufficientBuffer) break;
            }

            var package = new StringBuilder(256);
            var length = (uint)package.Capacity;
            if (NativeMethods.GetPackageFamilyName(handle, ref length, package) == 0) info.Package = package.ToString();

            if (NativeMethods.GetProcessTimes(handle, out var creation, out _, out _, out _))
                info.Started = DateTime.FromFileTime(creation);

            info.Match = settings.IsClaude(info.Package, info.Path, localAppData);
            return info;
        }
    }
}
