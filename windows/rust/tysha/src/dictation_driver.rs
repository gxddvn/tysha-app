//! Carries out the steps of the logic one by one, writes them to the log and keeps the mark on the disk in step. The same as
//! DictationDriver.cs and DictationDriver.swift, with the same lines in the log, so that scripts/log-summary.py reads them all.
//!
//! The logic lives on one thread of its own, where everything that happens is queued. The commands with Discord run on
//! another one; meanwhile this thread goes on hearing the microphone, a pause or a stop, and tells the logic at once.

use crate::discord_headphones::{DiscordHeadphones, SteadyClock};
use crate::event::Event;
use crate::log;
use std::io;
use std::path::Path;
use std::sync::mpsc::{Receiver, RecvTimeoutError, Sender, channel};
use std::sync::{Arc, Mutex, MutexGuard, PoisonError};
use std::thread;
use std::time::Duration;
use tysha_core::dictation_logic::{DictationLogic, DictationPhase, DictationStep};
use tysha_core::discord_reading::{DiscordReading, HeadphonesState, UnknownReason};
use tysha_core::headphones_command::{HeadphonesCommand, HeadphonesResult, LeaveAloneReason};
use tysha_core::headphones_switch::Clock;
use tysha_core::listening_tracker::ListeningChange;
use tysha_core::marks::{PauseMark, TurnedOffMark};
use tysha_core::settings::Settings;
use tysha_core::status::Status;

/// What the thread of the logic hears.
enum Heard {
    Start,
    Claude(ListeningChange),
    Pause,
    Resume,
    Microphone { is_visible: bool },
    Seen(HeadphonesState),
    Quit,
    Answer(Answer),
}

/// What a step with Discord has brought.
enum Answer {
    TurnedOff(HeadphonesResult),
    Looked(HeadphonesState),
    Checked(HeadphonesState),
    TurnedOn(HeadphonesResult),
}

/// What the thread of the commands gets.
enum Order {
    KeepReady,
    TurnOff,
    Look,
    Check,
    TurnOn,
}

/// Tells the driver what has happened, from any thread. Never waits.
#[derive(Clone)]
pub struct Driver {
    heard: Sender<Heard>,
    /// Set right before the program ends by `quit`.
    pub stopped: Arc<Event>,
}

impl Driver {
    pub fn claude(&self, change: ListeningChange) {
        self.tell(Heard::Claude(change));
    }

    pub fn pause(&self) {
        self.tell(Heard::Pause);
    }

    pub fn resume(&self) {
        self.tell(Heard::Resume);
    }

    /// Only for the status.
    pub fn microphone(&self, is_visible: bool) {
        self.tell(Heard::Microphone { is_visible });
    }

    /// Only for the status: each look at Discord tells whether Windows lets Tysha reach it.
    pub fn seen(&self, reading: &DiscordReading) {
        self.tell(Heard::Seen(reading.headphones));
    }

    /// Puts the headphones back, if that is needed and possible, and ends the program.
    pub fn quit(&self) {
        self.tell(Heard::Quit);
    }

    fn tell(&self, heard: Heard) {
        let _ = self.heard.send(heard);
    }
}

/// The driver before it starts: what happens until then waits in the queue.
pub struct Inbox(Receiver<Heard>);

pub fn open() -> windows::core::Result<(Driver, Inbox)> {
    let (heard, inbox) = channel();
    Ok((Driver { heard, stopped: Arc::new(Event::new(true)?) }, Inbox(inbox)))
}

pub type OnStatus = Box<dyn Fn(Status) + Send>;

pub struct DictationDriver {
    driver: Driver,
    inbox: Receiver<Heard>,
    orders: Sender<Order>,
    mark: TurnedOffMark,
    pause_mark: PauseMark,
    logic: DictationLogic,
    on_status: OnStatus,
    on_quit: Box<dyn FnMut() + Send>,
    remove_mark_again_seconds: f64,
    clock: SteadyClock,
    is_busy: bool,
    wake_at: Option<f64>,
    /// When to try again to remove a mark that could not be removed. On Windows another program, such as an antivirus, may
    /// hold the file for a moment, and a mark left behind would make the next run press.
    remove_mark_at: Option<f64>,
    /// What the log already says about Discord. A state that stays unknown gives one line, not one every second.
    last_line: String,
    last_seen: HeadphonesState,
    /// Until a look has shown that Discord runs as administrator.
    can_reach_discord: bool,
    is_microphone_visible: bool,
    last_status: Option<Status>,
}

impl DictationDriver {
    /// `folder` is where the marks are. `on_quit` ends the program; it is called on the thread of the logic. An error means
    /// that the mark of the last run is there but cannot be read: then it must stay.
    pub fn new(
        settings: &Settings,
        folder: &Path,
        discord: DiscordHeadphones,
        (driver, Inbox(inbox)): (Driver, Inbox),
        on_quit: Box<dyn FnMut() + Send>,
    ) -> io::Result<Self> {
        let clock = SteadyClock::new();
        let mark = TurnedOffMark::new(folder);
        let pause_mark = PauseMark::new(folder);
        let age = mark.age_seconds()?;
        let logic = DictationLogic::new(settings, age, pause_mark.is_there(), clock.seconds());
        if logic.is_paused() {
            log::write("still paused by the owner since an earlier run");
        }
        if let Some(seconds) = age {
            let decision =
                if logic.is_turned_off_by_tysha() { "will put them back" } else { "too long ago, leaving them as they are" };
            log::write(format!("the last run turned the headphones off, seen so {} s ago: {decision}", seconds as i64));
        }
        let (orders, waiting) = channel();
        let (of_commands, mark_of_commands) = (driver.clone(), mark.clone());
        thread::Builder::new()
            .name("commands".into())
            .spawn(move || carry_out_orders(&waiting, &discord, &mark_of_commands, &of_commands))?;
        let mut this = Self {
            driver,
            inbox,
            orders,
            mark,
            pause_mark,
            logic,
            on_status: Box::new(|_| {}),
            on_quit,
            remove_mark_again_seconds: settings.check_interval_seconds,
            clock,
            is_busy: false,
            wake_at: None,
            remove_mark_at: None,
            last_line: String::new(),
            last_seen: HeadphonesState::Off,
            can_reach_discord: true,
            is_microphone_visible: true,
            last_status: None,
        };
        this.update_mark();
        Ok(this)
    }

    pub fn status(&self) -> Status {
        let before = self.last_status.map(|status| status.message);
        Status::of(&self.logic, self.can_reach_discord, self.is_microphone_visible, before)
    }

    /// Call it after the microphone has been looked at for the first time: a dictation may be going on already. `on_status`
    /// gets the status whenever it changes, on the thread of the logic.
    pub fn start(mut self, on_status: OnStatus) -> io::Result<()> {
        self.on_status = on_status;
        self.driver.tell(Heard::Start);
        thread::Builder::new().name("logic".into()).spawn(move || self.run()).map(drop)
    }

    /// Until the program ends.
    fn run(mut self) {
        loop {
            // While a command is going on, its answer comes first, and the mark is looked after then anyway.
            let remove_mark_at = self.remove_mark_at.filter(|_| !self.is_busy);
            let heard = match self.wake_at.into_iter().chain(remove_mark_at).reduce(f64::min) {
                None => self.inbox.recv().map_err(|_| RecvTimeoutError::Disconnected),
                Some(at) => {
                    let milliseconds = ((at - self.clock.seconds()) * 1000.0).ceil().max(0.0);
                    self.inbox.recv_timeout(Duration::from_millis(milliseconds as u64))
                }
            };
            match heard {
                Ok(heard) => self.hear(heard),
                Err(RecvTimeoutError::Timeout) => {
                    if !self.is_busy && self.remove_mark_at.is_some_and(|at| at <= self.clock.seconds()) {
                        self.update_mark();
                    }
                    // The time that the logic waited for may have come: if not, it says to wait again.
                    self.wake_at = None;
                    self.proceed();
                }
                // This thread keeps a sender itself, so somebody can always speak.
                Err(RecvTimeoutError::Disconnected) => return,
            }
        }
    }

    fn hear(&mut self, heard: Heard) {
        let now = self.clock.seconds();
        match heard {
            Heard::Start => {
                let _ = self.orders.send(Order::KeepReady);
            }
            Heard::Claude(change) => {
                self.last_line.clear();
                self.logic.claude(change, now);
            }
            Heard::Pause => {
                log::write("paused by the owner, will turn nothing off");
                self.last_line.clear();
                self.logic.pause(now);
                if let Err(failure) = self.pause_mark.save() {
                    log::write(format!("problem: cannot save the pause, it will end with this run, {failure}"));
                }
            }
            Heard::Resume => {
                log::write("resumed by the owner");
                self.last_line.clear();
                self.logic.resume(now);
                if let Err(failure) = self.pause_mark.remove() {
                    log::write(format!("problem: cannot remove the pause, the next run will be paused, {failure}"));
                }
            }
            Heard::Microphone { is_visible } => {
                self.is_microphone_visible = is_visible;
                self.tell_status();
                return;
            }
            Heard::Seen(headphones) => {
                self.learn(headphones);
                self.tell_status();
                return;
            }
            Heard::Quit => self.logic.quit(),
            Heard::Answer(answer) => {
                self.take(answer, now);
                self.update_mark();
                self.is_busy = false;
            }
        }
        self.proceed();
    }

    fn proceed(&mut self) {
        if !self.is_busy {
            self.wake_at = None;
            match self.logic.next_step(self.clock.seconds()) {
                DictationStep::Rest => {}
                DictationStep::Wait { until } => self.wake_at = Some(until),
                DictationStep::TurnOff => self.order(Order::TurnOff),
                DictationStep::Look => self.order(Order::Look),
                DictationStep::Check => self.order(Order::Check),
                DictationStep::TurnOn => self.order(Order::TurnOn),
                DictationStep::Quit => {
                    log::write("Tysha stopped");
                    self.driver.stopped.set();
                    (self.on_quit)();
                }
            }
        }
        // At the end: the next step itself may end the dictation.
        self.tell_status();
    }

    /// Runs the step with Discord on the thread of the commands, which answers here. Until then no other step starts.
    fn order(&mut self, order: Order) {
        self.is_busy = self.orders.send(order).is_ok();
    }

    fn take(&mut self, answer: Answer, now: f64) {
        match answer {
            Answer::TurnedOff(result) => {
                self.logic.turned_off(result, now);
                self.last_seen = HeadphonesState::Off;
                self.learn_from_result(result);
                self.write(format!("turn off: {result}{}", self.hands_off()));
            }
            Answer::Looked(headphones) => {
                self.logic.looked(headphones, now);
                self.learn(headphones);
                self.write_if_new(headphones);
                if headphones == HeadphonesState::Off {
                    self.renew_mark();
                }
            }
            Answer::Checked(headphones) => {
                self.logic.checked(headphones, now);
                self.learn(headphones);
            }
            Answer::TurnedOn(result) => {
                self.logic.turned_on(result, now);
                self.learn_from_result(result);
                self.write(format!("turn on: {result}"));
            }
        }
    }

    // Whether Windows lets Tysha reach Discord

    fn learn_from_result(&mut self, result: HeadphonesResult) {
        match result {
            HeadphonesResult::NotConfirmed(state) => self.learn(state),
            HeadphonesResult::LeftAlone(LeaveAloneReason::Unknown(reason)) => self.learn(HeadphonesState::Unknown(reason)),
            HeadphonesResult::LeftAlone(_) | HeadphonesResult::Switched(_) => self.can_reach_discord = true,
        }
    }

    /// Only a Discord that runs as administrator is out of reach; a closed one is not. Behind a locked screen nothing is
    /// known, so what was known before still counts.
    fn learn(&mut self, headphones: HeadphonesState) {
        match headphones.reason() {
            Some(UnknownReason::DiscordElevated) => self.can_reach_discord = false,
            Some(UnknownReason::ScreenLocked) => {}
            _ => self.can_reach_discord = true,
        }
    }

    fn tell_status(&mut self) {
        let status = self.status();
        if self.last_status != Some(status) {
            (self.on_status)(status);
        }
        self.last_status = Some(status);
    }

    // The mark

    /// It appears in a command, right before the press. Here it only goes away, and never while a step is going on.
    fn update_mark(&mut self) {
        self.remove_mark_at = None;
        if self.logic.is_turned_off_by_tysha() {
            return;
        }
        if let Err(failure) = self.mark.remove() {
            self.write(format!("problem: cannot remove the mark, {failure}"));
            self.remove_mark_at = Some(self.clock.seconds() + self.remove_mark_again_seconds);
        }
    }

    fn renew_mark(&mut self) {
        if self.logic.is_turned_off_by_tysha()
            && let Err(failure) = self.mark.save()
        {
            self.write(format!("problem: cannot renew the mark, {failure}"));
        }
    }

    // The log

    fn write(&mut self, line: String) {
        if line != self.last_line {
            log::write(&line);
        }
        self.last_line = line;
    }

    fn write_if_new(&mut self, headphones: HeadphonesState) {
        if headphones != self.last_seen {
            self.last_seen = headphones;
            log::write(format!("look: {headphones}{}", self.hands_off()));
        }
    }

    fn hands_off(&self) -> &'static str {
        if self.logic.phase() == DictationPhase::HandsOff {
            ". The owner's choice, so hands off until the end of the dictation"
        } else {
            ""
        }
    }
}

// The thread of the commands. What went wrong is an answer that the logic knows.

fn carry_out_orders(orders: &Receiver<Order>, discord: &DiscordHeadphones, mark: &TurnedOffMark, driver: &Driver) {
    while let Ok(order) = orders.recv() {
        let answer = match order {
            Order::KeepReady => {
                discord.keep_ready();
                continue;
            }
            Order::TurnOff => Answer::TurnedOff(command(HeadphonesCommand::TurnOff, discord, mark)),
            Order::Look => Answer::Looked(read(discord)),
            Order::Check => Answer::Checked(read(discord)),
            Order::TurnOn => Answer::TurnedOn(command(HeadphonesCommand::TurnOn, discord, mark)),
        };
        driver.tell(Heard::Answer(answer));
    }
}

fn read(discord: &DiscordHeadphones) -> HeadphonesState {
    discord.read().map(|reading| reading.headphones).unwrap_or_else(|failure| {
        log::write(format!("problem: {failure}"));
        HeadphonesState::Unknown(UnknownReason::DiscordNotAnswering)
    })
}

#[derive(Default)]
struct Gate {
    is_abandoned: bool,
    is_pressing: bool,
}

fn lock(gate: &Mutex<Gate>) -> MutexGuard<'_, Gate> {
    gate.lock().unwrap_or_else(PoisonError::into_inner)
}

/// One command. The mark appears right before the press. If the command takes longer than DiscordHeadphones waits, which
/// only something stuck does, it may still be going on: then it must not press any more, or the logic would not know that
/// it did.
fn command(command: HeadphonesCommand, discord: &DiscordHeadphones, mark: &TurnedOffMark) -> HeadphonesResult {
    let gate = Arc::new(Mutex::new(Gate::default()));
    let (of_press, mark) = (gate.clone(), mark.clone());
    let before_press = move || {
        let mut gate = lock(&of_press);
        if gate.is_abandoned {
            return Err(io::Error::other("the command was given up"));
        }
        if command == HeadphonesCommand::TurnOff {
            mark.save()?;
        }
        gate.is_pressing = true;
        Ok(())
    };
    let result = match command {
        HeadphonesCommand::TurnOff => discord.turn_off(before_press),
        HeadphonesCommand::TurnOn => discord.turn_on(before_press),
    };
    result.unwrap_or_else(|failure| {
        log::write(format!("problem: {failure}"));
        let mut gate = lock(&gate);
        gate.is_abandoned = true;
        if gate.is_pressing {
            HeadphonesResult::NotConfirmed(HeadphonesState::Unknown(UnknownReason::DiscordNotAnswering))
        } else {
            HeadphonesResult::LeftAlone(LeaveAloneReason::Unknown(UnknownReason::DiscordNotAnswering))
        }
    })
}
