//! The way Tysha sees the microphone on Windows: the audio sessions of every active capture device (DM-RES-003). The same as
//! AudioSessions.cs with CoreAudio.cs. It never opens an audio stream and never records.
//!
//! Each look takes a fresh list of devices and of their sessions, like the Mac takes a fresh list of processes. Events only
//! say when to look: Windows calls them from its own threads, where nothing may be asked of it.
//!
//! Everything here is called from one thread of the multithreaded apartment (MTA): otherwise Windows sends no news of new
//! sessions. microphone_thread.rs is that thread. The three callbacks at the end are the only code that runs on other threads.

use crate::claude_processes::{ClaudeProcesses, ProcessInfo};
use crate::microphone_thread::{OnEvent, OnProblem};
use std::collections::HashSet;
use std::marker::PhantomData;
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::{Arc, Mutex, MutexGuard, PoisonError};
use std::time::Instant;
use tysha_core::microphone_listener::{IMicrophoneSource, MicrophoneReading, MicrophoneUnreadable};
use tysha_core::microphone_use::{CaptureSession, SessionState, per_claude_process};
use tysha_core::read_failures::ReadFailures;
use tysha_core::settings::Settings;
use windows::Win32::Devices::FunctionDiscovery::PKEY_Device_FriendlyName;
use windows::Win32::Foundation::{PROPERTYKEY, S_OK};
use windows::Win32::Media::Audio::{
    AudioSessionDisconnectReason, AudioSessionState, DEVICE_STATE, DEVICE_STATE_ACTIVE, DEVICE_STATE_DISABLED,
    DEVICE_STATE_NOTPRESENT, DEVICE_STATE_UNPLUGGED, DEVICE_STATEMASK_ALL, EDataFlow, ERole, IAudioSessionControl,
    IAudioSessionControl2, IAudioSessionEvents, IAudioSessionEvents_Impl, IAudioSessionManager2, IAudioSessionNotification,
    IAudioSessionNotification_Impl, IMMDevice, IMMDeviceEnumerator, IMMNotificationClient, IMMNotificationClient_Impl,
    MMDeviceEnumerator, eCapture, eCommunications, eConsole, eMultimedia,
};
use windows::Win32::System::Com::{
    CLSCTX_ALL, COINIT_MULTITHREADED, CoCreateInstance, CoInitializeEx, CoTaskMemFree, CoUninitialize, STGM_READ,
};
use windows::Win32::System::Variant::VT_LPWSTR;
use windows::core::{BOOL, GUID, HRESULT, Interface, PCWSTR, PWSTR, Ref, implement_decl};

/// GetProcessId: several processes share the session, the number is of the one that created it (AUDCLNT_S_NO_SINGLE_PROCESS).
const NO_SINGLE_PROCESS: HRESULT = HRESULT(0x0889000D);

/// This thread in the multithreaded apartment, until dropped. It must be dropped on the same thread, after every object of
/// Windows that the thread has.
pub struct Com(PhantomData<*const ()>);

impl Com {
    pub fn multithreaded() -> windows::core::Result<Self> {
        unsafe { CoInitializeEx(None, COINIT_MULTITHREADED) }.ok()?;
        Ok(Self(PhantomData))
    }
}

impl Drop for Com {
    fn drop(&mut self) {
        unsafe { CoUninitialize() };
    }
}

/// An HRESULT as the log writes it.
pub fn hex(code: HRESULT) -> String {
    format!("0x{:08X}", code.0 as u32)
}

pub fn describe(failure: &windows::core::Error) -> String {
    format!("HRESULT {}", hex(failure.code()))
}

/// What one look saw of one session, with what the diagnosis writes about it.
#[derive(Clone, Debug)]
pub struct SessionView {
    pub device: String,
    pub instance: String,
    pub process: Option<ProcessInfo>,
    pub process_id: Option<u32>,
    pub is_shared: bool,
    pub state: Option<SessionState>,
    /// What could not be read about the session.
    pub problem: Option<String>,
    /// Windows told about it by an event, and no list of sessions has shown it yet.
    pub from_event: bool,
}

impl SessionView {
    pub fn is_claude(&self) -> bool {
        self.process.as_ref().is_some_and(ProcessInfo::is_claude)
    }

    fn to_capture(&self) -> CaptureSession {
        CaptureSession {
            process_id: self.process_id.unwrap_or(0),
            is_claude: self.is_claude(),
            state: self.state,
            is_shared: self.is_shared,
        }
    }
}

struct Device {
    id: String,
    name: String,
    // The manager before the device: fields are released in this order.
    manager: IAudioSessionManager2,
    _endpoint: IMMDevice,
    /// Registered with the manager while it is here.
    watcher: Option<IAudioSessionNotification>,
    /// Where the watcher puts the new sessions.
    inbox: Arc<Inbox>,
    /// Its sessions were listed in this look.
    listed: bool,
}

struct Session {
    instance: String,
    device_id: String,
    device_name: String,
    control: IAudioSessionControl2,
    from_event: bool,
    listed: bool,
    process_id: Option<u32>,
    is_shared: bool,
    process_id_error: HRESULT,
    /// Registered with the control while it is here, and whether Windows has said that the session is disconnected.
    events: Option<(IAudioSessionEvents, Arc<AtomicBool>)>,
    expired: bool,
}

/// Tells each problem once.
struct Problems {
    reported: HashSet<String>,
    on_problem: OnProblem,
}

impl Problems {
    fn once(&mut self, problem: String) {
        if !self.reported.contains(&problem) {
            (self.on_problem)(&problem);
            self.reported.insert(problem);
        }
    }
}

pub struct AudioSessions {
    unreadable_microphone_seconds: f64,
    on_event: OnEvent,
    watch_every_session: bool,
    processes: ClaudeProcesses,
    devices: Vec<Device>,
    sessions: Vec<Session>,
    problems: Problems,
    read_failures: ReadFailures,
    clock: Instant,
    enumerator: Option<IMMDeviceEnumerator>,
    /// Registered with the enumerator while it is here. Windows may not count this reference, so it is kept until Windows
    /// has let go of it.
    device_watcher: Option<IMMNotificationClient>,
    last_look: Vec<SessionView>,
    /// The last field: COM is left after every object of Windows has been released.
    _com: Com,
}

impl AudioSessions {
    /// `on_event` is called from threads of Windows: it must only note what happened and wake the looking thread.
    /// `on_problem` hears what does not stop the look, such as an event that cannot be subscribed to, each text once.
    /// `watch_every_session` subscribes to the events of every session, not only Claude's: for the diagnosis.
    ///
    /// Call it on the thread that will look: it joins that thread to the multithreaded apartment.
    pub fn new(
        settings: &Settings,
        on_event: OnEvent,
        on_problem: OnProblem,
        watch_every_session: bool,
    ) -> windows::core::Result<Self> {
        let com = Com::multithreaded()?;
        Ok(Self {
            unreadable_microphone_seconds: settings.unreadable_microphone_seconds,
            on_event,
            watch_every_session,
            processes: ClaudeProcesses::new(settings),
            devices: Vec::new(),
            sessions: Vec::new(),
            problems: Problems { reported: HashSet::new(), on_problem },
            read_failures: ReadFailures::new(settings.unreadable_microphone_seconds),
            clock: Instant::now(),
            enumerator: None,
            device_watcher: None,
            last_look: Vec::new(),
            _com: com,
        })
    }

    /// Every session of the last look, Claude's and others'.
    pub fn last_look(&self) -> &[SessionView] {
        &self.last_look
    }

    /// The names of the devices whose sessions the last look saw.
    pub fn devices(&self) -> Vec<String> {
        self.devices.iter().map(|device| device.name.clone()).collect()
    }

    fn look(&mut self) -> Result<MicrophoneReading, MicrophoneUnreadable> {
        let enumerator = self.connect()?;
        let mut failures = Vec::new();
        self.refresh_devices(&enumerator, &mut failures)?;
        self.take_created_sessions();
        let mut broken = Vec::new();
        for index in 0..self.devices.len() {
            if let Some(id) = self.list_sessions(index, &mut failures) {
                broken.push(id);
            }
        }
        // Activated again at the next look: after a restart of the audio service or of a driver the old one may never answer
        // again.
        for id in broken {
            self.remove_device(&id);
        }
        self.forget_gone();
        let views = self.read_sessions();
        self.last_look = views;

        let unknown = self.read_failures.update(&failures, self.clock.elapsed().as_secs_f64());
        for failure in &unknown.newly_ignored {
            let seconds = self.unreadable_microphone_seconds;
            (self.problems.on_problem)(&format!("no longer waiting for it, it has failed for {seconds:.0} s: {failure}"));
        }
        let problem = (!unknown.counting.is_empty()).then(|| unknown.counting.join("; "));
        let sessions = self.last_look.iter().map(SessionView::to_capture);
        Ok(MicrophoneReading { claude_processes: per_claude_process(sessions, unknown.counting.len()), problem })
    }

    /// For the diagnosis: every capture device in any state, and which are the default ones.
    pub fn describe_capture_devices(&mut self) -> Result<Vec<String>, MicrophoneUnreadable> {
        let enumerator = self.connect()?;
        let mut lines = Vec::new();
        let mut defaults: Vec<(String, Vec<String>)> = Vec::new();
        for role in [eConsole, eCommunications] {
            let endpoint = match unsafe { enumerator.GetDefaultAudioEndpoint(eCapture, role) } {
                Ok(endpoint) => endpoint,
                Err(failure) => {
                    let code = hex(failure.code());
                    lines.push(format!("no default capture device for {}, HRESULT {code}", role_name(role)));
                    continue;
                }
            };
            if let Some(id) = unsafe { endpoint.GetId() }.ok().and_then(take_string) {
                let role = role_name(role).to_lowercase();
                match defaults.iter_mut().find(|(known, _)| *known == id) {
                    Some((_, roles)) => roles.push(role),
                    None => defaults.push((id, vec![role])),
                }
            }
        }

        let collection = match unsafe { enumerator.EnumAudioEndpoints(eCapture, DEVICE_STATE(DEVICE_STATEMASK_ALL)) } {
            Ok(collection) => collection,
            Err(failure) => {
                lines.push(format!("cannot list capture devices in any state, HRESULT {}", hex(failure.code())));
                return Ok(lines);
            }
        };
        let count = unsafe { collection.GetCount() }.unwrap_or(0);
        if count == 0 {
            lines.push("no capture devices at all, in any state".to_string());
        }
        for index in 0..count {
            let Ok(endpoint) = (unsafe { collection.Item(index) }) else {
                lines.push(format!("capture device {index}: cannot be read"));
                continue;
            };
            let id = unsafe { endpoint.GetId() }.ok().and_then(take_string);
            let state = unsafe { endpoint.GetState() }.unwrap_or(DEVICE_STATE(0));
            let name = friendly_name(&endpoint).unwrap_or_else(|| "without a name".to_string());
            let is_default = id
                .as_ref()
                .and_then(|id| defaults.iter().find(|(known, _)| known == id))
                .map(|(_, roles)| format!(", default for {}", roles.join(" and ")))
                .unwrap_or_default();
            let id = id.unwrap_or_default();
            lines.push(format!("capture device \"{name}\", {}{is_default}, id {id}", state_of_device(state)));
        }
        Ok(lines)
    }

    /// Lets go of everything Windows gave, so that the next look starts anew. Every callback is unregistered before the
    /// object it was registered with is released.
    fn disconnect(&mut self) {
        for session in std::mem::take(&mut self.sessions) {
            let_go_of_session(session);
        }
        for device in std::mem::take(&mut self.devices) {
            let_go_of_device(device);
        }
        if let Some(enumerator) = self.enumerator.take()
            && let Some(watcher) = self.device_watcher.take()
            && unsafe { enumerator.UnregisterEndpointNotificationCallback(&watcher) }.is_err()
        {
            // Windows may still call it: a small object stays in memory rather than being freed under its feet.
            std::mem::forget(watcher);
        }
    }

    fn connect(&mut self) -> Result<IMMDeviceEnumerator, MicrophoneUnreadable> {
        if let Some(enumerator) = &self.enumerator {
            return Ok(enumerator.clone());
        }
        let enumerator: IMMDeviceEnumerator =
            unsafe { CoCreateInstance(&MMDeviceEnumerator, None, CLSCTX_ALL) }.map_err(|failure| {
                MicrophoneUnreadable(format!("cannot reach the audio devices of Windows, {}", describe(&failure)))
            })?;
        let watcher: IMMNotificationClient = DeviceWatcher { on_event: self.on_event.clone() }.into();
        match unsafe { enumerator.RegisterEndpointNotificationCallback(&watcher) } {
            Ok(()) => self.device_watcher = Some(watcher),
            Err(failure) => {
                self.problems.once(format!("no events about microphones that come and go, HRESULT {}", hex(failure.code())))
            }
        }
        self.enumerator = Some(enumerator.clone());
        Ok(enumerator)
    }

    fn refresh_devices(
        &mut self,
        enumerator: &IMMDeviceEnumerator,
        failures: &mut Vec<(String, String)>,
    ) -> Result<(), MicrophoneUnreadable> {
        let unreadable = |what: &str, failure: windows::core::Error| {
            MicrophoneUnreadable(format!("cannot {what} capture devices, HRESULT {}", hex(failure.code())))
        };
        let collection = unsafe { enumerator.EnumAudioEndpoints(eCapture, DEVICE_STATE_ACTIVE) }
            .map_err(|failure| unreadable("list", failure))?;
        let count = unsafe { collection.GetCount() }.map_err(|failure| unreadable("count", failure))?;

        let mut present = HashSet::new();
        for index in 0..count {
            let endpoint = match unsafe { collection.Item(index) } {
                Ok(endpoint) => endpoint,
                Err(failure) => {
                    let text = format!("cannot read capture device {index}, HRESULT {}", hex(failure.code()));
                    failures.push((format!("device {index}"), text));
                    continue;
                }
            };
            let (id, code) = match unsafe { endpoint.GetId() } {
                Ok(id) => (take_string(id).filter(|id| !id.is_empty()), S_OK),
                Err(failure) => (None, failure.code()),
            };
            let Some(id) = id else {
                let text = format!("cannot read the ID of capture device {index}, HRESULT {}", hex(code));
                failures.push((format!("device {index}"), text));
                continue;
            };
            present.insert(id.clone());
            if !self.devices.iter().any(|device| device.id == id) {
                self.add_device(id, endpoint, failures);
            }
        }

        let gone: Vec<String> = self.devices.iter().map(|device| device.id.clone()).filter(|id| !present.contains(id)).collect();
        for id in gone {
            self.remove_device(&id);
        }
        Ok(())
    }

    /// A device that fails is tried again at the next look.
    fn add_device(&mut self, id: String, endpoint: IMMDevice, failures: &mut Vec<(String, String)>) {
        let name = friendly_name(&endpoint).unwrap_or_else(|| id.clone());
        let manager: IAudioSessionManager2 = match unsafe { endpoint.Activate(CLSCTX_ALL, None) } {
            Ok(manager) => manager,
            Err(failure) => {
                let text = format!("cannot see the sessions of \"{name}\", HRESULT {}", hex(failure.code()));
                failures.push((id, text));
                return;
            }
        };

        // Windows sends no news of new sessions until they have been listed and counted once.
        if let Ok(first) = unsafe { manager.GetSessionEnumerator() } {
            let _ = unsafe { first.GetCount() };
        }

        let inbox = Arc::new(Inbox::default());
        let watcher: IAudioSessionNotification =
            NewSessionWatcher { device: name.clone(), inbox: inbox.clone(), on_event: self.on_event.clone() }.into();
        let watcher = match unsafe { manager.RegisterSessionNotification(&watcher) } {
            Ok(()) => Some(watcher),
            Err(failure) => {
                self.problems.once(format!("no events about new sessions on \"{name}\", HRESULT {}", hex(failure.code())));
                None
            }
        };
        self.devices.push(Device { id, name, manager, _endpoint: endpoint, watcher, inbox, listed: false });
    }

    fn remove_device(&mut self, id: &str) {
        let (dropped, kept): (Vec<_>, Vec<_>) =
            std::mem::take(&mut self.sessions).into_iter().partition(|session| session.device_id == id);
        self.sessions = kept;
        for session in dropped {
            let_go_of_session(session);
        }
        if let Some(index) = self.devices.iter().position(|device| device.id == id) {
            let_go_of_device(self.devices.remove(index));
        }
    }

    fn take_created_sessions(&mut self) {
        let created: Vec<(String, String, Vec<IAudioSessionControl>)> =
            self.devices.iter().map(|device| (device.id.clone(), device.name.clone(), device.inbox.take())).collect();
        for (id, name, controls) in created {
            for control in controls {
                self.adopt(&id, &name, control, true);
            }
        }
    }

    /// The ID of the device when it did not answer and must be activated anew.
    fn list_sessions(&mut self, index: usize, failures: &mut Vec<(String, String)>) -> Option<String> {
        let device = self.devices.get_mut(index)?;
        device.listed = false;
        let (id, name, manager) = (device.id.clone(), device.name.clone(), device.manager.clone());
        for session in self.sessions.iter_mut().filter(|session| session.device_id == id) {
            session.listed = false;
        }

        let list = match unsafe { manager.GetSessionEnumerator() } {
            Ok(list) => list,
            Err(failure) => {
                let text = format!("cannot list the sessions of \"{name}\", HRESULT {}", hex(failure.code()));
                failures.push((id.clone(), text));
                return Some(id);
            }
        };
        let count = match unsafe { list.GetCount() } {
            Ok(count) => count,
            Err(failure) => {
                let text = format!("cannot count the sessions of \"{name}\", HRESULT {}", hex(failure.code()));
                failures.push((id.clone(), text));
                return Some(id);
            }
        };
        let mut complete = true;
        for number in 0..count {
            let failed = match unsafe { list.GetSession(number) } {
                Ok(control) => (!self.adopt(&id, &name, control, false)).then_some(S_OK),
                Err(failure) => Some(failure.code()),
            };
            if let Some(code) = failed {
                if complete {
                    let text = format!("cannot read a session of \"{name}\", HRESULT {}", hex(code));
                    failures.push((format!("{id} session"), text));
                }
                complete = false;
            }
        }
        if let Some(device) = self.devices.get_mut(index) {
            device.listed = complete;
        }
        None
    }

    /// False when the session could not be told apart from other sessions.
    fn adopt(&mut self, device_id: &str, device_name: &str, control: IAudioSessionControl, from_event: bool) -> bool {
        let Ok(control) = control.cast::<IAudioSessionControl2>() else { return false };
        let instance = unsafe { control.GetSessionInstanceIdentifier() }.ok().and_then(take_string);
        let Some(instance) = instance.filter(|instance| !instance.is_empty()) else { return false };

        if let Some(known) = self.sessions.iter_mut().find(|session| session.instance == instance) {
            // The same session again: this reference is released, the kept one stays.
            if !from_event {
                known.listed = true;
                known.from_event = false;
            }
            return true;
        }

        let mut session = Session {
            instance,
            device_id: device_id.to_string(),
            device_name: device_name.to_string(),
            control,
            from_event,
            listed: !from_event,
            process_id: None,
            is_shared: false,
            process_id_error: S_OK,
            events: None,
            expired: false,
        };
        read_process_id(&mut session);
        self.sessions.push(session);
        true
    }

    fn forget_gone(&mut self) {
        let ended = self.processes.forget_ended();
        let (gone, kept): (Vec<_>, Vec<_>) = std::mem::take(&mut self.sessions).into_iter().partition(|session| {
            let device_listed = self.devices.iter().any(|device| device.id == session.device_id && device.listed);
            session.events.as_ref().is_some_and(|(_, disconnected)| disconnected.load(Ordering::SeqCst))
                || session.process_id.is_some_and(|id| ended.contains(&id))
                // No longer in the list of its device. One known only from an event stays until it expires: the list may not
                // show a new session yet, says the documentation of GetSessionEnumerator.
                || (device_listed && !session.listed && (!session.from_event || session.expired))
        });
        self.sessions = kept;
        for session in gone {
            let_go_of_session(session);
        }
    }

    fn read_sessions(&mut self) -> Vec<SessionView> {
        let mut views = Vec::with_capacity(self.sessions.len());
        for session in &mut self.sessions {
            if session.process_id.is_none() {
                read_process_id(session);
            }
            let process = session.process_id.map(|id| self.processes.identify(id));

            let mut problem = None;
            let mut state = None;
            // Through the table of methods: the message names the value, also when Windows says it failed.
            let mut raw = AudioSessionState(0);
            let code = unsafe { (Interface::vtable(&session.control).base__.GetState)(session.control.as_raw(), &mut raw) };
            match (code, raw.0) {
                (S_OK, 0) => state = Some(SessionState::Inactive),
                (S_OK, 1) => state = Some(SessionState::Active),
                (S_OK, 2) => state = Some(SessionState::Expired),
                _ => problem = Some(format!("state unknown, HRESULT {}, value {}", hex(code), raw.0)),
            }
            let device = &session.device_name;
            match (session.process_id, process.as_ref().and_then(|process| process.open_error)) {
                (None, _) => {
                    let code = hex(session.process_id_error);
                    problem = Some(format!("process unknown, HRESULT {code}"));
                    self.problems
                        .once(format!("cannot tell the process of a session on \"{device}\", HRESULT {code}; it does not count"));
                }
                // Like a process without a name on the Mac: it does not count, and it is asked again at the next look.
                (Some(id), Some(error)) => self.problems.once(format!(
                    "cannot tell whose is process {id} with a session on \"{device}\", Windows error {error}; it does not count"
                )),
                (Some(_), None) => {}
            }
            session.expired = state == Some(SessionState::Expired);

            let is_claude = process.as_ref().is_some_and(ProcessInfo::is_claude);
            if session.events.is_none()
                && let Some(id) = session.process_id
                && (is_claude || self.watch_every_session)
            {
                subscribe(session, id, &self.on_event, &mut self.problems);
            }

            views.push(SessionView {
                device: session.device_name.clone(),
                instance: session.instance.clone(),
                process,
                process_id: session.process_id,
                is_shared: session.is_shared,
                state,
                problem,
                from_event: session.from_event,
            });
        }
        views
    }
}

impl IMicrophoneSource for AudioSessions {
    fn read(&mut self) -> Result<MicrophoneReading, MicrophoneUnreadable> {
        let reading = self.look();
        if reading.is_err() {
            // Connected again at the next look, for the same reason as a device is activated again.
            self.disconnect();
        }
        reading
    }
}

impl Drop for AudioSessions {
    fn drop(&mut self) {
        self.disconnect();
    }
}

fn subscribe(session: &mut Session, process_id: u32, on_event: &OnEvent, problems: &mut Problems) {
    let who = format!("process {process_id} on \"{}\"", session.device_name);
    let disconnected = Arc::new(AtomicBool::new(false));
    let events: IAudioSessionEvents =
        SessionEvents { who: who.clone(), on_event: on_event.clone(), disconnected: disconnected.clone() }.into();
    match unsafe { session.control.RegisterAudioSessionNotification(&events) } {
        Ok(()) => session.events = Some((events, disconnected)),
        Err(failure) => problems.once(format!("no events from the session of {who}, HRESULT {}", hex(failure.code()))),
    }
}

/// Unsubscribes, then releases the session.
fn let_go_of_session(session: Session) {
    if let Some((events, _)) = session.events
        && unsafe { session.control.UnregisterAudioSessionNotification(&events) }.is_err()
    {
        // Windows may still call it: a small object stays in memory rather than being freed under its feet.
        std::mem::forget(events);
    }
}

/// Unsubscribes, releases the new sessions that nobody has taken, then releases the device. Its sessions are gone already.
fn let_go_of_device(device: Device) {
    if let Some(watcher) = device.watcher
        && unsafe { device.manager.UnregisterSessionNotification(&watcher) }.is_err()
    {
        std::mem::forget(watcher);
    }
    drop(device.inbox.close());
}

fn read_process_id(session: &mut Session) {
    // Through the table of methods: AUDCLNT_S_NO_SINGLE_PROCESS is a success code, which GetProcessId of the `windows` crate
    // does not tell from S_OK.
    let mut id = 0;
    let code = unsafe { (Interface::vtable(&session.control).GetProcessId)(session.control.as_raw(), &mut id) };
    if code == S_OK || code == NO_SINGLE_PROCESS {
        session.process_id = Some(id);
        session.is_shared = code == NO_SINGLE_PROCESS;
    } else {
        session.process_id_error = code;
    }
}

/// Takes a string that Windows has allocated for Tysha, and frees it.
fn take_string(text: PWSTR) -> Option<String> {
    if text.is_null() {
        return None;
    }
    let copy = String::from_utf16_lossy(unsafe { text.as_wide() });
    unsafe { CoTaskMemFree(Some(text.0.cast_const().cast())) };
    Some(copy)
}

/// A string that Windows lends to a callback; None when there is none.
fn borrowed_string(text: &PCWSTR) -> Option<String> {
    (!text.is_null()).then(|| String::from_utf16_lossy(unsafe { text.as_wide() }))
}

fn friendly_name(endpoint: &IMMDevice) -> Option<String> {
    let store = unsafe { endpoint.OpenPropertyStore(STGM_READ) }.ok()?;
    // The value frees its string itself when dropped.
    let value = unsafe { store.GetValue(&PKEY_Device_FriendlyName) }.ok()?;
    if value.vt() != VT_LPWSTR {
        return None;
    }
    let text = unsafe { value.Anonymous.Anonymous.Anonymous.pwszVal };
    (!text.is_null()).then(|| String::from_utf16_lossy(unsafe { text.as_wide() }))
}

fn role_name(role: ERole) -> String {
    match role {
        role if role == eConsole => "Console".to_string(),
        role if role == eMultimedia => "Multimedia".to_string(),
        role if role == eCommunications => "Communications".to_string(),
        other => other.0.to_string(),
    }
}

fn state_of_device(state: DEVICE_STATE) -> String {
    match state {
        DEVICE_STATE_ACTIVE => "active".to_string(),
        DEVICE_STATE_DISABLED => "disabled".to_string(),
        DEVICE_STATE_NOTPRESENT => "not present".to_string(),
        DEVICE_STATE_UNPLUGGED => "unplugged".to_string(),
        other => format!("state {}", other.0),
    }
}

fn state_of_session(state: AudioSessionState) -> String {
    match state.0 {
        0 => "inactive".to_string(),
        1 => "active".to_string(),
        2 => "expired".to_string(),
        other => format!("in state {other}"),
    }
}

fn disconnect_reason(reason: AudioSessionDisconnectReason) -> String {
    match reason.0 {
        0 => "the device was removed".to_string(),
        1 => "the audio service stopped".to_string(),
        2 => "the format changed".to_string(),
        3 => "the user logged off".to_string(),
        4 => "the remote session was disconnected".to_string(),
        5 => "another app took the device for itself".to_string(),
        other => format!("reason {other}"),
    }
}

/// A new session on its way from a thread of Windows to the looking thread.
struct Created(IAudioSessionControl);

// Both threads are in the multithreaded apartment, where an interface may be passed on as it is, and counting the references
// of an object of Core Audio is safe from any thread. Only the looking thread asks the session anything.
unsafe impl Send for Created {}

/// The new sessions of one device. Closed when the device goes, so that a late call of Windows keeps nothing.
struct Inbox(Mutex<Option<Vec<Created>>>);

impl Default for Inbox {
    fn default() -> Self {
        Self(Mutex::new(Some(Vec::new())))
    }
}

impl Inbox {
    fn lock(&self) -> MutexGuard<'_, Option<Vec<Created>>> {
        self.0.lock().unwrap_or_else(PoisonError::into_inner)
    }

    fn put(&self, control: IAudioSessionControl) {
        if let Some(created) = self.lock().as_mut() {
            created.push(Created(control));
        }
    }

    fn take(&self) -> Vec<IAudioSessionControl> {
        let created = self.lock().as_mut().map(std::mem::take).unwrap_or_default();
        created.into_iter().map(|one| one.0).collect()
    }

    fn close(&self) -> Vec<IAudioSessionControl> {
        let created = self.lock().take().unwrap_or_default();
        created.into_iter().map(|one| one.0).collect()
    }
}

// The three callbacks. Windows calls them from its own threads, maybe several at once, so their fields are Send and Sync.
// They only note what happened: they ask Windows nothing, and they never register or unregister.

/// Windows calls it when an audio device comes, goes or changes.
struct DeviceWatcher {
    on_event: OnEvent,
}

implement_decl! {
    impl DeviceWatcher as DeviceWatcher_Impl: [IMMNotificationClient]
}

impl DeviceWatcher {
    fn tell(&self, what: String) -> windows::core::Result<()> {
        (self.on_event)(&what);
        Ok(())
    }
}

/// Endpoint IDs of capture devices begin so, but Microsoft does not promise it: only for the log.
fn kind_of_device(id: Option<&str>) -> &'static str {
    match id {
        Some(id) if id.starts_with("{0.0.1.") => "a capture device",
        Some(id) if id.starts_with("{0.0.0.") => "a playback device",
        _ => "a device",
    }
}

impl IMMNotificationClient_Impl for DeviceWatcher_Impl {
    fn OnDeviceStateChanged(&self, id: &PCWSTR, state: DEVICE_STATE) -> windows::core::Result<()> {
        let id = borrowed_string(id);
        let kind = kind_of_device(id.as_deref());
        self.tell(format!("{kind} is now {}: {}", state_of_device(state), id.unwrap_or_default()))
    }

    fn OnDeviceAdded(&self, id: &PCWSTR) -> windows::core::Result<()> {
        let id = borrowed_string(id);
        let kind = kind_of_device(id.as_deref());
        self.tell(format!("{kind} added: {}", id.unwrap_or_default()))
    }

    fn OnDeviceRemoved(&self, id: &PCWSTR) -> windows::core::Result<()> {
        let id = borrowed_string(id);
        let kind = kind_of_device(id.as_deref());
        self.tell(format!("{kind} removed: {}", id.unwrap_or_default()))
    }

    fn OnDefaultDeviceChanged(&self, flow: EDataFlow, role: ERole, id: &PCWSTR) -> windows::core::Result<()> {
        if flow != eCapture {
            return Ok(());
        }
        let id = borrowed_string(id).unwrap_or_else(|| "none".to_string());
        self.tell(format!("the default capture device for {} is now {id}", role_name(role)))
    }

    /// Comes often and tells nothing about who listens.
    fn OnPropertyValueChanged(&self, _id: &PCWSTR, _key: &PROPERTYKEY) -> windows::core::Result<()> {
        Ok(())
    }
}

/// Windows calls it when a new session appears on one device.
struct NewSessionWatcher {
    device: String,
    inbox: Arc<Inbox>,
    on_event: OnEvent,
}

implement_decl! {
    impl NewSessionWatcher as NewSessionWatcher_Impl: [IAudioSessionNotification]
}

impl IAudioSessionNotification_Impl for NewSessionWatcher_Impl {
    fn OnSessionCreated(&self, session: Ref<IAudioSessionControl>) -> windows::core::Result<()> {
        // Read on the looking thread: here Windows may not be asked anything.
        if let Some(session) = session.cloned() {
            self.inbox.put(session);
        }
        (self.on_event)(&format!("new session on \"{}\"", self.device));
        Ok(())
    }
}

/// Windows calls it when one session changes.
struct SessionEvents {
    who: String,
    on_event: OnEvent,
    disconnected: Arc<AtomicBool>,
}

implement_decl! {
    impl SessionEvents as SessionEvents_Impl: [IAudioSessionEvents]
}

impl IAudioSessionEvents_Impl for SessionEvents_Impl {
    fn OnDisplayNameChanged(&self, _name: &PCWSTR, _context: *const GUID) -> windows::core::Result<()> {
        Ok(())
    }

    fn OnIconPathChanged(&self, _path: &PCWSTR, _context: *const GUID) -> windows::core::Result<()> {
        Ok(())
    }

    fn OnSimpleVolumeChanged(&self, _volume: f32, _mute: BOOL, _context: *const GUID) -> windows::core::Result<()> {
        Ok(())
    }

    fn OnChannelVolumeChanged(
        &self,
        _count: u32,
        _volumes: *const f32,
        _changed: u32,
        _context: *const GUID,
    ) -> windows::core::Result<()> {
        Ok(())
    }

    fn OnGroupingParamChanged(&self, _grouping: *const GUID, _context: *const GUID) -> windows::core::Result<()> {
        Ok(())
    }

    fn OnStateChanged(&self, state: AudioSessionState) -> windows::core::Result<()> {
        (self.on_event)(&format!("session of {} is now {}", self.who, state_of_session(state)));
        Ok(())
    }

    fn OnSessionDisconnected(&self, reason: AudioSessionDisconnectReason) -> windows::core::Result<()> {
        self.disconnected.store(true, Ordering::SeqCst);
        (self.on_event)(&format!("session of {} disconnected: {}", self.who, disconnect_reason(reason)));
        Ok(())
    }
}
