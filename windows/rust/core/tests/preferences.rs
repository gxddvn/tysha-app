//! What the owner has chosen in the menu, in %LOCALAPPDATA%\Tysha\preferences.ini. The twin of PreferencesTests.cs: both
//! versions read the same file.

mod common;

use common::TemporaryFolder;
use tysha_core::language::Language;
use tysha_core::preferences::{LANGUAGE_KEY, Preferences, THEME_KEY, Values, format, parse};
use tysha_core::theme::Theme;

fn values(pairs: &[(&str, &str)]) -> Values {
    pairs.iter().map(|(key, value)| ((*key).to_owned(), (*value).to_owned())).collect()
}

#[test]
fn nothing_chosen_is_an_empty_file() {
    let folder = TemporaryFolder::new();
    assert!(Preferences::new(folder.path()).read().is_empty());
}

#[test]
fn a_choice_survives_a_restart_and_can_be_taken_back() {
    let folder = TemporaryFolder::new();
    let preferences = Preferences::new(folder.path());
    preferences.save(LANGUAGE_KEY, Some(Language::English.code())).unwrap();
    preferences.save(THEME_KEY, Some(Theme::Dark.code())).unwrap();
    let again = Preferences::new(folder.path()).read();
    assert_eq!(Language::from_code(&again[LANGUAGE_KEY]), Some(Language::English));
    assert_eq!(Theme::from_code(&again[THEME_KEY]), Some(Theme::Dark));
    // Back at the theme of Windows: the menu follows Windows again.
    preferences.save(THEME_KEY, None).unwrap();
    assert_eq!(Preferences::new(folder.path()).read(), values(&[("language", "en")]));
}

#[test]
fn the_file_can_be_read_by_a_person() {
    let chosen = values(&[("theme", "light"), ("language", "uk")]);
    let text = format(&chosen);
    assert!(text.starts_with(';'));
    assert!(text.contains("\r\nlanguage=uk\r\ntheme=light\r\n"));
    assert_eq!(parse(&text), chosen);
}

#[test]
fn what_is_not_understood_is_left_out() {
    let read = parse("# a note\r\n; another\r\nnonsense\r\n = nothing\r\n language = en \r\ntheme=\r\n");
    assert_eq!(read, values(&[("language", "en"), ("theme", "")]));
    assert_eq!(Theme::from_code(&read["theme"]), None);
}

#[test]
fn the_codes_of_the_choices_come_back() {
    for language in Language::ALL {
        assert_eq!(Language::from_code(language.code()), Some(language));
    }
    for theme in [Theme::Light, Theme::Dark] {
        assert_eq!(Theme::from_code(theme.code()), Some(theme));
    }
    assert_eq!(Language::from_code("de"), None);
    assert_eq!(Theme::from_code("blue"), None);
}
