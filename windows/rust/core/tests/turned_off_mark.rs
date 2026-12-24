//! Twins of windows/TyshaCore.Tests/TurnedOffMarkTests.cs: the real file, in a temporary folder.

mod common;

use common::TemporaryFolder;
use std::fs::{self, File};
use std::time::{Duration, SystemTime};
use tysha_core::marks::TurnedOffMark;

fn mark(folder: &TemporaryFolder) -> TurnedOffMark {
    TurnedOffMark::new(folder.path())
}

#[test]
fn is_there_only_between_save_and_remove() {
    let folder = TemporaryFolder::new();
    assert_eq!(None, mark(&folder).age_seconds().unwrap());
    mark(&folder).save().unwrap();
    assert!(mark(&folder).age_seconds().unwrap().is_some());
    mark(&folder).remove().unwrap();
    assert_eq!(None, mark(&folder).age_seconds().unwrap());
    assert!(folder.names().is_empty());
}

#[test]
fn removing_what_is_not_there_is_fine() {
    let folder = TemporaryFolder::new();
    mark(&folder).remove().unwrap();
}

#[test]
fn tells_its_age_and_gets_young_again() {
    let folder = TemporaryFolder::new();
    mark(&folder).save().unwrap();
    let file = File::options().write(true).open(mark(&folder).file()).unwrap();
    file.set_modified(SystemTime::now() - Duration::from_secs(3600)).unwrap();
    drop(file);
    let old = mark(&folder).age_seconds().unwrap().expect("the mark is there");
    assert!((3540.0..=3660.0).contains(&old), "{old}");
    mark(&folder).save().unwrap();
    let young = mark(&folder).age_seconds().unwrap().expect("the mark is there");
    assert!((-60.0..=60.0).contains(&young), "{young}");
}

#[test]
fn says_when_it_cannot_be_saved() {
    let folder = TemporaryFolder::new();
    fs::remove_dir_all(folder.path()).unwrap();
    assert!(mark(&folder).save().is_err());
}
