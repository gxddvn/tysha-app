//! Puts Tysha in its place, has Windows start it at login, and takes it away again: the same as Installation.cs and
//! Installation.swift (DM-APP-006). Both ways of installing end here, the windows of an opened copy and "--install", so they
//! cannot drift apart. Everything takes its time, up to 15 s when Discord is slow, and must not run in the Tysha that turns
//! off the headphones: it would have to stop itself.

use crate::registry::{self, Key};
use crate::running::{self, StartedProcess};
use crate::{own_folder, shortcut};
use std::ffi::{OsString, c_void};
use std::fs;
use std::io;
use std::os::windows::ffi::OsStringExt;
use std::path::{Path, PathBuf};
use std::ptr;
use std::thread;
use std::time::{Duration, Instant};
use tysha_core::launch_command::LaunchCommand;
use tysha_core::marks::TurnedOffMark;
use tysha_core::opening::InstallationProblem;
use tysha_core::places::{NOTIFY_ICON_SETTINGS_KEY, Places, RUN_KEY, STARTUP_APPROVED_KEY, Value};
use tysha_core::settings::Settings;
use windows::Win32::Foundation::{ERROR_ACCESS_DENIED, ERROR_SHARING_VIOLATION};
use windows::Win32::Storage::FileSystem::{
    GetFileVersionInfoSizeW, GetFileVersionInfoW, MOVEFILE_REPLACE_EXISTING, MOVEFILE_WRITE_THROUGH, MoveFileExW, VerQueryValueW,
};
use windows::Win32::System::SystemInformation::{GetLocalTime, GetSystemDirectoryW};
use windows::Win32::UI::Shell::{SHCNE_ASSOCCHANGED, SHCNF_IDLIST, SHChangeNotify};
use windows::core::HSTRING;

/// Paths for the hidden cmd.exe that removes the program after its own process has ended.
const PROGRAM_VARIABLE: &str = "TYSHA_REMOVE_PROGRAM";
const FOLDER_VARIABLE: &str = "TYSHA_REMOVE_FOLDER";

/// The program this process runs from: the downloaded copy, or the installed one.
pub fn own() -> io::Result<PathBuf> {
    std::env::current_exe()
}

type Outcome<T> = Result<T, InstallationProblem>;

fn other(failure: impl ToString) -> InstallationProblem {
    InstallationProblem::Other(failure.to_string())
}

fn of_windows(failure: windows::core::Error) -> InstallationProblem {
    InstallationProblem::Other(failure.message())
}

/// What Remove has done.
pub struct Removed {
    /// The files, folders, values and keys that were there.
    pub things: Vec<String>,
    /// Tysha has turned them off and could not put them back.
    pub leaves_headphones_off: bool,
    /// This process is the installed program: a hidden cmd.exe removes it once this process has ended.
    pub is_removed_later: bool,
}

pub struct Installation {
    settings: Settings,
    pub places: Places,
}

impl Installation {
    pub fn new(settings: &Settings) -> Outcome<Self> {
        let known = |folder: Option<PathBuf>, name: &str| {
            folder.map(|folder| folder.to_string_lossy().into_owned()).ok_or_else(|| other(format!("no {name}")))
        };
        let local_app_data = known(own_folder::local_app_data(), "%LOCALAPPDATA%")?;
        let start_menu = known(own_folder::start_menu(), "Start menu")?;
        Ok(Self { settings: settings.clone(), places: Places::new(&local_app_data, &start_menu, settings) })
    }

    /// Whether this process is the installed program.
    pub fn is_in_its_place(&self) -> bool {
        own().is_ok_and(|own| own.to_string_lossy().to_lowercase() == self.places.program.to_lowercase())
    }

    /// From the properties of its file, as the Mac reads Info.plist. None when none is installed or what is there cannot be
    /// read.
    pub fn installed_version(&self) -> Option<String> {
        if !Path::new(&self.places.program).is_file() {
            return None;
        }
        product_version(&self.places.program).filter(|version| !version.is_empty())
    }

    /// Whether Windows has been told to start the watchdog at login. Whether the owner has switched it off in Settings → Apps
    /// → Startup is the owner's choice, and nothing here changes it.
    pub fn starts_at_login(&self) -> bool {
        let command = Key::open(RUN_KEY).ok().and_then(|run| run.text(self.places.value_name));
        command.is_some_and(|command| command.to_lowercase() == self.places.run_command().to_lowercase())
    }

    /// Tysha or its watchdog.
    pub fn is_running(&self) -> bool {
        running::is_any(&self.settings)
    }

    /// Installs the program this process runs from, also over another version. `before_start` runs once everything is in its
    /// place, right before the new Tysha starts.
    pub fn install(&self, before_start: impl FnOnce()) -> Outcome<()> {
        let fresh = format!("{}.new", self.places.program);
        let result = self.install_through(&fresh, before_start);
        // Only a copy that was not needed.
        let _ = fs::remove_file(&fresh);
        result
    }

    fn install_through(&self, fresh: &str, before_start: impl FnOnce()) -> Outcome<()> {
        let own = own().map_err(other)?;
        let is_in_its_place = self.is_in_its_place();
        // Everything that may fail comes before the stop: then the installed version just goes on.
        fs::create_dir_all(&self.places.program_folder).map_err(other)?;
        if let Some(folder) = Path::new(&self.places.shortcut).parent() {
            fs::create_dir_all(folder).map_err(other)?;
        }
        if !is_in_its_place {
            // The bytes, not the file: so the copy does not get the mark "downloaded from the internet" (Zone.Identifier) of
            // the downloaded one, as forgetDownload on the Mac. By now the person has let Windows open the file and has
            // pressed Install.
            fs::read(&own).and_then(|bytes| fs::write(fresh, bytes)).map_err(other)?;
        }
        if let Err(problem) = self.stop() {
            // Tysha and its watchdog have heard the stop and end once Discord answers, and nobody would start them again: the
            // installed version has to go on, as when anything else fails.
            self.wait_until(|| !self.is_running());
            self.start();
            return Err(problem);
        }
        let replaced = if is_in_its_place { Ok(()) } else { replace(fresh, &self.places.program) };
        if let Err(problem) = replaced.and_then(|()| self.register()) {
            // Whatever is in its place now has to go on.
            self.start();
            return Err(problem);
        }
        before_start();
        if !self.start() {
            return Err(InstallationProblem::DoesNotStart);
        }
        // Enough to see one that ends at once.
        thread::sleep(Duration::from_secs(1));
        if self.wait_until(|| running::is_tysha(&self.settings)) { Ok(()) } else { Err(InstallationProblem::DoesNotStart) }
    }

    /// Starts the watchdog of the installed program, as Windows does at login. When Tysha runs already, this changes nothing.
    /// Returns whether Windows has started it.
    pub fn start(&self) -> bool {
        let folder = Path::new(&self.places.program_folder);
        self.is_running() || StartedProcess::start(&self.places.program, LaunchCommand::WATCHDOG_WORD, false, folder).is_ok()
    }

    /// Stops Tysha, so that it puts the headphones back, and removes everything that the installation has brought, and what
    /// Windows has written down about its icon next to the clock.
    pub fn remove(&self) -> Outcome<Removed> {
        self.stop()?;
        let places = &self.places;
        let leaves_headphones_off = TurnedOffMark::new(Path::new(&places.folder)).file().is_file();
        let mut things = Vec::new();
        // The files first: if one cannot be deleted, Tysha stays in Settings → Apps and can be removed again.
        let is_removed_later = self.is_in_its_place();
        for place in places.files() {
            // This process runs from the program, and Windows does not let a running program be deleted.
            if is_removed_later && (place == places.program || place == places.program_folder) {
                continue;
            }
            let path = Path::new(place);
            if path.is_file() {
                retry(|| fs::remove_file(path))?;
            } else if path.is_dir() {
                retry(|| fs::remove_dir_all(path))?;
            } else {
                continue;
            }
            things.push(place.to_owned());
        }
        for key in [RUN_KEY, STARTUP_APPROVED_KEY] {
            if registry::delete_value(key, places.value_name).map_err(of_windows)? {
                things.push(format!(r"HKCU\{key}\{}", places.value_name));
            }
        }
        for key in [places.uninstall_key.clone()].into_iter().chain(self.icon_keys()) {
            if registry::delete_key(&key).map_err(of_windows)? {
                things.push(format!(r"HKCU\{key}"));
            }
        }
        if is_removed_later {
            things.push(places.program.clone());
        }
        Ok(Removed { things, leaves_headphones_off, is_removed_later })
    }

    /// The program cannot delete its own file while it runs. A hidden cmd.exe tries to, once a second for up to ten seconds,
    /// and removes the folder as soon as the file is gone, so that an installation right after finds nothing of it at work.
    /// Call it right before this process ends. The paths go in variables of the environment, so that no letter of a user name
    /// can break the command; the command itself has no other percent sign, and /v:off keeps "!" a letter.
    pub fn remove_program_after_this_process(&self) -> Outcome<()> {
        // SAFETY: on Windows the environment may be changed while other threads read it.
        unsafe {
            std::env::set_var(PROGRAM_VARIABLE, &self.places.program);
            std::env::set_var(FOLDER_VARIABLE, &self.places.program_folder);
        }
        let program = format!("\"%{PROGRAM_VARIABLE}%\"");
        let tries = format!("(if exist {program} (ping -n 2 127.0.0.1 >nul & del /f /q {program} 2>nul ) ) & ").repeat(10);
        let command = format!("/d /v:off /c {tries}if not exist {program} rmdir /s /q \"%{FOLDER_VARIABLE}%\" 2>nul");
        let cmd = system_folder().join("cmd.exe");
        StartedProcess::start(&cmd.to_string_lossy(), &command, true, &std::env::temp_dir()).map(drop).map_err(other)
    }

    // The stop

    /// Never by force: Tysha puts the headphones back before it ends.
    fn stop(&self) -> Outcome<()> {
        if !self.is_running() {
            return Ok(());
        }
        let stop = running::stop_event(&self.settings).map_err(of_windows)?;
        stop.set();
        let has_stopped = self.wait_until(|| !self.is_running());
        // Otherwise the next Tysha would stop at once.
        stop.reset();
        if has_stopped { Ok(()) } else { Err(InstallationProblem::DoesNotStop) }
    }

    /// Usually 0.3 s is enough, but Discord may be slow to answer.
    fn wait_until(&self, is_so: impl Fn() -> bool) -> bool {
        let start = Instant::now();
        while start.elapsed().as_secs_f64() < self.settings.stop_wait_seconds {
            if is_so() {
                return true;
            }
            thread::sleep(Duration::from_millis(100));
        }
        is_so()
    }

    // The places

    fn register(&self) -> Outcome<()> {
        let places = &self.places;
        let run = Key::create(RUN_KEY).map_err(of_windows)?;
        run.set_text(places.value_name, &places.run_command()).map_err(of_windows)?;
        let size = fs::metadata(&places.program).map_err(other)?.len();
        let uninstall = Key::create(&places.uninstall_key).map_err(of_windows)?;
        for (name, value) in places.uninstall_values(tysha_core::VERSION, size, &today()) {
            match value {
                Value::Text(text) => uninstall.set_text(name, &text),
                Value::Number(number) => uninstall.set_number(name, number),
            }
            .map_err(of_windows)?;
        }
        shortcut::write(&places.shortcut, &places.program, self.settings.name).map_err(other)?;
        // Windows remembers the icon of a file it has shown once. Without this an update from 1.0.0, which had none, would
        // keep the empty one in the Start menu.
        // SAFETY: nothing is passed along.
        unsafe { SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, None, None) };
        Ok(())
    }

    /// The keys in which Windows 11 remembers the icon of the installed program next to the clock.
    fn icon_keys(&self) -> Vec<String> {
        let Ok(icons) = Key::open(NOTIFY_ICON_SETTINGS_KEY) else { return Vec::new() };
        let mut names = icons.subkey_names();
        names.retain(|name| {
            let path = icons.subkey(name).ok().and_then(|icon| icon.text("ExecutablePath"));
            self.places.is_the_program(path.as_deref())
        });
        names.into_iter().map(|name| format!(r"{NOTIFY_ICON_SETTINGS_KEY}\{name}")).collect()
    }
}

/// In one move, so there is always one of the two. A process that has just ended may still hold the old file for a moment.
fn replace(fresh: &str, old: &str) -> Outcome<()> {
    let start = Instant::now();
    let (fresh, old) = (HSTRING::from(fresh), HSTRING::from(old));
    loop {
        // SAFETY: only passes two paths on.
        let Err(failure) = (unsafe { MoveFileExW(&fresh, &old, MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH) }) else {
            return Ok(());
        };
        let is_in_use = [ERROR_ACCESS_DENIED, ERROR_SHARING_VIOLATION].iter().any(|each| failure.code() == each.to_hresult());
        if !is_in_use || start.elapsed() > Duration::from_secs(5) {
            return Err(of_windows(failure));
        }
        thread::sleep(Duration::from_millis(100));
    }
}

/// An antivirus or the search of Windows may hold a file for a moment.
fn retry(delete: impl Fn() -> io::Result<()>) -> Outcome<()> {
    let mut attempt = 1;
    loop {
        match delete() {
            Ok(()) => return Ok(()),
            Err(_) if attempt < 20 => thread::sleep(Duration::from_millis(100)),
            Err(failure) => return Err(other(failure)),
        }
        attempt += 1;
    }
}

/// As yyyyMMdd.
fn today() -> String {
    // SAFETY: only asks Windows.
    let time = unsafe { GetLocalTime() };
    format!("{:04}{:02}{:02}", time.wYear, time.wMonth, time.wDay)
}

fn system_folder() -> PathBuf {
    let mut letters = [0_u16; 260];
    // SAFETY: Windows writes at most that many letters, and tells how many.
    let length = unsafe { GetSystemDirectoryW(Some(&mut letters)) } as usize;
    letters.get(..length).map_or_else(|| PathBuf::from(r"C:\Windows\System32"), |path| OsString::from_wide(path).into())
}

/// The text "ProductVersion" in the resources of a file, in the language that the file names first.
fn product_version(program: &str) -> Option<String> {
    let program = HSTRING::from(program);
    // SAFETY: Windows writes at most `size` bytes.
    let info = unsafe {
        let size = GetFileVersionInfoSizeW(&program, None);
        let mut info = vec![0_u8; size as usize];
        (size > 0).then_some(())?;
        GetFileVersionInfoW(&program, None, size, info.as_mut_ptr().cast()).ok()?;
        info
    };
    let translation = query(&info, r"\VarFileInfo\Translation")?;
    let &[language, table] = translation.get(..2)? else { return None };
    let text = query(&info, &format!(r"\StringFileInfo\{language:04x}{table:04x}\ProductVersion"))?;
    let end = text.iter().position(|letter| *letter == 0).unwrap_or(text.len());
    Some(String::from_utf16_lossy(text.get(..end)?))
}

/// A part of the resource as 16-bit words: every part that is asked for here consists of them.
fn query(info: &[u8], name: &str) -> Option<Vec<u16>> {
    let mut place: *mut c_void = ptr::null_mut();
    let mut length = 0;
    // SAFETY: Windows gives a place inside `info`, or none.
    if !unsafe { VerQueryValueW(info.as_ptr().cast(), &HSTRING::from(name), &mut place, &mut length) }.as_bool() {
        return None;
    }
    // The length is in letters for a text and in bytes for the languages. Nothing is read past the end of `info`.
    let start = (place as usize).checked_sub(info.as_ptr() as usize)?;
    let words = info.get(start..)?.as_chunks::<2>().0.iter().copied().map(u16::from_le_bytes);
    Some(words.take(length as usize).collect())
}
