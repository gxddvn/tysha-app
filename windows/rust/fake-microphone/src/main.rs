//! Tysha as Tysha.exe is, with the same words (launch.rs), but with a microphone that the check controls: Claude listens while
//! the file claude-listening is in the folder named by the variable TYSHA_CHECK_CONTROL of the environment. A variable and
//! not a word, because the installation, the watchdog and the normal run pass their environment on, and so a fake Tysha
//! installed by the check still has its fake microphone after an update. The file pause asks for the pause of the menu: while
//! it is there, Tysha is paused. Everything else is the code of Tysha.exe. The same as windows/FakeMicrophone in C#.

#![cfg_attr(windows, windows_subsystem = "windows")]

#[cfg(windows)]
fn main() {
    std::process::exit(fake::run());
}

#[cfg(not(windows))]
fn main() {
    eprintln!("TyshaWithFakeMicrophone.exe runs on Windows only.");
}

#[cfg(windows)]
mod fake {
    use std::path::PathBuf;
    use std::sync::Arc;
    use std::sync::atomic::{AtomicBool, Ordering};
    use std::time::Duration;
    use std::{env, fs, thread};
    use tysha_core::marks::PauseMark;
    use tysha_core::microphone_listener::{IMicrophoneSource, MicrophoneReading, MicrophoneUnreadable};
    use tysha_core::settings::Settings;
    use tysha_core::watchdog::exit_codes;
    use tysha_program::dictation_driver::Driver;
    use tysha_program::launch;
    use tysha_program::microphone_thread::{OnEvent, OnProblem};
    use tysha_program::own_folder;

    const CONTROL_VARIABLE: &str = "TYSHA_CHECK_CONTROL";

    pub fn run() -> i32 {
        let Some(named) = env::var_os(CONTROL_VARIABLE).filter(|folder| !folder.is_empty()) else {
            eprintln!("TyshaWithFakeMicrophone: set {CONTROL_VARIABLE} to the control folder");
            return exit_codes::UNKNOWN_ARGUMENTS;
        };
        let control = std::path::absolute(&named).unwrap_or(PathBuf::from(named));
        fs::create_dir_all(&control).expect("the control folder can be made");
        let listening = control.join("claude-listening");
        let open = move |on_event: OnEvent, _: OnProblem| Ok(FolderMicrophone::new(listening.clone(), on_event));
        let watching = format!("the fake microphone of the check in {}", control.display());
        launch::run_with(open, &watching, |driver| follow_pause(control.join("pause"), driver.clone()))
    }

    /// The file mirrors the wish of the owner: a pause that an earlier run left on the disk is kept while the file is there,
    /// and ends when it goes.
    fn follow_pause(file: PathBuf, driver: Driver) {
        let folder = own_folder::place(&Settings::default()).expect("Tysha has a folder");
        let mut is_paused = PauseMark::new(&folder).is_there();
        thread::spawn(move || {
            loop {
                let wanted = file.exists();
                if wanted != is_paused {
                    is_paused = wanted;
                    if is_paused { driver.pause() } else { driver.resume() }
                }
                thread::sleep(Duration::from_millis(20));
            }
        });
    }

    /// One Claude process, which listens while the file is there. A change wakes the thread of the microphone like an event
    /// of Windows would; it looks once a second anyway.
    struct FolderMicrophone {
        file: PathBuf,
        is_over: Arc<AtomicBool>,
    }

    impl FolderMicrophone {
        fn new(file: PathBuf, on_event: OnEvent) -> Self {
            let is_over = Arc::new(AtomicBool::new(false));
            let (of_thread, watched) = (is_over.clone(), file.clone());
            thread::spawn(move || {
                let mut was = watched.exists();
                while !of_thread.load(Ordering::Relaxed) {
                    let now = watched.exists();
                    if now != was {
                        on_event(if now { "the fake microphone is taken" } else { "the fake microphone is let go" });
                    }
                    was = now;
                    thread::sleep(Duration::from_millis(10));
                }
            });
            Self { file, is_over }
        }
    }

    impl IMicrophoneSource for FolderMicrophone {
        fn read(&mut self) -> Result<MicrophoneReading, MicrophoneUnreadable> {
            let claude_processes = if self.file.exists() { vec![Some(true)] } else { Vec::new() };
            Ok(MicrophoneReading { claude_processes, problem: None })
        }
    }

    impl Drop for FolderMicrophone {
        fn drop(&mut self) {
            self.is_over.store(true, Ordering::Relaxed);
        }
    }
}
