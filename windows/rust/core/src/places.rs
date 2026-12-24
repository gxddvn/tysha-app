//! Where everything of the installed Tysha is, and what is written into the registry: the same as Places.cs. All of it belongs
//! to this user alone, so the installation asks for no administrator, as ~/Applications on the Mac (DM-APP-006).
//!
//! The paths are texts and not Path: they are of Windows also when the tests run on the Mac.

use crate::launch_command::LaunchCommand;
use crate::preferences;
use crate::settings::Settings;

/// The keys under HKEY_CURRENT_USER.
pub const RUN_KEY: &str = r"Software\Microsoft\Windows\CurrentVersion\Run";
pub const UNINSTALL_KEYS: &str = r"Software\Microsoft\Windows\CurrentVersion\Uninstall";
/// Where Windows keeps the switch of Settings → Apps → Startup, once the owner has touched it.
pub const STARTUP_APPROVED_KEY: &str = r"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
/// Where Windows 11 keeps what it knows of each icon next to the clock, for example that the owner has dragged it out from
/// under the arrow.
pub const NOTIFY_ICON_SETTINGS_KEY: &str = r"Control Panel\NotifyIconSettings";
/// FOLDERID_LocalAppData: Windows may write a path in it with this instead of the folder.
pub const LOCAL_APP_DATA_ID: &str = "{F1B32785-6FBA-4FCF-9D55-7B8E7F157091}";

/// A value of the registry.
#[derive(Clone, Debug, PartialEq, Eq)]
pub enum Value {
    Text(String),
    Number(u32),
}

#[derive(Clone, Debug)]
pub struct Places {
    local_app_data: String,
    project_page: &'static str,
    /// The program. In the folder of Windows for the programs of one user, %LOCALAPPDATA%\Programs, apart from the marks: a
    /// failed update cannot touch them.
    pub program: String,
    pub program_folder: String,
    /// The marks, the log and the choices of the menu, as since DM-CORE-007.
    pub folder: String,
    pub log: String,
    pub old_log: String,
    pub preferences: String,
    pub shortcut: String,
    /// The name of the value in RUN_KEY and STARTUP_APPROVED_KEY.
    pub value_name: &'static str,
    /// The key of Settings → Apps.
    pub uninstall_key: String,
}

impl Places {
    /// `local_app_data` is %LOCALAPPDATA%, `start_menu` the folder Programs of the Start menu of this user, in %APPDATA%.
    pub fn new(local_app_data: &str, start_menu: &str, settings: &Settings) -> Self {
        let name = settings.name;
        let program_folder = join(local_app_data, &["Programs", name]);
        let folder = join(local_app_data, &[name]);
        Self {
            local_app_data: local_app_data.to_owned(),
            project_page: settings.project_page,
            program: join(&program_folder, &[&format!("{name}.exe")]),
            program_folder,
            log: join(&folder, &[&format!("{name}.log")]),
            old_log: join(&folder, &[&format!("{name}.old.log")]),
            preferences: join(&folder, &[preferences::FILE_NAME]),
            folder,
            shortcut: join(start_menu, &[&format!("{name}.lnk")]),
            value_name: name,
            uninstall_key: format!(r"{UNINSTALL_KEYS}\{name}"),
        }
    }

    /// All the files and folders that an installed Tysha leaves on the disk. The folder holds the log, the old log, the marks,
    /// the choices and the copies of the diagnosis.
    pub fn files(&self) -> [&str; 4] {
        [&self.shortcut, &self.program, &self.program_folder, &self.folder]
    }

    /// What Windows runs at login: the watchdog, which runs Tysha and starts it again after a crash.
    pub fn run_command(&self) -> String {
        self.command(LaunchCommand::WATCHDOG_WORD)
    }

    /// What Settings → Apps shows and runs. Names of Windows, see "Uninstall Registry Key" in its documentation.
    /// `size_bytes` is that of the program, `today` the day of the installation as yyyyMMdd.
    pub fn uninstall_values(&self, version: &str, size_bytes: u64, today: &str) -> [(&'static str, Value); 11] {
        let text = |text: &str| Value::Text(text.to_owned());
        [
            ("DisplayName", text(self.value_name)),
            ("DisplayVersion", text(version)),
            // The path alone, as most programs write it: Windows takes the first icon of the file.
            ("DisplayIcon", text(&self.program)),
            ("InstallLocation", text(&self.program_folder)),
            ("InstallDate", text(today)),
            // The windows of the removal: Windows itself asks nothing in its Control Panel.
            ("UninstallString", Value::Text(self.command(LaunchCommand::REMOVE_WORD))),
            ("QuietUninstallString", Value::Text(self.command(LaunchCommand::UNINSTALL_WORD))),
            ("URLInfoAbout", text(self.project_page)),
            // In kilobytes, as Windows counts it there.
            ("EstimatedSize", Value::Number(u32::try_from(size_bytes.div_ceil(1024)).unwrap_or(u32::MAX).max(1))),
            // There is nothing to change or repair: only Uninstall.
            ("NoModify", Value::Number(1)),
            ("NoRepair", Value::Number(1)),
        ]
    }

    /// Whether a path that Windows wrote down for an icon next to the clock is the installed program. Windows may put the
    /// known folder in front instead of %LOCALAPPDATA% itself.
    pub fn is_the_program(&self, path: Option<&str>) -> bool {
        let Some(path) = path.filter(|path| !path.is_empty()) else { return false };
        let full = match path.get(..LOCAL_APP_DATA_ID.len()) {
            Some(start) if start.eq_ignore_ascii_case(LOCAL_APP_DATA_ID) => {
                self.local_app_data.trim_end_matches('\\').to_owned() + &path[start.len()..]
            }
            _ => path.to_owned(),
        };
        full.to_lowercase() == self.program.to_lowercase()
    }

    fn command(&self, word: &str) -> String {
        format!("\"{}\" {word}", self.program)
    }
}

fn join(folder: &str, names: &[&str]) -> String {
    format!(r"{}\{}", folder.trim_end_matches('\\'), names.join(r"\"))
}
