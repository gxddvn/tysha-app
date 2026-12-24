//! Which language the menu speaks. The twin of LanguageTests.cs.

use tysha_core::language::Language::{self, English, Ukrainian};

#[test]
fn the_choice_of_the_owner_comes_first() {
    assert_eq!(Language::choose(Some("en"), &["uk-UA"]), English);
    assert_eq!(Language::choose(Some("uk"), &["en-US"]), Ukrainian);
}

/// The languages in Settings → Time & language, then the language of Windows itself.
#[test]
fn the_first_run_looks_at_the_languages_of_windows() {
    let cases: [(Language, &[&str]); 6] = [
        (Ukrainian, &["uk-UA"]),
        (Ukrainian, &["en-US", "uk-ME", "ru-ME"]),
        (Ukrainian, &["uk"]),
        (English, &["en-US", "de-DE"]),
        (English, &["ukx-XX"]),
        (English, &[]),
    ];
    for (language, preferred) in cases {
        assert_eq!(Language::choose(None, preferred), language, "{preferred:?}");
        assert_eq!(Language::choose(Some("something else"), preferred), language, "{preferred:?}");
    }
}
