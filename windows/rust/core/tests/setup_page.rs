//! Twins of windows/TyshaCore.Tests/SetupPageTests.cs: the pages of the window that installs, updates and removes Tysha.
//! Windows only: the Mac shows alerts of macOS (DM-APP-006).

use tysha_core::language::Language;
use tysha_core::menu_colors;
use tysha_core::opening::InstallationProblem;
use tysha_core::setup_page::{HAPPY_CAT, SetupPage};
use tysha_core::status::Mood;
use tysha_core::texts::Texts;

fn pages(language: Language) -> Vec<(&'static str, SetupPage)> {
    let texts = Texts::new(language);
    vec![
        ("install", SetupPage::install(&texts)),
        ("installing", SetupPage::installing(&texts)),
        ("installed", SetupPage::installed(&texts)),
        ("update", SetupPage::update(&texts, "1.0.0", "1.0.1")),
        ("updating", SetupPage::updating(&texts)),
        ("updated", SetupPage::updated(&texts, "1.0.1")),
        ("running", SetupPage::running(&texts, "1.0.1")),
        ("remove", SetupPage::remove(&texts)),
        ("removing", SetupPage::removing(&texts)),
        ("removed", SetupPage::removed(&texts, false)),
        ("removed, headphones off", SetupPage::removed(&texts, true)),
        ("problem", SetupPage::problem(&texts, &InstallationProblem::DoesNotStop)),
    ]
}

fn page(language: Language, name: &str) -> SetupPage {
    pages(language).into_iter().find(|(key, _)| *key == name).unwrap_or_else(|| panic!("no page {name}")).1
}

#[test]
fn every_page_says_something() {
    for language in Language::ALL {
        for (key, page) in pages(language) {
            let case = format!("{key}, {language:?}");
            assert!(!page.title.is_empty() && !page.main.is_empty() && !page.window.is_empty(), "{case}");
            // Either points or a text: both would not fit.
            assert!(page.points.is_empty() == page.text.is_some(), "{case}");
            assert!(page.points.len() <= 3, "{case}");
        }
    }
}

/// Enter presses the coloured button, but not before a removal: one pressed by chance must erase nothing.
#[test]
fn only_the_removal_is_destructive() {
    let destructive: Vec<_> =
        pages(Language::English).into_iter().filter(|(_, page)| page.is_destructive).map(|(key, _)| key).collect();
    assert_eq!(vec!["remove"], destructive);
    assert!(page(Language::English, "remove").other.is_some());
}

#[test]
fn nothing_can_be_pressed_while_it_works() {
    let busy: Vec<_> = pages(Language::English).into_iter().filter(|(_, page)| page.is_busy).collect();
    assert_eq!(vec!["installing", "updating", "removing"], busy.iter().map(|(key, _)| *key).collect::<Vec<_>>());
    for (key, page) in busy {
        assert!(page.other.is_none(), "{key}");
    }
}

#[test]
fn the_update_names_both_versions() {
    for language in Language::ALL {
        let first = &page(language, "update").points[0];
        assert!(first.contains("1.0.0"), "{first}");
        assert!(first.contains("1.0.1"), "{first}");
    }
}

#[test]
fn the_cat_shows_how_it_went() {
    let cat = |name: &str| page(Language::English, name).cat;
    assert_eq!(HAPPY_CAT, cat("installed"));
    assert_eq!(HAPPY_CAT, cat("updated"));
    assert_eq!(menu_colors::cat(Mood::Paused), cat("removed"));
    // The person still has to turn the headphones on by hand.
    assert_eq!(menu_colors::cat(Mood::NoAccess), cat("removed, headphones off"));
    assert_eq!(menu_colors::cat(Mood::Error), cat("problem"));
}
