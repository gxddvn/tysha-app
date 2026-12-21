using System.Collections.Generic;

namespace TyshaCore
{
    /// <summary>The states of an audio session, with the numbers of AudioSessionState in Windows.</summary>
    public enum SessionState
    {
        Inactive = 0,
        Active = 1,
        Expired = 2,
    }

    /// <summary>What one look saw of one audio session on a capture device.</summary>
    public sealed class CaptureSession
    {
        public CaptureSession(uint processId, bool isClaude, SessionState? state, bool isShared = false)
        {
            ProcessId = processId;
            IsClaude = isClaude;
            State = state;
            IsShared = isShared;
        }

        /// <summary>The process of the session; for a shared one, the process that created it.</summary>
        public uint ProcessId { get; }

        public bool IsClaude { get; }

        /// <summary>Null when Windows could not tell.</summary>
        public SessionState? State { get; }

        /// <summary>Windows said that several processes share the session (AUDCLNT_S_NO_SINGLE_PROCESS).</summary>
        public bool IsShared { get; }
    }

    /// <summary>
    /// Turns the sessions on all capture devices into what <see cref="ListeningTracker"/> takes: one value for each Claude
    /// process. On the Mac macOS tells this for each process itself; Windows tells it for each session, and one process may
    /// have a session on each microphone.
    /// </summary>
    public static class MicrophoneUse
    {
        /// <param name="sessions">Every session that the look saw, Claude's and others'.</param>
        /// <param name="unreadableDevices">Capture devices whose sessions could not be listed: Claude may be listening on
        /// any of them, so each gives null.</param>
        public static IReadOnlyList<bool?> PerClaudeProcess(IEnumerable<CaptureSession> sessions, int unreadableDevices = 0)
        {
            var order = new List<uint>();
            var use = new Dictionary<uint, bool?>();
            foreach (var session in sessions)
            {
                if (!session.IsClaude) continue;
                bool? now = session.State switch
                {
                    SessionState.Active => true,
                    null => null,
                    _ => false,
                };
                if (!use.TryGetValue(session.ProcessId, out var before))
                {
                    order.Add(session.ProcessId);
                    use[session.ProcessId] = now;
                }
                else if (before != true && (now == true || now == null))
                {
                    // Active on any microphone wins; otherwise one session that could not be read makes it unknown.
                    use[session.ProcessId] = now;
                }
            }

            var result = new List<bool?>(order.Count + unreadableDevices);
            foreach (var process in order) result.Add(use[process]);
            for (var i = 0; i < unreadableDevices; i++) result.Add(null);
            return result;
        }
    }
}
