//! The window that installs, updates and removes Tysha (DM-APP-006), the same as SetupWindow.cs. One window for the whole way:
//! its pages change, it stays. Each call shows a page and comes back with the answer, so opened_by_hand.rs reads from top to
//! bottom. It lives on the thread that made it. What is on a page is in the logic: setup_page.rs and setup_layout.rs.

mod window;

use crate::ui::provider::{Ask, Element, Keyboard, Seen};
use crate::ui::text::TextEngine;
use crate::ui::{system_look, window as any_window};
use std::cell::Cell;
use std::sync::Arc;
use std::thread;
use std::time::{Duration, Instant};
use tysha_core::drawing::{self, Item, Words};
use tysha_core::language::Language;
use tysha_core::menu_placement::Area;
use tysha_core::opening::InstallationProblem;
use tysha_core::raster::Mask;
use tysha_core::setup_layout::{Action, Layout, Pointer, SHADOW_ROOM, build, default_action};
use tysha_core::setup_page::SetupPage;
use tysha_core::texts::Texts;
use tysha_core::theme::Theme;
use window::{Key, Mailbox, Note};
use windows::Win32::Foundation::{HWND, POINT};
use windows::Win32::System::Com::{COINIT_APARTMENTTHREADED, CoInitializeEx};
use windows::Win32::UI::Accessibility::UIA_WindowControlTypeId;
use windows::Win32::UI::Input::KeyboardAndMouse::GetCapture;
use windows::Win32::UI::WindowsAndMessaging::{DestroyWindow, GetCursorPos, SetWindowTextW};
use windows::core::{Error, HSTRING, Result};

/// A page that only tells what is going on stays at least so long, or it would only flicker.
const LEAST_WORK: Duration = Duration::from_millis(700);

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Answer {
    /// The coloured button.
    Main,
    /// The other one.
    Other,
    /// The cross, Escape or Alt+F4.
    Closed,
}

type MakePage = Box<dyn Fn(&Texts) -> SetupPage>;

pub struct SetupWindow {
    window: HWND,
    mailbox: Arc<Mailbox>,
    seen: Arc<Seen>,
    text: TextEngine,
    texts: Texts,
    theme: Theme,
    /// The person has chosen a language in the window.
    on_language: Box<dyn Fn(Language)>,
    page: Option<MakePage>,
    /// Counts the pages, so that a button of the last one cannot be taken for one of this.
    turned: i32,
    /// As it was drawn last, with what Enter presses.
    layout: Option<(Layout, Action)>,
    scale: f64,
    pointer: Pointer,
    /// Where the pointer is on the page, in points; None when it is elsewhere.
    pointed_at: Option<(f64, f64)>,
    /// The button that has the keyboard, once a key has brought it there.
    focus: Option<Action>,
    is_shown: bool,
}

impl SetupWindow {
    pub fn new(language: Language, theme: Theme, on_language: Box<dyn Fn(Language)>) -> Result<Self> {
        // SAFETY: this thread lives as long as the program. Windows wants an apartment of its own for a thread with windows.
        let _ = unsafe { CoInitializeEx(None, COINIT_APARTMENTTHREADED) };
        let mailbox = Arc::new(Mailbox::new()?);
        let text = TextEngine::new()?;
        let window = window::create()?;
        let seen = Seen::new(window, UIA_WindowControlTypeId);
        window::listen(mailbox.clone(), seen.clone());
        Ok(Self {
            window,
            mailbox,
            seen,
            text,
            texts: Texts::new(language),
            theme,
            on_language,
            page: None,
            turned: 0,
            layout: None,
            scale: system_look::scale(),
            pointer: Pointer::default(),
            pointed_at: None,
            focus: None,
            is_shown: false,
        })
    }

    /// Shows a page and waits for a button.
    pub fn ask(&mut self, page: impl Fn(&Texts) -> SetupPage + 'static) -> Result<Answer> {
        self.turn(Box::new(page))?;
        loop {
            self.mailbox.wait(|| Note::Close);
            while let Some(note) = self.mailbox.next() {
                if let Some(answer) = self.handle(note) {
                    return Ok(answer);
                }
            }
        }
    }

    /// Shows a page while the work goes on on a thread of its own: it may take 15 s, and the window has to answer Windows
    /// meanwhile. No button of such a page can be pressed, and nothing closes the window.
    pub fn work<T: Send>(
        &mut self,
        page: impl Fn(&Texts) -> SetupPage + 'static,
        work: impl FnOnce() -> std::result::Result<T, InstallationProblem> + Send,
    ) -> std::result::Result<T, InstallationProblem> {
        self.turn(Box::new(page)).map_err(|failure| InstallationProblem::Other(failure.message()))?;
        let mailbox = self.mailbox.clone();
        thread::scope(|scope| {
            let start = Instant::now();
            let worker = thread::Builder::new()
                .name("setup".into())
                .spawn_scoped(scope, move || {
                    let result = work();
                    if result.is_ok() {
                        thread::sleep(LEAST_WORK.saturating_sub(start.elapsed()));
                    }
                    mailbox.leave(Note::WorkIsDone);
                    result
                })
                .map_err(|failure| InstallationProblem::Other(failure.to_string()))?;
            'working: loop {
                self.mailbox.wait(|| Note::Close);
                while let Some(note) = self.mailbox.next() {
                    if matches!(note, Note::WorkIsDone) {
                        break 'working;
                    }
                    self.handle(note);
                }
            }
            worker.join().unwrap_or_else(|_| Err(InstallationProblem::Other("the work failed".into())))
        })
    }

    fn turn(&mut self, page: MakePage) -> Result<()> {
        // A second click before the page has changed answers nothing more.
        self.mailbox.clear();
        self.page = Some(page);
        self.turned += 1;
        (self.focus, self.pointer.held) = (None, None);
        self.draw()?;
        if !self.is_shown {
            window::show(self.window);
            self.is_shown = true;
        } else {
            self.seen.tell_new_page();
        }
        Ok(())
    }

    /// None when nothing is answered by it.
    fn handle(&mut self, note: Note) -> Option<Answer> {
        match note {
            Note::Moved(x, y) => self.pointer_moved(Some((x, y))),
            Note::Left => self.pointer_moved(None),
            Note::Pressed(x, y) => {
                self.pointer_moved(Some((x, y)));
                self.pointer.held = self.pointer.over;
                self.draw_again();
            }
            Note::Released(x, y) => {
                self.pointer_moved(Some((x, y)));
                let held = self.pointer.held.take();
                self.draw_again();
                return self.press(held.filter(|_| held == self.pointer.over)?);
            }
            Note::Key(Key::Tab { is_back }) => {
                let next = self.layout.as_ref().and_then(|(layout, _)| layout.next(self.focus, is_back));
                self.bring_keyboard_to(next);
            }
            Note::Key(Key::Enter) => return self.press(self.focus.or(self.layout.as_ref().map(|(_, default)| *default))?),
            Note::Key(Key::Space) => return self.press(self.focus?),
            Note::Key(Key::Escape) => return self.press(Action::Close),
            Note::Invoked(action) => return self.press(action),
            Note::Focused(action) => self.bring_keyboard_to(Some(action)),
            Note::Placed => {
                if let (Some(place), Some((layout, _))) = (window::place(self.window), &self.layout) {
                    self.seen.moved(on_screen(place, self.scale, panel(layout)));
                }
            }
            Note::Close => return Some(Answer::Closed),
            Note::WorkIsDone => {}
        }
        None
    }

    fn press(&mut self, action: Action) -> Option<Answer> {
        // A busy page has no cross, and its button cannot be pressed.
        self.layout.as_ref()?.0.button(action).filter(|button| button.is_enabled)?;
        match action {
            Action::Main => Some(Answer::Main),
            Action::Other => Some(Answer::Other),
            Action::Close => Some(Answer::Closed),
            Action::Choose(language) => {
                if language != self.texts.language {
                    self.texts = Texts::new(language);
                    (self.on_language)(language);
                    // It is as good as a new page, as in WPF: Enter goes on instead of choosing the same language again.
                    // UI Automation brings the keyboard to a button before it presses it.
                    self.focus = None;
                    self.draw_again();
                }
                None
            }
        }
    }

    fn bring_keyboard_to(&mut self, action: Option<Action>) {
        self.focus = action;
        self.draw_again();
        if let Some(action) = action {
            self.seen.tell_focus(self.id(action));
        }
    }

    fn pointer_moved(&mut self, to: Option<(i32, i32)>) {
        let in_points = |pixels: i32| f64::from(pixels) / self.scale - SHADOW_ROOM;
        self.pointed_at = to.map(|(x, y)| (in_points(x), in_points(y)));
        let before = self.pointer;
        self.pointer.over = self.layout.as_ref().and_then(|(layout, _)| self.over(layout));
        // SAFETY: only asks Windows.
        if to.is_none() && unsafe { GetCapture() } != self.window {
            // Gone without holding on to the pointer: the press is over.
            self.pointer.held = None;
        }
        if self.pointer != before {
            self.draw_again();
        }
    }

    fn over(&self, layout: &Layout) -> Option<Action> {
        let (x, y) = self.pointed_at?;
        layout.button_at(x, y).filter(|button| button.is_enabled).map(|button| button.action)
    }

    /// The same page, for the pointer or the keyboard. If that fails, the page only stays as it was.
    fn draw_again(&mut self) {
        let _ = self.draw();
    }

    fn draw(&mut self) -> Result<()> {
        let Some(page) = self.page.as_ref().map(|page| page(&self.texts)) else { return Ok(()) };
        let scale = self.scale;
        let failed: Cell<Option<Error>> = Cell::new(None);
        let measure = |words: &Words| {
            self.text.measure(words).unwrap_or_else(|failure| {
                failed.set(Some(failure));
                (0.0, 0.0)
            })
        };
        let lay_out = |pointer: &Pointer| build(&page, &self.texts, self.theme, pointer, self.focus, &measure);
        let mut layout = lay_out(&self.pointer);
        // Another button may have come under the pointer that did not move.
        let over = self.over(&layout);
        if over != self.pointer.over {
            self.pointer.over = over;
            layout = build(&page, &self.texts, self.theme, &self.pointer, self.focus, &measure);
        }
        let write = |words: &Words, at: (f64, f64)| {
            self.text.write(words, at, scale).unwrap_or_else(|failure| {
                failed.set(Some(failure));
                Mask::empty()
            })
        };
        let pixels = drawing::paint(&layout.drawing, scale, &write);
        let words = words_of(&layout, &measure);
        if let Some(failure) = failed.take() {
            return Err(failure);
        }

        let first = (!self.is_shown).then(|| in_the_middle(pixels.width, pixels.height));
        // SAFETY: the window is ours, and Windows copies the text.
        let _ = unsafe { SetWindowTextW(self.window, &HSTRING::from(page.window.as_str())) };
        any_window::put(self.window, &pixels, first)?;
        let whole = Area::default();
        window::set_places(
            on_screen(whole, scale, panel(&layout)),
            layout.buttons.iter().map(|button| on_screen(whole, scale, button.area)).collect(),
        );
        if let Some(place) = window::place(self.window) {
            let elements = self.elements(&layout, words, place);
            self.seen.update(&page.window, on_screen(place, scale, panel(&layout)), elements);
        }
        self.layout = Some((layout, default_action(&page)));
        Ok(())
    }

    // What UI Automation sees

    fn elements(&self, layout: &Layout, words: Vec<(String, Area)>, place: Area) -> Vec<Element> {
        let words = words.into_iter().enumerate().map(|(index, (name, area))| Element {
            id: self.turned * 1000 + 100 + index as i32,
            name,
            help: String::new(),
            is_chosen: false,
            is_enabled: true,
            area: on_screen(place, self.scale, area),
            press: None,
            keyboard: None,
        });
        let buttons = layout.buttons.iter().map(|button| Element {
            id: self.id(button.action),
            name: button.name.clone(),
            help: button.help.clone(),
            is_chosen: button.is_chosen,
            is_enabled: button.is_enabled,
            area: on_screen(place, self.scale, button.area),
            press: Some(self.ask_for(button.action, Note::Invoked)),
            keyboard: Some(Keyboard {
                is_here: self.focus == Some(button.action),
                take: self.ask_for(button.action, Note::Focused),
            }),
        });
        words.chain(buttons).collect()
    }

    fn ask_for(&self, action: Action, note: fn(Action) -> Note) -> Ask {
        let mailbox = self.mailbox.clone();
        Arc::new(move || mailbox.leave(note(action)))
    }

    fn id(&self, action: Action) -> i32 {
        self.turned * 1000
            + match action {
                Action::Main => 1,
                Action::Other => 2,
                Action::Close => 3,
                Action::Choose(language) => 10 + language as i32,
            }
    }
}

impl Drop for SetupWindow {
    fn drop(&mut self) {
        self.seen.clear();
        // SAFETY: the window is of this thread, and nobody uses it after this.
        let _ = unsafe { DestroyWindow(self.window) };
        window::stop_listening();
    }
}

/// The words that are not on a button: those are its name already.
fn words_of(layout: &Layout, measure: &dyn Fn(&Words) -> (f64, f64)) -> Vec<(String, Area)> {
    let is_on_a_button = |x: f64, y: f64| layout.buttons.iter().any(|button| button.area.contains(x + 1.0, y + 1.0));
    let words = layout.drawing.items.iter().filter_map(|item| match item {
        Item::Words { words, x, y, .. } if !is_on_a_button(*x, *y) => {
            let (width, height) = measure(words);
            Some((words.text.clone(), Area::new(*x, *y, x + width, y + height)))
        }
        _ => None,
    });
    words.collect()
}

fn panel(layout: &Layout) -> Area {
    Area::new(0.0, 0.0, layout.drawing.width, layout.drawing.height)
}

/// An area of the page in pixels, in a window at this place.
fn on_screen(window: Area, scale: f64, area: Area) -> Area {
    let x = |points: f64| window.left + (points + SHADOW_ROOM) * scale;
    let y = |points: f64| window.top + (points + SHADOW_ROOM) * scale;
    Area::new(x(area.left), y(area.top), x(area.right), y(area.bottom))
}

/// Of the screen where the pointer is, without the taskbar.
fn in_the_middle(width: usize, height: usize) -> (i32, i32) {
    let mut pointer = POINT::default();
    // SAFETY: Windows only writes the point.
    let _ = unsafe { GetCursorPos(&mut pointer) };
    let (x, y) = (f64::from(pointer.x), f64::from(pointer.y));
    let (_, work_area) = system_look::screen_of(Area::new(x, y, x, y));
    let middle = |from: f64, to: f64, size: usize| ((from + to - size as f64) / 2.0).max(from).round() as i32;
    (middle(work_area.left, work_area.right, width), middle(work_area.top, work_area.bottom, height))
}
