//! What a person gets who opens Tysha.exe: the downloaded file, or the installed one from the Start menu. It decides the same
//! as OpenedByHand.cs (DM-APP-006) and shows it in a window of its own look, setup/. Settings → Apps → Uninstall comes here
//! too, with "--remove".
//!
//! Such a process writes no log and is started by nobody again after a crash, so the watchdog has to run Tysha and not this
//! one. The window is only here: while one is open, the Tysha that turns off the headphones must go on.

use crate::installation::Installation;
use crate::setup::{Answer, SetupWindow};
use crate::ui::system_look;
use std::path::Path;
use std::sync::{Arc, Mutex, MutexGuard, PoisonError};
use tysha_core::VERSION;
use tysha_core::language::Language;
use tysha_core::opening::{InstallationProblem, Opening};
use tysha_core::preferences::{LANGUAGE_KEY, Preferences, THEME_KEY};
use tysha_core::settings::Settings;
use tysha_core::setup_page::SetupPage;
use tysha_core::texts::Texts;
use tysha_core::theme::ThemeChoice;
use tysha_core::watchdog::exit_codes;

type Outcome<T> = Result<T, InstallationProblem>;

/// The language chosen in the window.
struct Choice {
    preferences: Preferences,
    /// None: Tysha goes on with the language of its menu, or of Windows.
    chosen: Option<Language>,
    /// Whether Tysha is in its place, so that the choice belongs to it. Otherwise a person who only looks would leave a file
    /// behind, and one who removes Tysha would get its folder back.
    is_kept: bool,
}

impl Choice {
    /// The language chosen here is the one of Tysha too. A Tysha that runs reads it when its menu opens.
    fn save(&self) {
        if let (true, Some(language)) = (self.is_kept, self.chosen) {
            // If it fails, Tysha speaks as before, and its menu has the same choice.
            let _ = self.preferences.save(LANGUAGE_KEY, Some(language.code()));
        }
    }
}

/// The window and the thread of the work both have it.
#[derive(Clone)]
struct SharedChoice(Arc<Mutex<Choice>>);

impl SharedChoice {
    fn lock(&self) -> MutexGuard<'_, Choice> {
        self.0.lock().unwrap_or_else(PoisonError::into_inner)
    }

    fn keep(&self, is_kept: bool) {
        self.lock().is_kept = is_kept;
    }
}

struct OpenedByHand {
    installation: Installation,
    choice: SharedChoice,
    window: Option<SetupWindow>,
}

/// Installs, updates or starts Tysha, or tells that it is running.
pub fn handle(settings: &Settings) -> i32 {
    safely(settings, OpenedByHand::handle)
}

/// Settings → Apps → Uninstall: Windows itself asks nothing in its Control Panel, so this asks.
pub fn remove(settings: &Settings) -> i32 {
    safely(settings, OpenedByHand::remove)
}

/// A person sees only this process: whatever fails, it ends in a window of Tysha with the reason.
fn safely(settings: &Settings, work: impl FnOnce(&mut OpenedByHand) -> Outcome<()>) -> i32 {
    // Without its folders there is nothing to install to, and nothing to read the language from.
    let Ok(installation) = Installation::new(settings) else { return exit_codes::FAILED };
    let preferences = Preferences::new(Path::new(&installation.places.folder));
    let choice = SharedChoice(Arc::new(Mutex::new(Choice { preferences, chosen: None, is_kept: false })));
    let mut opened = OpenedByHand { installation, choice, window: None };
    match work(&mut opened) {
        Ok(()) => exit_codes::STOPPED,
        Err(problem) => {
            // If not even a window can be shown, the exit code tells the rest.
            let _ = opened.tell(problem);
            exit_codes::FAILED
        }
    }
}

impl OpenedByHand {
    fn handle(&mut self) -> Outcome<()> {
        let installation = &self.installation;
        let installed = installation.installed_version();
        let opening = Opening::decide(VERSION, installed.as_deref(), installation.starts_at_login(), installation.is_running());
        match opening {
            Opening::Install => {
                if self.ask(SetupPage::install)? == Answer::Main && self.installs(SetupPage::installing)? {
                    self.ask(SetupPage::installed)?;
                }
            }
            Opening::Update { installed } => {
                self.choice.keep(true);
                if self.ask(move |texts| SetupPage::update(texts, &installed, VERSION))? == Answer::Main
                    && self.installs(SetupPage::updating)?
                {
                    self.ask(|texts| SetupPage::updated(texts, VERSION))?;
                }
            }
            Opening::StartInstalled => {
                if !self.installation.start() {
                    self.tell(InstallationProblem::DoesNotStart)?;
                }
            }
            Opening::TellItRuns { version } => {
                self.choice.keep(true);
                if self.ask(move |texts| SetupPage::running(texts, &version))? == Answer::Other {
                    self.remove()?;
                }
            }
        }
        Ok(())
    }

    /// Whether it worked. Otherwise the person has been told why not.
    fn installs(&mut self, page: fn(&Texts) -> SetupPage) -> Outcome<bool> {
        let choice = self.choice.clone();
        let done = self.works(page, move |installation| {
            installation.install(|| {
                // Tysha reads it when it starts.
                let mut choice = choice.lock();
                choice.is_kept = true;
                choice.save();
            })
        })?;
        Ok(done.is_some())
    }

    fn remove(&mut self) -> Outcome<()> {
        self.choice.keep(false);
        if self.ask(SetupPage::remove)? != Answer::Main {
            return Ok(());
        }
        let Some(removed) = self.works(SetupPage::removing, Installation::remove)? else { return Ok(()) };
        self.ask(move |texts| SetupPage::removed(texts, removed.leaves_headphones_off))?;
        // Last: this process ends right after.
        if removed.is_removed_later { self.installation.remove_program_after_this_process() } else { Ok(()) }
    }

    // The window

    fn ask(&mut self, page: impl Fn(&Texts) -> SetupPage + 'static) -> Outcome<Answer> {
        window(&mut self.window, &self.choice)?.ask(page).map_err(of_windows)
    }

    /// None when it has not worked and the person has been told why not.
    fn works<T: Send>(
        &mut self,
        page: fn(&Texts) -> SetupPage,
        work: impl FnOnce(&Installation) -> Outcome<T> + Send,
    ) -> Outcome<Option<T>> {
        let installation = &self.installation;
        match window(&mut self.window, &self.choice)?.work(page, || work(installation)) {
            Ok(done) => Ok(Some(done)),
            Err(problem) => self.tell(problem).map(|()| None),
        }
    }

    fn tell(&mut self, problem: InstallationProblem) -> Outcome<()> {
        self.ask(move |texts| SetupPage::problem(texts, &problem)).map(drop)
    }
}

/// Made only when there is something to show: an installed Tysha that just has to start needs none.
fn window<'a>(window: &'a mut Option<SetupWindow>, choice: &SharedChoice) -> Outcome<&'a mut SetupWindow> {
    if window.is_none() {
        let saved = choice.lock().preferences.read();
        // As the menu: what was chosen in it, otherwise what Windows has.
        let language = Language::choose(saved.get(LANGUAGE_KEY).map(String::as_str), &system_look::languages());
        let theme = ThemeChoice::new(saved.get(THEME_KEY).map(String::as_str)).resolve(system_look::apps_theme());
        let of_window = choice.clone();
        let on_language = Box::new(move |language| {
            let mut choice = of_window.lock();
            choice.chosen = Some(language);
            choice.save();
        });
        *window = Some(SetupWindow::new(language, theme, on_language).map_err(of_windows)?);
    }
    window.as_mut().ok_or_else(|| InstallationProblem::Other("no window".into()))
}

fn of_windows(failure: windows::core::Error) -> InstallationProblem {
    InstallationProblem::Other(failure.message())
}
