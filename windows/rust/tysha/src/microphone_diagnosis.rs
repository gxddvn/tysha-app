//! "microphone state" and "microphone watch": what Tysha sees of the microphone, for the first try on a real Windows in
//! DM-QA-002. Only looks and writes; presses nothing and changes nothing. The same listener as the normal run, so what it sees
//! is what Tysha will see. The same as MicrophoneDiagnosis.cs, with the same lines and exit codes.

use crate::audio_sessions::{AudioSessions, Com, SessionView, describe};
use crate::claude_processes::ClaudeProcesses;
use crate::consent_store::ConsentStore;
use crate::event::Event;
use crate::log;
use crate::microphone_thread::{Callbacks, MicrophoneThread, OnProblem, audio_sessions};
use crate::own_folder;
use std::collections::HashSet;
use std::sync::mpsc::{Sender, channel};
use std::sync::{Arc, Mutex, MutexGuard, OnceLock, PoisonError};
use std::time::{Duration, Instant};
use tysha_core::chromium_process;
use tysha_core::listening_tracker::ListeningChange;
use tysha_core::microphone_listener::{LookSource, MicrophoneUnreadable};
use tysha_core::microphone_use::SessionState;
use tysha_core::settings::Settings;
use tysha_core::watchdog::exit_codes::{FAILED, STOPPED};
use windows::Win32::Foundation::WAIT_OBJECT_0;
use windows::Win32::Security::{CheckTokenMembership, CreateWellKnownSid, PSID, WinBuiltinAdministratorsSid};
use windows::Win32::System::Com::{
    CLSCTX_INPROC_SERVER, CoCreateInstance, CoInitializeSecurity, CoSetProxyBlanket, EOAC_NONE, RPC_C_AUTHN_LEVEL_CALL,
    RPC_C_AUTHN_LEVEL_DEFAULT, RPC_C_IMP_LEVEL_IMPERSONATE,
};
use windows::Win32::System::Console::{CTRL_BREAK_EVENT, CTRL_C_EVENT, SetConsoleCtrlHandler};
use windows::Win32::System::Registry::{HKEY_LOCAL_MACHINE, REG_DWORD, REG_SZ, REG_VALUE_TYPE, RRF_RT_ANY, RegGetValueW};
use windows::Win32::System::SystemInformation::GetLocalTime;
use windows::Win32::System::Threading::{
    GetCurrentProcess, GetCurrentProcessId, INFINITE, IsWow64Process, SetEvent, WaitForMultipleObjects,
};
use windows::Win32::System::Variant::{VARIANT, VT_BSTR, VT_I4, VT_UI4};
use windows::Win32::System::Wmi::{
    IEnumWbemClassObject, IWbemClassObject, IWbemLocator, IWbemServices, WBEM_FLAG_FORWARD_ONLY, WBEM_FLAG_RETURN_IMMEDIATELY,
    WBEM_INFINITE, WbemLocator,
};
use windows::core::{BOOL, BSTR, PCWSTR, w};

/// What the watch has seen, filled by both threads.
#[derive(Default)]
struct Seen {
    /// Both counted by LookSource: launch, event, poll.
    looks: [u32; 3],
    changes: [u32; 3],
    sessions: HashSet<String>,
    claude_sessions: HashSet<String>,
    shared_sessions: HashSet<String>,
    devices: HashSet<String>,
    /// Claude's processes that held a microphone, and what WMI told about each.
    claude_listeners: Vec<(u32, String)>,
    events: u32,
    problems: u32,
    is_listening: bool,
}

type Shared = Arc<Mutex<Seen>>;

fn lock(seen: &Shared) -> MutexGuard<'_, Seen> {
    seen.lock().unwrap_or_else(PoisonError::into_inner)
}

/// `watch` is "microphone watch", for `seconds` or until Ctrl+C; else "microphone state". Returns the exit code.
pub fn run(watch: bool, seconds: Option<u32>) -> i32 {
    let settings = Settings::default();
    let version = tysha_core::VERSION;
    if watch {
        let folder = own_folder::local_app_data().unwrap_or_default().join(settings.name);
        let time = unsafe { GetLocalTime() };
        let file = folder.join(format!(
            "microphone-{:04}-{:02}-{:02}-{:02}{:02}{:02}.log",
            time.wYear, time.wMonth, time.wDay, time.wHour, time.wMinute, time.wSecond
        ));
        if let Err(failure) = log::copy_to(&file) {
            log::write(format!("problem: cannot keep a copy of these lines in {}: {failure}", file.display()));
            return FAILED;
        }
        log::write(format!("Tysha {version} microphone watch: only looks and writes, presses nothing"));
        log::write(format!("a copy of these lines: {}", file.display()));
        log::write(match seconds {
            Some(seconds) => format!("watching for {seconds} s"),
            None => "watching until Ctrl+C".to_string(),
        });
    } else {
        log::write(format!("Tysha {version} microphone state: only looks and writes, presses nothing"));
    }

    let seen = Shared::default();
    let of_problems = seen.clone();
    let problem: OnProblem = Arc::new(move |problem: &str| {
        lock(&of_problems).problems += 1;
        log::write(format!("problem: {problem}"));
    });

    // WMI is asked on this thread too.
    let _com =
        Com::multithreaded().inspect_err(|failure| problem(&format!("cannot reach the COM of Windows: {}", describe(failure))));
    set_security();

    write_system(&settings);
    write_claude_processes(&settings, &problem);

    let mut registry = ConsentStore::new(&settings);
    registry.start(watch);

    let stop = hear_stop();

    let clock = Instant::now();
    let (first_look, first_looked) = channel();
    let of_changes = seen.clone();
    let of_events = seen.clone();
    let callbacks = Callbacks {
        on_change: Box::new(move |change, why| {
            {
                let mut seen = lock(&of_changes);
                count(&mut seen.changes, why);
                seen.is_listening = change == ListeningChange::Started;
            }
            let what = if change == ListeningChange::Started { "started" } else { "stopped" };
            let why = match why {
                LookSource::Launch => "launch",
                LookSource::Event => "event",
                LookSource::Poll => "poll",
            };
            log::write(format!("Claude {what} listening ({why})"));
        }),
        on_visible: Box::new(|visible| {
            log::write(if visible { "the microphone is visible again" } else { "problem: the microphone is not visible" });
        }),
        on_problem: problem.clone(),
        on_event: Some(Box::new(move |time, what| {
            lock(&of_events).events += 1;
            log::write_at(time, format!("event: {what}"));
        })),
        on_first_look: None,
    };
    let mut looked = Looked {
        seen: seen.clone(),
        problem: problem.clone(),
        first_look: Some(first_look),
        described: HashSet::new(),
        last_sessions: String::new(),
    };
    let thread = MicrophoneThread::start(&settings, callbacks, audio_sessions(settings.clone(), true), move |sessions, why| {
        looked.write(sessions, why);
    });
    let thread = match thread {
        Ok(thread) => thread,
        Err(failure) => {
            problem(&format!("cannot start the thread of the microphone: {failure}"));
            return FAILED;
        }
    };

    if first_looked.recv_timeout(Duration::from_secs(30)).is_err() {
        problem("the first look took longer than 30 s");
    }
    if watch {
        let deadline = seconds.map(|seconds| Duration::from_secs(u64::from(seconds)));
        watch_until(stop, deadline, clock, &mut registry);
    }

    drop(thread);
    if watch {
        write_summary(&lock(&seen), clock.elapsed());
        registry.write_summary();
    } else {
        let answer = if lock(&seen).is_listening { "yes" } else { "no" };
        log::write(format!("Claude is listening: {answer}"));
    }
    STOPPED
}

/// Waits for Ctrl+C or the deadline, and looks at the registry each time it changes.
fn watch_until(stop: Option<&Event>, deadline: Option<Duration>, clock: Instant, registry: &mut ConsentStore) {
    loop {
        let wait = match deadline {
            Some(end) => match end.checked_sub(clock.elapsed()) {
                Some(left) => u32::try_from(left.as_millis()).unwrap_or(INFINITE - 1),
                None => break,
            },
            None => INFINITE,
        };
        let changed = registry.changed();
        let handles: Vec<_> = stop.map(Event::handle).into_iter().chain(changed).collect();
        if handles.is_empty() {
            // Nothing to wait for but the time.
            std::thread::sleep(Duration::from_millis(u64::from(wait)));
            continue;
        }
        let which = unsafe { WaitForMultipleObjects(&handles, false, wait) };
        let signalled = which.0.checked_sub(WAIT_OBJECT_0.0).and_then(|index| handles.get(index as usize));
        // The time is over, Ctrl+C, or Windows cannot wait.
        if signalled.is_none() || signalled.copied() != changed {
            break;
        }
        registry.look();
    }
}

static STOP: OnceLock<Event> = OnceLock::new();

unsafe extern "system" fn on_console_control(what: u32) -> BOOL {
    if what != CTRL_C_EVENT && what != CTRL_BREAK_EVENT {
        return false.into();
    }
    if let Some(stop) = STOP.get() {
        // Nothing to do when it fails.
        let _ = unsafe { SetEvent(stop.handle()) };
    }
    true.into()
}

/// The event that Ctrl+C sets. Without a console there is no Ctrl+C to hear.
fn hear_stop() -> Option<&'static Event> {
    let event = Event::new(true).ok()?;
    let stop = STOP.get_or_init(|| event);
    let _ = unsafe { SetConsoleCtrlHandler(Some(on_console_control), true) };
    Some(stop)
}

fn count(counts: &mut [u32; 3], why: LookSource) {
    let [launch, event, poll] = counts;
    match why {
        LookSource::Launch => *launch += 1,
        LookSource::Event => *event += 1,
        LookSource::Poll => *poll += 1,
    }
}

/// What the looking thread writes after each look.
struct Looked {
    seen: Shared,
    problem: OnProblem,
    first_look: Option<Sender<()>>,
    described: HashSet<u32>,
    last_sessions: String,
}

impl Looked {
    fn write(&mut self, sessions: &mut AudioSessions, why: LookSource) {
        self.write_look(sessions, why);
        if let Some(first_look) = self.first_look.take() {
            // The main thread may have stopped waiting.
            let _ = first_look.send(());
        }
    }

    fn write_look(&mut self, sessions: &mut AudioSessions, why: LookSource) {
        count(&mut lock(&self.seen).looks, why);

        if why == LookSource::Launch {
            match sessions.describe_capture_devices() {
                Ok(lines) => lines.iter().for_each(log::write),
                Err(MicrophoneUnreadable(failure)) => {
                    (self.problem)(&format!("cannot describe the capture devices: {failure}"));
                }
            }
        }

        let mut lines = Vec::new();
        for view in sessions.last_look() {
            self.remember(view);
            if let Some(process) = &view.process
                && self.described.insert(process.id)
            {
                log::write(format!("{process}, {}", details(process.id, true)));
            }
            lines.push(line(view));

            if view.is_claude()
                && view.state == Some(SessionState::Active)
                && let Some(listener) = view.process_id
                && !lock(&self.seen).claude_listeners.iter().any(|(id, _)| *id == listener)
            {
                // WMI outside the lock: events from Windows take it too.
                let details = details(listener, false);
                lock(&self.seen).claude_listeners.push((listener, details));
            }
        }

        let devices: Vec<String> = sessions.devices().iter().map(|name| format!("\"{name}\"")).collect();
        let devices = if devices.is_empty() { "none".to_string() } else { devices.join(", ") };
        let sessions = if lines.is_empty() { "; no sessions".to_string() } else { format!("; sessions: {}", lines.join("; ")) };
        let now = format!("active capture devices: {devices}{sessions}");
        if now != self.last_sessions {
            log::write(&now);
            self.last_sessions = now;
        }
    }

    fn remember(&self, view: &SessionView) {
        let mut seen = lock(&self.seen);
        seen.devices.insert(view.device.clone());
        seen.sessions.insert(view.instance.clone());
        if view.is_claude() {
            seen.claude_sessions.insert(view.instance.clone());
        }
        if view.is_shared {
            seen.shared_sessions.insert(view.instance.clone());
        }
    }
}

fn line(view: &SessionView) -> String {
    let state = match view.state {
        Some(SessionState::Inactive) => "inactive",
        Some(SessionState::Active) => "active",
        Some(SessionState::Expired) => "expired",
        None => "unknown",
    };
    let owner = view.process_id.map_or_else(|| "unknown process".to_string(), |id| format!("process {id}"));
    let mut notes = vec![if view.is_claude() { "claude" } else { "not claude" }];
    if view.is_shared {
        notes.push("shared, the process created it");
    }
    if view.from_event {
        notes.push("known from an event only");
    }
    notes.extend(view.problem.as_deref());
    format!("\"{}\": {owner} {state}, {}", view.device, notes.join(", "))
}

fn write_system(settings: &Settings) {
    let version = |name| machine_value(w!(r"SOFTWARE\Microsoft\Windows NT\CurrentVersion"), name).unwrap_or_default();
    log::write(format!(
        "windows: {} {} {}, build {}.{}",
        version(w!("ProductName")),
        version(w!("EditionID")),
        version(w!("DisplayVersion")),
        version(w!("CurrentBuildNumber")),
        version(w!("UBR"))
    ));
    // Tysha in Rust needs no .NET; the line stays the same, so that the two versions can be compared on one computer.
    let framework = machine_value(w!(r"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full"), w!("Release"));
    let is_64_bit_process = cfg!(target_pointer_width = "64");
    let is_64_bit_windows = is_64_bit_process || {
        let mut emulated = BOOL::default();
        unsafe { IsWow64Process(GetCurrentProcess(), &mut emulated) }.is_ok() && emulated.as_bool()
    };
    let bits = |is_64| if is_64 { "64" } else { "32" };
    log::write(format!(
        "processor {}, {}-bit process on {}-bit Windows, .NET Framework release {}",
        std::env::var("PROCESSOR_ARCHITECTURE").unwrap_or_default(),
        bits(is_64_bit_process),
        bits(is_64_bit_windows),
        framework.as_deref().unwrap_or("unknown")
    ));

    let mut processes = ClaudeProcesses::new(settings);
    let own = processes.identify(unsafe { GetCurrentProcessId() });
    let elevated = if is_elevated() { "elevated" } else { "not elevated" };
    log::write(format!("tysha: {own}, {}, {elevated}", details(own.id, false)));
    log::write(format!(
        "claude is known by its package {}, by the folder of such a package, or by %LOCALAPPDATA%\\{}",
        settings.claude_package_families.join(", "),
        settings.claude_folders.join(", ")
    ));
}

/// A text or a number of HKEY_LOCAL_MACHINE as text; None when there is none.
fn machine_value(path: PCWSTR, name: PCWSTR) -> Option<String> {
    let mut kind = REG_VALUE_TYPE::default();
    let mut buffer = [0_u16; 512];
    let mut size = size_of_val(&buffer) as u32;
    let result = unsafe {
        RegGetValueW(
            HKEY_LOCAL_MACHINE,
            path,
            name,
            RRF_RT_ANY,
            Some(&mut kind),
            Some(buffer.as_mut_ptr().cast()),
            Some(&mut size),
        )
    };
    if result.0 != 0 {
        return None;
    }
    if kind == REG_DWORD {
        let [low, high, ..] = buffer;
        return Some((u32::from(high) << 16 | u32::from(low)).to_string());
    }
    let text = buffer.split(|unit| *unit == 0).next().unwrap_or_default();
    (kind == REG_SZ).then(|| String::from_utf16_lossy(text))
}

/// Whether the group of administrators is in use, as WindowsPrincipal.IsInRole tells.
fn is_elevated() -> bool {
    // A SID has at most 68 bytes.
    let mut sid = [0_u32; 17];
    let sid = PSID(sid.as_mut_ptr().cast());
    let mut size = 68;
    let mut member = BOOL::default();
    unsafe {
        CreateWellKnownSid(WinBuiltinAdministratorsSid, None, Some(sid), &mut size).is_ok()
            && CheckTokenMembership(None, sid, &mut member).is_ok()
            && member.as_bool()
    }
}

/// Every claude.exe now, also Claude Code, which must not count.
fn write_claude_processes(settings: &Settings, problem: &OnProblem) {
    let mut processes = ClaudeProcesses::new(settings);
    let mut found = 0;
    let listed = query("SELECT ProcessId, ParentProcessId, CommandLine FROM Win32_Process WHERE Name = 'claude.exe'", |row| {
        let id = number(row, w!("ProcessId")).unwrap_or(0);
        let parent = number(row, w!("ParentProcessId")).map(|parent| parent.to_string()).unwrap_or_default();
        let kind = chromium_process::kind(text(row, w!("CommandLine")).as_deref());
        let kind = kind.unwrap_or_else(|| "command line unknown".to_string());
        log::write(format!("claude.exe now: {}, parent {parent}, {kind}", processes.identify(id)));
        found += 1;
        true
    });
    match listed {
        Ok(()) if found == 0 => log::write("claude.exe now: none"),
        Ok(()) => {}
        Err(failure) => problem(&format!("cannot list the processes called claude.exe: {}", describe(&failure))),
    }
}

/// The parent and the command line, from WMI. Slow, so only once per process.
fn details(id: u32, full: bool) -> String {
    let mut details = None;
    let asked = query(&format!("SELECT ParentProcessId, CommandLine FROM Win32_Process WHERE ProcessId = {id}"), |row| {
        let parent = number(row, w!("ParentProcessId")).map(|parent| parent.to_string()).unwrap_or_default();
        let command_line = text(row, w!("CommandLine"));
        let kind = chromium_process::kind(command_line.as_deref()).unwrap_or_else(|| "unknown".to_string());
        details = Some(if full {
            let command_line = command_line.as_deref().unwrap_or("unknown");
            format!("parent {parent}, kind {kind}, command line {command_line}")
        } else {
            format!("parent {parent}, kind {kind}")
        });
        false
    });
    match asked {
        Ok(()) => details.unwrap_or_else(|| "it ended before WMI could tell more".to_string()),
        Err(failure) => format!("WMI cannot tell more: {}", describe(&failure)),
    }
}

/// Asks WMI of this computer, and gives each row to `row` until it returns false. COM must be ready on this thread.
fn query(question: &str, mut row: impl FnMut(&IWbemClassObject) -> bool) -> windows::core::Result<()> {
    let locator: IWbemLocator = unsafe { CoCreateInstance(&WbemLocator, None, CLSCTX_INPROC_SERVER) }?;
    let none = BSTR::new();
    let services = unsafe { locator.ConnectServer(&BSTR::from(r"root\cimv2"), &none, &none, &none, 0, &none, None) }?;
    allow_to_ask(&services)?;
    let flags = WBEM_FLAG_FORWARD_ONLY | WBEM_FLAG_RETURN_IMMEDIATELY;
    let rows: IEnumWbemClassObject = unsafe { services.ExecQuery(&BSTR::from("WQL"), &BSTR::from(question), flags, None) }?;
    loop {
        let mut next = [None];
        let mut returned = 0;
        unsafe { rows.Next(WBEM_INFINITE, &mut next, &mut returned) }.ok()?;
        let [next] = next;
        match next {
            Some(found) if returned > 0 => {
                if !row(&found) {
                    return Ok(());
                }
            }
            _ => return Ok(()),
        }
    }
}

/// WMI answers only one who lets it act in their name. These two calls are the ones of Microsoft's own example for WMI: the
/// first holds for the whole program, which here is only the diagnosis, the second for the proxy of the one interface.
fn set_security() {
    // Nothing to do when it fails, for example when it was set already: WMI then says itself what it refuses.
    let _ = unsafe {
        CoInitializeSecurity(None, -1, None, None, RPC_C_AUTHN_LEVEL_DEFAULT, RPC_C_IMP_LEVEL_IMPERSONATE, None, EOAC_NONE, None)
    };
}

fn allow_to_ask(services: &IWbemServices) -> windows::core::Result<()> {
    const RPC_C_AUTHN_WINNT: u32 = 10;
    const RPC_C_AUTHZ_NONE: u32 = 0;
    unsafe {
        CoSetProxyBlanket(
            services,
            RPC_C_AUTHN_WINNT,
            RPC_C_AUTHZ_NONE,
            PCWSTR::null(),
            RPC_C_AUTHN_LEVEL_CALL,
            RPC_C_IMP_LEVEL_IMPERSONATE,
            None,
            EOAC_NONE,
        )
    }
}

fn property(row: &IWbemClassObject, name: PCWSTR) -> Option<VARIANT> {
    let mut value = VARIANT::default();
    // The value frees what it holds when dropped.
    unsafe { row.Get(name, 0, &mut value, None, None) }.ok()?;
    Some(value)
}

fn number(row: &IWbemClassObject, name: PCWSTR) -> Option<u32> {
    let value = property(row, name)?;
    // WMI gives an unsigned number of 32 bits as a signed one.
    (value.vt() == VT_I4 || value.vt() == VT_UI4).then(|| unsafe { value.Anonymous.Anonymous.Anonymous.ulVal })
}

fn text(row: &IWbemClassObject, name: PCWSTR) -> Option<String> {
    let value = property(row, name)?;
    (value.vt() == VT_BSTR).then(|| String::from_utf16_lossy(unsafe { &value.Anonymous.Anonymous.Anonymous.bstrVal }))
}

fn write_summary(seen: &Seen, elapsed: Duration) {
    let [launch, event, poll] = seen.looks;
    log::write(format!(
        "summary: watched {:.1} s; looks {}: launch {launch}, event {event}, poll {poll}",
        elapsed.as_secs_f64(),
        launch + event + poll
    ));
    log::write(format!("summary: events from Windows {}", seen.events));
    let [launch, event, poll] = seen.changes;
    log::write(format!(
        "summary: changes {}: after an event {event}, at launch {launch}, found only by the poll {poll}",
        launch + event + poll
    ));
    log::write(format!(
        "summary: devices with sessions {}; sessions seen {}, Claude's {}, shared {}",
        seen.devices.len(),
        seen.sessions.len(),
        seen.claude_sessions.len(),
        seen.shared_sessions.len()
    ));
    let listeners: Vec<String> = seen.claude_listeners.iter().map(|(id, details)| format!("{id} ({details})")).collect();
    let listeners = if listeners.is_empty() { "none".to_string() } else { listeners.join("; ") };
    log::write(format!("summary: Claude's processes that held a microphone: {listeners}"));
    log::write(format!("summary: problems {}", seen.problems));
}
