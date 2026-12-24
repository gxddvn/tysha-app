//! Puts into Tysha.exe what Explorer, the taskbar and Settings read from a file: the icon, the version and the manifest. In
//! C# the compiler does it; here it is written as a file of resources (.res), which the linker of Microsoft takes as it is.
//! Nobody else's program is needed for that. The program with a fake microphone (../fake-microphone) uses this file too.

use std::env;
use std::fs;
use std::path::{Path, PathBuf};

const RT_ICON: u16 = 3;
const RT_GROUP_ICON: u16 = 14;
const RT_VERSION: u16 = 16;
const RT_MANIFEST: u16 = 24;
/// IDI_APPLICATION, the number that the C# compiler gives the icon too.
const ICON: u16 = 32512;
const LANGUAGE: u16 = 0x0409;

fn main() {
    let windows = Path::new(&env::var_os("CARGO_MANIFEST_DIR").expect("cargo tells the folder")).join("../../Tysha");
    let (icon, manifest) = (windows.join("Tysha.ico"), windows.join("app.manifest"));
    println!("cargo::rerun-if-changed=../tysha/build.rs");
    println!("cargo::rerun-if-changed={}", icon.display());
    println!("cargo::rerun-if-changed={}", manifest.display());
    let is_windows = env::var("CARGO_CFG_TARGET_OS").is_ok_and(|system| system == "windows");
    if !is_windows {
        return;
    }

    // It begins with an empty resource, which says that the file is of 32 bits.
    let mut file = resource(0, 0, 0, &[]);
    let (group, images) = icon_parts(&fs::read(&icon).expect("the icon is in the repository"));
    for (index, image) in images.iter().enumerate() {
        file.extend(resource(RT_ICON, index as u16 + 1, LANGUAGE, image));
    }
    file.extend(resource(RT_GROUP_ICON, ICON, LANGUAGE, &group));
    let mut number = env::var("CARGO_PKG_VERSION").expect("cargo tells the version");
    // Only the program with a fake microphone has this feature (fake-microphone/Cargo.toml). The same as VERSION in the logic.
    if env::var_os("CARGO_FEATURE_NEWER_FOR_CHECK").is_some() {
        number += ".1";
    }
    file.extend(resource(RT_VERSION, 1, LANGUAGE, &version(&number)));
    file.extend(resource(RT_MANIFEST, 1, LANGUAGE, &fs::read(&manifest).expect("the manifest is in the repository")));

    let place = PathBuf::from(env::var_os("OUT_DIR").expect("cargo tells the folder")).join("tysha.res");
    fs::write(&place, file).expect("the folder of cargo can be written to");
    println!("cargo::rustc-link-arg-bins={}", place.display());
}

/// RESOURCEHEADER and the data, both up to a multiple of 4 bytes.
fn resource(kind: u16, name: u16, language: u16, data: &[u8]) -> Vec<u8> {
    let mut bytes = Vec::new();
    bytes.extend((data.len() as u32).to_le_bytes());
    bytes.extend(32u32.to_le_bytes());
    // 0xFFFF: a number follows, not letters.
    for word in [0xFFFF, kind, 0xFFFF, name] {
        bytes.extend(word.to_le_bytes());
    }
    // DataVersion, MemoryFlags, LanguageId, Version, Characteristics.
    bytes.extend(0u32.to_le_bytes());
    bytes.extend(0u16.to_le_bytes());
    bytes.extend(language.to_le_bytes());
    bytes.extend(0u32.to_le_bytes());
    bytes.extend(0u32.to_le_bytes());
    bytes.extend(data);
    pad(&mut bytes);
    bytes
}

fn pad(bytes: &mut Vec<u8>) {
    bytes.resize(bytes.len().next_multiple_of(4), 0);
}

/// The list of the images as a program has it, with numbers in place of offsets, and the images themselves.
fn icon_parts(file: &[u8]) -> (Vec<u8>, Vec<Vec<u8>>) {
    let short = |at: usize| u16::from_le_bytes([file[at], file[at + 1]]);
    let long = |at: usize| u32::from_le_bytes([file[at], file[at + 1], file[at + 2], file[at + 3]]) as usize;
    assert_eq!((short(0), short(2)), (0, 1), "an icon");
    let mut group = file[..6].to_vec();
    let mut images = Vec::new();
    for index in 0..usize::from(short(4)) {
        let entry = 6 + 16 * index;
        // The size, the colours and the length are the same; the offset of 4 bytes becomes a number of 2.
        group.extend(&file[entry..entry + 12]);
        group.extend((index as u16 + 1).to_le_bytes());
        images.push(file[long(entry + 12)..][..long(entry + 8)].to_vec());
    }
    (group, images)
}

/// VS_VERSIONINFO, the same words as in the C# version.
fn version(version: &str) -> Vec<u8> {
    let mut parts: Vec<u32> = version.split('.').map(|part| part.parse().expect("only numbers")).collect();
    parts.resize(4, 0);
    let numbers = [parts[0] << 16 | parts[1], parts[2] << 16 | parts[3]];
    let mut fixed = Vec::new();
    // The signature, the version of the structure, the file, the product, no flags, for Windows (VOS_NT_WINDOWS32), a
    // program (VFT_APP), and no date.
    for number in [0xFEEF_04BD, 0x0001_0000, numbers[0], numbers[1], numbers[0], numbers[1], 0x3F, 0, 0x0004_0004, 1, 0, 0, 0] {
        fixed.extend(u32::to_le_bytes(number));
    }
    let file_version = format!("{}.{}.{}.{}", parts[0], parts[1], parts[2], parts[3]);
    let words = [
        ("FileDescription", "Tysha"),
        ("FileVersion", &file_version),
        ("InternalName", "Tysha.exe"),
        ("OriginalFilename", "Tysha.exe"),
        ("ProductName", "Tysha"),
        ("ProductVersion", version),
    ];
    let words: Vec<Vec<u8>> = words.iter().map(|(name, value)| block(name, Value::Text(value), &[])).collect();
    let table = block("040904B0", Value::None, &words);
    let strings = block("StringFileInfo", Value::None, &[table]);
    // American English in Unicode, as the name of the table says.
    let translation = block("Translation", Value::Bytes(&[0x09, 0x04, 0xB0, 0x04]), &[]);
    let translations = block("VarFileInfo", Value::None, &[translation]);
    block("VS_VERSION_INFO", Value::Bytes(&fixed), &[strings, translations])
}

enum Value<'a> {
    None,
    Bytes(&'a [u8]),
    Text(&'a str),
}

/// One block of the version: its length, the length of its value, whether that is text, its name, the value and the blocks
/// inside, each from a multiple of 4 bytes.
fn block(name: &str, value: Value, inside: &[Vec<u8>]) -> Vec<u8> {
    let letters = |text: &str| -> Vec<u8> { text.encode_utf16().chain([0]).flat_map(u16::to_le_bytes).collect() };
    let (value, length, is_text) = match value {
        Value::None => (Vec::new(), 0, 1u16),
        Value::Bytes(bytes) => (bytes.to_vec(), bytes.len(), 0),
        // Counted in letters, with the zero.
        Value::Text(text) => (letters(text), letters(text).len() / 2, 1),
    };
    let mut bytes = vec![0, 0];
    bytes.extend((length as u16).to_le_bytes());
    bytes.extend(is_text.to_le_bytes());
    bytes.extend(letters(name));
    pad(&mut bytes);
    bytes.extend(value);
    for each in inside {
        pad(&mut bytes);
        bytes.extend(each);
    }
    let length = bytes.len() as u16;
    bytes[..2].copy_from_slice(&length.to_le_bytes());
    bytes
}
