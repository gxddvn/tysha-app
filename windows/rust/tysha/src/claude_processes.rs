//! Tells whose a process is. The same as ClaudeProcesses.cs.

use crate::own_folder;
use std::collections::HashMap;
use std::fmt;
use tysha_core::settings::{ClaudeMatch, Settings};
use windows::Win32::Foundation::{CloseHandle, ERROR_INSUFFICIENT_BUFFER, ERROR_SUCCESS, FILETIME, HANDLE, SYSTEMTIME};
use windows::Win32::Storage::Packaging::Appx::GetPackageFamilyName;
use windows::Win32::System::Threading::{
    GetExitCodeProcess, GetProcessTimes, OpenProcess, PROCESS_NAME_WIN32, PROCESS_QUERY_LIMITED_INFORMATION,
    QueryFullProcessImageNameW,
};
use windows::Win32::System::Time::{FileTimeToSystemTime, SystemTimeToTzSpecificLocalTime};
use windows::core::PWSTR;

/// GetExitCodeProcess gives this while the process runs.
const STILL_ACTIVE: u32 = 259;

/// What Tysha knows about one process.
#[derive(Clone, Debug)]
pub struct ProcessInfo {
    pub id: u32,
    pub path: Option<String>,
    pub package: Option<String>,
    /// The local time, as the log writes it.
    pub started: Option<String>,
    pub claude: ClaudeMatch,
    /// The error of Windows when the process could not be opened; then nothing else is known.
    pub open_error: Option<u32>,
}

impl ProcessInfo {
    fn new(id: u32) -> Self {
        Self { id, path: None, package: None, started: None, claude: ClaudeMatch::No, open_error: None }
    }

    pub fn is_claude(&self) -> bool {
        self.claude != ClaudeMatch::No
    }
}

impl fmt::Display for ProcessInfo {
    fn fmt(&self, out: &mut fmt::Formatter<'_>) -> fmt::Result {
        if self.id == 0 {
            return out.write_str("process 0, the system");
        }
        if let Some(error) = self.open_error {
            return write!(out, "process {}, cannot be opened: Windows error {error}", self.id);
        }
        let claude = match self.claude {
            ClaudeMatch::ByPackage => "claude by package",
            ClaudeMatch::ByPackageFolder => "claude by the folder of its package",
            ClaudeMatch::ByFolder => "claude by the folder of the old installation",
            ClaudeMatch::No => "not claude",
        };
        write!(
            out,
            "process {}, {claude}, path {}, package {}, started {}",
            self.id,
            self.path.as_deref().unwrap_or("unknown"),
            self.package.as_deref().unwrap_or("none"),
            self.started.as_deref().unwrap_or("unknown")
        )
    }
}

/// An open process, closed when dropped.
struct ProcessHandle(HANDLE);

impl Drop for ProcessHandle {
    fn drop(&mut self) {
        // Nothing to do when it fails.
        let _ = unsafe { CloseHandle(self.0) };
    }
}

/// Asks Windows once per process: the open handle keeps its number from going to another process, until `forget_ended` sees
/// that it has ended. A process that could not be opened is asked again next time, like a process without a name on the Mac.
pub struct ClaudeProcesses {
    settings: Settings,
    local_app_data: Option<String>,
    known: HashMap<u32, (ProcessInfo, Option<ProcessHandle>)>,
}

impl ClaudeProcesses {
    pub fn new(settings: &Settings) -> Self {
        let local_app_data = own_folder::local_app_data().map(|folder| folder.to_string_lossy().into_owned());
        Self { settings: settings.clone(), local_app_data, known: HashMap::new() }
    }

    pub fn identify(&mut self, id: u32) -> ProcessInfo {
        if let Some((info, _)) = self.known.get(&id) {
            return info.clone();
        }
        let (info, handle) = self.read(id);
        if handle.is_some() || id == 0 {
            self.known.insert(id, (info.clone(), handle));
        }
        info
    }

    /// The processes that have ended since the last time.
    pub fn forget_ended(&mut self) -> Vec<u32> {
        let ended: Vec<u32> = self
            .known
            .iter()
            .filter(|(_, (_, handle))| {
                // If Windows cannot tell, it is still alive: forgetting it would only make Tysha ask again. A process that
                // ended with the code 259 looks alive too; its handle then waits until Tysha ends, and nothing worse.
                handle.as_ref().is_some_and(|handle| {
                    let mut code = 0;
                    unsafe { GetExitCodeProcess(handle.0, &mut code) }.is_ok() && code != STILL_ACTIVE
                })
            })
            .map(|(id, _)| *id)
            .collect();
        for id in &ended {
            self.known.remove(id);
        }
        ended
    }

    fn read(&self, id: u32) -> (ProcessInfo, Option<ProcessHandle>) {
        let mut info = ProcessInfo::new(id);
        if id == 0 {
            return (info, None);
        }

        let handle = match unsafe { OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, id) } {
            Ok(handle) => ProcessHandle(handle),
            Err(failure) => {
                info.open_error = Some(win32_code(&failure));
                return (info, None);
            }
        };

        info.path = image_path(handle.0);
        info.package = package(handle.0);

        let (mut creation, mut exit, mut kernel, mut user) =
            (FILETIME::default(), FILETIME::default(), FILETIME::default(), FILETIME::default());
        if unsafe { GetProcessTimes(handle.0, &mut creation, &mut exit, &mut kernel, &mut user) }.is_ok() {
            info.started = local_time(u64::from(creation.dwHighDateTime) << 32 | u64::from(creation.dwLowDateTime));
        }

        info.claude = self.settings.is_claude(info.package.as_deref(), info.path.as_deref(), self.local_app_data.as_deref());
        (info, Some(handle))
    }
}

/// The number that GetLastError gave, from the HRESULT that the `windows` crate made of it.
fn win32_code(failure: &windows::core::Error) -> u32 {
    failure.code().0 as u32 & 0xFFFF
}

fn image_path(process: HANDLE) -> Option<String> {
    // Most paths fit in 1024 characters, the longest in 32767.
    for capacity in [1024_u32, 32768] {
        let mut path = vec![0_u16; capacity as usize];
        let mut size = capacity;
        match unsafe { QueryFullProcessImageNameW(process, PROCESS_NAME_WIN32, PWSTR(path.as_mut_ptr()), &mut size) } {
            Ok(()) => return path.get(..size as usize).map(String::from_utf16_lossy),
            Err(failure) if win32_code(&failure) == ERROR_INSUFFICIENT_BUFFER.0 => {}
            Err(_) => break,
        }
    }
    None
}

/// None for a process without a package.
fn package(process: HANDLE) -> Option<String> {
    let mut name = [0_u16; 256];
    let mut length = name.len() as u32;
    let result = unsafe { GetPackageFamilyName(process, &mut length, Some(PWSTR(name.as_mut_ptr()))) };
    (result == ERROR_SUCCESS).then(|| String::from_utf16_lossy(name.split(|unit| *unit == 0).next().unwrap_or_default()))
}

/// A FILETIME of Windows as the local time of that day, as the log writes it; None when it is no date.
pub fn local_time(file_time: u64) -> Option<String> {
    let file_time = FILETIME { dwLowDateTime: file_time as u32, dwHighDateTime: (file_time >> 32) as u32 };
    let (mut utc, mut local) = (SYSTEMTIME::default(), SYSTEMTIME::default());
    unsafe {
        FileTimeToSystemTime(&file_time, &mut utc).ok()?;
        SystemTimeToTzSpecificLocalTime(None, &utc, &mut local).ok()?;
    }
    Some(format!(
        "{:04}-{:02}-{:02} {:02}:{:02}:{:02}.{:03}",
        local.wYear, local.wMonth, local.wDay, local.wHour, local.wMinute, local.wSecond, local.wMilliseconds
    ))
}
