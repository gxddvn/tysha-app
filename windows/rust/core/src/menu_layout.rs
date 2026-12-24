//! What is where in the menu: the cat with the status above, the buttons below, and between them what to do about a problem.
//! The same as MenuView.cs and MenuView.swift; the sizes are in points and come from docs/specs/DM-APP-004.md. Only the size
//! of a text comes from Windows, so the whole menu is laid out in the tests too.

use crate::language::Language;
use crate::menu_colors as colors;
use crate::menu_colors::MenuColors;
use crate::menu_placement::Area;
use crate::status::{Mood, Status};
use crate::texts::Texts;
use crate::theme::{Theme, ThemeChoice};

pub const WIDTH: f64 = 300.0;
/// Room for the shadow around the menu: the window is this much larger on every side.
pub const SHADOW_ROOM: f64 = 24.0;
pub const CORNERS: f64 = 16.0;
pub const SCENE_HEIGHT: f64 = 136.0;
const EDGE: f64 = 0.7;

/// Everything the menu shows.
#[derive(Clone, Debug)]
pub struct MenuState {
    pub status: Status,
    pub language: Language,
    /// What Windows has chosen.
    pub system_theme: Theme,
    pub theme_choice: ThemeChoice,
    pub shows_details: bool,
    pub shows_languages: bool,
}

impl MenuState {
    pub fn theme(&self) -> Theme {
        self.theme_choice.resolve(self.system_theme)
    }

    pub fn texts(&self) -> Texts {
        Texts::new(self.language)
    }

    /// A menu that opens again starts folded.
    pub fn fold(&mut self) {
        self.shows_details = false;
        self.shows_languages = false;
    }

    fn theme_hint(&self) -> String {
        let other = self.theme().other();
        self.texts().theme_hint(other, other == self.system_theme)
    }
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Action {
    Theme,
    Details,
    Languages,
    Pause,
    Resume,
    Quit,
    Choose(Language),
}

/// Where the pointer is.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct Pointer {
    pub over: Option<Action>,
    /// The left button went down on this one and has not come up yet.
    pub held: Option<Action>,
}

impl Pointer {
    /// A little lighter under the pointer, darker while pressed.
    fn brightness(&self, action: Action) -> f64 {
        if self.held == Some(action) {
            -0.1
        } else if self.over == Some(action) {
            0.06
        } else {
            0.0
        }
    }
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Weight {
    Regular,
    Medium,
    SemiBold,
    Bold,
    Black,
}

/// A text as Windows measures and draws it.
#[derive(Clone, Debug, PartialEq)]
pub struct Words {
    pub text: String,
    pub size: f64,
    pub weight: Weight,
    /// How wide the lines may be; one line when None.
    pub width: Option<f64>,
    /// How high each line is; as the font has it when None.
    pub line_height: Option<f64>,
}

impl Words {
    fn new(text: impl Into<String>, size: f64, weight: Weight) -> Self {
        Self { text: text.into(), size, weight, width: None, line_height: None }
    }
}

/// One thing to draw. The later ones are above the earlier.
#[derive(Clone, Debug)]
pub enum Item {
    Rounded {
        area: Area,
        corners: f64,
        argb: u32,
    },
    Gradient {
        area: Area,
        top: u32,
        bottom: u32,
    },
    Edge {
        area: Area,
        corners: f64,
        thickness: f64,
        argb: u32,
    },
    Shadow {
        area: Area,
        corners: f64,
        blur: f64,
        opacity: f64,
    },
    Picture {
        name: &'static str,
        area: Area,
        current: u32,
    },
    Words {
        words: Words,
        x: f64,
        y: f64,
        argb: u32,
    },
    /// Everything up to the next one is seen only inside the panel, or only inside the coloured part of it.
    Clip(Clip),
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Clip {
    None,
    Panel,
    Scene,
}

#[derive(Clone, Debug)]
pub struct Button {
    pub action: Action,
    /// What Narrator, and the check on GitHub, call it.
    pub name: String,
    pub help: String,
    pub is_chosen: bool,
    pub area: Area,
}

pub struct Layout {
    pub width: f64,
    pub height: f64,
    pub items: Vec<Item>,
    pub buttons: Vec<Button>,
    /// The open list of languages: what is under it cannot be clicked.
    pub cover: Option<Area>,
}

impl Layout {
    /// The button at a point of the menu.
    pub fn button_at(&self, x: f64, y: f64) -> Option<&Button> {
        let is_covered = self.cover.is_some_and(|cover| cover.contains(x, y));
        self.buttons
            .iter()
            .filter(|button| !is_covered || matches!(button.action, Action::Choose(_)))
            .find(|button| button.area.contains(x, y))
    }
}

/// The size of a text in points.
pub type Measure<'a> = &'a dyn Fn(&Words) -> (f64, f64);

pub fn build(state: &MenuState, pointer: &Pointer, measure: Measure) -> Layout {
    let mut builder = Builder {
        state,
        pointer,
        measure,
        texts: state.texts(),
        look: MenuColors::of(state.theme()),
        items: Vec::new(),
        buttons: Vec::new(),
    };
    builder.scene();
    let mut y = SCENE_HEIGHT + 12.0;
    y = builder.what_to_do(y);
    y = builder.row_of_buttons(y);
    y = builder.hint(y);
    let height = y + 12.0;
    let panel = Area::new(0.0, 0.0, WIDTH, height);

    let mut items = vec![
        Item::Shadow { area: moved(panel, 0.0, 4.0), corners: CORNERS, blur: 20.0, opacity: 0.3 },
        Item::Rounded { area: panel, corners: CORNERS, argb: builder.look.panel },
    ];
    let cover = state.shows_languages.then(|| builder.languages(height));
    items.append(&mut builder.items);
    items.push(Item::Clip(Clip::None));
    items.push(Item::Edge { area: panel, corners: CORNERS, thickness: EDGE, argb: builder.look.edge });
    Layout { width: WIDTH, height, items, buttons: builder.buttons, cover }
}

fn sized(x: f64, y: f64, width: f64, height: f64) -> Area {
    Area::new(x, y, x + width, y + height)
}

fn moved(area: Area, x: f64, y: f64) -> Area {
    Area::new(area.left + x, area.top + y, area.right + x, area.bottom + y)
}

struct Builder<'a> {
    state: &'a MenuState,
    pointer: &'a Pointer,
    measure: Measure<'a>,
    texts: Texts,
    look: &'static MenuColors,
    items: Vec<Item>,
    buttons: Vec<Button>,
}

impl Builder<'_> {
    fn circle(&mut self, center_x: f64, top: f64, size: f64, argb: u32) {
        self.items.push(Item::Rounded { area: sized(center_x - size / 2.0, top, size, size), corners: size / 2.0, argb });
    }

    fn picture(&mut self, name: &'static str, x: f64, y: f64, width: f64, height: f64, current: u32) {
        self.items.push(Item::Picture { name, area: sized(x, y, width, height), current });
    }

    fn words(&mut self, words: Words, x: f64, y: f64, argb: u32) {
        self.items.push(Item::Words { words, x, y, argb });
    }

    /// One line in the middle around `center_x`; returns its bottom.
    fn centered(&mut self, words: Words, center_x: f64, y: f64, argb: u32) -> f64 {
        let (width, height) = (self.measure)(&words);
        self.words(words, center_x - width / 2.0, y, argb);
        y + height
    }

    fn button(&mut self, action: Action, name: impl Into<String>, help: impl Into<String>, area: Area) -> f64 {
        self.buttons.push(Button { action, name: name.into(), help: help.into(), is_chosen: false, area });
        self.pointer.brightness(action)
    }

    /// The coloured part: the status, the words of the cat and the cat itself.
    fn scene(&mut self) {
        let mood = self.state.status.mood();
        let (top, bottom) = colors::scene(mood);
        self.items.push(Item::Clip(Clip::Scene));
        self.items.push(Item::Gradient { area: sized(0.0, 0.0, WIDTH, SCENE_HEIGHT), top, bottom });
        self.circle(152.0 + 85.0, 20.0, 170.0, colors::with_opacity(colors::WHITE, 0.25));
        self.picture(colors::cat(mood), 160.0, 24.0, 134.0, 134.0 * 700.0 / 760.0, colors::BLACK);
        if mood == Mood::Paused {
            for (letter, size, opacity, x, y) in
                [("z", 13.0, 0.55, 219.0, 30.0), ("z", 18.0, 0.7, 231.0, 16.0), ("Z", 23.0, 0.85, 246.0, 2.0)]
            {
                self.words(Words::new(letter, size, Weight::Black), x, y, colors::with_opacity(colors::INK, opacity));
            }
        }

        let sign = if mood == Mood::Active { 9.0 } else { 12.0 };
        let title = Words::new(self.texts.title(mood), 12.0, Weight::Bold);
        let (title_width, title_height) = (self.measure)(&title);
        let pill = sized(12.0, 12.0, 9.0 + sign + 5.0 + title_width + 9.0, 23.0);
        self.items.push(Item::Rounded { area: pill, corners: 11.5, argb: colors::with_opacity(colors::WHITE, 0.92) });
        self.picture(colors::sign(mood), pill.left + 9.0, pill.center_y() - sign / 2.0, sign, sign, colors::sign_colour(mood));
        // One point of room below: the words stand half a point higher than the middle.
        self.words(title, pill.left + 9.0 + sign + 5.0, pill.center_y() - (title_height + 1.0) / 2.0, colors::INK);
        let message = Words {
            width: Some(142.0),
            line_height: Some(16.0),
            ..Words::new(self.texts.text(self.state.status.message), 13.0, Weight::SemiBold)
        };
        self.words(message, 12.0, pill.bottom + 8.0, colors::INK);
        self.theme_button();
        self.items.push(Item::Clip(Clip::Panel));
    }

    /// Shows the theme of the menu now, and the last line says what a click brings.
    fn theme_button(&mut self) {
        let area = sized(WIDTH - 38.0, 0.0, 38.0, 38.0);
        let bright = self.button(Action::Theme, self.state.theme_hint(), "", area);
        self.circle(area.center_x(), 8.0, 22.0, colors::brighter(colors::with_opacity(colors::WHITE, 0.45), bright));
        let name = if self.state.theme() == Theme::Dark { "theme-dark" } else { "theme-light" };
        let ink = colors::brighter(colors::with_opacity(colors::INK, 0.75), bright);
        self.picture(name, area.center_x() - 6.5, area.center_y() - 6.5, 13.0, 13.0, ink);
    }

    /// What to do about a problem: how to reach Discord, or the details of an error.
    fn what_to_do(&mut self, y: f64) -> f64 {
        let is_open = self.state.shows_details;
        let chevron = if is_open { "chevron-up" } else { "chevron-down" };
        let details = self.texts.details(self.state.status.message);
        if !self.state.status.can_reach_discord {
            // The yellow button stands where "Open Settings" is on the Mac. Windows has no setting for this, so it shows how
            // to start Discord again.
            let label = if is_open { self.texts.hide_details() } else { self.texts.how_to_fix() };
            let area = sized(12.0, y, WIDTH - 24.0, 30.0);
            let bright = self.button(Action::Details, label, "", area);
            self.items.push(Item::Rounded { area, corners: 8.0, argb: colors::brighter(colors::YELLOW_BUTTON, bright) });
            let words = Words::new(label, 13.0, Weight::SemiBold);
            let (width, height) = (self.measure)(&words);
            let x = area.center_x() - (width + 16.0) / 2.0;
            self.words(words, x, area.center_y() - height / 2.0, colors::INK);
            self.picture(chevron, x + width + 6.0, area.center_y() - 4.5, 10.0, 10.0, colors::INK);
            let mut bottom = area.bottom;
            if let (true, Some(details)) = (is_open, details) {
                bottom = self.explanation(details, bottom + 10.0);
            }
            return bottom + 12.0;
        }
        let Some(details) = details else { return y };
        let y = if is_open { self.explanation(details, y) + 6.0 } else { y };
        let label = if is_open { self.texts.hide_details() } else { self.texts.show_details() };
        let words = Words::new(label, 12.0, Weight::SemiBold);
        let (width, height) = (self.measure)(&words);
        let bright = self.button(Action::Details, label, "", sized(14.0, y, width + 13.0, height));
        let red = colors::brighter(self.look.red, bright);
        self.words(words, 14.0, y, red);
        self.picture(chevron, 14.0 + width + 4.0, y + height / 2.0 - 3.5, 9.0, 9.0, red);
        y + height + 10.0
    }

    fn explanation(&mut self, text: String, y: f64) -> f64 {
        // 1.5 more than the font itself, as lineSpacing(1.5) on the Mac.
        let (_, line) = (self.measure)(&Words::new("X", 12.0, Weight::Regular));
        let words = Words { width: Some(WIDTH - 28.0), line_height: Some(line + 1.5), ..Words::new(text, 12.0, Weight::Regular) };
        let (_, height) = (self.measure)(&words);
        self.words(words, 14.0, y, self.look.text);
        y + height
    }

    fn row_of_buttons(&mut self, y: f64) -> f64 {
        let is_paused = self.state.status.is_paused;
        let (action, label, help) = if is_paused {
            (Action::Resume, self.texts.resume(), self.texts.resume_hint())
        } else {
            (Action::Pause, self.texts.pause(), self.texts.pause_hint())
        };
        // The big one stands in the middle, 112 wide, and the small ones 74 on its sides.
        let words = Words::new(label, 12.0, Weight::SemiBold);
        let height = 58.0 + 5.0 + (self.measure)(&words).1;
        let left = (WIDTH - 74.0 - 112.0 - 74.0) / 2.0;

        let bright =
            self.small(Action::Languages, self.texts.choose_language(), self.state.language.name(), sized(left, y, 74.0, height));
        let _ = bright;
        self.picture(self.state.language.flag(), left + 37.0 - 10.5, y + 10.0 + 19.0 - 7.0, 21.0, 14.0, colors::BLACK);

        let area = sized(left + 74.0, y, 112.0, height);
        let bright = self.button(action, label, help, area);
        let colour = if is_paused { self.look.green } else { self.look.violet };
        self.circle(area.center_x(), y, 58.0, colors::brighter(colour, bright));
        // Otherwise a triangle does not look centred.
        let (name, shift) = if is_paused { ("button-play", 2.0) } else { ("button-pause", 0.0) };
        let white = colors::brighter(colors::WHITE, bright);
        self.picture(name, area.center_x() - 12.0 + shift, y + 17.0, 24.0, 24.0, white);
        self.centered(words, area.center_x(), y + 63.0, colors::brighter(self.look.text, bright));

        let area = sized(area.right, y, 74.0, height);
        let bright = self.small(Action::Quit, self.texts.quit(), self.texts.quit_hint(), area);
        self.picture("button-power", area.center_x() - 9.5, y + 10.0 + 9.5, 19.0, 19.0, colors::brighter(self.look.text, bright));
        y + height
    }

    /// A small button without its picture.
    fn small(&mut self, action: Action, label: &'static str, help: &'static str, area: Area) -> f64 {
        let bright = self.button(action, label, help, area);
        self.circle(area.center_x(), area.top + 10.0, 38.0, colors::brighter(self.look.small_button, bright));
        let words = Words::new(label, 10.5, Weight::Medium);
        self.centered(words, area.center_x(), area.top + 53.0, colors::brighter(self.look.dim_text, bright));
        bright
    }

    /// The last line: what the button under the pointer does.
    fn hint(&mut self, y: f64) -> f64 {
        let hint = match self.pointer.over {
            Some(Action::Quit) => self.texts.quit_hint().to_owned(),
            Some(Action::Theme) => self.state.theme_hint(),
            _ if self.state.status.is_paused => self.texts.resume_hint().to_owned(),
            _ => self.texts.pause_hint().to_owned(),
        };
        self.centered(Words::new(hint, 10.5, Weight::Regular), WIDTH / 2.0, y + 8.0, self.look.dim_text)
    }

    /// Inside the menu and not a menu of Windows: that one would take the keyboard and run a loop of its own.
    fn languages(&mut self, menu_height: f64) -> Area {
        const ROW: f64 = 24.0;
        let around = 5.0 + EDGE;
        let height = ROW * Language::ALL.len() as f64 + 2.0 * around;
        let area = sized(36.0, menu_height - 9.0 - height, 158.0, height);
        self.items.push(Item::Shadow { area: moved(area, 0.0, 3.0), corners: 8.0, blur: 16.0, opacity: 0.3 });
        self.items.push(Item::Rounded { area, corners: 8.0, argb: self.look.panel });
        self.items.push(Item::Edge { area, corners: 8.0, thickness: EDGE, argb: self.look.edge });
        for (index, language) in Language::ALL.into_iter().enumerate() {
            let row = sized(area.left + around, area.top + around + ROW * index as f64, area.width() - 2.0 * around, ROW);
            let action = Action::Choose(language);
            let bright = self.button(action, language.name(), "", row);
            let is_chosen = language == self.state.language;
            if let Some(button) = self.buttons.last_mut() {
                button.is_chosen = is_chosen;
            }
            if bright != 0.0 {
                self.items.push(Item::Rounded { area: row, corners: 5.0, argb: self.look.small_button });
            }
            if is_chosen {
                self.picture("checkmark", row.left + 6.0, row.center_y() - 5.5, 11.0, 11.0, self.look.text);
            }
            self.picture(language.flag(), row.left + 23.0, row.center_y() - 5.5, 16.0, 11.0, colors::BLACK);
            let words = Words::new(language.name(), 13.0, Weight::Regular);
            let (_, height) = (self.measure)(&words);
            self.words(words, row.left + 45.0, row.center_y() - height / 2.0, self.look.text);
        }
        area
    }
}
