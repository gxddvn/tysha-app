//! A bitmap in the memory that both Tysha and GDI can write to, its rows from the top.

use windows::Win32::Graphics::Gdi::{
    BI_RGB, BITMAPINFO, BITMAPINFOHEADER, CreateCompatibleDC, CreateDIBSection, DIB_RGB_COLORS, DeleteDC, DeleteObject, HBITMAP,
    HDC, HGDIOBJ, SelectObject,
};
use windows::core::{Error, Result};

pub struct Bitmap {
    context: HDC,
    bitmap: HBITMAP,
    before: HGDIOBJ,
    pixels: *mut u32,
    length: usize,
}

impl Bitmap {
    /// Black and transparent.
    pub fn new(width: i32, height: i32) -> Result<Self> {
        let info = BITMAPINFO {
            bmiHeader: BITMAPINFOHEADER {
                biSize: size_of::<BITMAPINFOHEADER>() as u32,
                biWidth: width,
                // Below zero: from the top.
                biHeight: -height,
                biPlanes: 1,
                biBitCount: 32,
                biCompression: BI_RGB.0,
                ..Default::default()
            },
            ..Default::default()
        };
        // SAFETY: everything that is created here is let go of in Drop, or below when the bitmap cannot be created.
        unsafe {
            let context = CreateCompatibleDC(None);
            if context.is_invalid() {
                return Err(Error::from_thread());
            }
            let mut pixels = std::ptr::null_mut();
            let bitmap = match CreateDIBSection(Some(context), &info, DIB_RGB_COLORS, &mut pixels, None, 0) {
                Ok(bitmap) => bitmap,
                Err(failure) => {
                    let _ = DeleteDC(context);
                    return Err(failure);
                }
            };
            let before = SelectObject(context, bitmap.into());
            Ok(Self { context, bitmap, before, pixels: pixels.cast(), length: (width * height) as usize })
        }
    }

    pub fn context(&self) -> HDC {
        self.context
    }

    /// Call GdiFlush before it if GDI has drawn into the bitmap.
    pub fn pixels(&mut self) -> &mut [u32] {
        // SAFETY: Windows has given this memory for exactly so many pixels of 32 bits, and it lives as long as the bitmap.
        unsafe { std::slice::from_raw_parts_mut(self.pixels, self.length) }
    }
}

impl Drop for Bitmap {
    fn drop(&mut self) {
        // SAFETY: all three are ours, and nobody uses them after this.
        unsafe {
            SelectObject(self.context, self.before);
            let _ = DeleteObject(self.bitmap.into());
            let _ = DeleteDC(self.context);
        }
    }
}
