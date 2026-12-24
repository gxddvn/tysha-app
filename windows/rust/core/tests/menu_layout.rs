//! The whole menu, without Windows: its sizes, what can be clicked, and that every state can be drawn. Rust only: in C# WPF
//! lays the menu out, and only the check on GitHub sees it.
//!
//! With the variable TYSHA_PICTURES the menu of every state is written into that folder as BMP, with bars for the words, so
//! that a person can look at it on the Mac.

use std::path::Path;

use tysha_core::language::Language;
use tysha_core::menu_layout::{Action, Layout, MenuState, Pointer, SHADOW_ROOM, Words, build};
use tysha_core::menu_paint::paint;
use tysha_core::raster::{Mask, Pixels};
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

/// About as wide and high as Segoe UI.
fn measure(words: &Words) -> (f64, f64) {
    let letter = words.size * 0.54;
    let line = words.line_height.unwrap_or(words.size * 1.33);
    let mut lines = 1.0;
    let mut width: f64 = 0.0;
    let mut widest: f64 = 0.0;
    for word in words.text.split_inclusive(' ') {
        let more = word.chars().count() as f64 * letter;
        if words.width.is_some_and(|limit| width > 0.0 && width + more > limit) {
            lines += 1.0;
            width = 0.0;
        }
        width += more;
        widest = widest.max(width);
    }
    (widest, lines * line)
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
    assert_eq!(layout.width, 300.0);
    // The coloured part, the row of buttons with the big one, the hint and the room around them.
    let expected = 136.0 + 12.0 + (58.0 + 5.0 + 12.0 * 1.33) + 8.0 + 10.5 * 1.33 + 12.0;
    assert!((layout.height - expected).abs() < 0.01, "{} instead of {expected}", layout.height);
    let details = Message::Failed(Trouble::ButtonsStrange);
    let mut open = state(details);
    open.shows_details = true;
    assert!(laid_out(&open).height > laid_out(&state(details)).height + 60.0);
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
                one.area.left >= 0.0 && one.area.right <= layout.width && one.area.top >= 0.0 && one.area.bottom <= layout.height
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
    assert_eq!(open.height, closed.height, "the list lies over the menu and does not make it higher");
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
        layout.items.iter().rev().find_map(|item| match item {
            tysha_core::menu_layout::Item::Words { words, .. } => Some(words.text.clone()),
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
            let pixels = paint(&layout, scale, &|words, (x, y)| bars(words, scale, x, y));
            let at = |x: f64, y: f64| {
                let (x, y) = (((x + SHADOW_ROOM) * scale) as usize, ((y + SHADOW_ROOM) * scale) as usize);
                pixels.argb[y * pixels.width + x]
            };
            assert_eq!(pixels.width, ((300.0 + 2.0 * SHADOW_ROOM) * scale) as usize);
            assert_eq!(at(150.0, 80.0) >> 24, 255, "the coloured part hides what is behind it");
            assert_eq!(at(2.0, layout.height / 1.5) >> 24, 255);
            assert!(at(0.5, 0.5) >> 24 < 128, "the corner is round");
            assert_eq!(pixels.argb[0], 0, "nothing at the edge of the window");
            if let Some(folder) = &folder {
                save(&pixels, &Path::new(folder).join(format!("menu-{index}-{}.bmp", theme.code())));
            }
        }
    }
}

/// A bar in place of every word: the tests have no font.
fn bars(words: &Words, scale: f64, x: f64, y: f64) -> Mask {
    let (width, height) = measure(words);
    let (wide, high) = ((width * scale) as usize, (height * scale) as usize);
    let line = words.line_height.unwrap_or(words.size * 1.33) * scale;
    let covered =
        (0..wide * high).map(|at| if (0.35..0.75).contains(&((at / wide) as f64 % line / line)) { 0.6 } else { 0.0 }).collect();
    Mask { left: x as i32, top: y as i32, width: wide, height: high, covered }
}

/// 32 bits for a pixel, from the bottom row up, over a middling grey.
fn save(pixels: &Pixels, path: &Path) {
    let size = (pixels.argb.len() * 4) as u32;
    let mut bytes = b"BM".to_vec();
    for number in [54 + size, 0, 54, 40, pixels.width as u32, pixels.height as u32] {
        bytes.extend(number.to_le_bytes());
    }
    bytes.extend([1, 0, 32, 0]);
    for number in [0, size, 0, 0, 0, 0u32] {
        bytes.extend(number.to_le_bytes());
    }
    for row in pixels.argb.chunks(pixels.width).rev() {
        for argb in row {
            let clear = 255 - (argb >> 24);
            bytes.extend([0, 8, 16].map(|shift| ((argb >> shift & 0xFF) + 0xB0 * clear / 255) as u8));
            bytes.push(255);
        }
    }
    std::fs::write(path, bytes).unwrap();
}
