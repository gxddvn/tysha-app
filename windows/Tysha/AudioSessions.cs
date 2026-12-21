using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using TyshaCore;

namespace Tysha
{
    /// <summary>What one look saw of one session, with what the diagnosis writes about it.</summary>
    internal sealed class SessionView
    {
        public SessionView(string device, string instance, ProcessInfo? process, uint? processId, bool isShared,
            SessionState? state, string? problem, bool fromEvent)
        {
            Device = device;
            Instance = instance;
            Process = process;
            ProcessId = processId;
            IsShared = isShared;
            State = state;
            Problem = problem;
            FromEvent = fromEvent;
        }

        public string Device { get; }
        public string Instance { get; }
        public ProcessInfo? Process { get; }
        public uint? ProcessId { get; }
        public bool IsShared { get; }
        public SessionState? State { get; }
        /// <summary>What could not be read about the session.</summary>
        public string? Problem { get; }
        /// <summary>Windows told about it by an event, and no list of sessions has shown it yet.</summary>
        public bool FromEvent { get; }

        public bool IsClaude => Process?.IsClaude == true;

        public CaptureSession ToCapture() => new CaptureSession(ProcessId ?? 0, IsClaude, State, IsShared);
    }

    /// <summary>
    /// The way Tysha sees the microphone on Windows: the audio sessions of every active capture device (DM-RES-003). Each look
    /// takes a fresh list of devices and of their sessions, like the Mac takes a fresh list of processes. Events only say when
    /// to look: Windows calls them from its own threads, where nothing may be asked of it.
    ///
    /// Everything here must be called from one thread of the multithreaded apartment (MTA): otherwise Windows sends no
    /// news of new sessions. MicrophoneThread is that thread.
    /// </summary>
    internal sealed class AudioSessions : IMicrophoneSource, IDisposable
    {
        private sealed class Device
        {
            public Device(string id, string name, IMMDevice endpoint, IAudioSessionManager2 manager)
            {
                Id = id;
                Name = name;
                Endpoint = endpoint;
                Manager = manager;
            }

            public string Id { get; }
            public string Name { get; }
            public IMMDevice Endpoint { get; }
            public IAudioSessionManager2 Manager { get; }
            public NewSessionWatcher? Watcher { get; set; }
            /// <summary>Its sessions were listed in this look.</summary>
            public bool Listed { get; set; }
        }

        private sealed class Session
        {
            public Session(string instance, Device device, IAudioSessionControl2 control, bool fromEvent)
            {
                Instance = instance;
                Device = device;
                Control = control;
                FromEvent = fromEvent;
            }

            public string Instance { get; }
            public Device Device { get; }
            public IAudioSessionControl2 Control { get; }
            public bool FromEvent { get; set; }
            public bool Listed { get; set; }
            public uint? ProcessId { get; set; }
            public bool IsShared { get; set; }
            public int ProcessIdError { get; set; }
            public SessionEvents? Events { get; set; }
            public bool Expired { get; set; }
        }

        private readonly Settings settings;
        private readonly Action<string> onEvent;
        private readonly Action<string> onProblem;
        private readonly bool watchEverySession;
        private readonly ClaudeProcesses processes;
        private readonly ConcurrentQueue<KeyValuePair<Device, IAudioSessionControl>> created =
            new ConcurrentQueue<KeyValuePair<Device, IAudioSessionControl>>();
        private readonly Dictionary<string, Device> devices = new Dictionary<string, Device>(StringComparer.Ordinal);
        private readonly Dictionary<string, Session> sessions = new Dictionary<string, Session>(StringComparer.Ordinal);
        private readonly HashSet<string> reported = new HashSet<string>();
        private readonly ReadFailures readFailures;
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private IMMDeviceEnumerator? enumerator;
        private DeviceWatcher? deviceWatcher;

        /// <param name="onEvent">Called from threads of Windows: it must only note what happened and wake the looking
        /// thread.</param>
        /// <param name="onProblem">Something that does not stop the look, such as an event that cannot be subscribed to. Each
        /// text is told once.</param>
        /// <param name="watchEverySession">Subscribe to the events of every session, not only Claude's: for the diagnosis.</param>
        public AudioSessions(Settings settings, Action<string> onEvent, Action<string> onProblem, bool watchEverySession = false)
        {
            this.settings = settings;
            this.onEvent = onEvent;
            this.onProblem = onProblem;
            this.watchEverySession = watchEverySession;
            processes = new ClaudeProcesses(settings);
            readFailures = new ReadFailures(settings.UnreadableMicrophoneSeconds);
        }

        public ClaudeProcesses Processes => processes;

        /// <summary>Every session of the last look, Claude's and others'.</summary>
        public IReadOnlyList<SessionView> LastLook { get; private set; } = new SessionView[0];

        /// <summary>The names of the devices whose sessions the last look saw.</summary>
        public IReadOnlyList<string> Devices => devices.Values.Select(device => device.Name).ToList();

        public MicrophoneReading Read()
        {
            try
            {
                Connect();
                var failures = new List<KeyValuePair<string, string>>();
                RefreshDevices(failures);
                TakeCreatedSessions();
                var broken = new List<string>();
                foreach (var device in devices.Values)
                {
                    if (!ListSessions(device, failures)) broken.Add(device.Id);
                }
                // Activated again at the next look: after a restart of the audio service or of a driver the old one may
                // never answer again.
                foreach (var id in broken) RemoveDevice(id);
                ForgetGone();
                var views = ReadSessions();
                LastLook = views;

                var unknown = readFailures.Update(failures, clock.Elapsed.TotalSeconds, out var ignored);
                foreach (var failure in ignored)
                    onProblem($"no longer waiting for it, it has failed for {settings.UnreadableMicrophoneSeconds:0} s: {failure}");
                var problem = unknown.Count == 0 ? null : string.Join("; ", unknown);
                return new MicrophoneReading(MicrophoneUse.PerClaudeProcess(views.Select(view => view.ToCapture()), unknown.Count), problem);
            }
            catch (MicrophoneUnreadableException)
            {
                // Connected again at the next look, for the same reason.
                Disconnect();
                throw;
            }
            catch (Exception unexpected)
            {
                // A mistake of Tysha rather than of Windows. Keep the last answer and say so, never end a dictation for it,
                // and start anew at the next look.
                Disconnect();
                throw new MicrophoneUnreadableException($"the look failed: {Describe(unexpected)}");
            }
        }

        /// <summary>For the diagnosis: every capture device in any state, and which are the default ones.</summary>
        public List<string> DescribeCaptureDevices()
        {
            var lines = new List<string>();
            Connect();
            var defaults = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var role in new[] { DeviceRole.Console, DeviceRole.Communications })
            {
                var hr = enumerator!.GetDefaultAudioEndpoint(DataFlow.Capture, role, out var endpoint);
                if (hr != AudioCodes.Ok || endpoint == null)
                {
                    lines.Add($"no default capture device for {role}, HRESULT {AudioCodes.Hex(hr)}");
                    continue;
                }
                if (endpoint.GetId(out var id) == AudioCodes.Ok && id != null)
                {
                    if (!defaults.TryGetValue(id, out var roles)) defaults[id] = roles = new List<string>();
                    roles.Add(role.ToString().ToLowerInvariant());
                }
                Release(endpoint);
            }

            var result = enumerator!.EnumAudioEndpoints(DataFlow.Capture, DeviceStates.All, out var collection);
            if (result != AudioCodes.Ok || collection == null)
            {
                lines.Add($"cannot list capture devices in any state, HRESULT {AudioCodes.Hex(result)}");
                return lines;
            }
            try
            {
                if (collection.GetCount(out var count) != AudioCodes.Ok) count = 0;
                if (count == 0) lines.Add("no capture devices at all, in any state");
                for (uint i = 0; i < count; i++)
                {
                    if (collection.Item(i, out var endpoint) != AudioCodes.Ok || endpoint == null)
                    {
                        lines.Add($"capture device {i}: cannot be read");
                        continue;
                    }
                    endpoint.GetId(out var id);
                    endpoint.GetState(out var state);
                    var name = FriendlyName(endpoint) ?? "without a name";
                    var isDefault = id != null && defaults.TryGetValue(id, out var roles) ? $", default for {string.Join(" and ", roles)}" : "";
                    lines.Add($"capture device \"{name}\", {DeviceStates.Name(state)}{isDefault}, id {id}");
                    Release(endpoint);
                }
            }
            finally
            {
                Release(collection);
            }
            return lines;
        }

        public void Dispose()
        {
            Disconnect();
            processes.Dispose();
        }

        /// <summary>Lets go of everything Windows gave, so that the next look starts anew. Never throws.</summary>
        private void Disconnect()
        {
            try
            {
                LetGo();
            }
            catch (Exception failure)
            {
                // What could not be given back stays with the garbage collector; the next look starts anew all the same.
                ProblemOnce($"cannot let go of the audio devices: {Describe(failure)}");
                sessions.Clear();
                devices.Clear();
                deviceWatcher = null;
                enumerator = null;
            }
        }

        private void LetGo()
        {
            foreach (var session in sessions.Values.ToList()) Drop(session);
            foreach (var id in devices.Keys.ToList()) RemoveDevice(id);
            while (created.TryDequeue(out var item)) Release(item.Value);
            if (enumerator != null && deviceWatcher != null) enumerator.UnregisterEndpointNotificationCallback(deviceWatcher);
            deviceWatcher = null;
            Release(enumerator);
            enumerator = null;
        }

        private void Connect()
        {
            if (enumerator != null) return;
            try
            {
                enumerator = (IMMDeviceEnumerator)new DeviceEnumeratorObject();
            }
            catch (Exception failure)
            {
                throw new MicrophoneUnreadableException($"cannot reach the audio devices of Windows, {Describe(failure)}");
            }
            var watcher = new DeviceWatcher(onEvent);
            var hr = enumerator.RegisterEndpointNotificationCallback(watcher);
            if (hr == AudioCodes.Ok) deviceWatcher = watcher;
            else ProblemOnce($"no events about microphones that come and go, HRESULT {AudioCodes.Hex(hr)}");
        }

        private void RefreshDevices(List<KeyValuePair<string, string>> failures)
        {
            var hr = enumerator!.EnumAudioEndpoints(DataFlow.Capture, DeviceStates.Active, out var collection);
            if (hr != AudioCodes.Ok || collection == null)
                throw new MicrophoneUnreadableException($"cannot list capture devices, HRESULT {AudioCodes.Hex(hr)}");

            var present = new HashSet<string>(StringComparer.Ordinal);
            try
            {
                hr = collection.GetCount(out var count);
                if (hr != AudioCodes.Ok)
                    throw new MicrophoneUnreadableException($"cannot count capture devices, HRESULT {AudioCodes.Hex(hr)}");
                for (uint i = 0; i < count; i++)
                {
                    hr = collection.Item(i, out var endpoint);
                    if (hr != AudioCodes.Ok || endpoint == null)
                    {
                        failures.Add(Failure($"device {i}", $"cannot read capture device {i}, HRESULT {AudioCodes.Hex(hr)}"));
                        continue;
                    }
                    hr = endpoint.GetId(out var id);
                    if (hr != AudioCodes.Ok || string.IsNullOrEmpty(id))
                    {
                        failures.Add(Failure($"device {i}", $"cannot read the ID of capture device {i}, HRESULT {AudioCodes.Hex(hr)}"));
                        Release(endpoint);
                        continue;
                    }
                    present.Add(id);
                    if (devices.ContainsKey(id)) Release(endpoint);
                    else AddDevice(id, endpoint, failures);
                }
            }
            finally
            {
                Release(collection);
            }

            foreach (var id in devices.Keys.Where(id => !present.Contains(id)).ToList()) RemoveDevice(id);
        }

        /// <summary>Takes over <paramref name="endpoint"/>. A device that fails is tried again at the next look.</summary>
        private void AddDevice(string id, IMMDevice endpoint, List<KeyValuePair<string, string>> failures)
        {
            var name = FriendlyName(endpoint) ?? id;
            var iid = AudioCodes.SessionManager2;
            var hr = endpoint.Activate(ref iid, AudioCodes.AllContexts, IntPtr.Zero, out var instance);
            if (hr != AudioCodes.Ok || !(instance is IAudioSessionManager2 manager))
            {
                failures.Add(Failure(id, $"cannot see the sessions of \"{name}\", HRESULT {AudioCodes.Hex(hr)}"));
                Release(instance);
                Release(endpoint);
                return;
            }

            // Windows sends no news of new sessions until they have been listed and counted once.
            if (manager.GetSessionEnumerator(out var first) == AudioCodes.Ok && first != null)
            {
                first.GetCount(out _);
                Release(first);
            }

            var device = new Device(id, name, endpoint, manager);
            var watcher = new NewSessionWatcher(name, session => created.Enqueue(
                new KeyValuePair<Device, IAudioSessionControl>(device, session)), onEvent);
            hr = manager.RegisterSessionNotification(watcher);
            if (hr == AudioCodes.Ok) device.Watcher = watcher;
            else ProblemOnce($"no events about new sessions on \"{name}\", HRESULT {AudioCodes.Hex(hr)}");
            devices[id] = device;
        }

        private void RemoveDevice(string id)
        {
            var device = devices[id];
            foreach (var session in sessions.Values.Where(session => session.Device == device).ToList()) Drop(session);
            if (device.Watcher != null) device.Manager.UnregisterSessionNotification(device.Watcher);
            Release(device.Manager);
            Release(device.Endpoint);
            devices.Remove(id);
        }

        private void TakeCreatedSessions()
        {
            while (created.TryDequeue(out var item))
            {
                if (devices.TryGetValue(item.Key.Id, out var device) && device == item.Key) Adopt(device, item.Value, fromEvent: true);
                else Release(item.Value);
            }
        }

        /// <returns>False when the device did not answer and must be activated anew.</returns>
        private bool ListSessions(Device device, List<KeyValuePair<string, string>> failures)
        {
            device.Listed = false;
            foreach (var session in sessions.Values) if (session.Device == device) session.Listed = false;

            var hr = device.Manager.GetSessionEnumerator(out var list);
            if (hr != AudioCodes.Ok || list == null)
            {
                failures.Add(Failure(device.Id, $"cannot list the sessions of \"{device.Name}\", HRESULT {AudioCodes.Hex(hr)}"));
                return false;
            }
            try
            {
                hr = list.GetCount(out var count);
                if (hr != AudioCodes.Ok)
                {
                    failures.Add(Failure(device.Id, $"cannot count the sessions of \"{device.Name}\", HRESULT {AudioCodes.Hex(hr)}"));
                    return false;
                }
                var complete = true;
                for (var i = 0; i < count; i++)
                {
                    hr = list.GetSession(i, out var control);
                    if (hr != AudioCodes.Ok || control == null || !Adopt(device, control, fromEvent: false))
                    {
                        if (complete)
                            failures.Add(Failure(device.Id + " session", $"cannot read a session of \"{device.Name}\", HRESULT {AudioCodes.Hex(hr)}"));
                        complete = false;
                    }
                }
                device.Listed = complete;
                return true;
            }
            finally
            {
                Release(list);
            }
        }

        /// <summary>Takes over <paramref name="control"/>.</summary>
        /// <returns>False when it could not be told apart from other sessions.</returns>
        private bool Adopt(Device device, IAudioSessionControl control, bool fromEvent)
        {
            if (!(control is IAudioSessionControl2 control2)
                || control2.GetSessionInstanceIdentifier(out var instance) != AudioCodes.Ok
                || string.IsNullOrEmpty(instance))
            {
                Release(control);
                return false;
            }

            if (sessions.TryGetValue(instance, out var known))
            {
                if (!fromEvent)
                {
                    known.Listed = true;
                    known.FromEvent = false;
                }
                // The same session again: give back this one reference, the kept one stays.
                Release(control);
                return true;
            }

            var session = new Session(instance, device, control2, fromEvent) { Listed = !fromEvent };
            ReadProcessId(session);
            sessions[instance] = session;
            return true;
        }

        private static void ReadProcessId(Session session)
        {
            var hr = session.Control.GetProcessId(out var id);
            if (hr == AudioCodes.Ok || hr == AudioCodes.NoSingleProcess)
            {
                session.ProcessId = id;
                session.IsShared = hr == AudioCodes.NoSingleProcess;
            }
            else
            {
                session.ProcessIdError = hr;
            }
        }

        private void ForgetGone()
        {
            var ended = new HashSet<uint>(processes.ForgetEnded());
            foreach (var session in sessions.Values.ToList())
            {
                var gone =
                    session.Events?.Disconnected == true
                    || (session.ProcessId is uint id && ended.Contains(id))
                    // No longer in the list of its device. One known only from an event stays until it expires: the list
                    // may not show a new session yet, says the documentation of GetSessionEnumerator.
                    || (session.Device.Listed && !session.Listed && (!session.FromEvent || session.Expired));
                if (gone) Drop(session);
            }
        }

        private List<SessionView> ReadSessions()
        {
            var views = new List<SessionView>(sessions.Count);
            foreach (var session in sessions.Values)
            {
                if (session.ProcessId == null) ReadProcessId(session);
                var process = session.ProcessId is uint id ? processes.Identify(id) : null;

                string? problem = null;
                SessionState? state = null;
                var hr = session.Control.GetState(out var raw);
                if (hr == AudioCodes.Ok && raw >= 0 && raw <= 2) state = (SessionState)raw;
                else problem = $"state unknown, HRESULT {AudioCodes.Hex(hr)}, value {raw}";
                if (session.ProcessId == null)
                {
                    problem = $"process unknown, HRESULT {AudioCodes.Hex(session.ProcessIdError)}";
                    ProblemOnce($"cannot tell the process of a session on \"{session.Device.Name}\", HRESULT {AudioCodes.Hex(session.ProcessIdError)}; it does not count");
                }
                else if (process?.OpenError is int error)
                {
                    // Like a process without a name on the Mac: it does not count, and it is asked again at the next look.
                    ProblemOnce($"cannot tell whose is process {session.ProcessId} with a session on \"{session.Device.Name}\", Windows error {error}; it does not count");
                }
                session.Expired = state == SessionState.Expired;

                if (session.Events == null && session.ProcessId != null && (process?.IsClaude == true || watchEverySession))
                    Subscribe(session);

                views.Add(new SessionView(session.Device.Name, session.Instance, process, session.ProcessId, session.IsShared,
                    state, problem, session.FromEvent));
            }
            return views;
        }

        private void Subscribe(Session session)
        {
            var who = $"process {session.ProcessId} on \"{session.Device.Name}\"";
            var events = new SessionEvents(who, onEvent);
            var hr = session.Control.RegisterAudioSessionNotification(events);
            if (hr == AudioCodes.Ok) session.Events = events;
            else ProblemOnce($"no events from the session of {who}, HRESULT {AudioCodes.Hex(hr)}");
        }

        private void Drop(Session session)
        {
            if (session.Events != null) session.Control.UnregisterAudioSessionNotification(session.Events);
            Release(session.Control);
            sessions.Remove(session.Instance);
        }

        private static KeyValuePair<string, string> Failure(string key, string text) => new KeyValuePair<string, string>(key, text);

        private void ProblemOnce(string problem)
        {
            if (reported.Add(problem)) onProblem(problem);
        }

        private static string? FriendlyName(IMMDevice endpoint)
        {
            if (endpoint.OpenPropertyStore(AudioCodes.ReadOnly, out var store) != AudioCodes.Ok || store == null) return null;
            try
            {
                var key = AudioCodes.FriendlyName;
                if (store.GetValue(ref key, out var value) != AudioCodes.Ok) return null;
                try
                {
                    return value.VarType == AudioCodes.StringType && value.Value != IntPtr.Zero ? Marshal.PtrToStringUni(value.Value) : null;
                }
                finally
                {
                    NativeMethods.PropVariantClear(ref value);
                }
            }
            finally
            {
                Release(store);
            }
        }

        private static void Release(object? comObject)
        {
            if (comObject != null && Marshal.IsComObject(comObject)) Marshal.ReleaseComObject(comObject);
        }

        internal static string Describe(Exception failure) =>
            failure is COMException com ? $"HRESULT {AudioCodes.Hex(com.HResult)}" : $"{failure.GetType().Name}: {failure.Message}";
    }

    /// <summary>Windows calls it, from its own threads, when an audio device comes, goes or changes.</summary>
    [ComVisible(true)]
    public sealed class DeviceWatcher : IMMNotificationClient
    {
        private readonly Action<string> onEvent;

        internal DeviceWatcher(Action<string> onEvent)
        {
            this.onEvent = onEvent;
        }

        public int OnDeviceStateChanged(string deviceId, uint newState) =>
            Tell($"{Kind(deviceId)} is now {DeviceStates.Name(newState)}: {deviceId}");

        public int OnDeviceAdded(string deviceId) => Tell($"{Kind(deviceId)} added: {deviceId}");

        public int OnDeviceRemoved(string deviceId) => Tell($"{Kind(deviceId)} removed: {deviceId}");

        public int OnDefaultDeviceChanged(DataFlow flow, DeviceRole role, string? defaultDeviceId) =>
            flow == DataFlow.Capture ? Tell($"the default capture device for {role} is now {defaultDeviceId ?? "none"}") : 0;

        /// <summary>Comes often and tells nothing about who listens.</summary>
        public int OnPropertyValueChanged(string deviceId, PropertyKey key) => 0;

        /// <summary>Endpoint IDs of capture devices begin so, but Microsoft does not promise it: only for the log.</summary>
        private static string Kind(string? id) =>
            id == null ? "a device" : id.StartsWith("{0.0.1.", StringComparison.Ordinal) ? "a capture device"
            : id.StartsWith("{0.0.0.", StringComparison.Ordinal) ? "a playback device" : "a device";

        private int Tell(string what)
        {
            try
            {
                onEvent(what);
            }
            catch
            {
                // Nothing may fly back into Windows.
            }
            return AudioCodes.Ok;
        }
    }

    /// <summary>Windows calls it, from its own threads, when a new session appears on one device.</summary>
    [ComVisible(true)]
    public sealed class NewSessionWatcher : IAudioSessionNotification
    {
        private readonly string device;
        private readonly Action<IAudioSessionControl> onSession;
        private readonly Action<string> onEvent;

        internal NewSessionWatcher(string device, Action<IAudioSessionControl> onSession, Action<string> onEvent)
        {
            this.device = device;
            this.onSession = onSession;
            this.onEvent = onEvent;
        }

        public int OnSessionCreated(IAudioSessionControl session)
        {
            try
            {
                // Read on the looking thread: here Windows may not be asked anything.
                onSession(session);
                onEvent($"new session on \"{device}\"");
            }
            catch
            {
                // Nothing may fly back into Windows.
            }
            return AudioCodes.Ok;
        }
    }

    /// <summary>Windows calls it, from its own threads, when one session changes.</summary>
    [ComVisible(true)]
    public sealed class SessionEvents : IAudioSessionEvents
    {
        private readonly string who;
        private readonly Action<string> onEvent;
        private volatile bool disconnected;

        internal SessionEvents(string who, Action<string> onEvent)
        {
            this.who = who;
            this.onEvent = onEvent;
        }

        public bool Disconnected => disconnected;

        public int OnStateChanged(int state) => Tell($"session of {who} is now {StateName(state)}");

        public int OnSessionDisconnected(int reason)
        {
            disconnected = true;
            return Tell($"session of {who} disconnected: {AudioCodes.DisconnectReason(reason)}");
        }

        public int OnDisplayNameChanged(IntPtr name, IntPtr eventContext) => AudioCodes.Ok;
        public int OnIconPathChanged(IntPtr path, IntPtr eventContext) => AudioCodes.Ok;
        public int OnSimpleVolumeChanged(float volume, int mute, IntPtr eventContext) => AudioCodes.Ok;
        public int OnChannelVolumeChanged(uint channelCount, IntPtr volumes, uint changedChannel, IntPtr eventContext) => AudioCodes.Ok;
        public int OnGroupingParamChanged(IntPtr groupingId, IntPtr eventContext) => AudioCodes.Ok;

        internal static string StateName(int state) => state switch
        {
            0 => "inactive",
            1 => "active",
            2 => "expired",
            _ => $"in state {state}",
        };

        private int Tell(string what)
        {
            try
            {
                onEvent(what);
            }
            catch
            {
                // Nothing may fly back into Windows.
            }
            return AudioCodes.Ok;
        }
    }
}
