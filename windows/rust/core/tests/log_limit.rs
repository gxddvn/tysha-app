//! Twins of windows/TyshaCore.Tests/LogLimitTests.cs.

mod common;

use common::TemporaryFolder;
use std::fs;
use tysha_core::log_file::LogFile;

#[test]
fn a_file_within_the_limit_stays() {
    let folder = TemporaryFolder::new();
    // "12345" and its line end are 7 bytes, exactly the limit.
    let log = LogFile::new(folder.file("Tysha.log"), 7);
    log.write("12345").unwrap();
    log.write("6").unwrap();
    assert_eq!("12345\r\n6\r\n", folder.text("Tysha.log"));
    assert_eq!(["Tysha.log"], *folder.names());
}

#[test]
fn a_larger_file_becomes_the_old_one() {
    let folder = TemporaryFolder::new();
    let log = LogFile::new(folder.file("Tysha.log"), 4);
    log.write("first").unwrap();
    log.write("second").unwrap();
    assert_eq!("first\r\n", folder.text("Tysha.old.log"));
    assert_eq!("second\r\n", folder.text("Tysha.log"));
    // Somebody empties the log while Tysha is running.
    fs::write(log.path(), "").unwrap();
    log.write("third").unwrap();
    assert_eq!("third\r\n", folder.text("Tysha.log"));
}

#[test]
fn there_are_never_more_than_two_files() {
    let folder = TemporaryFolder::new();
    let log = LogFile::new(folder.file("Tysha.log"), 100);
    for number in 1000..2000 {
        log.write(&number.to_string()).unwrap();
    }
    assert_eq!(["Tysha.log", "Tysha.old.log"], *folder.names());
    // Nothing is lost or written twice between the two.
    let both = folder.text("Tysha.old.log") + &folder.text("Tysha.log");
    let lines: Vec<usize> = both.split("\r\n").filter(|line| !line.is_empty()).map(|line| line.parse().unwrap()).collect();
    assert_eq!((2000 - lines.len()..2000).collect::<Vec<_>>(), lines);
    // A line is 6 bytes: the file is moved once it has 17 of them, which is 102 bytes, more than the limit.
    assert!(folder.text("Tysha.log").len() <= 102);
    assert_eq!(102, folder.text("Tysha.old.log").len());
}

#[test]
fn goes_on_in_the_same_file_when_it_cannot_start_a_new_one() {
    let folder = TemporaryFolder::new();
    // A folder that is not empty can neither be deleted nor be replaced by a file, on the Mac and on Windows.
    let old = folder.file("Tysha.old.log");
    fs::create_dir(&old).unwrap();
    fs::write(old.join("in-the-way"), "x").unwrap();
    let log = LogFile::new(folder.file("Tysha.log"), 4);
    log.write("first").unwrap();
    log.write("second").unwrap();
    assert_eq!("first\r\nsecond\r\n", folder.text("Tysha.log"));
    assert!(old.is_dir());
}
