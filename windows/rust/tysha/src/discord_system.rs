//! What Windows itself says about Discord, before any question to Discord: its processes, its windows, whether Windows lets
//! Tysha reach it, whether the screen is locked. Looks only: nothing here moves, shows or activates a window. The same as
//! DiscordSystem.cs.

use std::collections::HashSet;
use std::ffi::c_void;
use std::fmt;
use tysha_core::discord_windows::{WindowInfo, is_locked};
use tysha_core::settings::DiscordSettings;
use windows::Win32::Foundation::{
    ERROR_ACCESS_DENIED, ERROR_INSUFFICIENT_BUFFER, ERROR_NO_MORE_FILES, HANDLE, HWND, LPARAM, RECT,
};
use windows::Win32::Graphics::Dwm::{DWMWA_CLOAKED, DwmGetWindowAttribute};
use windows::Win32::Security::{
    GetSidSubAuthority, GetSidSubAuthorityCount, GetTokenInformation, TOKEN_MANDATORY_LABEL, TOKEN_QUERY, TokenIntegrityLevel,
};
use windows::Win32::System::Diagnostics::ToolHelp::{
    CreateToolhelp32Snapshot, PROCESSENTRY32W, Process32FirstW, Process32NextW, TH32CS_SNAPPROCESS,
};
use windows::Win32::System::RemoteDesktop::{WTS_CURRENT_SESSION, WTSFreeMemory, WTSQuerySessionInformationW, WTSSessionInfoEx};
use windows::Win32::System::Threading::{
    GetCurrentProcessId, OpenProcess, OpenProcessToken, PROCESS_NAME_WIN32, PROCESS_QUERY_LIMITED_INFORMATION,
    QueryFullProcessImageNameW,
};
use windows::Win32::UI::WindowsAndMessaging::{
    EnumChildWindows, EnumWindows, FindWindowExW, GA_PARENT, GA_ROOT, GW_OWNER, GetAncestor, GetClassNameW, GetForegroundWindow,
    GetWindow, GetWindowRect, GetWindowThreadProcessId, HWND_MESSAGE, IsIconic, IsWindowVisible,
};
use windows::core::{BOOL, Owned, PCWSTR, PWSTR};

/// The number of a window as the rules and the log have it.
pub fn number(window: HWND) -> i64 {
    window.0 as isize as i64
}

/// The window behind such a number.
pub fn window_of(handle: i64) -> HWND {
    HWND(handle as isize as *mut c_void)
}

pub fn hex(handle: i64) -> String {
    format!("0x{handle:X}")
}

/// One window of Discord as the diagnosis writes it: never its title, which names a server or a channel.
pub struct WindowView {
    info: WindowInfo,
    parent_class: String,
    owner: i64,
    rect: Option<RECT>,
    is_foreground: bool,
}

impl fmt::Display for WindowView {
    fn fmt(&self, to: &mut fmt::Formatter<'_>) -> fmt::Result {
        let info = &self.info;
        write!(to, "window {} {}, process {}, ", hex(info.handle), info.class_name, info.process_id)?;
        if info.parent == 0 {
            to.write_str("top-level")?;
        } else {
            write!(to, "in {} {}", hex(info.parent), self.parent_class)?;
        }
        to.write_str(if info.is_visible { ", visible" } else { ", not visible" })?;
        if info.is_minimized {
            to.write_str(", minimized")?;
        }
        if info.is_cloaked {
            to.write_str(", cloaked")?;
        }
        if self.is_foreground {
            to.write_str(", foreground")?;
        }
        if self.owner != 0 {
            write!(to, ", owner {}", hex(self.owner))?;
        }
        if let Some(rect) = self.rect {
            let (width, height) = (rect.right.wrapping_sub(rect.left), rect.bottom.wrapping_sub(rect.top));
            write!(to, ", at {},{} {width}x{height}", rect.left, rect.top)?;
        }
        Ok(())
    }
}

/// The processes of the usual Discord, the main one and its helpers.
pub fn processes(settings: &DiscordSettings) -> windows::core::Result<HashSet<u32>> {
    let mut found = HashSet::new();
    // SAFETY: the snapshot is ours and is closed when it goes; the entry has its size set, as Windows asks.
    unsafe {
        let snapshot = Owned::new(CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0)?);
        let mut entry = PROCESSENTRY32W { dwSize: size_of::<PROCESSENTRY32W>() as u32, ..Default::default() };
        let mut next = Process32FirstW(*snapshot, &mut entry);
        while next.is_ok() {
            if settings.is_discord(Some(&text_up_to_zero(&entry.szExeFile))) {
                found.insert(entry.th32ProcessID);
            }
            next = Process32NextW(*snapshot, &mut entry);
        }
        match next {
            Err(failure) if failure.code() != ERROR_NO_MORE_FILES.to_hresult() => Err(failure),
            _ => Ok(found),
        }
    }
}

/// What the callbacks of the enumeration share.
struct Enumeration<'a> {
    processes: &'a HashSet<u32>,
    found: Vec<WindowInfo>,
    seen: HashSet<i64>,
}

/// Every window of these processes: top-level, child and message-only ones, visible or not.
pub fn windows(processes: &HashSet<u32>) -> Vec<WindowInfo> {
    let mut enumeration = Enumeration { processes, found: Vec::new(), seen: HashSet::new() };
    let context = LPARAM(&raw mut enumeration as isize);
    // SAFETY: the callbacks get the address of `enumeration`, which outlives every call here, and each takes it only for
    // the time of one window, never while it calls Windows to enumerate further.
    unsafe {
        // A failure leaves what was found, as in C#.
        let _ = EnumWindows(Some(top_level), context);
        // EnumWindows leaves out the message-only windows; Chromium's hidden window might be one of them.
        let mut message_only: Option<HWND> = None;
        while let Ok(window) = FindWindowExW(Some(HWND_MESSAGE), message_only, PCWSTR::null(), PCWSTR::null()) {
            let _ = top_level(window, context);
            message_only = Some(window);
        }
    }
    enumeration.found
}

unsafe extern "system" fn top_level(window: HWND, context: LPARAM) -> BOOL {
    // SAFETY: `context` is the address that `windows` passed.
    unsafe {
        if add(window, &mut *(context.0 as *mut Enumeration<'_>)) {
            let _ = EnumChildWindows(Some(window), Some(child), context);
        }
    }
    true.into()
}

unsafe extern "system" fn child(window: HWND, context: LPARAM) -> BOOL {
    // SAFETY: `context` is the address that `windows` passed.
    unsafe {
        add(window, &mut *(context.0 as *mut Enumeration<'_>));
    }
    true.into()
}

/// Returns whether the window belongs to one of the processes.
fn add(window: HWND, enumeration: &mut Enumeration<'_>) -> bool {
    // SAFETY: these functions only ask about a window, and answer with nothing for one that is gone.
    unsafe {
        let mut process = 0;
        GetWindowThreadProcessId(window, Some(&mut process));
        if !enumeration.processes.contains(&process) {
            return false;
        }
        if !enumeration.seen.insert(number(window)) {
            return true;
        }
        let parent = GetAncestor(window, GA_PARENT);
        let mut root = GetAncestor(window, GA_ROOT);
        if root.is_invalid() {
            root = window;
        }
        // GA_PARENT of a top-level window is the desktop.
        let is_top_level = root == window;
        enumeration.found.push(WindowInfo {
            handle: number(window),
            class_name: class_of(window),
            process_id: process,
            parent: if is_top_level { 0 } else { number(parent) },
            is_visible: IsWindowVisible(window).as_bool(),
            is_minimized: IsIconic(root).as_bool(),
            is_cloaked: is_cloaked(root),
        });
        true
    }
}

/// The same windows with what the diagnosis writes about them.
pub fn describe<'a>(windows: impl IntoIterator<Item = &'a WindowInfo>) -> Vec<WindowView> {
    // SAFETY: these functions only ask about windows; `bounds` is a place for the answer.
    unsafe {
        let foreground = number(GetForegroundWindow());
        windows
            .into_iter()
            .map(|info| {
                let handle = window_of(info.handle);
                let mut bounds = RECT::default();
                let rect = GetWindowRect(handle, &mut bounds).is_ok().then_some(bounds);
                WindowView {
                    info: info.clone(),
                    parent_class: if info.parent == 0 { String::new() } else { class_of(window_of(info.parent)) },
                    owner: GetWindow(handle, GW_OWNER).map_or(0, number),
                    rect,
                    is_foreground: info.handle == foreground,
                }
            })
            .collect()
    }
}

/// The window that has the keyboard now, as "0x… class, process …", without its title.
pub fn foreground() -> String {
    // SAFETY: these functions only ask; `process` is a place for the answer.
    unsafe {
        let window = GetForegroundWindow();
        if window.is_invalid() {
            return "none".into();
        }
        let mut process = 0;
        GetWindowThreadProcessId(window, Some(&mut process));
        format!("{} {}, process {process}", hex(number(window)), class_of(window))
    }
}

fn class_of(window: HWND) -> String {
    let mut name = [0; 256];
    // SAFETY: Windows writes no more than the buffer holds.
    let length = unsafe { GetClassNameW(window, &mut name) };
    if length > 0 { text_up_to_zero(&name) } else { String::new() }
}

fn text_up_to_zero(text: &[u16]) -> String {
    String::from_utf16_lossy(text.split(|unit| *unit == 0).next().unwrap_or_default())
}

/// Hidden from the screen by Windows, for example on another desktop.
fn is_cloaked(window: HWND) -> bool {
    let mut cloaked = 0u32;
    // SAFETY: the place for the answer is as large as said.
    let asked = unsafe { DwmGetWindowAttribute(window, DWMWA_CLOAKED, (&raw mut cloaked).cast(), size_of::<u32>() as u32) };
    asked.is_ok() && cloaked != 0
}

/// The integrity level of a process, the last part of its SID, and whether Windows did not let Tysha read it.
pub fn integrity(process_id: u32) -> (Option<u32>, bool) {
    // SAFETY: the handle is ours and is closed when it goes.
    match unsafe { OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, process_id) } {
        // SAFETY: as above.
        Ok(process) => integrity_of(*unsafe { Owned::new(process) }),
        Err(failure) => (None, failure.code() == ERROR_ACCESS_DENIED.to_hresult()),
    }
}

pub fn own_integrity() -> Option<u32> {
    // SAFETY: asks only for the number of this process.
    integrity(unsafe { GetCurrentProcessId() }).0
}

fn integrity_of(process: HANDLE) -> (Option<u32>, bool) {
    let mut token = HANDLE::default();
    // SAFETY: `token` is a place for the answer; the token is ours and is closed when it goes. The buffer is as long as
    // Windows asked, and aligned for TOKEN_MANDATORY_LABEL, whose SID lies inside it.
    unsafe {
        if let Err(failure) = OpenProcessToken(process, TOKEN_QUERY, &mut token) {
            return (None, failure.code() == ERROR_ACCESS_DENIED.to_hresult());
        }
        let token = Owned::new(token);
        let mut length = 0;
        // Fails, and says how long the answer is.
        let _ = GetTokenInformation(*token, TokenIntegrityLevel, None, 0, &mut length);
        if (length as usize) < size_of::<TOKEN_MANDATORY_LABEL>() {
            return (None, false);
        }
        let mut buffer = vec![0u64; (length as usize).div_ceil(size_of::<u64>())];
        let data = buffer.as_mut_ptr().cast::<c_void>();
        if GetTokenInformation(*token, TokenIntegrityLevel, Some(data), length, &mut length).is_err() {
            return (None, false);
        }
        let sid = (*data.cast::<TOKEN_MANDATORY_LABEL>()).Label.Sid;
        let count = GetSidSubAuthorityCount(sid);
        if count.is_null() || *count == 0 {
            return (None, false);
        }
        let level = GetSidSubAuthority(sid, u32::from(*count) - 1);
        (level.as_ref().copied(), false)
    }
}

/// The full path of the program of a process; None when Windows does not tell it.
pub fn image_path(process_id: u32) -> Option<String> {
    if process_id == 0 {
        return None;
    }
    // SAFETY: the handle is ours and is closed when it goes; Windows writes no more than the size it is told.
    unsafe {
        let process = Owned::new(OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, process_id).ok()?);
        // Most paths fit in 1024 characters, the longest in 32767.
        for capacity in [1024, 32768] {
            let mut path = vec![0u16; capacity];
            let mut size = capacity as u32;
            match QueryFullProcessImageNameW(*process, PROCESS_NAME_WIN32, PWSTR(path.as_mut_ptr()), &mut size) {
                Ok(()) => return path.get(..size as usize).map(String::from_utf16_lossy),
                Err(failure) if failure.code() == ERROR_INSUFFICIENT_BUFFER.to_hresult() => {}
                Err(_) => return None,
            }
        }
        None
    }
}

/// Whether the session of Tysha is locked, and what Windows said; false when Windows does not tell, as on the Mac.
pub fn is_screen_locked() -> (bool, String) {
    let mut buffer = PWSTR::null();
    let mut bytes = 0;
    // SAFETY: Windows gives a buffer of `bytes` bytes, read only within that and given back here.
    unsafe {
        if let Err(failure) = WTSQuerySessionInformationW(None, WTS_CURRENT_SESSION, WTSSessionInfoEx, &mut buffer, &mut bytes) {
            // The error of Windows is the low half of its HRESULT.
            return (false, format!("Windows does not tell, error {}", failure.code().0 as u32 & 0xFFFF));
        }
        // WTSINFOEXW: a DWORD Level, then WTSINFOEX_LEVEL1_W at 8, because it holds 8-byte numbers. In it SessionId,
        // SessionState and SessionFlags, 4 bytes each.
        let data = buffer.0.cast::<u8>();
        let number_at = |offset: usize| data.add(offset).cast::<i32>().read_unaligned();
        let answer = if data.is_null() || bytes < 20 || number_at(0) != 1 {
            (false, format!("Windows answered in another form, {bytes} bytes"))
        } else {
            let flags = number_at(16);
            (is_locked(flags), format!("session flags {flags}"))
        };
        WTSFreeMemory(data.cast());
        answer
    }
}
