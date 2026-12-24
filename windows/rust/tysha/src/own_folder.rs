//! The folder of Tysha in %LOCALAPPDATA%, with its marks and its log, and the right to use it: one Tysha at a time, because
//! two would press the same button twice. The same as OwnFolder.cs.

use std::ffi::OsString;
use std::fs;
use std::io;
use std::os::windows::ffi::OsStringExt;
use std::path::PathBuf;
use tysha_core::settings::Settings;
use windows::Win32::Foundation::{CloseHandle, GetLastError, HANDLE, WAIT_ABANDONED, WAIT_OBJECT_0};
use windows::Win32::System::Com::CoTaskMemFree;
use windows::Win32::System::Threading::{CreateMutexW, WaitForSingleObject};
use windows::Win32::UI::Shell::{FOLDERID_LocalAppData, FOLDERID_Programs, KF_FLAG_DEFAULT, SHGetKnownFolderPath};
use windows::core::{GUID, HSTRING};

/// %LOCALAPPDATA%, as Windows itself knows it; None when it does not tell.
pub fn local_app_data() -> Option<PathBuf> {
    known_folder(&FOLDERID_LocalAppData)
}

/// The programs in the Start menu of this person.
pub fn start_menu() -> Option<PathBuf> {
    known_folder(&FOLDERID_Programs)
}

fn known_folder(folder: &GUID) -> Option<PathBuf> {
    // SAFETY: Windows gives a text that ends with a zero, and it is given back after it is copied.
    unsafe {
        let path = SHGetKnownFolderPath(folder, KF_FLAG_DEFAULT, None).ok()?;
        let copy = PathBuf::from(OsString::from_wide(path.as_wide()));
        CoTaskMemFree(Some(path.as_ptr().cast()));
        Some(copy).filter(|folder| !folder.as_os_str().is_empty())
    }
}

/// The folder, whether it is there or not.
pub fn place(settings: &Settings) -> io::Result<PathBuf> {
    Ok(local_app_data().ok_or_else(|| io::Error::other("no %LOCALAPPDATA%"))?.join(settings.name))
}

/// Creates the folder.
pub fn create(settings: &Settings) -> io::Result<PathBuf> {
    let folder = place(settings)?;
    fs::create_dir_all(&folder)?;
    Ok(folder)
}

/// Takes a mutex and holds it until the program ends: Windows lets it go then, even by force. False when another program
/// has it. Call it on a thread that lives as long as the program: a mutex belongs to its thread.
pub fn take(name: &str) -> windows::core::Result<bool> {
    unsafe {
        let mutex: HANDLE = CreateMutexW(None, false, &HSTRING::from(name))?;
        // A little more than at once: another one may be just ending. An abandoned one is of a Tysha that has crashed.
        match WaitForSingleObject(mutex, 100) {
            WAIT_OBJECT_0 | WAIT_ABANDONED => Ok(true),
            waited => {
                let failure = GetLastError();
                let _ = CloseHandle(mutex);
                if waited == windows::Win32::Foundation::WAIT_FAILED { Err(failure.into()) } else { Ok(false) }
            }
        }
    }
}
