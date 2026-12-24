//! What the watchdog does when Tysha has ended. The same as Watchdog.cs. Windows has no launchd, so this is its KeepAlive with
//! SuccessfulExit = false and its limit of one start in 10 s (DM-APP-002), plus what the Mac never needs: an end of the
//! session that another program cancels. Tysha stops already when Windows asks whether the session may end, while Discord is
//! still there (DM-CORE-007); if the end is cancelled then, nobody would start it again until the next login.

use crate::settings::Settings;

/// How Tysha.exe ends. The watchdog decides by it whether to start Tysha again.
pub mod exit_codes {
    /// An ordinary stop: Quit in the menu, taskkill, the installation, or another Tysha that already runs. Not started again
    /// until the next login, as launchd does with 0 on the Mac.
    pub const STOPPED: i32 = 0;
    /// Tysha cannot use its folder. Tried again, because it may pass: a full disk, for example.
    pub const FAILED: i32 = 1;
    /// Tysha has stopped because Windows asked to end the session. Started again only if the session goes on, because another
    /// program or the owner has cancelled its end (DM-APP-006).
    pub const END_OF_SESSION: i32 = 2;
    /// EX_USAGE, the same as on the Mac.
    pub const UNKNOWN_ARGUMENTS: i32 = 64;
}

/// Times are seconds on the clock of the watchdog.
#[derive(Clone, Copy, Debug, PartialEq)]
pub enum WatchdogStep {
    /// Start Tysha at this time, or at once when it has come.
    StartAgain {
        at: f64,
    },
    /// Wait until Windows tells how the end of the session ends, or until this time, after which it has evidently not ended.
    WaitForTheSession {
        until: f64,
    },
    End,
}

/// Knows no clock and no Windows: the times are given as numbers, like the logic of the dictation.
pub struct WatchdogLogic {
    restart_interval: f64,
    session_wait: f64,
    is_stop_wanted: bool,
    is_session_ending: bool,
    has_session_ended: bool,
    session_went_on_at: Option<f64>,
    /// What was decided when Tysha ended; None while it runs.
    pending: Option<WatchdogStep>,
}

impl WatchdogLogic {
    pub fn new(settings: &Settings) -> Self {
        Self {
            restart_interval: settings.restart_interval_seconds,
            session_wait: settings.session_wait_seconds,
            is_stop_wanted: false,
            is_session_ending: false,
            has_session_ended: false,
            session_went_on_at: None,
            pending: None,
        }
    }

    /// The watchdog has started Tysha.
    pub fn started(&mut self) {
        self.pending = None;
    }

    /// The installation or taskkill asks to stop: Tysha is asked too, and nothing starts again.
    pub fn stop_wanted(&mut self) {
        self.is_stop_wanted = true;
    }

    /// WM_QUERYENDSESSION: Windows asks whether the session may end. The watchdog says yes at once.
    pub fn session_ending(&mut self) {
        self.is_session_ending = true;
    }

    /// WM_ENDSESSION: true when the session ends now, false when its end has been cancelled.
    pub fn session_ended(&mut self, is_ending: bool, now: f64) {
        self.is_session_ending = false;
        if is_ending {
            self.has_session_ended = true;
        } else {
            self.session_went_on_at = Some(now);
        }
    }

    /// `code` is the exit code of Tysha, `ran_seconds` is how long it ran.
    pub fn ended(&mut self, code: i32, ran_seconds: f64, now: f64) -> WatchdogStep {
        self.pending = Some(match code {
            exit_codes::STOPPED => WatchdogStep::End,
            exit_codes::END_OF_SESSION => self.wait_for_the_session(now),
            // A crash, a kill or a folder that cannot be used.
            _ => WatchdogStep::StartAgain { at: now + (self.restart_interval - ran_seconds).max(0.0) },
        });
        self.next(now)
    }

    /// While the watchdog waits: what to do now. Ask again when the time of the step has come or Windows has told something.
    ///
    /// # Panics
    ///
    /// While Tysha is running there is nothing to decide.
    pub fn next(&mut self, now: f64) -> WatchdogStep {
        let step = self.pending.expect("Tysha is running");
        let step = if self.is_stop_wanted || self.has_session_ended { WatchdogStep::End } else { step };
        // A cancel heard earlier counts only for an end that came with it, not for one long after.
        if self.session_went_on_at.is_some_and(|went_on| now - went_on > self.session_wait) {
            self.session_went_on_at = None;
        }
        let next = match step {
            WatchdogStep::End => WatchdogStep::End,
            WatchdogStep::WaitForTheSession { until } => {
                if self.session_went_on_at.is_some() {
                    self.start_now(now)
                } else if self.is_session_ending {
                    // Windows has asked the watchdog too, so it will tell the watchdog how the end ends, however long the
                    // owner looks at its screen of programs that keep it waiting.
                    if until > now { step } else { self.wait_for_the_session(now) }
                } else if now >= until {
                    // It has heard nothing: if Windows is still there after this, the session has evidently not ended.
                    self.start_now(now)
                } else {
                    step
                }
            }
            // Nothing starts while Windows is ending the session: it would only be ended too.
            WatchdogStep::StartAgain { .. } if self.is_session_ending => self.wait_for_the_session(now),
            WatchdogStep::StartAgain { at } => {
                if at <= now {
                    self.start_now(now)
                } else {
                    step
                }
            }
        };
        self.pending = Some(next);
        next
    }

    fn wait_for_the_session(&self, now: f64) -> WatchdogStep {
        WatchdogStep::WaitForTheSession { until: now + self.session_wait }
    }

    fn start_now(&mut self, now: f64) -> WatchdogStep {
        self.session_went_on_at = None;
        WatchdogStep::StartAgain { at: now }
    }
}
