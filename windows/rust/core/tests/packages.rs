//! What may get into Tysha: only its own code and Microsoft's packages, as the owner decided (DM-TECH-004).

use std::fs;
use std::path::Path;

#[test]
fn only_the_packages_of_microsoft_are_used() {
    let lock = fs::read_to_string(Path::new(env!("CARGO_MANIFEST_DIR")).join("../Cargo.lock")).unwrap();
    let names: Vec<&str> = lock.lines().filter_map(|line| line.strip_prefix("name = \"")?.strip_suffix('"')).collect();
    assert!(names.contains(&"windows"), "no packages found in Cargo.lock");
    let others: Vec<_> =
        names.iter().filter(|name| !(name.starts_with("tysha") || **name == "windows" || name.starts_with("windows-"))).collect();
    assert!(others.is_empty(), "not from Microsoft: {others:?}");
}
