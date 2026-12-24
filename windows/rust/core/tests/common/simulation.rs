//! The twin of windows/TyshaCore.Tests/Simulation.cs.
#![allow(dead_code)]

use tysha_core::dictation_logic::{DictationLogic, DictationPhase, DictationStep};
use tysha_core::discord_reading::{ButtonSigns, DiscordReading, HeadphonesState, UnknownReason};
use tysha_core::headphones_command::{HeadphonesCommand, HeadphonesDecision, HeadphonesResult, LeaveAloneReason};
use tysha_core::listening_tracker::ListeningChange;
use tysha_core::settings::Settings;
use tysha_core::status::{Message, Status};

/// Discord with two buttons and an owner who presses them.
pub struct PretendDiscord {
    pub headphones_are_off: bool,
    /// What the owner has chosen for the headphones. In the end it must be so, whatever Tysha did in between.
    pub owner_wants_them_off: bool,
    pub microphone_is_off_by_hand: bool,
    pub is_in_voice: bool,
    /// While it is not None, Tysha cannot tell the state.
    pub unknown: Option<UnknownReason>,
    /// Presses go nowhere until it is set back.
    pub is_deaf: bool,
    pub presses_by_tysha: u32,
}

impl PretendDiscord {
    fn new() -> Self {
        Self {
            headphones_are_off: false,
            owner_wants_them_off: false,
            microphone_is_off_by_hand: false,
            is_in_voice: true,
            unknown: None,
            is_deaf: false,
            presses_by_tysha: 0,
        }
    }

    pub fn owner_presses_headphones(&mut self) {
        self.headphones_are_off = !self.headphones_are_off;
        self.owner_wants_them_off = self.headphones_are_off;
    }

    pub fn press_by_tysha(&mut self) {
        self.presses_by_tysha += 1;
        if !self.is_deaf {
            self.headphones_are_off = !self.headphones_are_off;
        }
    }

    /// The same two switches that the real window shows.
    pub fn reading(&self) -> DiscordReading {
        if let Some(reason) = self.unknown {
            return DiscordReading::unknown(reason);
        }
        let microphone_is_off = self.headphones_are_off || self.microphone_is_off_by_hand;
        DiscordReading::from_buttons(
            &[
                ButtonSigns { is_pressed: Some(microphone_is_off), is_red: microphone_is_off },
                ButtonSigns { is_pressed: Some(self.headphones_are_off), is_red: self.headphones_are_off },
            ],
            self.is_in_voice,
        )
    }
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum CrashPoint {
    BeforeMark,
    BeforePress,
    AfterPress,
}

pub const CRASH_POINTS: [CrashPoint; 3] = [CrashPoint::BeforeMark, CrashPoint::BeforePress, CrashPoint::AfterPress];

/// Claude, Discord, the disk and Tysha itself, with a clock that goes only when a test says so. Tysha here is the real logic
/// with the real decision about a press. Only the waiting is pretended.
pub struct Simulation {
    claude_is_listening: bool,
    step_going_on: Option<DictationStep>,
    step_ends_at: f64,
    pub discord: PretendDiscord,
    /// When the mark on the disk was saved, None when there is none.
    pub mark_saved_at: Option<f64>,
    /// The other file: the owner has paused Tysha.
    pub is_paused_on_disk: bool,
    pub disk_is_full: bool,
    /// How often Tysha has looked whether its trouble is over.
    pub checks: i32,
    /// Every message the owner has seen, one after another, as DictationDriver shows them.
    pub shown: Vec<Message>,
    /// Where Tysha crashes the next time it is about to press.
    pub crash_at: Option<CrashPoint>,
    pub logic: Option<DictationLogic>,
    pub now: f64,
    /// The real ones usually take about as long, and up to a few seconds when Discord is slow.
    pub step_seconds: f64,
}

impl Simulation {
    pub fn new() -> Self {
        Self {
            claude_is_listening: false,
            step_going_on: None,
            step_ends_at: 0.0,
            discord: PretendDiscord::new(),
            mark_saved_at: None,
            is_paused_on_disk: false,
            disk_is_full: false,
            checks: 0,
            shown: Vec::new(),
            crash_at: None,
            logic: None,
            now: 1000.0,
            step_seconds: 0.1,
        }
    }

    /// What the constructor of a C# test class does.
    pub fn launched() -> Self {
        let mut mac = Self::new();
        mac.launch_tysha();
        mac
    }

    pub fn is_running(&self) -> bool {
        self.logic.is_some()
    }

    pub fn phase(&self) -> Option<DictationPhase> {
        self.logic.as_ref().map(DictationLogic::phase)
    }

    /// What the owner sees in the end: everything is as they left it, and nothing is left on the disk.
    pub fn is_as_the_owner_left_it(&self) -> bool {
        self.discord.headphones_are_off == self.discord.owner_wants_them_off && self.mark_saved_at.is_none()
    }

    // What happens

    pub fn launch_tysha(&mut self) {
        let age = self.mark_saved_at.map(|saved_at| self.now - saved_at);
        let mut logic = DictationLogic::new(&Settings::default(), age, self.is_paused_on_disk, self.now);
        if !logic.is_turned_off_by_tysha() {
            self.mark_saved_at = None;
        }
        if self.claude_is_listening {
            logic.claude(ListeningChange::Started, self.now);
        }
        self.logic = Some(logic);
        self.wait(0.0);
    }

    pub fn kill_tysha(&mut self) {
        self.logic = None;
        self.step_going_on = None;
    }

    pub fn quit_tysha(&mut self) {
        if let Some(logic) = &mut self.logic {
            logic.quit();
        }
        self.wait(5.0);
    }

    pub fn pause_tysha(&mut self) {
        self.is_paused_on_disk = true;
        if let Some(logic) = &mut self.logic {
            logic.pause(self.now);
        }
        self.wait(0.0);
    }

    pub fn resume_tysha(&mut self) {
        self.is_paused_on_disk = false;
        if let Some(logic) = &mut self.logic {
            logic.resume(self.now);
        }
        self.wait(0.0);
    }

    pub fn claude_starts(&mut self) {
        self.claude_is_listening = true;
        if let Some(logic) = &mut self.logic {
            logic.claude(ListeningChange::Started, self.now);
        }
        self.wait(0.0);
    }

    pub fn claude_stops(&mut self) {
        self.claude_is_listening = false;
        if let Some(logic) = &mut self.logic {
            logic.claude(ListeningChange::Stopped, self.now);
        }
        self.wait(0.0);
    }

    pub fn dictate(&mut self, seconds: f64) {
        self.claude_starts();
        self.wait(seconds);
        self.claude_stops();
    }

    pub fn clock_jumps(&mut self, seconds: f64) {
        self.mark_saved_at = self.mark_saved_at.map(|saved_at| saved_at - seconds);
    }

    /// Does the same as DictationDriver: one step at a time, and the mark goes away only between steps.
    pub fn wait(&mut self, seconds: f64) {
        let end = self.now + seconds;
        while self.logic.is_some() {
            if let Some(going) = self.step_going_on {
                if self.step_ends_at > end {
                    break;
                }
                self.now = self.now.max(self.step_ends_at);
                self.step_going_on = None;
                self.finish(going);
                continue;
            }
            let Some(logic) = &mut self.logic else { break };
            let step = logic.next_step(self.now);
            self.show();
            match step {
                DictationStep::Wait { until } => {
                    if until > end {
                        break;
                    }
                    assert!(until > self.now, "Tysha would never wake up");
                    self.now = (self.now + 0.001).max(until);
                }
                DictationStep::Rest => break,
                DictationStep::Quit => self.logic = None,
                _ => {
                    self.step_going_on = Some(step);
                    self.step_ends_at = self.now + self.step_seconds;
                }
            }
        }
        self.now = self.now.max(end);
    }

    fn show(&mut self) {
        let Some(logic) = &self.logic else { return };
        let before = self.shown.last().copied();
        let message = Status::of(logic, true, true, before).message;
        if Some(message) != before {
            self.shown.push(message);
        }
    }

    // What Tysha does

    fn finish(&mut self, step: DictationStep) {
        match step {
            DictationStep::TurnOff => {
                let Some(result) = self.carry_out(HeadphonesCommand::TurnOff) else { return };
                if let Some(logic) = &mut self.logic {
                    logic.turned_off(result, self.now);
                }
            }
            DictationStep::TurnOn => {
                let Some(result) = self.carry_out(HeadphonesCommand::TurnOn) else { return };
                if let Some(logic) = &mut self.logic {
                    logic.turned_on(result, self.now);
                }
            }
            DictationStep::Check => {
                self.checks += 1;
                let headphones = self.discord.reading().headphones;
                if let Some(logic) = &mut self.logic {
                    logic.checked(headphones, self.now);
                }
            }
            _ => {
                let headphones = self.discord.reading().headphones;
                if let Some(logic) = &mut self.logic {
                    logic.looked(headphones, self.now);
                    if headphones == HeadphonesState::Off && logic.is_turned_off_by_tysha() {
                        self.mark_saved_at = Some(self.now);
                    }
                }
            }
        }
        if self.logic.as_ref().is_some_and(|logic| !logic.is_turned_off_by_tysha()) {
            self.mark_saved_at = None;
        }
    }

    /// None when Tysha has crashed.
    fn carry_out(&mut self, command: HeadphonesCommand) -> Option<HeadphonesResult> {
        if let HeadphonesDecision::LeaveAlone(reason) = command.decision(&self.discord.reading()) {
            return Some(HeadphonesResult::LeftAlone(reason));
        }
        if self.crash(CrashPoint::BeforeMark) {
            return None;
        }
        if command == HeadphonesCommand::TurnOff {
            if self.disk_is_full {
                return Some(HeadphonesResult::LeftAlone(LeaveAloneReason::MarkNotSaved));
            }
            self.mark_saved_at = Some(self.now);
        }
        if self.crash(CrashPoint::BeforePress) {
            return None;
        }
        self.discord.press_by_tysha();
        if self.crash(CrashPoint::AfterPress) {
            return None;
        }
        let state = self.discord.reading().headphones;
        Some(if state == command.wanted_state() { HeadphonesResult::Switched(30) } else { HeadphonesResult::NotConfirmed(state) })
    }

    fn crash(&mut self, point: CrashPoint) -> bool {
        if self.crash_at != Some(point) {
            return false;
        }
        self.crash_at = None;
        self.kill_tysha();
        true
    }
}

/// Every moment a test tries: first, first + step, ... up to last, as stride(from:through:by:) gives them in Swift.
pub fn moments(first: f64, last: f64, step: f64) -> impl Iterator<Item = f64> {
    (0..).map(move |i| first + f64::from(i) * step).take_while(move |moment| *moment <= last)
}

/// SplitMix64, with the numbers in a range and the elements picked the way Swift picks them (Lemire's method), so that a seed
/// tells the same story on both systems.
pub struct SeededRandom {
    state: u64,
}

impl SeededRandom {
    pub fn new(state: u64) -> Self {
        Self { state }
    }

    pub fn next_number(&mut self) -> u64 {
        self.state = self.state.wrapping_add(0x9E37_79B9_7F4A_7C15);
        let mut z = self.state;
        z = (z ^ (z >> 30)).wrapping_mul(0xBF58_476D_1CE4_E5B9);
        z = (z ^ (z >> 27)).wrapping_mul(0x94D0_49BB_1331_11EB);
        z ^ (z >> 31)
    }

    /// Int.random(in: 0..<upperBound, using:) in Swift.
    pub fn below(&mut self, upper_bound: usize) -> usize {
        let bound = upper_bound as u64;
        let mut product = u128::from(self.next_number()) * u128::from(bound);
        if (product as u64) < bound {
            let threshold = bound.wrapping_neg() % bound;
            while (product as u64) < threshold {
                product = u128::from(self.next_number()) * u128::from(bound);
            }
        }
        (product >> 64) as usize
    }

    /// randomElement(using:) in Swift.
    pub fn element<T: Copy>(&mut self, elements: &[T]) -> T {
        elements[self.below(elements.len())]
    }
}
