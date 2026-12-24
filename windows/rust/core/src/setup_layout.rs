//! What is where on a page of the window that installs, updates and removes Tysha: the cat on the left, what to do on the
//! right. The same as SetupView.cs; the sizes are in points and come from docs/specs/DM-APP-006.md, the colours are those of
//! the menu. Which page it is, setup_page.rs says.

use crate::drawing::{self, Clip, Drawing, Item, Measure, Weight, Words, moved, sized};
use crate::language::Language;
use crate::menu_colors as colors;
use crate::menu_colors::MenuColors;
use crate::menu_placement::Area;
use crate::setup_page::SetupPage;
use crate::texts::Texts;
use crate::theme::Theme;

pub const WIDTH: f64 = 680.0;
/// A long reason of a problem makes the window higher.
pub const LEAST_HEIGHT: f64 = 384.0;
pub const SHADOW_ROOM: f64 = 32.0;
const CORNERS: f64 = 16.0;
const SCENE_WIDTH: f64 = 256.0;
/// Between the coloured part and the words, and between the words and the right edge.
const SIDE: f64 = 30.0;
const WORDS_LEFT: f64 = SCENE_WIDTH + SIDE;
const WORDS_WIDTH: f64 = WIDTH - WORDS_LEFT - SIDE;
const WORDS_TOP: f64 = 16.0 + 34.0 + 24.0;
/// The buttons and what is around them, from the words to the lower edge.
const BUTTONS: f64 = 20.0 + 44.0 + 22.0;
const CHOSEN_ON_DARK: u32 = 0xFF55555E;

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Action {
    Choose(Language),
    /// The cross.
    Close,
    /// The other button.
    Other,
    /// The coloured button.
    Main,
}

pub type Pointer = drawing::Pointer<Action>;
pub type Button = drawing::Button<Action>;

pub struct Layout {
    pub drawing: Drawing,
    /// In the order of the Tab key.
    pub buttons: Vec<Button>,
}

impl Layout {
    pub fn button_at(&self, x: f64, y: f64) -> Option<&Button> {
        self.buttons.iter().find(|button| button.area.contains(x, y))
    }

    pub fn button(&self, action: Action) -> Option<&Button> {
        self.buttons.iter().find(|button| button.action == action)
    }

    /// The button that Tab goes to from this one, or Shift+Tab. Around in a circle, from the first one when none has the
    /// keyboard.
    pub fn next(&self, from: Option<Action>, is_back: bool) -> Option<Action> {
        let mut enabled: Vec<Action> =
            self.buttons.iter().filter(|button| button.is_enabled).map(|button| button.action).collect();
        if is_back {
            enabled.reverse();
        }
        let after = from.and_then(|from| enabled.iter().position(|action| *action == from)).map_or(0, |at| at + 1);
        enabled.get(after).or(enabled.first()).copied()
    }
}

/// What Enter presses when no button has the keyboard. An Enter pressed by chance must not remove Tysha.
pub fn default_action(page: &SetupPage) -> Action {
    if page.is_destructive { Action::Other } else { Action::Main }
}

/// `focus` is the button that has the keyboard, once a key has brought it there.
pub fn build(
    page: &SetupPage,
    texts: &Texts,
    theme: Theme,
    pointer: &Pointer,
    focus: Option<Action>,
    measure: Measure,
) -> Layout {
    let look = MenuColors::of(theme);
    let is_light = theme == Theme::Light;
    let mut builder = Builder {
        page,
        texts,
        pointer,
        measure,
        look,
        is_light,
        main: if page.is_destructive { look.red } else { look.violet },
        // White on the darker colours of the light theme, ink on the lighter ones of the dark theme.
        on_main: if is_light { colors::WHITE } else { colors::INK },
        items: Vec::new(),
        buttons: Vec::new(),
    };
    // The words first: they say how high the window is.
    let bottom = builder.words_of_the_page();
    let words = std::mem::take(&mut builder.items);
    let height = (bottom + BUTTONS).max(LEAST_HEIGHT);
    let panel = sized(0.0, 0.0, WIDTH, height);
    builder.items = vec![
        Item::Shadow { area: moved(panel, 0.0, 6.0), corners: CORNERS, blur: 28.0, opacity: 0.3 },
        Item::Rounded { area: panel, corners: CORNERS, argb: look.panel },
    ];
    builder.scene(height);
    builder.items.push(Item::Clip(Clip::Panel));
    builder.items.extend(words);
    builder.top();
    builder.buttons_below(height);
    let ring = focus.and_then(|focus| builder.buttons.iter().find(|button| button.action == focus)).map(|button| {
        let area = button.area.inflate(3.0);
        // In violet, which both themes have.
        Item::Edge { area, corners: corners(button.action) + 3.0, thickness: 2.0, argb: MenuColors::of(Theme::Dark).violet }
    });
    builder.items.extend(ring);
    builder.items.push(Item::Clip(Clip::None));
    builder.items.push(Item::Edge { area: panel, corners: CORNERS, thickness: 0.7, argb: look.edge });
    let drawing = Drawing { width: WIDTH, height, corners: CORNERS, room: SHADOW_ROOM, items: builder.items };
    Layout { drawing, buttons: builder.buttons }
}

fn corners(button: Action) -> f64 {
    match button {
        Action::Choose(_) => 14.0,
        Action::Close => 16.0,
        Action::Other | Action::Main => 22.0,
    }
}

struct Builder<'a> {
    page: &'a SetupPage,
    texts: &'a Texts,
    pointer: &'a Pointer,
    measure: Measure<'a>,
    look: &'static MenuColors,
    is_light: bool,
    main: u32,
    on_main: u32,
    items: Vec<Item>,
    buttons: Vec<Button>,
}

impl Builder<'_> {
    // The coloured part: the name, what is going on, and the cat.

    fn scene(&mut self, height: f64) {
        let (top, bottom) = colors::scene(self.page.mood);
        let scene = sized(0.0, 0.0, SCENE_WIDTH, height);
        self.items.push(Item::Clip(Clip::Part(scene)));
        self.items.push(Item::Gradient { area: scene, top, bottom });
        // Both hold on to the bottom, so that the cat sits on it in a higher window too.
        let circle = sized(scene.center_x() - 140.0, height - 4.0 - 280.0, 280.0, 280.0);
        self.rounded(circle, 140.0, colors::with_opacity(colors::WHITE, 0.25));
        let cat = 224.0 * 700.0 / 760.0;
        // The picture has a little room under the chin.
        self.picture(self.page.cat, sized(scene.center_x() - 112.0, height + 20.0 - cat, 224.0, cat), colors::BLACK);
        let width = SCENE_WIDTH - 24.0 - 16.0;
        self.words(words("Tysha", 26.0, 32.0, Weight::Bold, width), 24.0, 22.0, colors::INK);
        if let Some(part) = &self.page.part {
            self.words(words(part, 13.0, 18.0, Weight::SemiBold, width), 24.0, 22.0 + 32.0 + 1.0, colors::INK);
        }
    }

    // The right part: the words, the languages and the cross, the buttons.

    /// Returns their bottom.
    fn words_of_the_page(&mut self) -> f64 {
        let title = self.balanced(words(&self.page.title, 23.0, 30.0, Weight::Bold, WORDS_WIDTH));
        let mut y = WORDS_TOP + self.words(title, WORDS_LEFT, WORDS_TOP, self.look.text) + 16.0;
        for (index, point) in self.page.points.iter().enumerate() {
            if index > 0 {
                y += 14.0;
            }
            y += self.point(index, point, y);
        }
        if let Some(text) = &self.page.text {
            y += self.words(words(text, 14.0, 22.0, Weight::Regular, WORDS_WIDTH), WORDS_LEFT, y, self.look.text);
        }
        y
    }

    /// Returns its height.
    fn point(&mut self, index: usize, text: &str, y: f64) -> f64 {
        let circle = sized(WORDS_LEFT, y, 22.0, 22.0);
        self.rounded(circle, 11.0, self.main);
        if self.page.are_steps {
            self.centered(one_line((index + 1).to_string(), 12.0, 16.0, Weight::Bold), circle, self.on_main);
        } else {
            self.picture("checkmark", inside(circle, 13.0, 13.0), self.on_main);
        }
        let left = circle.right + 11.0;
        let width = WORDS_LEFT + WORDS_WIDTH - left;
        self.words(words(text, 14.0, 22.0, Weight::Regular, width), left, y, self.look.text).max(22.0)
    }

    fn top(&mut self) {
        let row = Area::new(0.0, 16.0, WIDTH - 18.0, 16.0 + 34.0);
        let cross = sized(row.right - 32.0, row.center_y() - 16.0, 32.0, 32.0);
        let right = if self.page.is_busy { row.right } else { cross.left - 10.0 };
        let names: Vec<(Language, Words, f64)> = Language::ALL
            .into_iter()
            .map(|language| {
                let name = one_line(language.name(), 12.0, 16.0, Weight::SemiBold);
                let width = (self.measure)(&name).0;
                (language, name, width)
            })
            .collect();
        let width_of = |name: f64| 11.0 + 18.0 + 6.0 + name + 11.0;
        let all: f64 = names.iter().map(|(_, _, name)| width_of(*name)).sum();
        let group = Area::new(right - all - 6.0, row.top, right, row.bottom);
        self.rounded(group, 17.0, self.look.small_button);
        let mut x = group.left + 3.0;
        for (language, name, width) in names {
            let area = sized(x, group.top + 3.0, width_of(width), 28.0);
            let is_chosen = language == self.texts.language;
            let bright = self.button(Action::Choose(language), language.name(), area);
            if let Some(button) = self.buttons.last_mut() {
                // As in the menu: a screen reader says which one it is.
                button.is_chosen = is_chosen;
            }
            if is_chosen {
                self.rounded(area, 14.0, if self.is_light { colors::WHITE } else { CHOSEN_ON_DARK });
            } else if bright != 0.0 {
                self.rounded(area, 14.0, self.look.small_button);
            }
            self.picture(language.flag(), sized(x + 11.0, area.center_y() - 6.0, 18.0, 12.0), colors::BLACK);
            self.words(name, x + 11.0 + 18.0 + 6.0, area.center_y() - 8.0, self.look.text);
            x = area.right;
        }
        if !self.page.is_busy {
            let bright = self.button(Action::Close, self.texts.close(), cross);
            self.rounded(cross, 16.0, self.small(bright));
            self.picture("close", inside(cross, 11.0, 11.0), self.look.text);
        }
    }

    fn buttons_below(&mut self, height: f64) {
        let (top, right) = (height - 22.0 - 44.0, WIDTH - SIDE);
        let label = one_line(self.page.main.as_str(), 15.0, 20.0, Weight::Bold);
        let width = ((self.measure)(&label).0 + 2.0 * 26.0).max(132.0);
        let main = sized(right - width, top, width, 44.0);
        if let Some(other) = &self.page.other {
            let label = one_line(other.as_str(), 14.0, 20.0, Weight::SemiBold);
            let width = (self.measure)(&label).0 + 2.0 * 20.0;
            let area = sized(main.left - 10.0 - width, top, width, 44.0);
            let bright = self.button(Action::Other, other, area);
            self.pill(label, area, self.small(bright), self.look.text);
        }
        let bright = self.button(Action::Main, &self.page.main, main);
        if let Some(button) = self.buttons.last_mut() {
            button.is_enabled = !self.page.is_busy;
        }
        let (mut colour, mut on_it) = (colors::brighter(self.main, bright), self.on_main);
        if self.page.is_busy {
            // The whole button is seen through; under it is nothing but the panel.
            colour = colors::mixed(self.look.panel, self.main, 0.55);
            on_it = colors::mixed(self.look.panel, self.on_main, 0.55);
        }
        self.pill(label, main, colour, on_it);
    }

    fn pill(&mut self, label: Words, area: Area, colour: u32, on_it: u32) {
        self.rounded(area, 22.0, colour);
        // One point of room below: the words stand half a point higher than the middle.
        self.centered(label, Area { bottom: area.bottom - 1.0, ..area }, on_it);
    }

    /// The quiet background. It is seen through, so a brightness would not show: it gets thicker instead.
    fn small(&self, brightness: f64) -> u32 {
        let thicker = if brightness < 0.0 {
            2.2
        } else if brightness > 0.0 {
            1.6
        } else {
            1.0
        };
        let colour = self.look.small_button;
        colors::with_opacity(colour, (f64::from(colour >> 24) / 255.0 * thicker).min(1.0))
    }

    // Pieces

    /// Returns how much brighter it is because of the pointer.
    fn button(&mut self, action: Action, name: &str, area: Area) -> f64 {
        let name = name.to_owned();
        self.buttons.push(Button { action, name, help: String::new(), is_chosen: false, is_enabled: true, area });
        self.pointer.brightness(action)
    }

    fn rounded(&mut self, area: Area, corners: f64, argb: u32) {
        self.items.push(Item::Rounded { area, corners, argb });
    }

    fn picture(&mut self, name: &'static str, area: Area, current: u32) {
        self.items.push(Item::Picture { name, area, current });
    }

    /// Returns their height.
    fn words(&mut self, words: Words, x: f64, y: f64, argb: u32) -> f64 {
        let height = (self.measure)(&words).1;
        self.items.push(Item::Words { words, x, y, argb });
        height
    }

    fn centered(&mut self, words: Words, area: Area, argb: u32) {
        let (width, height) = (self.measure)(&words);
        self.items.push(Item::Words { words, x: area.center_x() - width / 2.0, y: area.center_y() - height / 2.0, argb });
    }

    /// Lines of about the same length: as narrow as it can be without one more line.
    fn balanced(&self, words: Words) -> Words {
        let at = |width: f64| Words { width: Some(width), ..words.clone() };
        let height = (self.measure)(&words).1;
        let mut narrow = WORDS_WIDTH;
        // Not narrower than half: a title of one line stays as it is.
        while narrow - 4.0 > WORDS_WIDTH / 2.0 && (self.measure)(&at(narrow - 4.0)).1 <= height {
            narrow -= 4.0;
        }
        // A little room, because Windows rounds to whole pixels.
        at((narrow + 2.0).min(WORDS_WIDTH))
    }
}

fn inside(area: Area, width: f64, height: f64) -> Area {
    sized(area.center_x() - width / 2.0, area.center_y() - height / 2.0, width, height)
}

fn words(text: &str, size: f64, line: f64, weight: Weight, width: f64) -> Words {
    Words { width: Some(width), line_height: Some(line), ..Words::new(together(text), size, weight) }
}

fn one_line(text: impl Into<String>, size: f64, line: f64, weight: Weight) -> Words {
    Words { line_height: Some(line), ..Words::new(text, size, weight) }
}

/// A word of one letter goes to the next line with the word after it: no "з" or "I" alone at the end.
pub fn together(text: &str) -> String {
    let mut joined = String::with_capacity(text.len());
    // The letter before this one, and the one before that.
    let (mut before, mut last) = (None, None);
    for letter in text.chars() {
        let is_in_a_word = |letter: Option<char>| letter.is_some_and(|letter: char| letter.is_alphanumeric() || letter == '’');
        let is_alone = last.is_some_and(char::is_alphabetic) && !is_in_a_word(before);
        joined.push(if letter == ' ' && is_alone { '\u{A0}' } else { letter });
        (before, last) = (last, Some(letter));
    }
    joined
}
