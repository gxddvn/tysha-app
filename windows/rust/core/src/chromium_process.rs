//! Which of Chromium's processes this is, from its command line: only for the diagnosis. The same as ChromiumProcess.cs. On
//! Windows the microphone of Claude is expected in the Audio Service, a utility process (DM-RES-003); the first try on a real
//! Windows checks it.

/// "main" for the process without a type, such as "renderer" or "utility audio.mojom.AudioService" for the others, None when
/// the command line is unknown.
pub fn kind(command_line: Option<&str>) -> Option<String> {
    let command_line = command_line?;
    let Some(kind) = value(command_line, "--type=") else { return Some("main".to_string()) };
    Some(match value(command_line, "--utility-sub-type=") {
        Some(sub_type) => format!("{kind} {sub_type}"),
        None => kind.to_string(),
    })
}

/// The value of the first such flag: the flag at the start of a word, which may begin with a quote. The words inside a path
/// are not a flag. The same as the regular expressions in C#.
fn value<'a>(command_line: &'a str, flag: &str) -> Option<&'a str> {
    let starts_a_word = |before: &str| before.is_empty() || before.ends_with(char::is_whitespace);
    command_line.match_indices(flag).find_map(|(at, _)| {
        let before = command_line.get(..at)?;
        if !starts_a_word(before) && !before.strip_suffix('"').is_some_and(starts_a_word) {
            return None;
        }
        let rest = command_line.get(at + flag.len()..)?;
        rest.split(|letter: char| letter.is_whitespace() || letter == '"').next().filter(|value| !value.is_empty())
    })
}
