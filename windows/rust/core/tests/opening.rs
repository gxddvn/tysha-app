//! Twins of windows/TyshaCore.Tests/OpeningTests.cs: what a copy opened by hand does.

use tysha_core::opening::Opening;

fn decide(version: &str, installed: Option<&str>, starts_at_login: bool, is_running: bool) -> Opening {
    Opening::decide(version, installed, starts_at_login, is_running)
}

fn update(installed: &str) -> Opening {
    Opening::Update { installed: installed.to_owned() }
}

fn tell_it_runs(version: &str) -> Opening {
    Opening::TellItRuns { version: version.to_owned() }
}

#[test]
fn without_an_installed_one_it_offers_to_install() {
    for is_running in [true, false] {
        assert_eq!(Opening::Install, decide("1.0.0", None, false, is_running), "is running: {is_running}");
    }
}

/// The autostart may have stayed after someone has deleted the program.
#[test]
fn the_job_alone_is_not_an_installation() {
    assert_eq!(Opening::Install, decide("1.0.0", None, true, true));
}

/// Someone has copied the program into its place by hand: it would not start at login.
#[test]
fn the_app_alone_is_not_an_installation() {
    assert_eq!(Opening::Install, decide("1.0.0", Some("1.0.0"), false, true));
}

#[test]
fn a_newer_one_offers_to_update() {
    for (newer, older, is_running) in [
        ("1.0.1", "1.0.0", true),
        ("1.10.0", "1.9.0", true),
        ("2.0.0", "1.99.99", true),
        ("1.0.0", "0.1.0", true),
        ("1.0.1", "1.0.0", false),
        ("1.10.0", "1.9.0", false),
        ("2.0.0", "1.99.99", false),
        ("1.0.0", "0.1.0", false),
        // The newer build of the check on GitHub (DM-APP-006).
        ("0.1.0.1", "0.1.0", true),
    ] {
        let decided = decide(newer, Some(older), true, is_running);
        assert_eq!(update(older), decided, "{newer} over {older}, is running: {is_running}");
    }
}

#[test]
fn the_same_or_an_older_one_changes_nothing() {
    for (opened, installed) in [("1.0.0", "1.0.0"), ("1.9.0", "1.10.0"), ("0.1.0", "1.0.0"), ("0.1.0", "0.1.0.1")] {
        let case = format!("{opened} over {installed}");
        assert_eq!(Opening::StartInstalled, decide(opened, Some(installed), true, false), "{case}");
        assert_eq!(tell_it_runs(installed), decide(opened, Some(installed), true, true), "{case}");
    }
}
