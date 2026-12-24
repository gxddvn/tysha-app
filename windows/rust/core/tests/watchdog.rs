//! Twins of windows/TyshaCore.Tests/WatchdogTests.cs: what the watchdog does when Tysha has ended. Only on Windows, see
//! windows/tests-on-one-system.md: on the Mac launchd does it.

use tysha_core::settings::Settings;
use tysha_core::watchdog::{WatchdogLogic, WatchdogStep, exit_codes};

fn watchdog() -> WatchdogLogic {
    WatchdogLogic::new(&Settings::default())
}

fn start_at(at: f64) -> WatchdogStep {
    WatchdogStep::StartAgain { at }
}

fn wait_until(until: f64) -> WatchdogStep {
    WatchdogStep::WaitForTheSession { until }
}

#[test]
fn an_ordinary_stop_ends_the_watchdog() {
    let mut watchdog = watchdog();
    assert_eq!(WatchdogStep::End, watchdog.ended(exit_codes::STOPPED, 60.0, 100.0));
    assert_eq!(WatchdogStep::End, watchdog.next(200.0));
}

#[test]
fn a_crash_starts_tysha_again_at_once() {
    // -532462766 is an exception nobody caught, 0xE0434352.
    for code in [1, -532462766, 255] {
        assert_eq!(start_at(100.0), watchdog().ended(code, 60.0, 100.0), "exit code {code}");
    }
}

/// As launchd: not more often than once in 10 s, so one that fails at once does not run again and again.
#[test]
fn one_that_fails_soon_after_its_start_waits_for_ten_seconds() {
    let mut watchdog = watchdog();
    assert_eq!(start_at(108.0), watchdog.ended(exit_codes::FAILED, 2.0, 100.0));
    assert_eq!(start_at(108.0), watchdog.next(105.0));
    assert_eq!(start_at(108.0), watchdog.next(108.0));
    watchdog.started();
    assert_eq!(start_at(118.5), watchdog.ended(exit_codes::FAILED, 0.5, 109.0));
}

#[test]
fn the_end_of_the_session_waits_for_windows() {
    let mut watchdog = watchdog();
    watchdog.session_ending();
    assert_eq!(wait_until(130.0), watchdog.ended(exit_codes::END_OF_SESSION, 600.0, 100.0));
    assert_eq!(wait_until(130.0), watchdog.next(110.0));
    watchdog.session_ended(true, 111.0);
    assert_eq!(WatchdogStep::End, watchdog.next(111.0));
}

/// The gap of DM-CORE-007: another program or the owner cancels the end of the session after Tysha has stopped.
#[test]
fn a_cancelled_end_of_the_session_starts_tysha_again() {
    let mut watchdog = watchdog();
    watchdog.session_ending();
    assert_eq!(wait_until(130.0), watchdog.ended(exit_codes::END_OF_SESSION, 600.0, 100.0));
    watchdog.session_ended(false, 105.0);
    assert_eq!(start_at(105.0), watchdog.next(105.0));
}

/// Windows may tell the watchdog before Tysha has put the headphones back and ended.
#[test]
fn a_cancel_before_tysha_has_ended_counts_too() {
    let mut watchdog = watchdog();
    watchdog.session_ending();
    watchdog.session_ended(false, 100.0);
    assert_eq!(start_at(101.0), watchdog.ended(exit_codes::END_OF_SESSION, 600.0, 101.0));
}

/// The watchdog has not heard Windows, so it does not know how the end has ended: if Windows is still there after half a
/// minute, the session has gone on.
#[test]
fn without_a_word_of_windows_tysha_starts_again_after_half_a_minute() {
    let mut watchdog = watchdog();
    assert_eq!(wait_until(130.0), watchdog.ended(exit_codes::END_OF_SESSION, 600.0, 100.0));
    assert_eq!(wait_until(130.0), watchdog.next(129.0));
    assert_eq!(start_at(130.0), watchdog.next(130.0));
}

/// Windows has asked the watchdog too, so it will answer: the owner may look at its screen of programs that keep it waiting
/// for longer than half a minute.
#[test]
fn having_heard_windows_the_watchdog_waits_for_its_word() {
    let mut watchdog = watchdog();
    watchdog.session_ending();
    assert_eq!(wait_until(130.0), watchdog.ended(exit_codes::END_OF_SESSION, 600.0, 100.0));
    assert_eq!(wait_until(160.0), watchdog.next(130.0));
    watchdog.session_ended(false, 170.0);
    assert_eq!(start_at(170.0), watchdog.next(170.0));
}

#[test]
fn a_cancel_long_ago_does_not_count() {
    let mut watchdog = watchdog();
    watchdog.session_ended(false, 100.0);
    assert_eq!(wait_until(230.0), watchdog.ended(exit_codes::END_OF_SESSION, 600.0, 200.0));
}

/// A crash while Windows is ending the session: a new Tysha would only be ended too.
#[test]
fn nothing_starts_while_the_session_ends() {
    let mut watchdog = watchdog();
    watchdog.session_ending();
    assert_eq!(wait_until(130.0), watchdog.ended(1, 600.0, 100.0));
    watchdog.session_ended(true, 101.0);
    assert_eq!(WatchdogStep::End, watchdog.next(101.0));
}

#[test]
fn a_stop_ends_even_a_wait() {
    let mut watchdog = watchdog();
    assert_eq!(start_at(108.0), watchdog.ended(1, 2.0, 100.0));
    watchdog.stop_wanted();
    assert_eq!(WatchdogStep::End, watchdog.next(101.0));
}

/// Quit in the menu right after a cancelled end of the session: the owner's choice wins.
#[test]
fn an_ordinary_stop_after_a_cancel_still_ends() {
    let mut watchdog = watchdog();
    watchdog.session_ending();
    watchdog.session_ended(false, 100.0);
    assert_eq!(WatchdogStep::End, watchdog.ended(exit_codes::STOPPED, 600.0, 101.0));
}
