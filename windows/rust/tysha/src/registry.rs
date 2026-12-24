//! The registry of Windows, as much of it as Tysha needs. Everything is below HKEY_CURRENT_USER.

use windows::Win32::Foundation::{ERROR_FILE_NOT_FOUND, ERROR_SUCCESS, WIN32_ERROR};
use windows::Win32::System::Registry::{
    HKEY, HKEY_CURRENT_USER, KEY_READ, KEY_WRITE, REG_DWORD, REG_OPTION_NON_VOLATILE, REG_QWORD, REG_SZ, REG_VALUE_TYPE,
    RRF_RT_REG_SZ, RegCloseKey, RegCreateKeyExW, RegDeleteKeyValueW, RegDeleteTreeW, RegEnumKeyExW, RegGetValueW, RegOpenKeyExW,
    RegQueryValueExW, RegSetValueExW,
};
use windows::core::{HSTRING, PCWSTR, PWSTR, Result};

/// A key, closed when dropped.
pub struct Key(HKEY);

impl Key {
    /// The error is the number of Windows.
    pub fn open(path: &str) -> std::result::Result<Self, u32> {
        Self::open_below(HKEY_CURRENT_USER, path)
    }

    pub fn subkey(&self, name: &str) -> std::result::Result<Self, u32> {
        Self::open_below(self.0, name)
    }

    fn open_below(parent: HKEY, path: &str) -> std::result::Result<Self, u32> {
        let mut key = HKEY::default();
        // SAFETY: Windows only writes the handle, and this owns it.
        let result = unsafe { RegOpenKeyExW(parent, &HSTRING::from(path), None, KEY_READ, &mut key) };
        if result == ERROR_SUCCESS { Ok(Self(key)) } else { Err(result.0) }
    }

    /// Opens it for writing too, and makes it when there is none.
    pub fn create(path: &str) -> Result<Self> {
        let mut key = HKEY::default();
        // SAFETY: as above.
        unsafe {
            RegCreateKeyExW(
                HKEY_CURRENT_USER,
                &HSTRING::from(path),
                None,
                PCWSTR::null(),
                REG_OPTION_NON_VOLATILE,
                KEY_READ | KEY_WRITE,
                None,
                &mut key,
                None,
            )
        }
        .ok()?;
        Ok(Self(key))
    }

    pub fn handle(&self) -> HKEY {
        self.0
    }

    pub fn subkey_names(&self) -> Vec<String> {
        let mut names = Vec::new();
        // The name of a key has at most 255 characters.
        let mut name = [0_u16; 256];
        for index in 0.. {
            let mut length = name.len() as u32;
            // SAFETY: Windows writes at most `length` characters.
            let result =
                unsafe { RegEnumKeyExW(self.0, index, Some(PWSTR(name.as_mut_ptr())), &mut length, None, None, None, None) };
            if result != ERROR_SUCCESS {
                break;
            }
            names.extend(name.get(..length as usize).map(String::from_utf16_lossy));
        }
        names
    }

    /// None when there is no such value or it is not a 64-bit number.
    pub fn number(&self, name: PCWSTR) -> Option<i64> {
        let mut kind = REG_VALUE_TYPE::default();
        let mut value = 0_i64;
        let mut size = size_of::<i64>() as u32;
        // SAFETY: Windows writes at most `size` bytes.
        let result =
            unsafe { RegQueryValueExW(self.0, name, None, Some(&mut kind), Some((&raw mut value).cast()), Some(&mut size)) };
        (result == ERROR_SUCCESS && kind == REG_QWORD && size as usize == size_of::<i64>()).then_some(value)
    }

    /// None when there is no such value or it is not a text.
    pub fn text(&self, name: &str) -> Option<String> {
        let name = HSTRING::from(name);
        let mut size = 0;
        // SAFETY: without a place to write to, Windows tells only the size, in bytes with the zero at the end.
        let result = unsafe { RegGetValueW(self.0, None, &name, RRF_RT_REG_SZ, None, None, Some(&mut size)) };
        if result != ERROR_SUCCESS {
            return None;
        }
        let mut letters = vec![0_u16; (size as usize).div_ceil(2)];
        // SAFETY: Windows writes at most `size` bytes.
        let result =
            unsafe { RegGetValueW(self.0, None, &name, RRF_RT_REG_SZ, None, Some(letters.as_mut_ptr().cast()), Some(&mut size)) };
        letters.truncate((size as usize / 2).saturating_sub(1));
        (result == ERROR_SUCCESS).then(|| String::from_utf16_lossy(&letters))
    }

    pub fn set_text(&self, name: &str, text: &str) -> Result<()> {
        let bytes: Vec<u8> = text.encode_utf16().chain([0]).flat_map(u16::to_le_bytes).collect();
        // SAFETY: Windows copies the bytes.
        unsafe { RegSetValueExW(self.0, &HSTRING::from(name), None, REG_SZ, Some(&bytes)) }.ok()
    }

    pub fn set_number(&self, name: &str, number: u32) -> Result<()> {
        // SAFETY: as above.
        unsafe { RegSetValueExW(self.0, &HSTRING::from(name), None, REG_DWORD, Some(&number.to_le_bytes())) }.ok()
    }
}

impl Drop for Key {
    fn drop(&mut self) {
        // SAFETY: nobody uses the handle after this.
        let _ = unsafe { RegCloseKey(self.0) };
    }
}

/// Whether there was one.
pub fn delete_value(key: &str, name: &str) -> Result<bool> {
    // SAFETY: only passes two names on.
    was_there(unsafe { RegDeleteKeyValueW(HKEY_CURRENT_USER, &HSTRING::from(key), &HSTRING::from(name)) })
}

/// With everything in it. Whether there was one.
pub fn delete_key(key: &str) -> Result<bool> {
    // SAFETY: only passes a name on.
    was_there(unsafe { RegDeleteTreeW(HKEY_CURRENT_USER, &HSTRING::from(key)) })
}

fn was_there(result: WIN32_ERROR) -> Result<bool> {
    if result == ERROR_FILE_NOT_FOUND { Ok(false) } else { result.ok().map(|()| true) }
}
