//! Light or dark. The twin of ThemeTests.cs.

use tysha_core::theme::{Theme, ThemeChoice};

const BOTH: [Theme; 2] = [Theme::Light, Theme::Dark];

#[test]
fn without_a_choice_it_looks_like_windows() {
    for saved in [None, Some(""), Some("something else")] {
        let choice = ThemeChoice::new(saved);
        for system in BOTH {
            assert_eq!(choice.resolve(system), system);
        }
    }
}

#[test]
fn every_click_changes_what_is_seen() {
    for system in BOTH {
        let mut choice = ThemeChoice::new(None);
        choice.toggle(system);
        assert_eq!(choice.resolve(system), system.other());
        choice.toggle(system);
        assert_eq!(choice.resolve(system), system);
        assert_eq!(choice.chosen(), None, "it follows Windows again");
        assert_eq!(choice.resolve(system.other()), system.other());
    }
}

/// Windows may change from light to dark in the evening.
#[test]
fn the_choice_stays_when_windows_changes() {
    for system in BOTH {
        let mut choice = ThemeChoice::new(None);
        choice.toggle(system);
        let chosen = system.other();
        assert_eq!(choice.resolve(chosen), chosen);
        assert_eq!(choice.resolve(system), chosen);
        // A click while Windows happens to look the same still changes what is seen.
        choice.toggle(chosen);
        assert_eq!(choice.resolve(chosen), system);
    }
}

#[test]
fn the_choice_survives_a_restart() {
    for chosen in BOTH {
        let choice = ThemeChoice::new(Some(chosen.code()));
        for system in BOTH {
            assert_eq!(choice.resolve(system), chosen);
        }
    }
}
