//! The icon next to the clock: the silhouette of the cat for each mood.

use crate::menu_colors as colors;
use crate::menu_placement::Area;
use crate::pictures;
use crate::raster::Pixels;
use crate::status::Mood;
use crate::theme::Theme;

/// `size` is in pixels: 16 at 100 %, 24 at 150 %. The icon is white on a dark taskbar and black on a light one, like the
/// icons of Windows itself.
pub fn draw(mood: Mood, taskbar: Theme, size: usize) -> Pixels {
    let mut pixels = Pixels::new(size, size);
    let current = if taskbar == Theme::Dark { colors::WHITE } else { colors::BLACK };
    if let Some(picture) = pictures::read(colors::icon(mood)) {
        pixels.picture(&picture, Area::new(0.0, 0.0, size as f64, size as f64), current, None);
    }
    pixels
}

/// The same pixels as the data of an icon in a program or in an .ico file, which CreateIconFromResourceEx reads: a header, the
/// colours from the bottom row up, not multiplied by the opacity, and an empty mask of the time before opacity.
pub fn resource(pixels: &Pixels) -> Vec<u8> {
    let mask_row = pixels.width.div_ceil(32) * 4;
    let mut data = Vec::with_capacity(40 + pixels.argb.len() * 4 + mask_row * pixels.height);
    data.extend(40u32.to_le_bytes());
    data.extend((pixels.width as u32).to_le_bytes());
    // The colours and the mask together.
    data.extend((pixels.height as u32 * 2).to_le_bytes());
    data.extend(1u16.to_le_bytes());
    data.extend(32u16.to_le_bytes());
    data.extend([0; 24]);
    for row in pixels.argb.chunks(pixels.width.max(1)).rev() {
        for argb in row {
            let alpha = argb >> 24;
            let part = |shift: u32| {
                (argb >> shift & 0xFF).saturating_mul(255).saturating_add(alpha / 2).checked_div(alpha).unwrap_or(0).min(255)
                    as u8
            };
            data.extend([part(0), part(8), part(16), alpha as u8]);
        }
    }
    data.resize(data.len() + mask_row * pixels.height, 0);
    data
}
