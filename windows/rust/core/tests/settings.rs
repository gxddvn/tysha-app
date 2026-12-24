//! Twins of windows/TyshaCore.Tests/SettingsTests.cs.

use tysha_core::settings::{ClaudeMatch, Settings};

const LOCAL_APP_DATA: &str = r"C:\Users\vlad\AppData\Local";
const INSTALLED: &str = r"C:\Program Files\WindowsApps\Claude_1.0.3218.0_x64__pzs8sxrjxfjjc\app\claude.exe";

#[test]
fn every_claude_process_counts() {
    let cases: &[(Option<&str>, Option<&str>, ClaudeMatch)] = &[
        // The main process and its Audio Service child: the same program in the same package.
        (Some("Claude_pzs8sxrjxfjjc"), Some(INSTALLED), ClaudeMatch::ByPackage),
        // Windows writes the package as it likes.
        (Some("claude_PZS8SXRJXFJJC"), None, ClaudeMatch::ByPackage),
        (
            Some("AnthropicPBC.Claude_fnn82j28hfe8t"),
            Some(r"C:\Program Files\WindowsApps\AnthropicPBC.Claude_1.0.0.0_x64__fnn82j28hfe8t\app\claude.exe"),
            ClaudeMatch::ByPackage,
        ),
        (Some("ClaudeNestBeta_pzs8sxrjxfjjc"), None, ClaudeMatch::ByPackage),
        // The package could not be read, or a child lost it.
        (None, Some(INSTALLED), ClaudeMatch::ByPackageFolder),
        (None, Some(r"D:\WindowsApps\Claude_1.0.3218.0_arm64__pzs8sxrjxfjjc\app\claude.exe"), ClaudeMatch::ByPackageFolder),
        (
            Some(""),
            Some(r"c:\program files\windowsapps\claude_1.0.3218.0_x64__PZS8SXRJXFJJC\app\resources\helper.exe"),
            ClaudeMatch::ByPackageFolder,
        ),
        // The old installation without a package.
        (None, Some(r"C:\Users\vlad\AppData\Local\AnthropicClaude\app-0.14.10\claude.exe"), ClaudeMatch::ByFolder),
        (None, Some(r"c:\users\VLAD\appdata\local\anthropicclaude\claude.exe"), ClaudeMatch::ByFolder),
    ];
    for (package, path, expected) in cases {
        assert_eq!(*expected, Settings::default().is_claude(*package, *path, Some(LOCAL_APP_DATA)), "{package:?} {path:?}");
    }
}

#[test]
fn other_apps_do_not_count() {
    let cases: &[(Option<&str>, Option<&str>)] = &[
        (None, Some(r"C:\Users\vlad\AppData\Local\Discord\app-1.0.9200\Discord.exe")),
        // Claude Code has the same file name and no package.
        (None, Some(r"C:\Users\vlad\.local\bin\claude.exe")),
        (None, Some(r"C:\Users\vlad\AppData\Roaming\npm\node_modules\@anthropic-ai\claude-code\bin\claude.exe")),
        // Another publisher with the same package name.
        (Some("Claude_8wekyb3d8bbwe"), Some(r"C:\Program Files\WindowsApps\Claude_1.0.0.0_x64__8wekyb3d8bbwe\claude.exe")),
        (Some("AnthropicPBC.Other_fnn82j28hfe8t"), None),
        // The data folder of the package, not its program: Claude Code may lie there.
        (
            None,
            Some(r"C:\Users\vlad\AppData\Local\Packages\Claude_pzs8sxrjxfjjc\LocalCache\Roaming\Claude\claude-code\claude.exe"),
        ),
        // A folder that only looks like the old installation, or lies elsewhere.
        (None, Some(r"C:\Users\vlad\AppData\Local\AnthropicClaudeOld\claude.exe")),
        (None, Some(r"C:\Users\other\AppData\Local\AnthropicClaude\claude.exe")),
        (None, Some(r"C:\Program Files\Google\Chrome\Application\chrome.exe")),
        // Nothing could be read.
        (None, None),
        (Some(""), Some("")),
    ];
    for (package, path) in cases {
        assert_eq!(ClaudeMatch::No, Settings::default().is_claude(*package, *path, Some(LOCAL_APP_DATA)), "{package:?} {path:?}");
    }
}

#[test]
fn without_the_folder_of_the_user_only_the_package_tells() {
    let settings = Settings::default();
    assert_eq!(ClaudeMatch::No, settings.is_claude(None, Some(r"C:\Users\vlad\AppData\Local\AnthropicClaude\claude.exe"), None));
    assert_eq!(ClaudeMatch::ByPackageFolder, settings.is_claude(None, Some(INSTALLED), None));
}
