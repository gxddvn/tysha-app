//! The other way to see the microphone, only for the diagnosis: Windows keeps, for each app, when it last started and
//! stopped using the microphone, and LastUsedTimeStop is 0 while it uses it. Microsoft does not describe it, and it shows
//! apps rather than processes (DM-RES-003). The diagnosis writes every change next to the sessions, so that one try on a real
//! Windows shows whether this way would be needed and fast enough. The same as ConsentStore.cs, see docs/specs/DM-CORE-005.md.

use crate::claude_processes::local_time;
use crate::log;
use crate::own_folder;
use tysha_core::settings::{ClaudeMatch, Settings};
use windows::Win32::Foundation::{CloseHandle, ERROR_FILE_NOT_FOUND, ERROR_SUCCESS, HANDLE};
use windows::Win32::System::Registry::{
    HKEY, HKEY_CURRENT_USER, KEY_READ, REG_NOTIFY_CHANGE_LAST_SET, REG_NOTIFY_CHANGE_NAME, REG_QWORD, REG_VALUE_TYPE,
    RegCloseKey, RegEnumKeyExW, RegNotifyChangeKeyValue, RegOpenKeyExW, RegQueryValueExW,
};
use windows::Win32::System::Threading::CreateEventW;
use windows::core::{HSTRING, PWSTR, w};

const KEY_PATH: &str = r"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone";
const NON_PACKAGED: &str = "NonPackaged";

/// An event of Windows, closed when dropped.
pub struct Event(HANDLE);

// A handle of an event may be used from any thread.
unsafe impl Send for Event {}
unsafe impl Sync for Event {}

impl Event {
    pub fn new(stays_set: bool) -> windows::core::Result<Self> {
        unsafe { CreateEventW(None, stays_set, false, None) }.map(Self)
    }

    pub fn handle(&self) -> HANDLE {
        self.0
    }
}

impl Drop for Event {
    fn drop(&mut self) {
        let _ = unsafe { CloseHandle(self.0) };
    }
}

/// A key of the registry, closed when dropped.
struct Key(HKEY);

impl Key {
    /// The error is the number of Windows.
    fn open(parent: HKEY, path: &str) -> Result<Self, u32> {
        let mut key = HKEY::default();
        let result = unsafe { RegOpenKeyExW(parent, &HSTRING::from(path), None, KEY_READ, &mut key) };
        if result == ERROR_SUCCESS { Ok(Self(key)) } else { Err(result.0) }
    }

    fn subkey_names(&self) -> Vec<String> {
        let mut names = Vec::new();
        // The name of a key has at most 255 characters.
        let mut name = [0_u16; 256];
        for index in 0.. {
            let mut length = name.len() as u32;
            let result =
                unsafe { RegEnumKeyExW(self.0, index, Some(PWSTR(name.as_mut_ptr())), &mut length, None, None, None, None) };
            if result != ERROR_SUCCESS {
                break;
            }
            names.extend(name.get(..length as usize).map(String::from_utf16_lossy));
        }
        names
    }

    /// None when there is no such value or it is not a 64-bit number.
    fn number(&self, name: windows::core::PCWSTR) -> Option<i64> {
        let mut kind = REG_VALUE_TYPE::default();
        let mut value = 0_i64;
        let mut size = size_of::<i64>() as u32;
        let result =
            unsafe { RegQueryValueExW(self.0, name, None, Some(&mut kind), Some((&raw mut value).cast()), Some(&mut size)) };
        (result == ERROR_SUCCESS && kind == REG_QWORD && size as usize == size_of::<i64>()).then_some(value)
    }
}

impl Drop for Key {
    fn drop(&mut self) {
        let _ = unsafe { RegCloseKey(self.0) };
    }
}

/// When an app last started and last stopped using the microphone.
type Times = (Option<i64>, Option<i64>);

pub struct ConsentStore {
    settings: Settings,
    local_app_data: Option<String>,
    // The key before the event: closing it ends the watch.
    key: Option<Key>,
    changed: Option<Event>,
    last: Vec<(String, Times)>,
    claude_changes: u32,
}

impl ConsentStore {
    pub fn new(settings: &Settings) -> Self {
        let local_app_data = own_folder::local_app_data().map(|folder| folder.to_string_lossy().into_owned());
        Self { settings: settings.clone(), local_app_data, key: None, changed: None, last: Vec::new(), claude_changes: 0 }
    }

    /// Signalled when something below the key has changed; None when it is not watched.
    pub fn changed(&self) -> Option<HANDLE> {
        self.changed.as_ref().map(Event::handle)
    }

    pub fn start(&mut self, watch: bool) {
        match Key::open(HKEY_CURRENT_USER, KEY_PATH) {
            Ok(key) => self.key = Some(key),
            Err(error) if error == ERROR_FILE_NOT_FOUND.0 => {
                return log::write(format!("registry: no HKCU\\{KEY_PATH}"));
            }
            Err(error) => return log::write(format!("registry: cannot open HKCU\\{KEY_PATH}: Windows error {error}")),
        }

        if watch {
            // Before reading, so that no change between the two is missed.
            match Event::new(false) {
                Ok(changed) => self.changed = Some(changed),
                Err(failure) => log::write(format!(
                    "problem: registry changes cannot be watched, Windows error {}",
                    failure.code().0 as u32 & 0xFFFF
                )),
            }
            self.arm();
        }
        self.last = self.read_all();
        let mut claude = 0;
        for (name, times) in &self.last {
            if !self.is_claude(name) {
                continue;
            }
            claude += 1;
            log::write(format!("registry: {name} (claude) {}", describe(*times)));
        }
        log::write(format!("registry: {} apps have used the microphone, {claude} of them Claude", self.last.len()));
    }

    /// After `changed`: writes what changed and watches again, because Windows tells only once.
    pub fn look(&mut self) {
        if self.key.is_none() {
            return;
        }
        self.arm();
        let now = self.read_all();
        for (name, times) in &now {
            if self.last.iter().any(|(before, old)| before.to_lowercase() == name.to_lowercase() && old == times) {
                continue;
            }
            let claude = self.is_claude(name);
            if claude {
                self.claude_changes += 1;
            }
            let mark = if claude { " (claude)" } else { "" };
            log::write(format!("registry: {name}{mark} {}", describe(*times)));
        }
        self.last = now;
    }

    pub fn write_summary(&self) {
        log::write(match self.key {
            None => "summary: the registry was not watched".to_string(),
            Some(_) => format!("summary: registry changes of Claude's keys {}", self.claude_changes),
        });
    }

    fn arm(&self) {
        let (Some(key), Some(changed)) = (&self.key, &self.changed) else { return };
        let filter = REG_NOTIFY_CHANGE_NAME | REG_NOTIFY_CHANGE_LAST_SET;
        let result = unsafe { RegNotifyChangeKeyValue(key.0, true, filter, Some(changed.handle()), true) };
        if result != ERROR_SUCCESS {
            log::write(format!("problem: registry changes cannot be watched, Windows error {}", result.0));
        }
    }

    fn is_claude(&self, name: &str) -> bool {
        let (package, path) = if name.contains('\\') { (None, Some(name)) } else { (Some(name), None) };
        self.settings.is_claude(package, path, self.local_app_data.as_deref()) != ClaudeMatch::No
    }

    /// Apps with a package by their package name; others by their path, which Windows writes with # for \.
    fn read_all(&self) -> Vec<(String, Times)> {
        let mut all: Vec<(String, Times)> = Vec::new();
        let mut put = |name: String, times: Times| {
            let lower = name.to_lowercase();
            match all.iter_mut().find(|(known, _)| known.to_lowercase() == lower) {
                Some((_, known)) => *known = times,
                None => all.push((name, times)),
            }
        };
        let Some(key) = &self.key else { return all };
        for name in key.subkey_names() {
            if name.to_lowercase() == NON_PACKAGED.to_lowercase() {
                let Ok(other) = Key::open(key.0, &name) else { continue };
                for path in other.subkey_names() {
                    put(path.replace('#', "\\"), times(&other, &path));
                }
            } else {
                let times = times(key, &name);
                put(name, times);
            }
        }
        all
    }
}

fn times(parent: &Key, name: &str) -> Times {
    match Key::open(parent.0, name) {
        Ok(app) => (app.number(w!("LastUsedTimeStart")), app.number(w!("LastUsedTimeStop"))),
        Err(_) => (None, None),
    }
}

fn describe((started, stopped): Times) -> String {
    let time = |value: Option<i64>| match value {
        Some(time) if time > 0 => local_time(time as u64).unwrap_or_else(|| time.to_string()),
        Some(other) => other.to_string(),
        None => "none".to_string(),
    };
    let in_use = if stopped == Some(0) { ", in use now" } else { "" };
    format!("last started {}, last stopped {}{in_use}", time(started), time(stopped))
}
