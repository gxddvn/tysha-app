//! The colours of the menu, as ARGB, and which picture shows a mood. The same as MenuColors.cs, MenuLook.swift and
//! docs/specs/DM-APP-004.md.

use crate::status::Mood;
use crate::theme::Theme;

#[derive(Debug)]
pub struct MenuColors {
    pub panel: u32,
    pub text: u32,
    pub dim_text: u32,
    pub small_button: u32,
    pub edge: u32,
    /// Active, and the button that resumes.
    pub green: u32,
    /// The sound is off, and the button that pauses.
    pub violet: u32,
    pub gray: u32,
    pub yellow: u32,
    pub red: u32,
}

pub static DARK: MenuColors = MenuColors {
    panel: 0xFF2A2A2E,
    text: 0xFFF5F5F5,
    dim_text: 0xFFA3A3A3,
    // White 8 % and 16 %.
    small_button: 0x14FFFFFF,
    edge: 0x29FFFFFF,
    green: 0xFF32D074,
    violet: 0xFF9A8CFF,
    gray: 0xFF9AA3B2,
    yellow: 0xFFFFB83D,
    red: 0xFFFF6159,
};

pub static LIGHT: MenuColors = MenuColors {
    panel: 0xFFF6F6F8,
    text: 0xFF1C1C1C,
    dim_text: 0xFF6B6B6B,
    // Black 5.5 % and 14 %.
    small_button: 0x0E000000,
    edge: 0x24000000,
    green: 0xFF1FA85A,
    violet: 0xFF6A55E0,
    gray: 0xFF707A8C,
    yellow: 0xFFD98200,
    red: 0xFFDB3A32,
};

/// The words and the drawings on the coloured part, which is the same on both backgrounds.
pub const INK: u32 = 0xFF1B2340;
/// The yellow button: "Open Settings" on the Mac, "How to fix" here.
pub const YELLOW_BUTTON: u32 = 0xFFF5AE32;
pub const WHITE: u32 = 0xFFFFFFFF;
pub const BLACK: u32 = 0xFF000000;

impl MenuColors {
    pub fn of(theme: Theme) -> &'static Self {
        match theme {
            Theme::Dark => &DARK,
            Theme::Light => &LIGHT,
        }
    }
}

/// The sign next to the title, in the colours of the light background, as on the Mac.
pub fn sign_colour(mood: Mood) -> u32 {
    match mood {
        Mood::Active => LIGHT.green,
        Mood::SoundOff => LIGHT.violet,
        Mood::Paused => LIGHT.gray,
        Mood::NoAccess => LIGHT.yellow,
        Mood::Error => LIGHT.red,
    }
}

/// The coloured part of the menu, from its top to its bottom.
pub fn scene(mood: Mood) -> (u32, u32) {
    match mood {
        Mood::Active => (0xFF9BF0D8, 0xFF2FB8A8),
        Mood::SoundOff => (0xFFC3B8FF, 0xFF7B6AE0),
        Mood::Paused => (0xFFD5DCE8, 0xFF98A5BA),
        Mood::NoAccess => (0xFFFFE39A, 0xFFF5AE32),
        Mood::Error => (0xFFFFBBA8, 0xFFEE6352),
    }
}

/// A colour at some opacity, such as white 45 %.
pub fn with_opacity(rgb: u32, opacity: f64) -> u32 {
    ((opacity * 255.0).round_ties_even() as u32) << 24 | (rgb & 0xFFFFFF)
}

/// The second colour at some opacity over the first one. Both cover what is under them.
pub fn mixed(under: u32, over: u32, opacity: f64) -> u32 {
    let part = |shift: u32| {
        let of = |argb: u32| f64::from(argb >> shift & 0xFF);
        ((of(under) * (1.0 - opacity) + of(over) * opacity).round_ties_even() as u32) << shift
    };
    0xFF000000 | part(16) | part(8) | part(0)
}

/// `brightness` is added to each of red, green and blue, as brightness() in SwiftUI: a little lighter under the pointer,
/// darker while pressed.
pub fn brighter(argb: u32, brightness: f64) -> u32 {
    let part = |shift: u32| {
        let value = f64::from(argb >> shift & 0xFF);
        ((value + brightness * 255.0).round_ties_even().clamp(0.0, 255.0) as u32) << shift
    };
    argb & 0xFF000000 | part(16) | part(8) | part(0)
}

/// The cats are those of the Mac, in Resources.
pub fn cat(mood: Mood) -> &'static str {
    match mood {
        Mood::Active => "cat-active",
        Mood::SoundOff => "cat-sound-off",
        Mood::Paused => "cat-paused",
        // The same face as the missing permission on the Mac.
        Mood::NoAccess => "cat-no-permission",
        Mood::Error => "cat-error",
    }
}

/// Next to the title: every mood has a shape of its own, so nobody has to tell the colours apart.
pub fn sign(mood: Mood) -> &'static str {
    match mood {
        Mood::Active => "sign-active",
        Mood::SoundOff => "sign-sound-off",
        Mood::Paused => "sign-paused",
        Mood::NoAccess => "sign-no-access",
        Mood::Error => "sign-error",
    }
}

/// Next to the clock: the cat as a silhouette. The first three are drawn in the colour of the taskbar's own icons; the last
/// two have colours of their own, because then the owner has to do something.
pub fn icon(mood: Mood) -> &'static str {
    match mood {
        Mood::Active => "icon-active",
        Mood::SoundOff => "icon-sound-off",
        Mood::Paused => "icon-paused",
        Mood::NoAccess => "icon-no-access",
        Mood::Error => "icon-error",
    }
}

pub fn icon_has_colours(mood: Mood) -> bool {
    matches!(mood, Mood::NoAccess | Mood::Error)
}
