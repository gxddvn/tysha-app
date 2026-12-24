//! What the owner has chosen in the menu: the language and the theme, in %LOCALAPPDATA%\Tysha\preferences.ini. The same file
//! and the same format as Preferences.cs. A key that is not there means that the owner has not chosen.

use std::collections::BTreeMap;
use std::fs;
use std::io;
use std::path::{Path, PathBuf};

pub const FILE_NAME: &str = "preferences.ini";
pub const LANGUAGE_KEY: &str = "language";
pub const THEME_KEY: &str = "theme";

/// Sorted by the key, so that the file does not change when nothing has.
pub type Values = BTreeMap<String, String>;

pub struct Preferences {
    file: PathBuf,
}

impl Preferences {
    pub fn new(folder: &Path) -> Self {
        Self { file: folder.join(FILE_NAME) }
    }

    /// Nothing for a file that is not there or cannot be read: the owner then sees what Windows has.
    pub fn read(&self) -> Values {
        fs::read(&self.file).map(|bytes| parse(&String::from_utf8_lossy(&bytes))).unwrap_or_default()
    }

    /// Changes one key and keeps the others. None removes it. When the file cannot be written, the choice lasts only until
    /// Tysha ends.
    pub fn save(&self, key: &str, value: Option<&str>) -> io::Result<()> {
        let mut values = self.read();
        match value {
            Some(value) => values.insert(key.to_owned(), value.to_owned()),
            None => values.remove(key),
        };
        if let Some(folder) = self.file.parent() {
            fs::create_dir_all(folder)?;
        }
        fs::write(&self.file, format(&values))
    }
}

/// Lines of key=value. Anything else is left out, so that a damaged file only loses what it has lost.
pub fn parse(text: &str) -> Values {
    text.trim_start_matches('\u{feff}')
        .lines()
        .map(str::trim)
        .filter(|line| !line.starts_with([';', '#']))
        .filter_map(|line| line.split_once('='))
        // As in C#: a line that begins with = has no key.
        .filter(|(key, _)| !key.is_empty())
        .map(|(key, value)| (key.trim().to_owned(), value.trim().to_owned()))
        .collect()
}

pub fn format(values: &Values) -> String {
    let mut text = String::from("; What the owner has chosen in the menu of Tysha. Without a line Tysha follows Windows.\r\n");
    for (key, value) in values {
        text.push_str(&format!("{key}={value}\r\n"));
    }
    text
}
