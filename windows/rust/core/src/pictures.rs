//! The pictures of the menu and of the icon, inside Tysha.exe: the very files of Resources, which the Mac uses too, and of
//! windows/Tysha/Images, which the C# version uses.

use crate::svg::Picture;

macro_rules! pictures {
    ($folder:literal: $($name:literal)*) => {
        &[$(($name, include_str!(concat!("../../../../", $folder, "/", $name, ".svg")))),*]
    };
}

const CATS: &[(&str, &str)] =
    pictures!("Resources": "cat-active" "cat-sound-off" "cat-paused" "cat-no-permission" "cat-error" "cat-happy");

const IMAGES: &[(&str, &str)] = pictures!("windows/Tysha/Images":
    "button-pause" "button-play" "button-power" "checkmark" "chevron-down" "chevron-up" "close" "flag-gb" "flag-ua"
    "icon-active" "icon-error" "icon-no-access" "icon-paused" "icon-sound-off"
    "sign-active" "sign-error" "sign-no-access" "sign-paused" "sign-sound-off" "theme-dark" "theme-light");

/// None for a name that is no picture or a file that cannot be read; the tests read every one of them.
pub fn read(name: &str) -> Option<Picture> {
    let (_, text) = CATS.iter().chain(IMAGES).find(|(each, _)| *each == name)?;
    Picture::parse(text).ok()
}

pub fn names() -> impl Iterator<Item = &'static str> {
    CATS.iter().chain(IMAGES).map(|(name, _)| *name)
}
