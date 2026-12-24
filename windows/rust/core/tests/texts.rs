//! The words of the menu. The twin of TextsTests.cs.

mod common;

use std::collections::BTreeSet;
use std::fs;

use common::repository;
use tysha_core::language::Language;
use tysha_core::status::{Message, Mood};
use tysha_core::texts::Texts;
use tysha_core::theme::Theme;
use tysha_core::trouble::Trouble;

fn messages() -> Vec<Message> {
    let mut messages = vec![
        Message::Waiting,
        Message::LeavesDictationAlone,
        Message::KeepsSoundOff,
        Message::BringsSoundBack,
        Message::Sleeps,
        Message::SleepsWithoutAccess,
        Message::NeedsAccess,
        Message::NeedsAccessToBringSoundBack,
    ];
    messages
        .extend(Trouble::ALL.into_iter().flat_map(|trouble| [Message::Failed(trouble), Message::CannotBringSoundBack(trouble)]));
    messages
}

fn all(language: Language) -> Vec<String> {
    let texts = Texts::new(language);
    let mut all: Vec<String> = Mood::ALL.map(|mood| texts.title(mood).to_owned()).into();
    all.extend(messages().into_iter().map(|message| texts.text(message)));
    all.extend(messages().into_iter().filter_map(|message| texts.details(message)));
    all.extend([texts.theme_hint(Theme::Light, true), texts.theme_hint(Theme::Dark, false)]);
    let buttons = [texts.pause(), texts.pause_hint(), texts.resume(), texts.resume_hint(), texts.quit(), texts.quit_hint()];
    all.extend(buttons.map(str::to_owned));
    all.extend([texts.choose_language(), texts.how_to_fix(), texts.show_details(), texts.hide_details()].map(str::to_owned));
    all
}

fn is_cyrillic(text: &str) -> bool {
    text.chars().any(|letter| ('\u{0400}'..='\u{04FF}').contains(&letter))
}

#[test]
fn every_text_is_in_its_language() {
    for text in all(Language::Ukrainian) {
        assert!(is_cyrillic(&text), "{text}");
    }
    for text in all(Language::English) {
        assert!(!is_cyrillic(&text) && !text.is_empty(), "{text}");
    }
}

/// On the Mac a missing permission has the button Open Settings instead, also while Tysha sleeps. Windows has no setting to
/// open, so its yellow button shows how to reach Discord (DM-APP-005).
#[test]
fn only_an_error_or_a_missing_access_has_details() {
    for language in Language::ALL {
        for message in messages() {
            let is_about_access = message.mood() == Mood::NoAccess || message == Message::SleepsWithoutAccess;
            let has_details = Texts::new(language).details(message).is_some();
            assert_eq!(has_details, message.mood() == Mood::Error || is_about_access, "{message:?}");
        }
    }
}

/// Five lines next to the cat. A longer one would run into the buttons.
#[test]
fn the_cat_has_room_for_its_words() {
    for language in Language::ALL {
        for message in messages() {
            assert!(Texts::new(language).text(message).chars().count() <= 75, "{message:?}");
        }
    }
}

/// Both versions for Windows say the same words, and TextsTests.cs compares those with the Mac. The window of the
/// installation is not in the Rust version yet, so its words are left out.
#[test]
fn the_words_are_the_same_as_in_the_c_sharp_version() {
    let c_sharp = fs::read_to_string(repository().join("windows/TyshaCore/Texts.cs")).unwrap();
    let (menu, _) = c_sharp.split_once("// The windows of an opened copy").unwrap();
    let rust = fs::read_to_string(repository().join("windows/rust/core/src/texts.rs")).unwrap();
    let expected = pairs(menu, "Say(");
    assert!(expected.len() > 40, "only {} pairs found in Texts.cs", expected.len());
    assert_eq!(expected, pairs(&rust, "say("));
}

/// Every call of say with two texts. In C# a text may be several literals joined with +.
fn pairs(source: &str, call: &str) -> BTreeSet<(String, String)> {
    let mut pairs = BTreeSet::new();
    for (at, _) in source.match_indices(call) {
        let mut rest = source[at + call.len()..].trim_start();
        // The declaration, or a call with other things than texts.
        if source[..at].ends_with(|letter: char| letter.is_alphanumeric()) || !rest.starts_with('"') {
            continue;
        }
        let first = text(&mut rest);
        rest = rest.strip_prefix(',').unwrap_or_else(|| panic!("no comma after «{first}»")).trim_start();
        pairs.insert((first, text(&mut rest)));
    }
    pairs
}

fn text(rest: &mut &str) -> String {
    let mut text = String::new();
    loop {
        let mut letters = rest.strip_prefix('"').expect("a text").chars();
        loop {
            match letters.next().expect("the end of a text") {
                '"' => break,
                '\\' => match letters.next().expect("an escape") {
                    // Rust: the text goes on in the next line.
                    '\n' => letters = letters.as_str().trim_start().chars(),
                    'n' => text.push('\n'),
                    other => text.push(other),
                },
                other => text.push(other),
            }
        }
        *rest = letters.as_str().trim_start();
        match rest.strip_prefix('+') {
            Some(more) => *rest = more.trim_start(),
            None => return text,
        }
    }
}
