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
