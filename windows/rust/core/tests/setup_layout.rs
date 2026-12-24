//! Every page of the window of the installation, without Windows: its sizes, what can be pressed, and that it can be drawn.
//! Rust only: in C# WPF lays it out, and only MenuCheck on GitHub draws it.
//!
//! With the variable TYSHA_PICTURES every page is written into that folder as BMP, with bars for the words, so that a person
//! can look at it on the Mac.

#[path = "common/drawings.rs"]
mod drawings;

use drawings::{bars, measure, save};
use std::path::Path;
use tysha_core::drawing::paint;
use tysha_core::language::Language;
use tysha_core::opening::InstallationProblem;
use tysha_core::setup_layout::{Action, LEAST_HEIGHT, Layout, Pointer, SHADOW_ROOM, WIDTH, build, default_action, together};
use tysha_core::setup_page::SetupPage;
use tysha_core::texts::Texts;
use tysha_core::theme::Theme;

type MakePage = fn(&Texts) -> SetupPage;

const PAGES: [(&str, MakePage); 14] = [
    ("install", SetupPage::install),
    ("installing", SetupPage::installing),
    ("installed", SetupPage::installed),
    ("update", |texts| SetupPage::update(texts, "1.0.0", "1.0.1")),
    ("updating", SetupPage::updating),
    ("updated", |texts| SetupPage::updated(texts, "1.0.1")),
    ("running", |texts| SetupPage::running(texts, "1.0.1")),
    ("remove", SetupPage::remove),
    ("removing", SetupPage::removing),
    ("removed", |texts| SetupPage::removed(texts, false)),
    ("removed-by-hand", |texts| SetupPage::removed(texts, true)),
    ("does-not-stop", |texts| SetupPage::problem(texts, &InstallationProblem::DoesNotStop)),
    ("does-not-start", |texts| SetupPage::problem(texts, &InstallationProblem::DoesNotStart)),
    ("long-reason", |texts| {
        SetupPage::problem(texts, &InstallationProblem::Other("The process cannot access the file. ".repeat(12)))
    }),
];

fn laid_out(page: &SetupPage, texts: &Texts, theme: Theme, focus: Option<Action>) -> Layout {
    build(page, texts, theme, &Pointer::default(), focus, &measure)
}

#[test]
fn every_page_has_its_buttons_in_their_places() {
    for language in Language::ALL {
        let texts = Texts::new(language);
        for (name, make) in PAGES {
            let page = make(&texts);
            let layout = laid_out(&page, &texts, Theme::Light, None);
            let mut expected: Vec<Action> = Language::ALL.map(Action::Choose).into();
            expected.extend((!page.is_busy).then_some(Action::Close));
            expected.extend(page.other.is_some().then_some(Action::Other));
            expected.push(Action::Main);
            let actions: Vec<Action> = layout.buttons.iter().map(|button| button.action).collect();
            assert_eq!(actions, expected, "{name}");
            assert_eq!(layout.button(Action::Main).unwrap().is_enabled, !page.is_busy, "{name}");
            let chosen: Vec<Action> =
                layout.buttons.iter().filter(|button| button.is_chosen).map(|button| button.action).collect();
            assert_eq!(chosen, [Action::Choose(language)], "{name}");
            for (index, one) in layout.buttons.iter().enumerate() {
                let area = one.area;
                assert!(!one.name.is_empty());
                assert!(area.left > 256.0 && area.right <= WIDTH && area.top >= 0.0 && area.bottom <= layout.drawing.height);
                for other in &layout.buttons[index + 1..] {
                    assert!(area.right <= other.area.left || area.bottom <= other.area.top, "{name}: {:?}", one.action);
                }
                assert_eq!(layout.button_at(area.center_x(), area.center_y()).map(|button| button.action), Some(one.action));
            }
            assert!(layout.button_at(10.0, 10.0).is_none());
        }
    }
}

#[test]
fn a_page_is_as_high_as_its_words_need() {
    let texts = Texts::new(Language::Ukrainian);
    for (name, make) in PAGES {
        let height = laid_out(&make(&texts), &texts, Theme::Light, None).drawing.height;
        assert!(height >= LEAST_HEIGHT, "{name}");
        assert_eq!(height > LEAST_HEIGHT + 30.0, name == "long-reason", "{name} is {height} high");
    }
}

#[test]
fn tab_goes_around_and_leaves_out_what_cannot_be_pressed() {
    let texts = Texts::new(Language::Ukrainian);
    let layout = laid_out(&SetupPage::remove(&texts), &texts, Theme::Light, None);
    let mut seen = Vec::new();
    let mut at = None;
    for _ in 0..6 {
        at = layout.next(at, false);
        seen.extend(at);
    }
    let first = Action::Choose(Language::ALL[0]);
    assert_eq!(seen, [first, Action::Choose(Language::ALL[1]), Action::Close, Action::Other, Action::Main, first]);
    assert_eq!(layout.next(None, true), Some(Action::Main));
    assert_eq!(layout.next(Some(first), true), Some(Action::Main));
    assert_eq!(layout.next(Some(Action::Main), true), Some(Action::Other));

    let busy = laid_out(&SetupPage::removing(&texts), &texts, Theme::Light, None);
    assert_eq!(busy.next(Some(Action::Choose(Language::ALL[1])), false), Some(first), "the button of a busy page");
}

/// An Enter pressed by chance must not remove Tysha.
#[test]
fn enter_never_removes() {
    let texts = Texts::new(Language::English);
    for (name, make) in PAGES {
        let expected = if name == "remove" { Action::Other } else { Action::Main };
        assert_eq!(default_action(&make(&texts)), expected, "{name}");
    }
}

#[test]
fn a_word_of_one_letter_stays_with_the_next_one() {
    assert_eq!(together("Іти з дому і в поле"), "Іти з\u{A0}дому і\u{A0}в\u{A0}поле");
    assert_eq!(together("I am a cat"), "I\u{A0}am a\u{A0}cat");
    // The end of a word is not a word, and neither is a number.
    assert_eq!(together("м’я кота, 5 kg"), "м’я кота, 5 kg");
}

#[test]
fn every_page_can_be_drawn() {
    let folder = std::env::var_os("TYSHA_PICTURES");
    for (name, make) in PAGES {
        for (language, theme, scale) in [(Language::Ukrainian, Theme::Light, 1.0), (Language::English, Theme::Dark, 1.5)] {
            let texts = Texts::new(language);
            let page = make(&texts);
            let layout = laid_out(&page, &texts, theme, Some(Action::Main));
            let pixels = paint(&layout.drawing, scale, &|words, (x, y)| bars(words, scale, x, y));
            let at = |x: f64, y: f64| {
                let (x, y) = (((x + SHADOW_ROOM) * scale) as usize, ((y + SHADOW_ROOM) * scale) as usize);
                pixels.argb[y * pixels.width + x]
            };
            assert_eq!(pixels.width, ((WIDTH + 2.0 * SHADOW_ROOM) * scale) as usize);
            assert_eq!(at(100.0, 200.0) >> 24, 255);
            assert_eq!(at(600.0, 200.0) >> 24, 255);
            assert!(at(0.5, 0.5) >> 24 < 128, "the corner is round");
            assert_eq!(pixels.argb[0], 0, "nothing at the edge of the window");
            if let Some(folder) = &folder {
                save(&pixels, &Path::new(folder).join(format!("setup-{name}-{}.bmp", theme.code())));
            }
        }
    }
}
