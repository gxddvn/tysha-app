//! Everything that may need changing without touching the logic. The only place for such values, like Settings.cs.

/// Why a process counts as Claude's, or that it does not.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum ClaudeMatch {
    No,
    /// Its package is one of Claude's.
    ByPackage,
    /// It lies in the folder of one of Claude's packages, but its package could not be read.
    ByPackageFolder,
    /// It lies in the folder of the old installation, without a package.
    ByFolder,
}

#[derive(Clone, Debug)]
pub struct Settings {
    /// The program, its folder in %LOCALAPPDATA% and its log are called so.
    pub name: &'static str,
    /// Taken while Tysha runs, so that only one runs at a time: two would press the same button twice.
    pub mutex_name: &'static str,
    /// Taken by the watchdog, so that one watchdog runs at a time (DM-APP-006).
    pub watchdog_mutex_name: &'static str,
    /// An event that the installation sets to ask the running Tysha and its watchdog to stop the ordinary way.
    pub stop_event_name: &'static str,
    /// The watchdog starts Tysha again no more often than this, as launchd does on the Mac: one that fails at once does not
    /// run again and again.
    pub restart_interval_seconds: f64,
    /// How long the watchdog waits to hear how the end of the session ended when it has heard nothing itself. If Windows is
    /// still there after this, the session has gone on, and Tysha starts again.
    pub session_wait_seconds: f64,
    /// How long the installation waits for the running Tysha to stop. Usually 0.3 s is enough, but Discord may be slow to
    /// give the headphones back. The same 15 s as on the Mac.
    pub stop_wait_seconds: f64,
    /// The page of the project, for Settings → Apps.
    pub project_page: &'static str,
    /// How long Claude must be silent before the dictation counts as over. At the start of a dictation the microphone may go
    /// away for 75 ms, and the shortest pause between two dictations in a row was 0.68 s (on the Mac, DM-CORE-001).
    pub pause_seconds: f64,
    /// How often to look at Discord while the headphones are off because of Tysha, and to try again while its state is
    /// unknown.
    pub look_interval_seconds: f64,
    /// How often to look whether the trouble is over, between dictations and only while there is trouble.
    pub check_interval_seconds: f64,
    /// How long to wait after a press that Discord did not confirm: a slow Discord may still carry it out.
    pub press_again_seconds: f64,
    /// If Tysha has not been running for longer than this, it no longer knows who has turned the headphones off.
    pub oldest_mark_seconds: f64,
    /// When the log gets larger, it becomes the old one and a new one begins, so there are at most two of this size.
    pub largest_log_bytes: u64,
    /// How long the end of the session waits for the headphones to come back. Windows gives a program 5 s before it lets the
    /// owner close it, and Tysha asks Discord only once then, as on the Mac.
    pub quit_seconds: f64,
    /// The package family names of Claude: the usual installation, the Microsoft Store and the beta (DM-RES-003).
    pub claude_package_families: Vec<&'static str>,
    /// The old installation of Claude, without a package: these folders in %LOCALAPPDATA%.
    pub claude_folders: Vec<&'static str>,
    /// How often to look at the microphone in case Windows sent no event.
    pub poll_interval_seconds: f64,
    /// How long a microphone whose sessions cannot be read keeps a dictation from ending. Longer than a device takes to
    /// come back after Windows wakes or its driver restarts; short enough that a microphone that never answers does not
    /// keep the headphones off for good. See ReadFailures.
    pub unreadable_microphone_seconds: f64,
    pub discord: DiscordSettings,
}

impl Default for Settings {
    fn default() -> Self {
        Self {
            name: "Tysha",
            mutex_name: r"Local\Tysha",
            watchdog_mutex_name: r"Local\Tysha.Watchdog",
            stop_event_name: r"Local\Tysha.Stop",
            restart_interval_seconds: 10.0,
            session_wait_seconds: 30.0,
            stop_wait_seconds: 15.0,
            project_page: "https://github.com/gxddvn/tysha-app",
            pause_seconds: 1.5,
            look_interval_seconds: 1.0,
            check_interval_seconds: 5.0,
            press_again_seconds: 10.0,
            oldest_mark_seconds: 600.0,
            largest_log_bytes: 1_000_000,
            quit_seconds: 4.5,
            claude_package_families: vec![
                "Claude_pzs8sxrjxfjjc",
                "AnthropicPBC.Claude_fnn82j28hfe8t",
                "ClaudeNestBeta_pzs8sxrjxfjjc",
            ],
            claude_folders: vec!["AnthropicClaude"],
            poll_interval_seconds: 1.0,
            unreadable_microphone_seconds: 10.0,
            discord: DiscordSettings::default(),
        }
    }
}

impl Settings {
    /// Whether a process is Claude's. Every process of Claude counts, not only the main one: on Windows the microphone is
    /// taken by a child process, the Audio Service, and Quick Write may take it with another one. The file name decides
    /// nothing, because Claude Code is also called claude.exe.
    ///
    /// `package_family_name` and `image_path` are None when they could not be read.
    pub fn is_claude(
        &self,
        package_family_name: Option<&str>,
        image_path: Option<&str>,
        local_app_data: Option<&str>,
    ) -> ClaudeMatch {
        if let Some(package) = package_family_name
            && !package.is_empty()
            && self.claude_package_families.iter().any(|family| same(family, package))
        {
            return ClaudeMatch::ByPackage;
        }
        let Some(image_path) = image_path.filter(|path| !path.is_empty()) else { return ClaudeMatch::No };
        let folders = folders(image_path);

        // A package lies in a folder named <name>_<version>_<architecture>_<resource ID>_<publisher ID>.
        for family in &self.claude_package_families {
            let Some(split) = family.rfind('_').filter(|at| *at > 0 && *at < family.len() - 1) else { continue };
            let (start, end) = (family[..=split].to_lowercase(), family[split..].to_lowercase());
            if folders.iter().any(|folder| {
                let folder = folder.to_lowercase();
                folder.len() > start.len() + end.len() && folder.starts_with(&start) && folder.ends_with(&end)
            }) {
                return ClaudeMatch::ByPackageFolder;
            }
        }

        if let Some(local_app_data) = local_app_data.filter(|path| !path.is_empty()) {
            let root = self::folders(local_app_data);
            let is_inside = folders.len() > root.len() && root.iter().zip(&folders).all(|(a, b)| same(a, b));
            if is_inside && self.claude_folders.iter().any(|name| same(folders[root.len()], name)) {
                return ClaudeMatch::ByFolder;
            }
        }
        ClaudeMatch::No
    }
}

/// What Tysha knows about Discord. The classes of its page are those seen on the Mac in versions 0.0.421 and 0.0.429;
/// Electron gives the same page on Windows (DM-RES-003). Class names there end with random letters, so only their beginnings
/// are used.
#[derive(Clone, Debug)]
pub struct DiscordSettings {
    /// The program of the usual Discord. Its helper processes have the same name; PTB and Canary have others.
    pub program_names: Vec<&'static str>,
    /// The window of the page in Chromium. It moves under a hidden window of Chromium while Discord is hidden or covered, so
    /// Tysha looks for it among all the windows of Discord, not under its main window (DM-RES-003).
    pub page_window_class: &'static str,
    /// The other windows of Chromium: tried only when Discord has no window of the page at all.
    pub chromium_window_class_prefix: &'static str,
    /// What UI Automation calls an element with role="switch" (AriaRole). Chromium gives it to the two buttons.
    pub switch_role: &'static str,
    /// The bottom-left panel: voice connection, microphone and headphones.
    pub panel_class_prefix: &'static str,
    /// The look of a button that has turned something off.
    pub red_class_prefix: &'static str,
    /// In the panel only while the owner is in a voice channel or is connecting to one.
    pub voice_class_prefix: &'static str,
    /// Parts of the window that Tysha never looks into.
    pub chat_class_prefixes: Vec<&'static str>,
    /// The whole window had about 450 elements on the Mac. A limit in case a window never ends.
    pub maximum_elements: usize,
    /// How long Discord needs to show the real state of a window that is not visible.
    pub refresh_seconds: f64,
    /// How long to wait until Discord shows that it has switched. It took 12–50 ms on the Mac.
    pub confirm_seconds: f64,
    /// How long one question to Discord may take, through UI Automation.
    pub answer_seconds: f64,
    /// How long one look may take in all. A slow Discord answers each question in time but may still have many elements;
    /// then it counts as not answering instead of holding the command.
    pub look_seconds: f64,
    /// How often to look for a new Discord, or for the buttons of one that has not shown them yet.
    pub ready_interval_seconds: f64,
    /// A Discord that does not show its buttons for long, on its login screen for example, is asked less and less often, up
    /// to this.
    pub ready_maximum_interval_seconds: f64,
}

impl Default for DiscordSettings {
    fn default() -> Self {
        Self {
            program_names: vec!["Discord.exe"],
            page_window_class: "Chrome_RenderWidgetHostHWND",
            chromium_window_class_prefix: "Chrome_WidgetWin_",
            switch_role: "switch",
            panel_class_prefix: "panels_",
            red_class_prefix: "redGlow",
            voice_class_prefix: "rtcConnectionStatus",
            chat_class_prefixes: vec!["chat_", "chatContent", "messagesWrapper"],
            maximum_elements: 5000,
            refresh_seconds: 0.05,
            confirm_seconds: 1.0,
            answer_seconds: 1.0,
            look_seconds: 5.0,
            ready_interval_seconds: 2.0,
            ready_maximum_interval_seconds: 30.0,
        }
    }
}

impl DiscordSettings {
    /// Whether a program is the usual Discord, by its file name. The folder decides nothing: Discord may be installed
    /// elsewhere. `image_path` is the full path of the program or only its file name; None when it could not be read.
    pub fn is_discord(&self, image_path: Option<&str>) -> bool {
        let Some(path) = image_path else { return false };
        let name = path.rsplit(['\\', '/']).next().unwrap_or("");
        !name.is_empty() && self.program_names.iter().any(|program| same(program, name))
    }
}

/// As Windows compares names of files and packages: capital and small letters are the same.
fn same(one: &str, other: &str) -> bool {
    one.to_lowercase() == other.to_lowercase()
}

/// The parts of a Windows path, without empty ones: C:\a\\b\ gives C:, a, b.
fn folders(path: &str) -> Vec<&str> {
    path.split(['\\', '/']).filter(|part| !part.is_empty()).collect()
}
