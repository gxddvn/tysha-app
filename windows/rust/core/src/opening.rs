//! What has to happen when a person opens a copy of Tysha: the downloaded file, or the installed one from the Start menu. The
//! same as Opening.cs.

use std::cmp::Ordering;
use std::fmt;

#[derive(Clone, Debug, PartialEq, Eq)]
pub enum Opening {
    Install,
    /// `installed` is the version that is there now.
    Update {
        installed: String,
    },
    StartInstalled,
    /// `version` is the one that is running.
    TellItRuns {
        version: String,
    },
}

impl Opening {
    /// `version` is that of the opened copy. `installed_version` is None when none is installed or what is there cannot be
    /// read. `starts_at_login` is whether Windows has been told to start it, `is_running` whether Tysha or its watchdog runs.
    pub fn decide(version: &str, installed_version: Option<&str>, starts_at_login: bool, is_running: bool) -> Self {
        // Without the autostart the installation is not complete, for example when someone has copied the file by hand.
        let Some(installed) = installed_version.filter(|_| starts_at_login) else { return Self::Install };
        // An older copy changes nothing, and neither does another build of the same version.
        if compare_versions(version, installed) == Ordering::Greater {
            return Self::Update { installed: installed.to_owned() };
        }
        if is_running { Self::TellItRuns { version: installed.to_owned() } } else { Self::StartInstalled }
    }
}

/// Versions compared as Swift compares them with the option .numeric: the numbers in them as numbers, so 1.10.0 is newer than
/// 1.9.0. Greater means that `a` is newer.
pub fn compare_versions(a: &str, b: &str) -> Ordering {
    let (mut a, mut b) = (a, b);
    loop {
        match (a.chars().next(), b.chars().next()) {
            (Some(one), Some(other)) if one.is_ascii_digit() && other.is_ascii_digit() => {
                let (number_a, number_b) = (take_number(&mut a), take_number(&mut b));
                let order = number_a.len().cmp(&number_b.len()).then_with(|| number_a.cmp(number_b));
                if order != Ordering::Equal {
                    return order;
                }
            }
            (Some(one), Some(other)) if one == other => {
                a = &a[one.len_utf8()..];
                b = &b[other.len_utf8()..];
            }
            (one, other) => return one.cmp(&other),
        }
    }
}

/// The digits at the beginning, without the zeros in front.
fn take_number<'a>(text: &mut &'a str) -> &'a str {
    let end = text.find(|letter: char| !letter.is_ascii_digit()).unwrap_or(text.len());
    let (number, rest) = text.split_at(end);
    *text = rest;
    number.trim_start_matches('0')
}

/// Why Tysha could not be installed or removed. The same as InstallationProblem in Opening.swift, without notAnApp: on
/// Windows the program that runs is always the file to install, whatever it is called.
#[derive(Clone, Debug, PartialEq, Eq)]
pub enum InstallationProblem {
    /// The one that is running has not ended. Never by force: it puts the headphones back first.
    DoesNotStop,
    DoesNotStart,
    /// In the words of Windows.
    Other(String),
}

impl fmt::Display for InstallationProblem {
    fn fmt(&self, to: &mut fmt::Formatter<'_>) -> fmt::Result {
        match self {
            Self::DoesNotStop => to.write_str("DoesNotStop"),
            Self::DoesNotStart => to.write_str("DoesNotStart"),
            Self::Other(reason) => to.write_str(reason),
        }
    }
}
