//! The logic of Tysha for Windows, the same as windows/TyshaCore in C# and Sources/TyshaCore on the Mac. It asks nothing of
//! Windows, so its tests run on the Mac too.

pub mod chromium_process;
pub mod dictation_logic;
pub mod discord_panel;
pub mod discord_reading;
pub mod discord_windows;
pub mod drawing;
pub mod headphones_command;
pub mod headphones_switch;
pub mod language;
pub mod launch_command;
pub mod listening_tracker;
pub mod log_file;
pub mod marks;
pub mod menu_colors;
pub mod menu_icon;
pub mod menu_layout;
pub mod menu_placement;
pub mod microphone_listener;
pub mod microphone_use;
pub mod opening;
pub mod pictures;
pub mod places;
pub mod preferences;
pub mod raster;
pub mod read_failures;
pub mod settings;
pub mod setup_layout;
pub mod setup_page;
pub mod status;
pub mod svg;
pub mod texts;
pub mod theme;
pub mod trouble;
pub mod watchdog;

/// The version of the Windows version. The same as TyshaVersion.Value in C#. A copy with a higher one offers to update the
/// installed Tysha, so every release needs its own. Tysha.exe also carries it in the properties of its file (build.rs), where
/// the installation reads the version of the installed one.
#[cfg(not(feature = "newer-for-check"))]
pub const VERSION: &str = env!("CARGO_PKG_VERSION");
/// Only for the check on GitHub: a newer one to update with.
#[cfg(feature = "newer-for-check")]
pub const VERSION: &str = concat!(env!("CARGO_PKG_VERSION"), ".1");
