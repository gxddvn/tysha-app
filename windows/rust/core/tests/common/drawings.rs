//! Draws the menu and the window of the installation without Windows, with bars for the words.

use std::path::Path;
use tysha_core::drawing::Words;
use tysha_core::raster::{Mask, Pixels};

/// About as wide and high as Segoe UI.
pub fn measure(words: &Words) -> (f64, f64) {
    let letter = words.size * 0.54;
    let line = words.line_height.unwrap_or(words.size * 1.33);
    let mut lines = 1.0;
    let mut width: f64 = 0.0;
    let mut widest: f64 = 0.0;
    for word in words.text.split_inclusive(' ') {
        let more = word.chars().count() as f64 * letter;
        if words.width.is_some_and(|limit| width > 0.0 && width + more > limit) {
            lines += 1.0;
            width = 0.0;
        }
        width += more;
        widest = widest.max(width);
    }
    (widest, lines * line)
}

/// A bar in place of every word: the tests have no font.
pub fn bars(words: &Words, scale: f64, x: f64, y: f64) -> Mask {
    let (width, height) = measure(words);
    let (wide, high) = ((width * scale) as usize, (height * scale) as usize);
    let line = words.line_height.unwrap_or(words.size * 1.33) * scale;
    let covered =
        (0..wide * high).map(|at| if (0.35..0.75).contains(&((at / wide) as f64 % line / line)) { 0.6 } else { 0.0 }).collect();
    Mask { left: x as i32, top: y as i32, width: wide, height: high, covered }
}

/// 32 bits for a pixel, from the bottom row up, over a middling grey.
pub fn save(pixels: &Pixels, path: &Path) {
    let size = (pixels.argb.len() * 4) as u32;
    let mut bytes = b"BM".to_vec();
    for number in [54 + size, 0, 54, 40, pixels.width as u32, pixels.height as u32] {
        bytes.extend(number.to_le_bytes());
    }
    bytes.extend([1, 0, 32, 0]);
    for number in [0, size, 0, 0, 0, 0u32] {
        bytes.extend(number.to_le_bytes());
    }
    for row in pixels.argb.chunks(pixels.width).rev() {
        for argb in row {
            let clear = 255 - (argb >> 24);
            bytes.extend([0, 8, 16].map(|shift| ((argb >> shift & 0xFF) + 0xB0 * clear / 255) as u8));
            bytes.push(255);
        }
    }
    std::fs::write(path, bytes).unwrap();
}
