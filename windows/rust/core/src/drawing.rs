//! What the menu and the window of the installation are drawn from: a list of simple things with their places in points, and
//! how it becomes the pixels of a window. Only the texts come from Windows, so everything is drawn in the tests too.

use crate::menu_placement::Area;
use crate::pictures;
use crate::raster::{Ink, Mask, Pixels};
use crate::svg::Stop;

/// A panel with rounded corners and everything on it.
#[derive(Clone, Debug)]
pub struct Drawing {
    pub width: f64,
    pub height: f64,
    pub corners: f64,
    /// Room for the shadow: the window is this much larger on every side.
    pub room: f64,
    pub items: Vec<Item>,
}

/// Where the pointer is.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct Pointer<A> {
    pub over: Option<A>,
    /// The left button went down on this one and has not come up yet.
    pub held: Option<A>,
}

impl<A: Copy + PartialEq> Pointer<A> {
    /// A little lighter under the pointer, darker while pressed.
    pub fn brightness(&self, action: A) -> f64 {
        if self.held == Some(action) {
            -0.1
        } else if self.over == Some(action) {
            0.06
        } else {
            0.0
        }
    }
}

impl<A> Default for Pointer<A> {
    fn default() -> Self {
        Self { over: None, held: None }
    }
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Weight {
    Regular,
    Medium,
    SemiBold,
    Bold,
    Black,
}

/// A text as Windows measures and draws it.
#[derive(Clone, Debug, PartialEq)]
pub struct Words {
    pub text: String,
    pub size: f64,
    pub weight: Weight,
    /// How wide the lines may be; one line when None.
    pub width: Option<f64>,
    /// How high each line is; as the font has it when None.
    pub line_height: Option<f64>,
}

impl Words {
    pub fn new(text: impl Into<String>, size: f64, weight: Weight) -> Self {
        Self { text: text.into(), size, weight, width: None, line_height: None }
    }
}

/// One thing to draw. The later ones are above the earlier.
#[derive(Clone, Debug)]
pub enum Item {
    Rounded {
        area: Area,
        corners: f64,
        argb: u32,
    },
    Gradient {
        area: Area,
        top: u32,
        bottom: u32,
    },
    Edge {
        area: Area,
        corners: f64,
        thickness: f64,
        argb: u32,
    },
    Shadow {
        area: Area,
        corners: f64,
        blur: f64,
        opacity: f64,
    },
    Picture {
        name: &'static str,
        area: Area,
        current: u32,
    },
    Words {
        words: Words,
        x: f64,
        y: f64,
        argb: u32,
    },
    /// Everything up to the next one is seen only inside the panel, or only inside a part of it.
    Clip(Clip),
}

#[derive(Clone, Copy, Debug, PartialEq)]
pub enum Clip {
    None,
    Panel,
    /// Only what is in this part of the panel.
    Part(Area),
}

#[derive(Clone, Debug)]
pub struct Button<A> {
    pub action: A,
    /// What Narrator, and the check on GitHub, call it.
    pub name: String,
    pub help: String,
    pub is_chosen: bool,
    pub is_enabled: bool,
    pub area: Area,
}

/// The size of a text in points.
pub type Measure<'a> = &'a dyn Fn(&Words) -> (f64, f64);

pub fn sized(x: f64, y: f64, width: f64, height: f64) -> Area {
    Area::new(x, y, x + width, y + height)
}

pub fn moved(area: Area, x: f64, y: f64) -> Area {
    Area::new(area.left + x, area.top + y, area.right + x, area.bottom + y)
}

/// The pixels that a text covers, from its left top corner at a point of the window, all in pixels.
pub type Write<'a> = &'a dyn Fn(&Words, (f64, f64)) -> Mask;

/// `scale` is pixels for one point: 1.5 at 150 %.
pub fn paint(drawing: &Drawing, scale: f64, write: Write) -> Pixels {
    let room = drawing.room * scale;
    let to_pixels = |area: &Area| {
        Area::new(room + area.left * scale, room + area.top * scale, room + area.right * scale, room + area.bottom * scale)
    };
    let size = |points: f64| (points * scale + 2.0 * room).round() as usize;
    let mut pixels = Pixels::new(size(drawing.width), size(drawing.height));
    let panel = to_pixels(&Area::new(0.0, 0.0, drawing.width, drawing.height));
    let inside_panel = pixels.rounded(panel, drawing.corners * scale);

    let mut clip: Option<Mask> = None;
    for item in &drawing.items {
        let clipped = |mask: Mask| match &clip {
            Some(clip) => mask.inside(clip),
            None => mask,
        };
        match item {
            Item::Clip(Clip::None) => clip = None,
            Item::Clip(Clip::Panel) => clip = Some(inside_panel.clone()),
            Item::Clip(Clip::Part(area)) => clip = Some(pixels.rounded(to_pixels(area), 0.0).inside(&inside_panel)),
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
                    pixels.picture(&picture, to_pixels(area), *current, clip.as_ref());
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
