//! The words of the menu and of the window of the installation. The twin of TextsTests.cs.

mod common;

use std::collections::BTreeSet;

use common::source;
use tysha_core::language::Language;
use tysha_core::opening::InstallationProblem;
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
    all.extend(windows(&texts));
    all
}

/// The windows of an opened copy (DM-APP-006).
fn windows(texts: &Texts) -> Vec<String> {
    let problems =
        [InstallationProblem::DoesNotStop, InstallationProblem::DoesNotStart, InstallationProblem::Other("1".to_owned())];
    let mut all: Vec<String> = problems.iter().map(|problem| texts.problem(problem)).collect();
    let fixed = [
        texts.setup_window(),
        texts.setup(),
        texts.updates(),
        texts.removal(),
        texts.install_title(),
        texts.install(),
        texts.installing(),
        texts.update_title(),
        texts.update(),
        texts.updating(),
        texts.cancel(),
        texts.close(),
        texts.not_long(),
        texts.one_moment(),
        texts.installed_title(),
        texts.updated_title(),
        texts.fine(),
        texts.running_text(),
        texts.remove(),
        texts.remove_title(),
        texts.remove_now(),
        texts.removing(),
        texts.removed_title(),
        texts.removed_text(true),
        texts.removed_text(false),
        texts.problem_title(),
    ];
    all.extend(fixed.map(str::to_owned));
    all.extend([texts.updated_text("2"), texts.running_title("1")]);
    all.extend(texts.install_points());
    all.extend(texts.update_points("1", "2"));
    all.extend(texts.installed_steps());
    all.extend(texts.remove_steps());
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

/// Both versions for Windows say the same words, and TextsTests.cs compares those with the Mac.
#[test]
fn the_words_are_the_same_as_in_the_c_sharp_version() {
    let c_sharp = source("windows/TyshaCore/Texts.cs");
    let rust = source("windows/rust/core/src/texts.rs");
    let expected = pairs(&c_sharp, "Say(");
    assert!(expected.len() > 40, "only {} pairs found in Texts.cs", expected.len());
    // In Rust a text with something put into it is written with fill instead of say.
    let mut actual = pairs(&rust, "say(");
    actual.extend(pairs(&rust, "fill("));
    let only_c_sharp: Vec<_> = expected.difference(&actual).collect();
    let only_rust: Vec<_> = actual.difference(&expected).collect();
    assert!(
        only_c_sharp.is_empty() && only_rust.is_empty(),
        "only in Texts.cs: {only_c_sharp:#?}\nonly in texts.rs: {only_rust:#?}"
    );
}

/// Every call of say or fill with two texts. In C# a text may be several literals joined with +. A value put into a text,
/// such as {old}, stays as it is written: both versions call it the same.
fn pairs(source: &str, call: &str) -> BTreeSet<(String, String)> {
    let mut pairs = BTreeSet::new();
    for (at, _) in source.match_indices(call) {
        let mut rest = source[at + call.len()..].trim_start();
        // The declaration, a longer name that ends the same, or a call with other things than texts.
        if source[..at].ends_with(|letter: char| letter.is_alphanumeric() || letter == '_') || !starts_a_text(rest) {
            continue;
        }
        let first = text(&mut rest);
        rest = rest.strip_prefix(',').unwrap_or_else(|| panic!("no comma after «{first}»")).trim_start();
        let second = text(&mut rest);
        // After the two texts fill has the values.
        assert!(rest.starts_with([')', ',']), "no end of the call after «{second}»");
        pairs.insert((first, second));
    }
    pairs
}

/// A literal, or an interpolated one of C#.
fn starts_a_text(rest: &str) -> bool {
    rest.starts_with('"') || rest.starts_with("$\"")
}

fn text(rest: &mut &str) -> String {
    let mut text = String::new();
    loop {
        let literal = rest.strip_prefix('$').unwrap_or(rest);
        let mut letters = literal.strip_prefix('"').expect("a text").chars();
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
