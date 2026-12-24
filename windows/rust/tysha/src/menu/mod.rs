//! The icon next to the clock and its menu, the same as TrayMenu.cs and MenuThread.cs. They live on a thread of their own,
//! which does nothing but read their messages: the hook that hears clicks elsewhere needs a thread that always answers. The
//! logic goes on on its own thread, so a menu that is open, or one that fails, never holds a dictation up.
//!
//! It only shows what it is told and passes on what the owner chooses.

mod bitmap;
mod mailbox;
mod panel;
mod provider;
mod system_look;
mod text;
mod tray_icon;
pub mod window;

use crate::log;
use mailbox::{Mailbox, Note};
use panel::Panel;
use std::cell::OnceCell;
use std::path::Path;
use std::sync::Arc;
use std::sync::mpsc;
use std::thread;
use std::time::{Duration, Instant};
use tray_icon::TrayIcon;
use tysha_core::language::Language;
use tysha_core::menu_layout::{Action, MenuState};
use tysha_core::menu_placement::Area;
use tysha_core::preferences::{LANGUAGE_KEY, Preferences, THEME_KEY};
use tysha_core::status::Status;
use tysha_core::theme::ThemeChoice;
use windows::Win32::System::Com::{COINIT_APARTMENTTHREADED, CoInitializeEx};
use windows::Win32::System::Threading::INFINITE;
use windows::Win32::UI::WindowsAndMessaging::{
    DispatchMessageW, MSG, MWMO_INPUTAVAILABLE, MsgWaitForMultipleObjectsEx, PM_REMOVE, PeekMessageW, QS_ALLINPUT, WM_CLOSE,
};

pub use tray_icon::remove;

/// What the owner chooses in the menu. Called on the thread of the menu, which must not wait.
pub struct Choices {
    pub on_pause: Box<dyn Fn() + Send>,
    pub on_resume: Box<dyn Fn() + Send>,
    pub on_quit: Box<dyn Fn() + Send>,
    /// Somebody, for example taskkill, has asked a window of this thread to close.
    pub on_close_request: Box<dyn Fn() + Send>,
}

/// Tells the menu what to show, from any thread.
#[derive(Clone)]
pub struct Menu(Arc<Mailbox>);

impl Menu {
    pub fn show(&self, status: Status) {
        self.0.leave(Note::Status(status));
    }
}

thread_local! {
    /// The procedures of the windows and the hooks, which Windows calls on the thread of the menu, leave their notes here.
    static MAILBOX: OnceCell<Arc<Mailbox>> = const { OnceCell::new() };
}

fn leave(note: Note) {
    MAILBOX.with(|mailbox| {
        if let Some(mailbox) = mailbox.get() {
            mailbox.leave(note);
        }
    });
}

/// Returns when the icon is next to the clock, or cannot be.
pub fn start(folder: &Path, status: Status, choices: Choices) -> windows::core::Result<Menu> {
    let mailbox = Arc::new(Mailbox::new()?);
    let of_thread = mailbox.clone();
    let preferences = Preferences::new(folder);
    let (ready, is_ready) = mpsc::channel::<()>();
    let started = thread::Builder::new().name("menu".into()).spawn(move || {
        MAILBOX.with(|mailbox| mailbox.set(of_thread.clone()).ok());
        // SAFETY: this thread is ours and lives as long as the program. Windows wants an apartment of its own for a thread
        // with windows.
        let _ = unsafe { CoInitializeEx(None, COINIT_APARTMENTTHREADED) };
        match TrayMenu::new(preferences, status, choices, of_thread.clone()) {
            Ok(mut menu) => {
                drop(ready);
                menu.run(&of_thread);
            }
            Err(failure) => log::write(format!(
                "problem: cannot show the icon next to the clock, Tysha works without it, {}",
                failure.message()
            )),
        }
    });
    if let Err(failure) = started {
        log::write(format!("problem: cannot show the icon next to the clock, Tysha works without it, {failure}"));
    }
    // Ends when the thread lets go of its end, too.
    let _ = is_ready.recv_timeout(Duration::from_secs(10));
    Ok(Menu(mailbox))
}

struct TrayMenu {
    preferences: Preferences,
    /// The language in the file when it was last read, None when there is none.
    saved_language: Option<String>,
    choices: Choices,
    state: MenuState,
    icon: TrayIcon,
    /// Where the icon was when the menu opened, in pixels of the screen.
    icon_place: Area,
    /// When the owner last pressed a button of the mouse on the icon: the taskbar becomes the active window then, and that
    /// must not close the menu, which the icon closes itself.
    icon_pressed_at: Option<Instant>,
    panel: Option<Panel>,
    mailbox: Arc<Mailbox>,
}

impl TrayMenu {
    fn new(preferences: Preferences, status: Status, choices: Choices, mailbox: Arc<Mailbox>) -> windows::core::Result<Self> {
        let saved = preferences.read();
        let saved_language = saved.get(LANGUAGE_KEY).cloned();
        let state = MenuState {
            status,
            language: Language::choose(saved_language.as_deref(), &system_look::languages()),
            system_theme: system_look::apps_theme(),
            theme_choice: ThemeChoice::new(saved.get(THEME_KEY).map(String::as_str)),
            shows_details: false,
            shows_languages: false,
        };
        panel::register()?;
        let icon = TrayIcon::new()?;
        let mut menu = Self {
            preferences,
            saved_language,
            choices,
            state,
            icon,
            icon_place: Area::new(0.0, 0.0, 0.0, 0.0),
            icon_pressed_at: None,
            panel: None,
            mailbox,
        };
        menu.show_icon();
        Ok(menu)
    }

    /// Until the program ends.
    fn run(&mut self, mailbox: &Mailbox) {
        loop {
            // SAFETY: the event lives as long as the mailbox.
            unsafe { MsgWaitForMultipleObjectsEx(Some(&[mailbox.wake.handle()]), INFINITE, QS_ALLINPUT, MWMO_INPUTAVAILABLE) };
            let mut message = MSG::default();
            // SAFETY: Windows only writes the message.
            while unsafe { PeekMessageW(&mut message, None, 0, 0, PM_REMOVE) }.as_bool() {
                if message.message == WM_CLOSE {
                    // Also for a window that Windows itself has made on this thread, for example that of the input method.
                    // The menu never closes that way itself.
                    leave(Note::CloseRequested);
                } else {
                    // SAFETY: the message is as Windows has given it.
                    unsafe { DispatchMessageW(&message) };
                }
            }
            while let Some(note) = mailbox.next() {
                self.handle(note);
            }
        }
    }

    fn handle(&mut self, note: Note) {
        match note {
            Note::Icon { wparam, lparam } => {
                if let Some(at) = self.icon.clicked(wparam, lparam) {
                    self.icon_clicked(at);
                }
            }
            Note::TaskbarCreated => {
                log::write("the taskbar has started again, adding the icon next to the clock again");
                self.icon.add();
            }
            Note::ThemeChanged => {
                self.state.system_theme = system_look::apps_theme();
                self.show_icon();
                self.draw();
            }
            Note::Status(status) => {
                if status.message != self.state.status.message {
                    self.state.shows_details = false;
                }
                self.state.status = status;
                self.show_icon();
                self.draw();
            }
            Note::Moved(x, y) => {
                if self.panel.as_mut().is_some_and(|panel| panel.moved(Some((x, y)))) {
                    self.draw();
                }
            }
            Note::Left => {
                if self.panel.as_mut().is_some_and(|panel| panel.moved(None)) {
                    self.draw();
                }
            }
            Note::Pressed(x, y) => {
                if let Some(panel) = &mut self.panel {
                    panel.pressed((x, y));
                    self.draw();
                }
            }
            Note::Released(x, y) => {
                let clicked = self.panel.as_mut().and_then(|panel| panel.released((x, y)));
                match clicked {
                    Some(action) => self.act(action),
                    None => self.draw(),
                }
            }
            Note::Invoked(action) => {
                if self.panel.is_some() {
                    self.act(action);
                }
            }
            Note::ClickedAnywhere(x, y) => {
                if self.icon_place.contains(f64::from(x), f64::from(y)) {
                    self.icon_pressed_at = Some(Instant::now());
                }
                if self.panel.as_ref().is_some_and(|panel| panel.closes_on_click(x, y, self.icon_place)) {
                    self.close();
                }
            }
            Note::ForegroundChanged => {
                if self.icon_pressed_at.is_none_or(|pressed| pressed.elapsed() >= Duration::from_millis(500)) {
                    self.close();
                }
            }
            Note::CloseRequested => (self.choices.on_close_request)(),
        }
    }

    fn act(&mut self, action: Action) {
        match action {
            Action::Theme => {
                // The menu only: the icon is as light or dark as the taskbar.
                self.state.theme_choice.toggle(self.state.system_theme);
                self.save(THEME_KEY, self.state.theme_choice.chosen().map(|theme| theme.code()));
            }
            Action::Details => self.state.shows_details = !self.state.shows_details,
            Action::Languages => self.state.shows_languages = !self.state.shows_languages,
            Action::Choose(language) => {
                self.state.shows_languages = false;
                self.state.language = language;
                self.save(LANGUAGE_KEY, Some(language.code()));
                self.saved_language = self.language_in_the_file();
                self.show_icon();
            }
            Action::Pause => (self.choices.on_pause)(),
            Action::Resume => (self.choices.on_resume)(),
            Action::Quit => {
                self.close();
                (self.choices.on_quit)();
            }
        }
        self.draw();
    }

    fn icon_clicked(&mut self, at: (f64, f64)) {
        if self.panel.is_some() {
            self.close();
            return;
        }
        // Windows may have changed it while the menu was closed and nobody listened.
        self.state.system_theme = system_look::apps_theme();
        self.hear_language();
        // Windows tells where the icon is; while it is hidden under the arrow, where it was clicked. Then a square as large as
        // an icon around that point, so that the next click on the icon is still taken for one and closes the menu.
        let around = || Area::new(at.0, at.1, at.0, at.1).inflate(12.0 * system_look::scale());
        self.icon_place = self.icon.place().unwrap_or_else(around);
        // Windows may change the active window just after the click that opens the menu, for example when it closes its small
        // window of the icons under the arrow. That must not close the menu again.
        self.icon_pressed_at = Some(Instant::now());
        match Panel::open(&self.state, self.icon_place, &self.mailbox) {
            Ok(panel) => self.panel = Some(panel),
            Err(failure) => log::write(format!("problem: the menu failed, {}", failure.message())),
        }
    }

    fn close(&mut self) {
        if self.panel.take().is_some() {
            // A menu that opens again starts folded.
            self.state.fold();
        }
    }

    fn draw(&mut self) {
        if let Some(panel) = &mut self.panel
            && let Err(failure) = panel.draw(&self.state, self.icon_place)
        {
            log::write(format!("problem: the menu failed, {}", failure.message()));
        }
    }

    fn show_icon(&mut self) {
        let texts = self.state.texts();
        let mood = self.state.status.mood();
        let tip = format!("{}. {}", texts.title(mood), texts.text(self.state.status.message));
        self.icon.show(mood, system_look::taskbar_theme(), &tip);
    }

    fn language_in_the_file(&self) -> Option<String> {
        self.preferences.read().get(LANGUAGE_KEY).cloned()
    }

    /// A copy of Tysha that a person has opened has a choice of the language too, and writes it into the same file. Only a
    /// change counts: a choice made here that could not be saved must stay.
    fn hear_language(&mut self) {
        let language = self.language_in_the_file();
        if language == self.saved_language {
            return;
        }
        if let Some(chosen) = language.as_deref().and_then(Language::from_code)
            && chosen != self.state.language
        {
            self.state.language = chosen;
            self.show_icon();
        }
        self.saved_language = language;
    }

    fn save(&self, key: &str, value: Option<&str>) {
        if let Err(failure) = self.preferences.save(key, value) {
            // As on the Mac, only in the log: the choice still works until Tysha ends.
            log::write(format!("problem: cannot save the {key} of the menu, {failure}"));
        }
    }
}
