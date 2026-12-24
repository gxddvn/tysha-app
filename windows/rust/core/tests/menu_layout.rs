//! The whole menu, without Windows: its sizes, what can be clicked, and that every state can be drawn. Rust only: in C# WPF
//! lays the menu out, and only the check on GitHub sees it.
//!
//! With the variable TYSHA_PICTURES the menu of every state is written into that folder as BMP, with bars for the words, so
//! that a person can look at it on the Mac.

#[path = "common/drawings.rs"]
mod drawings;

use drawings::{bars, measure, save};
use std::path::Path;

use tysha_core::drawing::{Item, paint};
use tysha_core::language::Language;
use tysha_core::menu_layout::{Action, Layout, MenuState, Pointer, SHADOW_ROOM, build};
use tysha_core::status::{Message, Mood, Status};
use tysha_core::theme::{Theme, ThemeChoice};
use tysha_core::trouble::Trouble;

fn state(message: Message) -> MenuState {
    let mood = message.mood();
    MenuState {
        status: Status {
            message,
            is_paused: mood == Mood::Paused,
            can_reach_discord: mood != Mood::NoAccess && message != Message::SleepsWithoutAccess,
        },
        language: Language::Ukrainian,
        system_theme: Theme::Light,
        theme_choice: ThemeChoice::new(None),
        shows_details: false,
        shows_languages: false,
    }
}

fn laid_out(state: &MenuState) -> Layout {
    build(state, &Pointer::default(), &measure)
}

fn button(layout: &Layout, action: Action) -> (f64, f64) {
    let button = layout.buttons.iter().find(|button| button.action == action).unwrap_or_else(|| panic!("no {action:?}"));
    (button.area.center_x(), button.area.center_y())
}

fn messages() -> [Message; 6] {
    [
        Message::Waiting,
        Message::KeepsSoundOff,
        Message::Sleeps,
        Message::NeedsAccess,
        Message::SleepsWithoutAccess,
        Message::Failed(Trouble::ButtonsNotVisible),
    ]
}

#[test]
fn the_menu_has_the_sizes_of_the_mac() {
    let layout = laid_out(&state(Message::Waiting));
    assert_eq!(layout.drawing.width, 300.0);
    // The coloured part, the row of buttons with the big one, the hint and the room around them.
    let expected = 136.0 + 12.0 + (58.0 + 5.0 + 12.0 * 1.33) + 8.0 + 10.5 * 1.33 + 12.0;
    assert!((layout.drawing.height - expected).abs() < 0.01, "{} instead of {expected}", layout.drawing.height);
    let details = Message::Failed(Trouble::ButtonsStrange);
    let mut open = state(details);
    open.shows_details = true;
    assert!(laid_out(&open).drawing.height > laid_out(&state(details)).drawing.height + 60.0);
}

#[test]
fn every_state_has_its_buttons() {
    for message in messages() {
        let state = state(message);
        let layout = laid_out(&state);
        let actions: Vec<Action> = layout.buttons.iter().map(|button| button.action).collect();
        let big = if state.status.is_paused { Action::Resume } else { Action::Pause };
        let has_details = matches!(message.mood(), Mood::Error | Mood::NoAccess) || !state.status.can_reach_discord;
        let details = has_details.then_some(Action::Details);
        let expected: Vec<Action> =
            [Action::Theme].into_iter().chain(details).chain([Action::Languages, big, Action::Quit]).collect();
        assert_eq!(actions, expected, "{message:?}");
        for (index, one) in layout.buttons.iter().enumerate() {
            assert!(!one.name.is_empty());
            assert!(
                one.area.left >= 0.0
                    && one.area.right <= layout.drawing.width
                    && one.area.top >= 0.0
                    && one.area.bottom <= layout.drawing.height
            );
            for other in &layout.buttons[index + 1..] {
                let apart = one.area.right <= other.area.left
                    || other.area.right <= one.area.left
                    || one.area.bottom <= other.area.top
                    || other.area.bottom <= one.area.top;
                assert!(apart, "{:?} and {:?} lie on each other", one.action, other.action);
            }
        }
    }
}

#[test]
fn the_open_list_of_languages_covers_what_is_under_it() {
    let mut state = state(Message::Waiting);
    let closed = laid_out(&state);
    let (x, y) = button(&closed, Action::Languages);
    assert_eq!(closed.button_at(x, y).map(|button| button.action), Some(Action::Languages));
    assert_eq!(closed.button_at(2.0, 2.0).map(|button| button.action), None);

    state.shows_languages = true;
    let open = laid_out(&state);
    assert_eq!(open.drawing.height, closed.drawing.height, "the list lies over the menu and does not make it higher");
    for language in Language::ALL {
        let (x, y) = button(&open, Action::Choose(language));
        assert_eq!(open.button_at(x, y).map(|button| button.action), Some(Action::Choose(language)));
    }
    let cover = open.cover.unwrap();
    assert_eq!(open.button_at(cover.left + 1.0, cover.top + 1.0).map(|button| button.action), None, "the edge of the list");
    let chosen: Vec<&str> = open.buttons.iter().filter(|button| button.is_chosen).map(|button| button.name.as_str()).collect();
    assert_eq!(chosen, ["Українська"]);
}

#[test]
fn the_hint_follows_the_pointer() {
    let state = state(Message::Waiting);
    let last_words = |over: Option<Action>| {
        let layout = build(&state, &Pointer { over, held: None }, &measure);
        layout.drawing.items.iter().rev().find_map(|item| match item {
            Item::Words { words, .. } => Some(words.text.clone()),
            _ => None,
        })
    };
    let texts = state.texts();
    assert_eq!(last_words(None).as_deref(), Some(texts.pause_hint()));
    assert_eq!(last_words(Some(Action::Pause)).as_deref(), Some(texts.pause_hint()));
    assert_eq!(last_words(Some(Action::Quit)).as_deref(), Some(texts.quit_hint()));
    assert_eq!(last_words(Some(Action::Theme)), Some(texts.theme_hint(Theme::Dark, false)));
}

#[test]
fn every_state_can_be_drawn() {
    let folder = std::env::var_os("TYSHA_PICTURES");
    for (index, message) in messages().into_iter().enumerate() {
        for (theme, scale) in [(Theme::Light, 1.0), (Theme::Dark, 1.5)] {
            let mut state = state(message);
            state.system_theme = theme;
            state.shows_details = theme == Theme::Dark;
            state.shows_languages = message == Message::Waiting && theme == Theme::Dark;
            let layout = laid_out(&state);
            let pixels = paint(&layout.drawing, scale, &|words, (x, y)| bars(words, scale, x, y));
            let at = |x: f64, y: f64| {
                let (x, y) = (((x + SHADOW_ROOM) * scale) as usize, ((y + SHADOW_ROOM) * scale) as usize);
                pixels.argb[y * pixels.width + x]
            };
            assert_eq!(pixels.width, ((300.0 + 2.0 * SHADOW_ROOM) * scale) as usize);
            assert_eq!(at(150.0, 80.0) >> 24, 255, "the coloured part hides what is behind it");
            assert_eq!(at(2.0, layout.drawing.height / 1.5) >> 24, 255);
            assert!(at(0.5, 0.5) >> 24 < 128, "the corner is round");
            assert_eq!(pixels.argb[0], 0, "nothing at the edge of the window");
            if let Some(folder) = &folder {
                save(&pixels, &Path::new(folder).join(format!("menu-{index}-{}.bmp", theme.code())));
            }
        }
    }
}
