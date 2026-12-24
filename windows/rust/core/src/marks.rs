//! The marks on the disk, in %LOCALAPPDATA%\Tysha. The same as Marks.cs.

use std::fs::{self, File};
use std::io::{self, Write};
use std::path::{Path, PathBuf};
use std::time::SystemTime;

/// A file that is there exactly while the headphones are off because of Tysha, so that the next run can put them back after a
/// crash. Its date is the last moment when Tysha saw them off.
#[derive(Clone, Debug)]
pub struct TurnedOffMark {
    file: PathBuf,
}

impl TurnedOffMark {
    pub fn new(folder: &Path) -> Self {
        Self { file: folder.join("headphones-off") }
    }

    pub fn file(&self) -> &Path {
        &self.file
    }

    /// Creates it or renews its date.
    pub fn save(&self) -> io::Result<()> {
        write(&self.file, "Tysha has turned the headphones in Discord off and has not put them back yet.\n")
    }

    pub fn remove(&self) -> io::Result<()> {
        remove(&self.file)
    }

    /// None when there is no mark. An error means that it is there but cannot be read: then it must stay.
    pub fn age_seconds(&self) -> io::Result<Option<f64>> {
        self.age_seconds_at(SystemTime::now())
    }

    /// Negative when the mark is from the future: the clock of the computer was moved back.
    pub fn age_seconds_at(&self, now: SystemTime) -> io::Result<Option<f64>> {
        let written = match fs::metadata(&self.file) {
            Ok(file) => file.modified()?,
            Err(failure) if failure.kind() == io::ErrorKind::NotFound => return Ok(None),
            Err(failure) => return Err(failure),
        };
        Ok(Some(match now.duration_since(written) {
            Ok(age) => age.as_secs_f64(),
            Err(ahead) => -ahead.duration().as_secs_f64(),
        }))
    }
}

/// A file that is there exactly while the owner keeps Tysha paused, so that a restart does not end the pause in silence.
#[derive(Clone, Debug)]
pub struct PauseMark {
    file: PathBuf,
}

impl PauseMark {
    pub fn new(folder: &Path) -> Self {
        Self { file: folder.join("paused") }
    }

    pub fn file(&self) -> &Path {
        &self.file
    }

    pub fn is_there(&self) -> bool {
        self.file.is_file()
    }

    pub fn save(&self) -> io::Result<()> {
        write(&self.file, "The owner has paused Tysha and has not resumed it yet.\n")
    }

    pub fn remove(&self) -> io::Result<()> {
        remove(&self.file)
    }
}

fn write(path: &Path, text: &str) -> io::Result<()> {
    let mut file = File::create(path)?;
    file.write_all(text.as_bytes())?;
    // Writing the same bytes again may leave the date as it was on some file systems: the date is what counts.
    file.set_modified(SystemTime::now())
}

/// Not being there is what was wanted.
fn remove(path: &Path) -> io::Result<()> {
    match fs::remove_file(path) {
        Err(failure) if failure.kind() != io::ErrorKind::NotFound => Err(failure),
        _ => Ok(()),
    }
}
