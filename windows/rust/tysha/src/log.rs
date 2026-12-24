//! Writes one line with the local time to standard output, and from any thread. The normal run also writes it to its log,
//! %LOCALAPPDATA%\Tysha\Tysha.log; the diagnosis keeps a copy of its own in a file. The same as Log.cs.

use std::fs::{self, File};
use std::io::{self, Write};
use std::path::Path;
use std::sync::{Mutex, MutexGuard, PoisonError};
use tysha_core::log_file::LogFile;
use windows::Win32::System::SystemInformation::GetLocalTime;

struct Places {
    copy: Option<File>,
    file: Option<LogFile>,
}

static PLACES: Mutex<Places> = Mutex::new(Places { copy: None, file: None });

fn places() -> MutexGuard<'static, Places> {
    PLACES.lock().unwrap_or_else(PoisonError::into_inner)
}

/// For the diagnosis: a copy of every line from now on.
pub fn copy_to(path: &Path) -> io::Result<()> {
    if let Some(folder) = path.parent() {
        fs::create_dir_all(folder)?;
    }
    places().copy = Some(fs::OpenOptions::new().append(true).create(true).open(path)?);
    Ok(())
}

/// For the normal run: every line from now on goes to this file too.
pub fn use_file(log: LogFile) {
    places().file = Some(log);
}

/// Now, as the log writes it. scripts/log-summary.py reads the time as the Mac writes it.
pub fn now() -> String {
    let time = unsafe { GetLocalTime() };
    format!(
        "{:04}-{:02}-{:02} {:02}:{:02}:{:02}.{:03}",
        time.wYear, time.wMonth, time.wDay, time.wHour, time.wMinute, time.wSecond, time.wMilliseconds
    )
}

pub fn write(text: impl AsRef<str>) {
    write_at(&now(), text);
}

/// `time` is what now() gave when it happened, if that was earlier.
pub fn write_at(time: &str, text: impl AsRef<str>) {
    let line = format!("{time} {}", text.as_ref());
    let mut places = places();
    // Nobody may read the output: the file still gets it.
    let mut out = io::stdout().lock();
    let _ = writeln!(out, "{line}").and_then(|()| out.flush());
    // A full disk, for example: there is nowhere else to tell it but the output.
    if let Some(file) = &places.file {
        let _ = file.write(&line);
    }
    if let Some(copy) = &mut places.copy {
        let _ = write!(copy, "{line}\r\n").and_then(|()| copy.flush());
    }
}
