//! The logic of Tysha for Windows, the same as windows/TyshaCore in C# and Sources/TyshaCore on the Mac. It asks nothing of
//! Windows, so its tests run on the Mac too.

pub mod chromium_process;
pub mod discord_panel;
pub mod discord_reading;
pub mod discord_windows;
pub mod headphones_command;
pub mod headphones_switch;
pub mod language;
pub mod launch_command;
pub mod listening_tracker;
pub mod log_file;
pub mod menu_colors;
pub mod menu_icon;
pub mod menu_layout;
pub mod menu_paint;
pub mod menu_placement;
pub mod microphone_listener;
pub mod microphone_use;
pub mod pictures;
pub mod preferences;
pub mod raster;
pub mod read_failures;
pub mod settings;
pub mod status;
pub mod svg;
pub mod texts;
pub mod theme;
pub mod trouble;

/// The version of the Windows version. The same as TyshaVersion.Value in C#.
pub const VERSION: &str = env!("CARGO_PKG_VERSION");
