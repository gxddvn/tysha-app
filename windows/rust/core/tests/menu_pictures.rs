//! The pictures and colours of the menu are those of the C# version, which takes them from the Mac: the same files, and every
//! colour of MenuColors.cs. The twin of MenuPicturesTests.cs.

mod common;

use std::collections::BTreeSet;
use std::fs;
use std::path::PathBuf;

use common::repository;
use tysha_core::language::Language;
use tysha_core::menu_colors as colors;
use tysha_core::status::Mood;
use tysha_core::svg::{Paint, Picture};

/// The file of a picture by its name: the cats come from the Mac.
fn file(name: &str) -> PathBuf {
    let folder = if name.starts_with("cat-") { "Resources" } else { "windows/Tysha/Images" };
    repository().join(folder).join(format!("{name}.svg"))
}

fn picture(name: &str) -> Picture {
    let text = fs::read_to_string(file(name)).unwrap_or_else(|failure| panic!("{name}: {failure}"));
    Picture::parse(&text).unwrap_or_else(|failure| panic!("{name}: {}", failure.0))
}

#[test]
fn every_picture_of_the_menu_exists_and_can_be_read() {
    let mut names: BTreeSet<&str> =
        Mood::ALL.into_iter().flat_map(|mood| [colors::cat(mood), colors::sign(mood), colors::icon(mood)]).collect();
    names.extend(Language::ALL.map(Language::flag));
    names.extend(["theme-light", "theme-dark", "button-pause", "button-play", "button-power", "chevron-down", "chevron-up"]);
    // The checkmark of the languages, and the window of the installation (DM-APP-006).
    names.extend(["checkmark", "cat-happy", "close"]);
    for name in &names {
        let picture = picture(name);
        assert!(!picture.shapes.is_empty() && picture.width > 0.0 && picture.height > 0.0, "{name}");
    }
    // Every picture of Windows is used, none is forgotten in the folder.
    let drawn: BTreeSet<String> = fs::read_dir(repository().join("windows/Tysha/Images"))
        .unwrap()
        .map(|entry| entry.unwrap().file_name().into_string().unwrap().trim_end_matches(".svg").to_owned())
        .collect();
    let used: BTreeSet<String> = names.iter().filter(|name| !name.starts_with("cat-")).map(|name| (*name).to_owned()).collect();
    assert_eq!(drawn, used);
}

/// Only the yellow cat and the red one have colours of their own, as on the Mac. The rest takes the colour of the taskbar's
/// own icons.
#[test]
fn only_the_troubles_have_coloured_icons() {
    for mood in Mood::ALL {
        let picture = picture(colors::icon(mood));
        let coloured =
            picture.shapes.iter().any(|shape| matches!(shape.fill, Paint::Color(_)) || matches!(shape.stroke, Paint::Color(_)));
        assert_eq!(coloured, colors::icon_has_colours(mood), "{mood:?}");
    }
}

/// Every colour of MenuColors.cs, in the same order.
#[test]
fn the_colours_are_those_of_the_mac() {
    let colours_of = |path: &str| -> Vec<String> {
        let text = fs::read_to_string(repository().join(path)).unwrap();
        text.match_indices("0x")
            .filter_map(|(at, _)| text.get(at + 2..at + 10))
            .filter(|hex| hex.bytes().all(|byte| byte.is_ascii_hexdigit()))
            .map(str::to_owned)
            .collect()
    };
    let expected: BTreeSet<String> = colours_of("windows/TyshaCore/MenuColors.cs").into_iter().collect();
    let actual: BTreeSet<String> = colours_of("windows/rust/core/src/menu_colors.rs").into_iter().collect();
    assert!(expected.len() > 20, "only {} colours found in MenuColors.cs", expected.len());
    // Black, white and the mask of the arithmetic need no source. The red of the icon next to the clock is in its SVG, and
    // nothing in Rust asks for it by itself.
    let compared = |hex: &&String| !["FF000000", "00FFFFFF", "FFFFFFFF", "FFF0483E"].contains(&hex.as_str());
    assert_eq!(expected.iter().filter(compared).collect::<Vec<_>>(), actual.iter().filter(compared).collect::<Vec<_>>());
    assert_eq!((colors::DARK.small_button, colors::DARK.edge), (0x14FFFFFF, 0x29FFFFFF));
    assert_eq!((colors::LIGHT.small_button, colors::LIGHT.edge), (0x0E000000, 0x24000000));
}

#[test]
fn every_mood_has_the_scene_of_the_mac() {
    for (mood, top) in [(Mood::Active, 0xFF9BF0D8), (Mood::NoAccess, 0xFFFFE39A), (Mood::Error, 0xFFFFBBA8)] {
        assert_eq!(colors::scene(mood).0, top);
    }
    assert_eq!(Mood::ALL.map(colors::scene).into_iter().collect::<BTreeSet<_>>().len(), 5);
    assert_eq!(Mood::ALL.map(colors::cat).into_iter().collect::<BTreeSet<_>>().len(), 5);
}
