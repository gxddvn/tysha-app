# Tysha: notes for Claude sessions

A small background program for macOS in Swift, and its version for Windows in C#, which is being built in `windows/` (phase F3, branch `dev-windows`). When the owner starts dictating to Claude, it turns off the headphones in Discord, and when the dictation ends it puts everything back. What it is: [README.md](README.md). How to build it and work on it: [docs/development.md](docs/development.md).

Two rules decide every argument about behaviour:

- **Tysha restores only what it turned off itself** (ADR-002). If the state of Discord is unknown, it presses nothing, writes the reason to its log and tries later (ADR-005).
- **Discord stays in the background.** Never raise, show or focus its window: the owner must see no change on the screen.

## Language

- Talk to the owner in Ukrainian, in plain words and briefly.
- Code, comments, identifiers, file names, commit messages, this file and `docs/development.md` are in English.
- The README says everything twice: in English, then in Ukrainian. Change both halves together.
- Specs in `docs/specs/` are in Ukrainian with English section headings.

## The vault: plan, design and decisions live there

The source of truth is the owner's Obsidian vault, project codename `dictation-mute`: `/Users/gxddvn/GithubPersonal/obsidian-vault/20-projects/personal/dictation-mute/`.

- `plan/_plan.md` — order of tasks; `plan/DM-<AREA>-NNN.md` — task notes; `plan/f*/board.md` — status. The board can lag behind the work: check `git log dev`, `git log dev-windows` and `docs/specs/`.
- `design.md` — behaviour table and architecture.
- `decisions/adr-NNN-*.md` — trigger ADR-001, headphones rather than microphone ADR-002, Swift without dependencies ADR-003, the Discord button ADR-005, the Windows version in C# on .NET Framework 4.8 ADR-006, replaced by ADR-007: Rust with only the packages of Microsoft. The C# one stays the version in use until the Rust one has passed the check on the owner's laptop.

From this repo the vault is read-only, unless the owner allows a specific edit. Do not settle in code anything that contradicts an ADR: stop and ask.

## Commands

| | |
|---|---|
| Build | `swift build` |
| Test | `swift test` |
| Test one suite | `swift test --filter LaunchCommandTests` |
| Check that it starts | `swift run Tysha --version` |
| Install or update, and start | `scripts/tysha.sh install`. From then on Tysha **presses the button in Discord at every dictation** |
| See whether it runs, its version, permission and log | `scripts/tysha.sh status` |
| Sum up the log: dictations, delays, problems, restarts | `scripts/log-summary.py --since "2026-12-20 12:30" --all`, only reads |
| Remove | `scripts/tysha.sh uninstall`, the certificate and the permission stay |
| Build `build/Tysha.app` without installing it | `scripts/make-app.sh` |
| Make `build/Tysha.dmg`, the file for GitHub Releases | `scripts/make-release.sh`, only from a commit. The steps are in `docs/development.md` |
| Make `build/Tysha-Setup.exe`, the file for the Windows release | `scripts/make-windows-release.sh`, only from a commit. It is `Tysha.exe` under the name of an installer |
| Draw the icon of `Tysha.exe` again, after a change in `Resources/icon.svg` | `scripts/windows-icon.sh`, then commit `windows/Tysha/Tysha.ico` |
| Draw the pictures of the README again, after a change in the menu or its words | `scripts/readme-images.sh`, shows nothing on the screen |
| Create the certificate that signs it, once per Mac | `scripts/certificate.sh create`, only with the owner's consent |
| One action with Discord by hand | `open -n -g -W --stdout out.log --stderr out.log build/Tysha.app --args discord state`, the other words are in `LaunchCommand.swift` |
| Windows: build `Tysha.exe` and run the tests of its logic | `cd windows && dotnet test`. This Mac builds it but cannot start it |
| Windows: what Tysha sees of the microphone, on a real Windows | `.\Tysha.exe microphone state \| Out-Host` in PowerShell, or `microphone watch` until Ctrl+C. `Tysha.exe` has no console since DM-APP-006, so it prints only where its output is redirected. Only looks; GitHub runs it too |
| Windows: what Tysha sees of Discord, on a real Windows | `.\Tysha.exe discord state \| Out-Host`, or `discord watch` until Ctrl+C. Only looks. `discord off` and `discord on` press, like on the Mac; GitHub runs all four with a fake Discord |
| Windows: install, update, remove, on a real Windows | Open `Tysha.exe` without arguments: the windows of the installation, as an opened `Tysha.app` on the Mac. `Tysha.exe --install` and `--uninstall` do the same without windows and end with a code. It goes to `%LOCALAPPDATA%\Programs\Tysha`, the key Run starts `--watchdog` at login, Settings → Apps → Uninstall runs `--remove`. From then on it **presses in Discord at every dictation**. GitHub runs all of it with a fake Discord |
| Windows: the normal run, on a real Windows | `Tysha.exe --run` works in the background and **presses in Discord at every dictation**, until `taskkill /PID <id>` or the end of the session. The watchdog, `Tysha.exe --watchdog`, starts it and starts it again after a crash. Its log and marks are in `%LOCALAPPDATA%\Tysha`. GitHub runs it with a fake Discord |
| Windows in Rust (branch `dev-windows-rust`, DM-TECH-004): test the logic | `export PATH="$HOME/.cargo/bin:$PATH"; cd windows/rust && cargo test -p tysha-core`. Its layouts can be looked at: `TYSHA_PICTURES=<folder>` in front of `cargo test --test menu_layout --test setup_layout` saves them, with bars for the words |
| Windows in Rust: check the types of the program | `cargo clippy --workspace --all-targets --target x86_64-pc-windows-msvc` from `windows/rust`. This Mac cannot link it: a finished `Tysha.exe` comes only from GitHub |
| Compare the tests of the Mac and Windows | `scripts/compare-tests.py`, only reads. `--check` ends with 1 if anything is not explained |

The owner uses the installed Tysha every day, and `launchd` keeps it running. Ask the owner before you stop or remove it, and leave it installed and running. A change in the code does nothing for the owner until `scripts/tysha.sh install`, which needs no new permission. Only one Tysha runs at a time: while the installed one does, one started by hand stops at once.

macOS gives the Accessibility permission to the program that starts Tysha, so start it with `launchd` or `open`, not from the shell. A copy of Tysha opened like an app, also `build/Tysha.app`, does the work itself only if `launchd` cannot: it starts the installed one, or asks whether to install, update or remove it, see `OpenedByHand.swift`. With a version higher than the installed one it offers to update: do not say yes for the owner. The permission is tied to the bundle ID and to the certificate `Tysha Local Signing` in the owner's login keychain, so it survives every rebuild. Never delete or recreate the certificate and never sign with `--sign -`: either one loses the permission, and only the owner can give it again.

The owner has chosen Always Allow for the key, so a build shows no window. If one appears again, stop building and find out why instead of making the owner type the password each time. Do not ask the owner to switch the permission for a test: replace the new process with a script instead, as in `docs/proofs/DM-APP-001.log`.

This Mac has Command Line Tools and, since 2026-12-23, also Xcode, whose newer Swift is what plain `swift` starts. It builds into `.build/out` and not where the scripts look, so the scripts choose Command Line Tools with `DEVELOPER_DIR`; keep that. Tests use Swift Testing (`import Testing`), not XCTest, which Command Line Tools do not have.

For Windows this Mac has the .NET SDK 10.0.403 in `~/.dotnet`, installed by another project of the owner: use it, but install and change nothing in it, neither workloads nor tools nor the global NuGet settings. Run `dotnet` from `windows/`, where `global.json` pins SDK 10. The packages in the `.csproj` files are the versions that were already in the NuGet cache of this Mac; before a new package or version, ask the owner, with its name and size. A real Windows is only on GitHub, after a push to `dev-windows`, and every push needs the owner's consent. The owner's laptop with Windows is for the last task, DM-QA-002: ask for no checks on it before.

## Structure

- `Sources/Tysha/` — the program: startup and everything that touches macOS and Discord (Core Audio, Accessibility, AppKit). `DictationDriver.swift` connects the microphone, the logic, Discord, the marks on the disk and the icon.
- `Sources/Tysha/MenuBarIcon.swift` — the icon. Its menu is a window of our own: `MenuPanel.swift` opens and closes it, `MenuView.swift` draws it, `MenuLook.swift` has the colours. The window never becomes key and Tysha never becomes active: if Claude lost the keyboard, a dictation could break off. Do not put a menu or an alert of macOS into it: while one is open, the main queue may wait, and a dictation would turn nothing off.
- Which state, which icon and which words the owner sees is decided in `TyshaCore`: `Status.swift`, `Trouble.swift` says what counts as an error, `Texts.swift` has every text in both languages and is the only place for them. The log stays in English.
- `Resources/` — the icon, the five cats and `icon-*.svg`, the same cat as a silhouette for the menu bar, drawn by us as SVG. `make-app.sh` makes the sizes of the icon with `make-icon.swift`. Colours and sizes are written down in `docs/specs/DM-APP-004.md`, because Windows copies them: change them there too.
- `Sources/TyshaCore/` — the logic, the main part is `DictationLogic.swift`. It never imports Core Audio, Accessibility or AppKit, so its tests need neither Claude nor Discord. Values that may need changing, such as the bundle ID prefix of Claude or the class names of Discord, live only in `Settings.swift`.
- `Tests/TyshaCoreTests/` — tests of the logic. `Simulation.swift` plays Claude, Discord, the disk and the owner with a clock of its own: add a case there before you try it live.
- `~/Library/Application Support/Tysha/headphones-off`, outside the repo — the mark "Tysha turned the headphones off". It exists only between that and putting them back. If a check leaves it behind, start Tysha once more within ten minutes: it puts the headphones back and removes it. Do not just delete it, or the owner stays deafened.
- `~/Library/Application Support/Tysha/paused` — the mark "the owner has paused Tysha", it lasts through restarts. It is the owner's choice: do not remove it.
- `Sources/Tysha/Installation.swift` — puts Tysha in its place and takes it away, for the windows and for `scripts/tysha.sh` alike (`--install`, `--uninstall`). Change it only there, so that the two do not drift apart. It looks for the installed Tysha by `name` and `bundleID` in `Settings.swift`.
- `Sources/Tysha/OpenedByHand.swift` — the windows of an opened copy. They are alerts of macOS, and that is fine only because this process never turns off the headphones. The running Tysha opens such a copy when somebody opens it once more.
- `docs/images/` — the pictures of the README. Drawn by `scripts/readme-images.swift` with the real `MenuView.swift`, so do not edit them by hand.
- `docs/release/` — the texts of the releases, in Ukrainian and English. `Resources/disk-image/` — what lies next to Tysha in the disk image.
- `scripts/tysha.sh` — install, uninstall, status. `launchd` starts Tysha again only after a failure, so an ordinary stop and a second copy must end with the status 0.
- `~/Applications/Tysha.app`, `~/Library/LaunchAgents/dev.tysha.app.plist`, `~/Library/Logs/Tysha.log`, `~/Library/Preferences/dev.tysha.app.plist` with the language, the theme and the place of the icon — the installed Tysha, outside the repo. The program itself keeps the log small, see `LogLimit.swift`.
- `scripts/log-summary.py` — sums up that log. It knows the lines by their words: if you change a line, change it there too.
- `scripts/make-app.sh` — packs the program into an app and signs it. `universal` adds Intel, for a release.
- `scripts/certificate.sh` — creates and finds the local certificate for that.
- `build/` — not in git. Holds `Tysha.dmg` after a release and `Tysha.app`, which has the owner's Accessibility permission. Rebuilding it with `make-app.sh` is safe, changing its bundle ID or certificate is not. `Tysha Spike.app` from phase F0 may still be there with a permission of its own; nothing needs it any more, but ask before deleting it.
- `docs/specs/`, `docs/proofs/` — task specs and raw data from checks.
- `windows/` — the Windows version (ADR-006). `TyshaCore/` is the logic as `netstandard2.0`: no Windows API, and `LogicBoundaryTests` fails if it references anything but `netstandard` or declares a function of Windows. `Tysha/` is the program on .NET Framework 4.8; it compiles the files of `TyshaCore` itself, so that the friend gets one file. The microphone: `AudioSessions.cs` sees it through the audio sessions of Windows, behind `IMicrophoneSource`, so another way would replace one class; `MicrophoneThread.cs` looks at launch, after each event and once a second; COM and P/Invoke are declared by hand in `CoreAudio.cs`, `UIAutomation.cs` and `NativeMethods.cs`. Discord: `UiaDiscord.cs` reaches it through UI Automation behind `IDiscordWay`, `DiscordHeadphones.cs` runs one command at a time on a thread of its own, and pressing and confirming are in `TyshaCore/HeadphonesSwitch.cs`; `ProgramBoundaryTests` fails if `Tysha.exe` declares a function that could raise a window or press a key. `FakeDiscord/` is the check with a fake Discord on GitHub, never part of `Tysha.exe`. `Launch.cs` says what each word starts, `Program.cs` only calls it. The normal run, `--run`: `Background.cs` starts it, `DictationDriver.cs` joins the microphone, `TyshaCore/DictationLogic.cs` and Discord as on the Mac, on a thread of its own, and `StopRequests.cs` is a hidden window that hears `taskkill` and the end of the session, and the stop event of `Running.cs`. It ends with the codes of `TyshaCore/Watchdog.cs`: 0 a stop, 1 its folder, 2 the end of the session. The installation (DM-APP-006): `Tysha.exe` installs itself, no installer of others. `Installation.cs` puts it in its place, `OpenedByHand.cs` is what a person gets who opened a copy, the only place that may show its window: `Setup/SetupWindow.cs`, the only window of WPF in `Tysha.exe`, which asks and works page after page, `Setup/SetupView.cs` draws a page and `TyshaCore/SetupPage.cs` says what is on it (`ProgramBoundaryTests` checks who uses them). The language chosen there goes to `preferences.ini`, and the menu reads it when it opens, `Shortcut.cs` the Start menu, `Tysha.ico` the icon that all of them and Settings → Apps take from `Tysha.exe`, `TyshaCore/Opening.cs` and `TyshaCore/Places.cs` the twins of the Mac. `Watchdog.cs` is the second process, `--watchdog`, which the key Run starts at login: it runs `--run` and decides by `TyshaCore/Watchdog.cs` whether to start it again, also after a cancelled end of the session. `FakeMicrophone/` is Tysha with a microphone that is a file, only for the checks on GitHub: it knows the words of `Tysha.exe` and takes its folder from the variable `TYSHA_CHECK_CONTROL`, and its configuration `CheckNewer` is a newer version to update with. `Tysha.exe` itself has no way to be given a fake microphone or that version, and `ProgramBoundaryTests` checks that. `FakeDiscord/Installing.cs` installs, updates and removes Tysha on GitHub as the friend would, pressing the buttons of the windows through UI Automation. The icon next to the clock and its menu are `Tysha/Menu/` (DM-APP-005): `TrayIcon.cs` is `Shell_NotifyIcon` with a hidden window, `MenuPanel.cs` a popup of WPF that Windows never activates, `MenuView.cs` the twin of `MenuView.swift`, all on a thread of their own (`MenuThread.cs`). Its buttons cannot take the focus, and `ProgramBoundaryTests` fails if `Tysha.exe` uses a message box or the keyboard focus of WPF, a window anywhere but in `SetupWindow.cs`, or Windows Forms at all. The words are in `TyshaCore/Texts.cs`, and `TextsTests.TheWordsAreTheSameAsOnTheMac` fails when they drift from `Texts.swift`; the colours in `TyshaCore/MenuColors.cs`, checked against `MenuLook.swift`. The cats are `Resources/cat-*.svg`, embedded in `Tysha.exe` as they are, never copied; the other pictures are `Tysha/Images/*.svg`, read by the small reader in `TyshaCore/Svg.cs`. The language and theme the owner chose are in `%LOCALAPPDATA%\Tysha\preferences.ini`. `MenuCheck/` draws the menu next to `docs/images` and every page of the window of the installation, and clicks the menu next to a stand-in for Claude on GitHub, never part of `Tysha.exe`. `TyshaCore.Tests/` — xUnit tests of the logic on .NET 10, `Simulation.cs` is the twin of `Simulation.swift`; `dotnet test` builds `Tysha.exe` too.
- `windows/rust/` — the try of the Windows version in Rust (DM-TECH-004), next to the C# one it is compared with; what the owner decided about it is in `docs/specs/DM-TECH-004.md`. `core/` is the logic, without Windows, with a twin of every C# test; it also lays out and paints the menu (`menu_layout.rs`) and the window of the installation (`setup_layout.rs`) with a rasterizer of its own, so both are tested on the Mac. `tysha/` is the program, its files named like their C# twins: `ui/` is what the menu and that window share, the provider for UI Automation included; `menu/` never becomes active; `setup/window.rs` is the only window that may, and only `opened_by_hand.rs` gets to it. `core/tests/program_boundary.rs` checks this and the forbidden functions, `core/tests/packages.rs` that only the packages of Microsoft (`windows`, `windows-*`) are used: another package or version needs the owner's consent. `fake-microphone/` is the twin of `FakeMicrophone/`, only for the checks. A window procedure only leaves a note in the mailbox of its thread and never works inside a call from Windows. A panic ends the process, and the watchdog starts it again.
- `windows/Measure/` and `.github/workflows/windows-rust.yml` — builds both versions, puts the Rust one through the checks of the C# one and measures both; only for pushes to `dev-windows-rust`. `windows/rust/report.ps1` puts the results into notices, which anyone can read without signing in.
- `windows/tests-on-one-system.md` and `scripts/compare-tests.py` — a test of the Mac and its twin on Windows have the same suite and name, only with a capital first letter in C#. What exists on one system only, or under another name, that table explains. A change of behaviour on one system needs the same change and test on the other.
- `.github/workflows/windows.yml` — build and tests on `windows-latest`, only for pushes to `dev-windows` that change `windows/` or the workflow: a change of the Mac version needs no Windows. The repository is public, so the runs cost nothing, but each push still needs the owner's consent. For the fake Discord of DM-CORE-006 it downloads Electron 44.13.2 on the runner, by its pinned SHA-256: the owner allowed exactly that, another version or download needs consent again. The pictures of the menu and the screens of its check are the artifact `menu-pictures` of each run.

No third-party code in the program: on the Mac only what macOS and Swift have (ADR-003), on Windows only what Windows and .NET Framework 4.8 have (ADR-006), in the Rust version the packages of Microsoft and the standard library of Rust (ADR-007). The build and tests of the Windows version use packages of Microsoft and xUnit, which never get into `Tysha.exe`.

## How a task goes

1. Read the task note in the vault and the ADRs it links.
2. Write the spec `docs/specs/<task ID>.md`: goal, approach, out of scope, done when.
3. Implement. New logic comes with tests.
4. Prove it: fill in the spec's Result section with real output and an honest list of what was not tested. Raw data goes to `docs/proofs/<task ID>.*`.
5. Make one commit in the branch of the task, see Git. The owner starts the next task in a new session.

Ask the owner before any check that presses buttons in Discord or needs a dictation: they have to be in an empty voice channel. The normal run presses at every dictation, also at one that is not meant for the check.

## Git

- `main` is the main branch: what is released. It changes only through a pull request that the owner merges.
- `dev` is for the Mac, `dev-windows` for Windows, phase F3 of the plan. Both start from `main`. Check which one is checked out before you change anything: there is one working folder for both.
- A fix of the Mac version goes to `dev` even if you find it while working on Windows. `dev-windows` gets it through `main`.
- Never push unless the owner asks.
- Commit message: `<type>(<task ID>): <past-tense description>`, one line in English, no body, **no `Co-Authored-By`** and no Claude signature. Types: `fix`, `feat`, `ref`, `chore`, `docs`, `test`. Example: `chore(DM-TECH-001): added the Swift package, tests and CLAUDE.md`.
