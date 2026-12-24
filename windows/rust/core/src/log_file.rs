//! The log of the normal run, kept from growing without end. The same as LogFile.cs.

use std::fs;
use std::io::{self, Write};
use std::path::{Path, PathBuf};
use std::time::Duration;

/// Each line opens the file, appends and closes it again: nothing is held open, so the owner may empty or delete the log at
/// any time, and the old one can always be moved away.
///
/// When the file is larger than the limit, Tysha.log becomes Tysha.old.log in place of the previous old one, and the lines go
/// on in a new Tysha.log. Not safe for several threads: the program calls it under one lock.
pub struct LogFile {
    path: PathBuf,
    old_path: PathBuf,
    largest_bytes: u64,
}

impl LogFile {
    pub fn new(path: impl Into<PathBuf>, largest_bytes: u64) -> Self {
        let path = path.into();
        let mut old_path = path.with_extension("old");
        if let Some(extension) = path.extension() {
            old_path.as_mut_os_string().push(".");
            old_path.as_mut_os_string().push(extension);
        }
        Self { path, old_path, largest_bytes }
    }

    pub fn path(&self) -> &Path {
        &self.path
    }

    /// Appends one line. When a new file cannot be started, the lines stay in the old one.
    pub fn write(&self, line: &str) -> io::Result<()> {
        self.start_new_file_if_large();
        let bytes = format!("{line}\r\n");
        // Another Tysha may be writing its last line, "another Tysha is already running", at the same moment.
        let mut attempt = 1;
        loop {
            // Rust lets others read, write and delete the file meanwhile, as the C# version asks for.
            let written = fs::OpenOptions::new()
                .append(true)
                .create(true)
                .open(&self.path)
                .and_then(|mut file| file.write_all(bytes.as_bytes()));
            match written {
                Err(_) if attempt < 5 && self.path.parent().is_some_and(Path::is_dir) => {
                    attempt += 1;
                    std::thread::sleep(Duration::from_millis(20));
                }
                result => return result,
            }
        }
    }

    /// When it fails, the next line tries again; until then the lines go on in the same file.
    fn start_new_file_if_large(&self) {
        if fs::metadata(&self.path).is_ok_and(|file| file.len() > self.largest_bytes) {
            if let Err(failure) = fs::remove_file(&self.old_path)
                && failure.kind() != io::ErrorKind::NotFound
            {
                return;
            }
            let _ = fs::rename(&self.path, &self.old_path);
        }
    }
}
