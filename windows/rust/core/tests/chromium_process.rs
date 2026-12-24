//! Twins of windows/TyshaCore.Tests/ChromiumProcessTests.cs.

use tysha_core::chromium_process::kind;

/// Chromium puts the program in quotes.
const PROGRAM: &str = r#""C:\Program Files\WindowsApps\Claude_1.0.0.0_x64__pzs8sxrjxfjjc\app\claude.exe""#;

#[test]
fn tells_the_kind_from_the_command_line() {
    let cases = [
        (PROGRAM.to_string(), "main"),
        (format!(r#"{PROGRAM} --type=renderer --user-data-dir="C:\Users\vlad\AppData\Roaming\Claude""#), "renderer"),
        (
            format!(
                "{PROGRAM} --type=utility --utility-sub-type=audio.mojom.AudioService --lang=en-US --service-sandbox-type=audio"
            ),
            "utility audio.mojom.AudioService",
        ),
        (format!("{PROGRAM} --type=gpu-process --field-trial-handle=1234"), "gpu-process"),
        (
            format!(r#"{PROGRAM} "--type=crashpad-handler" "--database=C:\Users\vlad\AppData\Roaming\Claude\Crashpad""#),
            "crashpad-handler",
        ),
        // A path that only contains the words is not a flag.
        (r#""C:\x--type=renderer\claude.exe""#.to_string(), "main"),
    ];
    for (command_line, expected) in cases {
        assert_eq!(Some(expected.to_string()), kind(Some(&command_line)), "{command_line}");
    }
}

#[test]
fn an_unknown_command_line_has_no_kind() {
    assert_eq!(None, kind(None));
}
