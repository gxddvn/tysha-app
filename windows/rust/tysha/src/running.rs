//! Whether Tysha runs, how to ask it to stop, and how to start it: for the installation, the watchdog and Tysha itself
//! (DM-APP-006). The same as Running.cs.

use crate::event::Event;
use std::path::Path;
use tysha_core::settings::Settings;
use windows::Win32::Foundation::{CloseHandle, ERROR_ACCESS_DENIED, HANDLE};
use windows::Win32::System::Threading::{
    CREATE_NO_WINDOW, CreateProcessW, GetExitCodeProcess, OpenMutexW, PROCESS_CREATION_FLAGS, PROCESS_INFORMATION, STARTUPINFOW,
    SYNCHRONIZATION_SYNCHRONIZE,
};
use windows::core::{HSTRING, PWSTR, Result};

/// Whether Tysha or its watchdog runs. The mutexes are only opened, never taken: a Tysha that is just starting must not think
/// that another one is there.
pub fn is_any(settings: &Settings) -> bool {
    is_tysha(settings) || exists(settings.watchdog_mutex_name)
}

/// Tysha itself, not only its watchdog.
pub fn is_tysha(settings: &Settings) -> bool {
    exists(settings.mutex_name)
}

/// Set by whoever wants Tysha and its watchdog to stop, as launchctl bootout on the Mac: the installation and the removal,
/// and the watchdog when it is asked to stop. Tysha then does what it does on taskkill. A message to its window would do the
/// same, but Tysha.exe must not be able to post one (core/tests/program_boundary.rs).
pub fn stop_event(settings: &Settings) -> Result<Event> {
    Event::named(settings.stop_event_name)
}

fn exists(name: &str) -> bool {
    // SAFETY: only asks for a handle and closes it.
    unsafe {
        match OpenMutexW(SYNCHRONIZATION_SYNCHRONIZE, false, &HSTRING::from(name)) {
            Ok(mutex) => {
                let _ = CloseHandle(mutex);
                true
            }
            Err(failure) => failure.code() == ERROR_ACCESS_DENIED.to_hresult(),
        }
    }
}

/// A program started by Tysha. It inherits no handle of this process, so it cannot keep the output of a terminal open, and
/// gets its environment. Not std::process::Command, which lets every handle be inherited.
pub struct StartedProcess(HANDLE);

impl StartedProcess {
    /// `program` is the full path, `arguments` are already quoted where needed. `without_window` is for a console program,
    /// which would otherwise get a console window. `directory` is the current folder of the new process.
    pub fn start(program: &str, arguments: &str, without_window: bool, directory: &Path) -> std::result::Result<Self, String> {
        let mut line: Vec<u16> = format!("\"{program}\" {arguments}").trim_end().encode_utf16().chain([0]).collect();
        let startup = STARTUPINFOW { cb: size_of::<STARTUPINFOW>() as u32, ..Default::default() };
        let mut started = PROCESS_INFORMATION::default();
        // SAFETY: everything lives longer than the call, and Windows may write into the line.
        unsafe {
            CreateProcessW(
                &HSTRING::from(program),
                Some(PWSTR(line.as_mut_ptr())),
                None,
                None,
                false,
                if without_window { CREATE_NO_WINDOW } else { PROCESS_CREATION_FLAGS(0) },
                None,
                &HSTRING::from(directory),
                &startup,
                &mut started,
            )
            .map_err(|failure| format!("cannot start {program}, {}", failure.message()))?;
            let _ = CloseHandle(started.hThread);
        }
        Ok(Self(started.hProcess))
    }

    /// Signalled when the process has ended.
    pub fn ended(&self) -> HANDLE {
        self.0
    }

    /// -1 when Windows does not tell it.
    pub fn exit_code(&self) -> i32 {
        let mut code = 0;
        // SAFETY: the handle is open as long as this lives.
        unsafe { GetExitCodeProcess(self.0, &mut code) }.map_or(-1, |()| code as i32)
    }
}

impl Drop for StartedProcess {
    fn drop(&mut self) {
        // SAFETY: nobody uses the handle after this. The process goes on.
        let _ = unsafe { CloseHandle(self.0) };
    }
}
