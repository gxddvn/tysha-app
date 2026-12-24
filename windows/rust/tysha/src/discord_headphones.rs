//! Reads and switches the headphones in Discord, wherever its window is. Never raises or shows it. The same as
//! DiscordHeadphones.cs.
//!
//! Everything runs on one thread of its own, in the multithreaded apartment that UI Automation wants, one command at a time:
//! the second one cannot read the state while the first is changing it.

use crate::discord_system;
use crate::uia_discord::UiaDiscord;
use std::collections::HashSet;
use std::io;
use std::rc::Rc;
use std::sync::Arc;
use std::sync::mpsc::{self, Receiver, RecvTimeoutError, Sender};
use std::thread::{self, JoinHandle};
use std::time::{Duration, Instant};
use tysha_core::discord_reading::{DiscordReading, UnknownReason};
use tysha_core::headphones_command::{HeadphonesCommand, HeadphonesResult};
use tysha_core::headphones_switch::{Clock, DiscordWay, carry_out};
use tysha_core::settings::Settings;
use windows::Win32::System::Com::{COINIT_MULTITHREADED, CoInitializeEx, CoUninitialize};

const CALL_SECONDS: u64 = 60;

/// A clock that only goes forward.
#[derive(Clone, Copy)]
pub struct SteadyClock(Instant);

impl SteadyClock {
    pub fn new() -> Self {
        Self(Instant::now())
    }
}

impl Clock for SteadyClock {
    fn seconds(&self) -> f64 {
        self.0.elapsed().as_secs_f64()
    }

    fn sleep(&self, seconds: f64) {
        thread::sleep(Duration::try_from_secs_f64(seconds).unwrap_or_default());
    }
}

/// Told on the thread of Discord.
pub type OnProblem = Arc<dyn Fn(&str) + Send + Sync>;
/// For the diagnosis: called on the thread of Discord with the way, before the first command.
pub type Configure = Box<dyn FnOnce(&mut UiaDiscord) + Send>;
/// What each look of `keep_ready` saw, on the thread of Discord. Only for the status: whether Windows lets Tysha reach
/// Discord is seen in no other way between dictations.
pub type OnReadyLook = Box<dyn FnMut(&DiscordReading) + Send>;

type Work = Box<dyn FnOnce(&mut Worker) + Send>;

/// What the thread of Discord has.
struct Worker {
    settings: Settings,
    way: UiaDiscord,
    clock: SteadyClock,
    tell: OnProblem,
    on_ready_look: Option<OnReadyLook>,
    keeping_ready: bool,
    next_ready: f64,
    ready_misses: i32,
    ready_processes: HashSet<u32>,
}

pub struct DiscordHeadphones {
    work: Option<Sender<Work>>,
    /// Closed when the thread has ended.
    finished: Receiver<()>,
    thread: Option<JoinHandle<()>>,
}

impl DiscordHeadphones {
    pub fn new(
        settings: &Settings,
        on_problem: OnProblem,
        configure: Option<Configure>,
        on_ready_look: Option<OnReadyLook>,
    ) -> io::Result<Self> {
        let (work, waiting) = mpsc::channel::<Work>();
        let (ending, finished) = mpsc::channel::<()>();
        let settings = settings.clone();
        let thread = thread::Builder::new().name("discord".into()).spawn(move || {
            let _ending = ending;
            run(settings, waiting, on_problem, configure, on_ready_look);
        })?;
        Ok(Self { work: Some(work), finished, thread: Some(thread) })
    }

    #[allow(dead_code)] // For the normal run, which is not in Rust yet.
    pub fn read(&self) -> Result<DiscordReading, String> {
        self.call(|way| way.look().reading.clone())
    }

    /// `before_press` is called only when the button is about to be pressed. If it fails, nothing is pressed.
    pub fn turn_off<E>(&self, before_press: impl FnOnce() -> Result<(), E> + Send + 'static) -> Result<HeadphonesResult, String> {
        self.carry_out(HeadphonesCommand::TurnOff, before_press)
    }

    /// `before_press` as for `turn_off`; the normal run uses it to give up a command that took too long.
    pub fn turn_on<E>(&self, before_press: impl FnOnce() -> Result<(), E> + Send + 'static) -> Result<HeadphonesResult, String> {
        self.carry_out(HeadphonesCommand::TurnOn, before_press)
    }

    fn carry_out<E>(
        &self,
        command: HeadphonesCommand,
        before_press: impl FnOnce() -> Result<(), E> + Send + 'static,
    ) -> Result<HeadphonesResult, String> {
        self.on_thread(move |worker| carry_out(command, &mut worker.way, &worker.settings.discord, &worker.clock, before_press))
    }

    /// Discord builds its buttons only after a question and only while its window is not hidden or minimized; a question
    /// asked while it is hidden counts from the moment its window is shown (DM-RES-003). So every new Discord is asked
    /// early, not when a dictation starts: every `ready_interval_seconds`, a look while its buttons have not been seen.
    pub fn keep_ready(&self) {
        self.send(Box::new(|worker| {
            worker.keeping_ready = true;
            worker.next_ready = worker.clock.seconds();
        }));
    }

    /// Runs something on the thread of Discord, between commands, and waits for it, but not for ever: every question to
    /// Discord has its limit, so a minute means that something else is stuck.
    pub fn call<T: Send + 'static>(&self, action: impl FnOnce(&mut UiaDiscord) -> T + Send + 'static) -> Result<T, String> {
        self.on_thread(move |worker| action(&mut worker.way))
    }

    fn on_thread<T: Send + 'static>(&self, action: impl FnOnce(&mut Worker) -> T + Send + 'static) -> Result<T, String> {
        let (done, answer) = mpsc::channel();
        self.send(Box::new(move |worker| {
            // If the wait has ended already, nobody takes the answer.
            let _ = done.send(action(worker));
        }));
        answer.recv_timeout(Duration::from_secs(CALL_SECONDS)).map_err(|failure| match failure {
            RecvTimeoutError::Timeout => format!("the command with Discord took more than {CALL_SECONDS} s"),
            RecvTimeoutError::Disconnected => "the command with Discord failed".into(),
        })
    }

    /// Work for a thread that has ended is dropped: whoever waits for its answer is told so.
    fn send(&self, work: Work) {
        if let Some(sender) = &self.work {
            let _ = sender.send(work);
        }
    }
}

impl Drop for DiscordHeadphones {
    /// Lets the thread finish what it was given, and waits for it, but not for ever.
    fn drop(&mut self) {
        self.work = None;
        if self.finished.recv_timeout(Duration::from_secs(5)) == Err(RecvTimeoutError::Disconnected)
            && let Some(thread) = self.thread.take()
        {
            let _ = thread.join();
        }
    }
}

fn run(
    settings: Settings,
    waiting: Receiver<Work>,
    on_problem: OnProblem,
    configure: Option<Configure>,
    on_ready_look: Option<OnReadyLook>,
) {
    // SAFETY: this thread is ours; it leaves the apartment below, after everything of COM is dropped.
    let joined = unsafe { CoInitializeEx(None, COINIT_MULTITHREADED) };
    {
        let tell = on_problem.clone();
        let mut way = UiaDiscord::new(settings.discord.clone(), Rc::new(move |problem: &str| tell(problem)));
        if let Some(configure) = configure {
            configure(&mut way);
        }
        let mut worker = Worker {
            settings,
            way,
            clock: SteadyClock::new(),
            tell: on_problem,
            on_ready_look,
            keeping_ready: false,
            next_ready: 0.0,
            ready_misses: 0,
            ready_processes: HashSet::new(),
        };
        loop {
            let next = if worker.keeping_ready {
                let wait = (worker.next_ready - worker.clock.seconds()).max(0.0);
                waiting.recv_timeout(Duration::from_millis((wait * 1000.0).ceil() as u64))
            } else {
                waiting.recv().map_err(|_| RecvTimeoutError::Disconnected)
            };
            match next {
                Ok(work) => work(&mut worker),
                Err(RecvTimeoutError::Disconnected) => break,
                Err(RecvTimeoutError::Timeout) => {
                    if worker.keeping_ready && worker.clock.seconds() >= worker.next_ready {
                        let wait = worker.get_ready();
                        worker.next_ready = worker.clock.seconds() + wait;
                    }
                }
            }
        }
    }
    if joined.is_ok() {
        // SAFETY: pairs with the CoInitializeEx above.
        unsafe { CoUninitialize() };
    }
}

impl Worker {
    /// Looks only while the buttons of this Discord have not been seen: once they have, Chromium keeps them. A Discord that
    /// does not show them for long is asked less often; a new one at once. Returns the seconds until the next look.
    fn get_ready(&mut self) -> f64 {
        let interval = self.settings.discord.ready_interval_seconds;
        match discord_system::processes(&self.settings.discord) {
            Err(failure) => (self.tell)(&format!("cannot look for Discord: {failure}")),
            Ok(processes) => {
                if processes != self.ready_processes {
                    self.ready_misses = 0;
                }
                self.ready_processes = processes;
                if self.ready_processes.is_empty() {
                    self.tell_ready(&DiscordReading::unknown(UnknownReason::DiscordNotRunning));
                    return interval;
                }
                if self.way.ready_process().is_some_and(|ready| self.ready_processes.contains(&ready)) {
                    self.ready_misses = 0;
                    return interval;
                }
                let reading = self.way.look().reading.clone();
                self.tell_ready(&reading);
                if self.way.ready_process().is_some() {
                    self.ready_misses = 0;
                    return interval;
                }
            }
        }
        self.ready_misses = (self.ready_misses + 1).min(10);
        (interval * 2f64.powi(self.ready_misses - 1)).min(self.settings.discord.ready_maximum_interval_seconds)
    }

    fn tell_ready(&mut self, reading: &DiscordReading) {
        if let Some(on_ready_look) = &mut self.on_ready_look {
            on_ready_look(reading);
        }
    }
}
