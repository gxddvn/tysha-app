//! One page of the window that installs, updates and removes Tysha: which cat, which words and which buttons. The same as
//! SetupPage.cs. The window asks for the page again when the person changes the language, so a page is always made from the
//! texts. How it is drawn is in setup_layout.rs. The Mac has alerts of macOS instead (OpenedByHand.swift).

use crate::menu_colors;
use crate::opening::InstallationProblem;
use crate::status::Mood;
use crate::texts::Texts;

/// The cat of the icon, pleased. No mood of the menu has it.
pub const HAPPY_CAT: &str = "cat-happy";

const NAME: &str = "Tysha";

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct SetupPage {
    /// The name of the window on the taskbar.
    pub window: String,
    /// Under the name of Tysha: installation, update or removal. None when it is none of them.
    pub part: Option<String>,
    /// Its colours are behind the cat.
    pub mood: Mood,
    /// The name of its picture.
    pub cat: &'static str,
    pub title: String,
    /// Short lines with a sign in front of each. A page has either them or a text.
    pub points: Vec<String>,
    /// Whether the points go one after another: 1, 2, 3 in place of check marks.
    pub are_steps: bool,
    pub text: Option<String>,
    /// The coloured button.
    pub main: String,
    /// The other button, None when there is only one.
    pub other: Option<String>,
    /// The coloured button is red, and Enter presses the other one.
    pub is_destructive: bool,
    /// Tysha is being installed or removed: no button can be pressed and the window cannot be closed.
    pub is_busy: bool,
}

impl SetupPage {
    fn new(window: &str, part: Option<&str>, mood: Mood, title: impl Into<String>, main: &str) -> Self {
        Self {
            window: window.to_owned(),
            part: part.map(str::to_owned),
            mood,
            cat: menu_colors::cat(mood),
            title: title.into(),
            points: Vec::new(),
            are_steps: false,
            text: None,
            main: main.to_owned(),
            other: None,
            is_destructive: false,
            is_busy: false,
        }
    }

    fn busy(texts: &Texts, window: &str, part: &str, mood: Mood, title: &str) -> Self {
        Self {
            text: Some(texts.not_long().to_owned()),
            is_busy: true,
            ..Self::new(window, Some(part), mood, title, texts.one_moment())
        }
    }

    pub fn install(texts: &Texts) -> Self {
        Self {
            points: texts.install_points(),
            other: Some(texts.cancel().to_owned()),
            ..Self::new(texts.setup_window(), Some(texts.setup()), Mood::Active, texts.install_title(), texts.install())
        }
    }

    pub fn installing(texts: &Texts) -> Self {
        Self::busy(texts, texts.setup_window(), texts.setup(), Mood::SoundOff, texts.installing())
    }

    pub fn installed(texts: &Texts) -> Self {
        Self {
            cat: HAPPY_CAT,
            points: texts.installed_steps(),
            are_steps: true,
            ..Self::new(texts.setup_window(), Some(texts.setup()), Mood::Active, texts.installed_title(), texts.fine())
        }
    }

    /// `old` is the version that is there now, `next` that of the opened file.
    pub fn update(texts: &Texts, old: &str, next: &str) -> Self {
        Self {
            points: texts.update_points(old, next),
            other: Some(texts.cancel().to_owned()),
            ..Self::new(texts.setup_window(), Some(texts.updates()), Mood::Active, texts.update_title(), texts.update())
        }
    }

    pub fn updating(texts: &Texts) -> Self {
        Self::busy(texts, texts.setup_window(), texts.updates(), Mood::SoundOff, texts.updating())
    }

    pub fn updated(texts: &Texts, version: &str) -> Self {
        Self {
            cat: HAPPY_CAT,
            text: Some(texts.updated_text(version)),
            ..Self::new(texts.setup_window(), Some(texts.updates()), Mood::Active, texts.updated_title(), texts.fine())
        }
    }

    pub fn running(texts: &Texts, version: &str) -> Self {
        Self {
            text: Some(texts.running_text().to_owned()),
            other: Some(texts.remove().to_owned()),
            ..Self::new(NAME, None, Mood::Active, texts.running_title(version), texts.fine())
        }
    }

    pub fn remove(texts: &Texts) -> Self {
        Self {
            points: texts.remove_steps(),
            are_steps: true,
            other: Some(texts.cancel().to_owned()),
            is_destructive: true,
            ..Self::new(NAME, Some(texts.removal()), Mood::NoAccess, texts.remove_title(), texts.remove_now())
        }
    }

    pub fn removing(texts: &Texts) -> Self {
        Self::busy(texts, NAME, texts.removal(), Mood::NoAccess, texts.removing())
    }

    /// `leaves_headphones_off`: Tysha has turned them off and could not put them back.
    pub fn removed(texts: &Texts, leaves_headphones_off: bool) -> Self {
        let mood = if leaves_headphones_off { Mood::NoAccess } else { Mood::Paused };
        Self {
            text: Some(texts.removed_text(leaves_headphones_off).to_owned()),
            ..Self::new(NAME, Some(texts.removal()), mood, texts.removed_title(), texts.fine())
        }
    }

    pub fn problem(texts: &Texts, problem: &InstallationProblem) -> Self {
        Self { text: Some(texts.problem(problem)), ..Self::new(NAME, None, Mood::Error, texts.problem_title(), texts.fine()) }
    }
}
