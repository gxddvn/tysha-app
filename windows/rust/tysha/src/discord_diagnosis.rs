//! "discord state", "discord off", "discord on" and "discord watch": one action with Discord by hand, and what Tysha sees of
//! Discord's windows, for the first try on a real Windows in DM-QA-002. Only "off" and "on" press, and only the headphones
//! button. Never writes a title, a label other than those of the two switches, or a text. The same as DiscordDiagnosis.cs;
//! FakeDiscord/Check.cs reads these lines.

use crate::discord_headphones::{Configure, DiscordHeadphones, OnProblem};
use crate::discord_system;
use crate::uia_discord::{LookReport, UiaDiscord, UiaElement};
use crate::{log, own_folder};
use std::collections::HashSet;
use std::convert::Infallible;
use std::ffi::c_void;
use std::sync::atomic::{AtomicU32, Ordering};
use std::sync::{Arc, Condvar, Mutex, PoisonError};
use std::thread;
use std::time::{Duration, Instant};
use tysha_core::discord_panel::DiscordPanel;
use tysha_core::discord_reading::{DiscordReading, HeadphonesState, UnknownReason};
use tysha_core::discord_windows::{WindowInfo, can_reach, integrity_levels};
use tysha_core::headphones_switch::DiscordWay;
use tysha_core::launch_command::LaunchCommand;
use tysha_core::settings::Settings;
use tysha_core::watchdog::exit_codes::{FAILED, STOPPED};
use windows::Win32::Storage::FileSystem::{GetFileVersionInfoSizeW, GetFileVersionInfoW, VerQueryValueW};
use windows::Win32::System::Console::{
    ATTACH_PARENT_PROCESS, AttachConsole, CTRL_BREAK_EVENT, CTRL_C_EVENT, SetConsoleCtrlHandler,
};
use windows::Win32::System::Registry::{
    HKEY_LOCAL_MACHINE, REG_DWORD, REG_VALUE_TYPE, RRF_RT_REG_DWORD, RRF_RT_REG_SZ, RegGetValueW,
};
use windows::core::{BOOL, HSTRING, w};

#[derive(Clone, Copy, PartialEq)]
enum Check {
    State,
    Off,
    On,
    Watch(Option<u32>),
}

/// Ctrl+C or Ctrl+Break was pressed.
static STOP: (Mutex<bool>, Condvar) = (Mutex::new(false), Condvar::new());

/// Runs one of the four words; any other command is taken for "state".
pub fn run(command: &LaunchCommand) -> i32 {
    let check = match command {
        LaunchCommand::DiscordOff => Check::Off,
        LaunchCommand::DiscordOn => Check::On,
        LaunchCommand::DiscordWatch(seconds) => Check::Watch(*seconds),
        _ => Check::State,
    };
    if check == Check::Watch(None) {
        hear_ctrl_c();
    }
    match Diagnosis::new().start(check) {
        Ok(()) => STOPPED,
        Err(problem) => {
            log::write(format!("problem: {problem}"));
            FAILED
        }
    }
}

/// Tysha.exe has no console of its own, so Ctrl+C in the terminal would not reach a watch that runs until it: it joins the
/// console of the terminal. Only then, so that every other diagnosis prints exactly as before.
fn hear_ctrl_c() {
    // SAFETY: the handler lives as long as the program. Without a console there is no Ctrl+C to hear either.
    unsafe {
        let _ = AttachConsole(ATTACH_PARENT_PROCESS);
        let _ = SetConsoleCtrlHandler(Some(on_ctrl_c), true);
    }
}

unsafe extern "system" fn on_ctrl_c(event: u32) -> BOOL {
    if event != CTRL_C_EVENT && event != CTRL_BREAK_EVENT {
        return false.into();
    }
    *STOP.0.lock().unwrap_or_else(PoisonError::into_inner) = true;
    STOP.1.notify_all();
    true.into()
}

/// Waits, and says whether the watch is to stop.
fn wait_for_stop(wait: Duration) -> bool {
    let stopped = STOP.0.lock().unwrap_or_else(PoisonError::into_inner);
    let (stopped, _) = STOP.1.wait_timeout_while(stopped, wait, |stopped| !*stopped).unwrap_or_else(PoisonError::into_inner);
    *stopped
}

struct Diagnosis {
    settings: Settings,
    last_look: String,
    said: HashSet<String>,
}

impl Diagnosis {
    fn new() -> Self {
        Self { settings: Settings::default(), last_look: String::new(), said: HashSet::new() }
    }

    fn start(&mut self, check: Check) -> Result<(), String> {
        let version = tysha_core::VERSION;
        match check {
            Check::Watch(seconds) => {
                let folder = own_folder::local_app_data().unwrap_or_default().join(self.settings.name);
                // "yyyy-MM-dd HH:mm:ss.fff" without the milliseconds, as a name of a file.
                let time: String = log::now().chars().take(19).filter(|letter| *letter != ':').collect();
                let file = folder.join(format!("discord-{}.log", time.replace(' ', "-")));
                log::copy_to(&file).map_err(|failure| format!("cannot write {}: {failure}", file.display()))?;
                log::write(format!("Tysha {version} discord watch: only looks and writes, presses nothing"));
                log::write(format!("a copy of these lines: {}", file.display()));
                log::write(match seconds {
                    Some(seconds) => format!("watching for {seconds} s"),
                    None => "watching until Ctrl+C".into(),
                });
            }
            _ => {
                let word = match check {
                    Check::Off => "off",
                    Check::On => "on",
                    _ => "state",
                };
                let presses = if check == Check::State {
                    "only looks and writes, presses nothing"
                } else {
                    "presses the headphones button"
                };
                log::write(format!("Tysha {version} discord {word}: {presses}"));
            }
        }
        self.write_system();

        let problems = Arc::new(AtomicU32::new(0));
        let counted = problems.clone();
        let on_problem: OnProblem = Arc::new(move |problem: &str| {
            counted.fetch_add(1, Ordering::Relaxed);
            log::write(format!("problem: {problem}"));
        });
        let discord = DiscordHeadphones::new(&self.settings, on_problem, Some(describe_panels()), None)
            .map_err(|failure| format!("cannot start the thread of Discord: {failure}"))?;
        match check {
            Check::State => {
                let reading = self.read_when_ready(&discord)?;
                log::write(format!("state: {reading}"));
            }
            Check::Off | Check::On => self.switch(&discord, check == Check::Off)?,
            Check::Watch(seconds) => self.watch(&discord, seconds)?,
        }
        drop(discord);
        log::write(format!("problems: {}", problems.load(Ordering::Relaxed)));
        Ok(())
    }

    fn switch(&mut self, discord: &DiscordHeadphones, off: bool) -> Result<(), String> {
        self.read_when_ready(discord)?;
        let foreground = discord_system::foreground();
        let windows = self.placement_now();
        let never_fails = || Ok::<(), Infallible>(());
        let result = if off { discord.turn_off(never_fails) } else { discord.turn_on(never_fails) }?;
        log::write(format!("{}: {result}", if off { "off" } else { "on" }));

        let foreground_after = discord_system::foreground();
        log::write(if foreground_after == foreground {
            format!("the foreground window stayed the same: {foreground}")
        } else {
            format!("problem: the foreground window changed from {foreground} to {foreground_after}")
        });
        let windows_after = self.placement_now();
        if windows_after == windows {
            log::write("the windows of Discord stayed the same");
        } else {
            log::write("problem: the windows of Discord changed");
            for line in windows.iter().filter(|line| !windows_after.contains(line)) {
                log::write(format!("  before: {line}"));
            }
            for line in windows_after.iter().filter(|line| !windows.contains(line)) {
                log::write(format!("  after:  {line}"));
            }
        }
        Ok(())
    }

    fn watch(&mut self, discord: &DiscordHeadphones, seconds: Option<u32>) -> Result<(), String> {
        discord.keep_ready();

        let clock = Instant::now();
        let deadline = seconds.map(|seconds| Duration::from_secs(seconds.into()));
        // In the order the states were first seen.
        let mut by_state: Vec<(String, f64)> = Vec::new();
        let mut last: Option<DiscordReading> = None;
        let mut last_time = 0.0;
        let mut last_placement: Vec<String> = Vec::new();
        let mut discord_since: Option<f64> = None;
        let mut buttons_seen = false;
        let mut looks = 0;
        let mut changes = 0;
        loop {
            let (reading, report) = self.look(discord)?;
            looks += 1;
            let now = clock.elapsed().as_secs_f64();
            if let Some(last) = &last {
                add(&mut by_state, last.headphones, now - last_time);
            }
            last_time = now;
            if last.as_ref() != Some(&reading) {
                log::write(format!("watch: {reading}"));
                if last.is_some() {
                    changes += 1;
                }
            }

            if reading.headphones == HeadphonesState::Unknown(UnknownReason::DiscordNotRunning) {
                discord_since = None;
                buttons_seen = false;
            } else if discord_since.is_none() {
                discord_since = Some(now);
            }
            let known = reading.headphones.reason().is_none();
            if known
                && !buttons_seen
                && let Some(since) = discord_since
            {
                log::write(format!("the buttons were seen {:.2} s after this Discord was first seen", now - since));
                buttons_seen = true;
            }
            last = Some(reading);

            let placement = self.placement(&report.windows);
            if placement != last_placement {
                log::write(if placement.is_empty() { "windows of Discord: none" } else { "windows of Discord:" });
                for line in &placement {
                    log::write(format!("  {line}"));
                }
                last_placement = placement;
            }

            let mut wait = Duration::try_from_secs_f64(self.settings.poll_interval_seconds).unwrap_or_default();
            if let Some(end) = deadline {
                let left = end.saturating_sub(clock.elapsed());
                if left.is_zero() {
                    break;
                }
                wait = wait.min(left);
            }
            if wait_for_stop(wait) {
                break;
            }
        }

        if let Some(last) = &last {
            add(&mut by_state, last.headphones, clock.elapsed().as_secs_f64() - last_time);
        }
        log::write(format!(
            "summary: watched {:.1} s; looks {looks}; changes of the state {changes}",
            clock.elapsed().as_secs_f64()
        ));
        let times: Vec<String> = by_state.iter().map(|(state, seconds)| format!("{state} {seconds:.1} s")).collect();
        log::write(format!("summary: time by state: {}", times.join("; ")));
        Ok(())
    }

    /// Discord that has just been asked for its buttons shows them within a second (DM-RES-003), and its first answers may be
    /// slow while it builds them.
    fn read_when_ready(&mut self, discord: &DiscordHeadphones) -> Result<DiscordReading, String> {
        let (mut reading, _) = self.look(discord)?;
        let mut silent = 0;
        for _ in 0..32 {
            let reason = reading.headphones.reason();
            let is_silent = reason == Some(UnknownReason::DiscordNotAnswering);
            if is_silent {
                silent += 1;
            }
            if reason != Some(UnknownReason::ButtonsNotVisible) && (!is_silent || silent > 4) {
                break;
            }
            thread::sleep(Duration::from_millis(250));
            (reading, _) = self.look(discord)?;
        }
        Ok(reading)
    }

    /// One look, with what it did written when that changes.
    fn look(&mut self, discord: &DiscordHeadphones) -> Result<(DiscordReading, LookReport), String> {
        let (reading, report, about) = discord.call(look_once)?;
        if let Some(about) = about {
            self.once(about);
        }

        let mut parts = vec![reading.to_string()];
        if !report.processes.is_empty() {
            let mut ids: Vec<u32> = report.processes.iter().copied().collect();
            ids.sort_unstable();
            let ids: Vec<String> = ids.iter().map(u32::to_string).collect();
            parts.push(format!("processes {}", ids.join(" ")));
        }
        parts.extend(report.lock.clone());
        parts.extend(report.reach.clone());
        if !report.tries.is_empty() {
            parts.push(format!("pages: {}", report.tries.join("; ")));
        }
        parts.extend(report.problem.clone());
        let line = parts.join(", ");
        // The same look without its cost: written once until something changes.
        if line != self.last_look {
            log::write(format!(
                "look: {line}, {} questions, {} elements, {} ms",
                report.questions, report.elements, report.milliseconds
            ));
            self.last_look = line;
        }
        Ok((reading, report))
    }

    fn once(&mut self, line: String) {
        if !self.said.contains(&line) {
            log::write(&line);
            self.said.insert(line);
        }
    }

    /// Where Discord's windows are: the top-level ones of Chromium and every window of the page.
    fn placement(&self, windows: &[WindowInfo]) -> Vec<String> {
        let discord = &self.settings.discord;
        let shown = windows.iter().filter(|window| {
            window.class_name == discord.page_window_class
                || (window.parent == 0 && window.class_name.starts_with(discord.chromium_window_class_prefix))
        });
        discord_system::describe(shown).iter().map(ToString::to_string).collect()
    }

    fn placement_now(&self) -> Vec<String> {
        // Without the processes there are no windows to compare.
        let processes = discord_system::processes(&self.settings.discord).unwrap_or_default();
        self.placement(&discord_system::windows(&processes))
    }

    fn write_system(&self) {
        log::write(format!(
            "windows: {} {}, build {}.{}, {}-bit process",
            windows_version("ProductName"),
            windows_version("DisplayVersion"),
            windows_version("CurrentBuildNumber"),
            windows_version("UBR"),
            usize::BITS
        ));
        let own = discord_system::own_integrity();
        log::write(format!("tysha: integrity {}", own.map_or_else(|| "unknown".into(), integrity_levels::name)));
        let (_, lock_detail) = discord_system::is_screen_locked();
        log::write(format!("screen: {lock_detail}"));
        let discord = &self.settings.discord;
        log::write(format!(
            "discord is known by {}; its page by the window {}",
            discord.program_names.join(", "),
            discord.page_window_class
        ));

        let processes = discord_system::processes(discord).unwrap_or_else(|failure| {
            log::write(format!("problem: cannot look for Discord: {failure}"));
            HashSet::new()
        });
        if processes.is_empty() {
            log::write("discord processes: none");
        }
        let mut ids: Vec<u32> = processes.iter().copied().collect();
        ids.sort_unstable();
        for id in ids {
            let path = discord_system::image_path(id);
            let (level, denied) = discord_system::integrity(id);
            let integrity = if denied {
                "does not tell its integrity".into()
            } else {
                format!("integrity {}", level.map_or_else(|| "unknown".into(), integrity_levels::name))
            };
            let version = path.as_deref().map_or_else(String::new, |path| format!(", version {}", file_version(path)));
            let reach = if can_reach(own, level, denied) { "Tysha can reach it" } else { "Windows keeps Tysha away from it" };
            log::write(format!(
                "discord process {id}: path {}{version}, {integrity}, {reach}",
                path.as_deref().unwrap_or("unknown")
            ));
        }
        let windows = discord_system::describe(&discord_system::windows(&processes));
        log::write(format!("windows of discord: {}", windows.len()));
        for window in &windows {
            log::write(format!("  {window}"));
        }
        log::write(format!("the foreground window: {}", discord_system::foreground()));
    }
}

/// One look on the thread of Discord, with what it says about UI Automation.
fn look_once(way: &mut UiaDiscord) -> (DiscordReading, LookReport, Option<String>) {
    let look = way.look();
    let about = way.session().map(|session| {
        let focus = if session.auto_set_focus_off { "off" } else { "ON" };
        format!("UI Automation: automatic focus {focus}, {}", session.timeouts)
    });
    (look.reading.clone(), way.last_report().clone(), about)
}

/// Writes each panel that differs from the last one written, on the thread of Discord, while its elements are alive.
fn describe_panels() -> Configure {
    Box::new(|way| {
        let mut last_panel = String::new();
        way.on_panel = Some(Box::new(move |panel: &DiscordPanel<UiaElement>| {
            let mut lines = vec![format!(
                "panel: {}, {} switches, {}",
                panel.element.describe(false),
                panel.switches.len(),
                if panel.is_in_voice { "in voice" } else { "not in voice" }
            )];
            for (number, switch) in (1..).zip(&panel.switches) {
                lines.push(format!("  switch {number}: {}", switch.describe(true)));
            }
            let text = lines.join("\n");
            if text != last_panel {
                last_panel = text;
                for line in lines {
                    log::write(line);
                }
            }
        }));
    })
}

fn add(by_state: &mut Vec<(String, f64)>, state: HeadphonesState, seconds: f64) {
    let state = state.to_string();
    match by_state.iter_mut().find(|(known, _)| *known == state) {
        Some((_, sum)) => *sum += seconds,
        None => by_state.push((state, seconds)),
    }
}

/// One value of what Windows says about itself; empty when it says nothing.
fn windows_version(name: &str) -> String {
    let mut kind = REG_VALUE_TYPE::default();
    let mut data = [0u16; 256];
    let mut size = size_of_val(&data) as u32;
    // SAFETY: Windows writes no more than the size it is told.
    let asked = unsafe {
        RegGetValueW(
            HKEY_LOCAL_MACHINE,
            w!("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion"),
            &HSTRING::from(name),
            RRF_RT_REG_SZ | RRF_RT_REG_DWORD,
            Some(&mut kind),
            Some(data.as_mut_ptr().cast::<c_void>()),
            Some(&mut size),
        )
    };
    if asked.0 != 0 {
        return String::new();
    }
    if kind == REG_DWORD {
        return (u32::from(data[0]) | u32::from(data[1]) << 16).to_string();
    }
    String::from_utf16_lossy(data.split(|unit| *unit == 0).next().unwrap_or_default())
}

/// The version of a program as FileVersionInfo.ProductVersion of .NET Framework finds it: in the language the file names
/// first, else in US English. "unknown" without a version at all, empty when the version has no such text.
fn file_version(path: &str) -> String {
    let path = HSTRING::from(path);
    // SAFETY: the block is as large as Windows asked and aligned; what VerQueryValueW points to lies inside it, and is read
    // only as long as it says.
    unsafe {
        let size = GetFileVersionInfoSizeW(&path, None);
        if size == 0 {
            return "unknown".into();
        }
        let mut block = vec![0u32; (size as usize).div_ceil(size_of::<u32>())];
        if GetFileVersionInfoW(&path, None, size, block.as_mut_ptr().cast()).is_err() {
            return "unknown".into();
        }
        let block = block.as_ptr().cast::<c_void>();
        let query = |name: &str| {
            let mut value = std::ptr::null_mut();
            let mut length = 0;
            let found = VerQueryValueW(block, &HSTRING::from(name), &mut value, &mut length).as_bool();
            (found && !value.is_null() && length > 0).then_some((value.cast::<u16>().cast_const(), length as usize))
        };
        // Its length is in bytes: a language and a code page, 2 bytes each.
        let first = query("\\VarFileInfo\\Translation")
            .filter(|(_, bytes)| *bytes >= 4)
            .map(|(value, _)| format!("{:04X}{:04X}", value.read_unaligned(), value.add(1).read_unaligned()));
        let languages = first.as_deref().into_iter().chain(["040904B0", "040904E4", "04090000"]);
        for language in languages {
            // The length of a text is in characters, with the zero at its end.
            if let Some((value, length)) = query(&format!("\\StringFileInfo\\{language}\\ProductVersion")) {
                let text = std::slice::from_raw_parts(value, length);
                return String::from_utf16_lossy(text.split(|unit| *unit == 0).next().unwrap_or_default());
            }
        }
        String::new()
    }
}
