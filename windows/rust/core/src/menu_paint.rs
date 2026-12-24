//! Draws the menu as menu_layout.rs has laid it out, with its shadow, into the pixels of its window.

use crate::menu_layout::{CORNERS, Clip, Item, Layout, SCENE_HEIGHT, SHADOW_ROOM, Words};
use crate::menu_placement::Area;
use crate::pictures;
use crate::raster::{Ink, Mask, Pixels};
use crate::svg::Stop;

/// The pixels that a text covers, from its left top corner at a point of the window, all in pixels.
pub type Write<'a> = &'a dyn Fn(&Words, (f64, f64)) -> Mask;

/// `scale` is pixels for one point: 1.5 at 150 %.
pub fn paint(layout: &Layout, scale: f64, write: Write) -> Pixels {
    let room = SHADOW_ROOM * scale;
    let to_pixels = |area: &Area| {
        Area::new(room + area.left * scale, room + area.top * scale, room + area.right * scale, room + area.bottom * scale)
    };
    let size = |points: f64| (points * scale + 2.0 * room).round() as usize;
    let mut pixels = Pixels::new(size(layout.width), size(layout.height));
    let panel = to_pixels(&Area::new(0.0, 0.0, layout.width, layout.height));
    let inside_panel = pixels.rounded(panel, CORNERS * scale);
    let scene = to_pixels(&Area::new(0.0, 0.0, layout.width, SCENE_HEIGHT));
    let inside_scene = pixels.rounded(scene, 0.0).inside(&inside_panel);

    let mut clip = None;
    for item in &layout.items {
        let clipped = |mask: Mask| match clip {
            Some(clip) => mask.inside(clip),
            None => mask,
        };
        match item {
            Item::Clip(Clip::None) => clip = None,
            Item::Clip(Clip::Panel) => clip = Some(&inside_panel),
            Item::Clip(Clip::Scene) => clip = Some(&inside_scene),
            Item::Shadow { area, corners, blur, opacity } => {
                pixels.shadow(to_pixels(area), corners * scale, blur * scale, *opacity)
            }
            Item::Rounded { area, corners, argb } => {
                let mask = clipped(pixels.rounded(to_pixels(area), corners * scale));
                pixels.fill(&mask, &Ink::Plain(*argb), 1.0);
            }
            Item::Edge { area, corners, thickness, argb } => {
                let mask = clipped(pixels.edge(to_pixels(area), corners * scale, thickness * scale));
                pixels.fill(&mask, &Ink::Plain(*argb), 1.0);
            }
            Item::Gradient { area, top, bottom } => {
                let area = to_pixels(area);
                let mask = clipped(pixels.rounded(area, 0.0));
                let stops = [Stop { offset: 0.0, argb: *top }, Stop { offset: 1.0, argb: *bottom }];
                pixels.fill(&mask, &Ink::Linear { from: (0.0, area.top), to: (0.0, area.bottom), stops: &stops }, 1.0);
            }
            Item::Picture { name, area, current } => {
                if let Some(picture) = pictures::read(name) {
                    pixels.picture(&picture, to_pixels(area), *current, clip);
                }
            }
            Item::Words { words, x, y, argb } => {
                let mask = clipped(write(words, (room + x * scale, room + y * scale)));
                pixels.fill(&mask, &Ink::Plain(*argb), 1.0);
            }
        }
    }
    pixels
}
