//! The icon next to the clock at the sizes that Windows asks for. Rust only.

use std::collections::BTreeSet;

use tysha_core::menu_colors as colors;
use tysha_core::menu_icon;
use tysha_core::status::Mood;
use tysha_core::theme::Theme;

#[test]
fn every_mood_has_an_icon_of_its_own_at_every_size() {
    for size in [16, 20, 24, 32] {
        let icons: BTreeSet<Vec<u32>> = Mood::ALL.into_iter().map(|mood| menu_icon::draw(mood, Theme::Dark, size).argb).collect();
        assert_eq!(icons.len(), Mood::ALL.len());
    }
}

/// White on a dark taskbar and black on a light one; the troubles have the same colours on both.
#[test]
fn the_icon_follows_the_taskbar() {
    for mood in Mood::ALL {
        let on = |taskbar| menu_icon::draw(mood, taskbar, 16);
        let brightest = |taskbar| on(taskbar).argb.iter().map(|argb| argb & 0xFF).max().unwrap();
        assert_eq!(on(Theme::Dark).argb == on(Theme::Light).argb, colors::icon_has_colours(mood), "{mood:?}");
        if !colors::icon_has_colours(mood) {
            assert_eq!((brightest(Theme::Dark), brightest(Theme::Light)), (255, 0), "{mood:?}");
        }
        let covered = on(Theme::Dark).argb.iter().filter(|argb| *argb >> 24 > 128).count();
        assert!((60..200).contains(&covered), "{mood:?}: {covered} of 256 pixels");
    }
}
