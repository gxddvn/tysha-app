//! What the program was asked to do when it was started. The same as LaunchCommand.cs: Windows has no launchd to tell a
//! person's double click from the start at login, so here the words tell it.

#[derive(Clone, Debug, PartialEq, Eq)]
pub enum LaunchCommand {
    /// No arguments: a person has opened the file. Shows the windows of the installation, or starts the installed Tysha.
    OpenedByHand,
    /// "--run": the normal background run. The watchdog starts it so.
    Run,
    /// "--watchdog": what Windows starts at login. Runs Tysha and starts it again after a crash (DM-APP-006).
    Watchdog,
    /// "--install" and "--uninstall": what the windows do, without the windows.
    Install,
    Uninstall,
    /// "--remove": the windows of the removal. Settings → Apps → Uninstall runs it.
    Remove,
    PrintVersion,
    /// One look at the devices, the sessions and Claude's processes. Presses nothing.
    MicrophoneState,
    /// Writes every event and every change until stopped, or for some seconds.
    MicrophoneWatch(Option<u32>),
    /// Reads the state once, and writes what Tysha sees of Discord's windows. Presses nothing.
    DiscordState,
    DiscordOff,
    DiscordOn,
    /// Writes every change of the state until stopped, or for some seconds. Presses nothing.
    DiscordWatch(Option<u32>),
    /// Arguments the program does not know, joined by spaces. They must not start the background run by mistake.
    Unknown(String),
}

impl LaunchCommand {
    /// A day: longer than any try, short enough to catch a mistyped number.
    pub const LONGEST_WATCH_SECONDS: u32 = 86400;

    pub const RUN_WORD: &'static str = "--run";
    pub const WATCHDOG_WORD: &'static str = "--watchdog";
    pub const INSTALL_WORD: &'static str = "--install";
    pub const UNINSTALL_WORD: &'static str = "--uninstall";
    pub const REMOVE_WORD: &'static str = "--remove";

    /// `arguments` is the command line without the program name.
    pub fn parse<S: AsRef<str>>(arguments: &[S]) -> Self {
        let words: Vec<&str> = arguments.iter().map(AsRef::as_ref).collect();
        let known = match words.as_slice() {
            [] => Some(Self::OpenedByHand),
            [Self::RUN_WORD] => Some(Self::Run),
            [Self::WATCHDOG_WORD] => Some(Self::Watchdog),
            [Self::INSTALL_WORD] => Some(Self::Install),
            [Self::UNINSTALL_WORD] => Some(Self::Uninstall),
            [Self::REMOVE_WORD] => Some(Self::Remove),
            ["--version"] => Some(Self::PrintVersion),
            ["microphone", "state"] => Some(Self::MicrophoneState),
            ["microphone", "watch"] => Some(Self::MicrophoneWatch(None)),
            ["microphone", "watch", word] => seconds(word).map(|seconds| Self::MicrophoneWatch(Some(seconds))),
            ["discord", "state"] => Some(Self::DiscordState),
            ["discord", "off"] => Some(Self::DiscordOff),
            ["discord", "on"] => Some(Self::DiscordOn),
            ["discord", "watch"] => Some(Self::DiscordWatch(None)),
            ["discord", "watch", word] => seconds(word).map(|seconds| Self::DiscordWatch(Some(seconds))),
            _ => None,
        };
        known.unwrap_or_else(|| Self::Unknown(words.join(" ")))
    }
}

/// Only plain digits: "5s", "+5" or "1e3" are a typo rather than a number.
fn seconds(word: &str) -> Option<u32> {
    if word.is_empty() || word.len() > 5 || !word.bytes().all(|byte| byte.is_ascii_digit()) {
        return None;
    }
    word.parse().ok().filter(|seconds| (1..=LaunchCommand::LONGEST_WATCH_SECONDS).contains(seconds))
}
