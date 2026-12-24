//! The shortcut in the Start menu, through IShellLink of Windows itself. It opens the installed Tysha without arguments, as a
//! person would: it starts Tysha, or tells that it runs (DM-APP-006). The same as Shortcut.cs.

use std::path::Path;
use std::thread;
use windows::Win32::System::Com::{
    CLSCTX_INPROC_SERVER, COINIT_APARTMENTTHREADED, CoCreateInstance, CoInitializeEx, CoUninitialize, IPersistFile,
};
use windows::Win32::UI::Shell::{IShellLinkW, ShellLink};
use windows::core::{Error, HSTRING, Interface, Result};

/// Writes the shortcut, also over an old one.
pub fn write(shortcut: &str, program: &str, description: &str) -> std::result::Result<(), String> {
    let work = || {
        // SAFETY: this thread is ours; it leaves the apartment after everything of COM is dropped.
        unsafe { CoInitializeEx(None, COINIT_APARTMENTTHREADED) }.ok()?;
        let result = write_here(shortcut, program, description);
        unsafe { CoUninitialize() };
        result
    };
    // The shell objects want a single-threaded apartment.
    thread::scope(|scope| scope.spawn(work).join())
        .map_err(|_| "the shortcut failed".to_owned())?
        .map_err(|failure: Error| failure.message())
}

fn write_here(shortcut: &str, program: &str, description: &str) -> Result<()> {
    let folder = Path::new(program).parent().unwrap_or(Path::new(""));
    let program = HSTRING::from(program);
    // SAFETY: every text lives longer than the call it is passed to.
    unsafe {
        let link: IShellLinkW = CoCreateInstance(&ShellLink, None, CLSCTX_INPROC_SERVER)?;
        link.SetPath(&program)?;
        link.SetWorkingDirectory(&HSTRING::from(folder))?;
        link.SetDescription(&HSTRING::from(description))?;
        link.SetIconLocation(&program, 0)?;
        link.cast::<IPersistFile>()?.Save(&HSTRING::from(shortcut), true)
    }
}
