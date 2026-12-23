# Build Tysha and work on it

What Tysha is and how to just use it: [README](../README.md).

- [Build and install](#build-and-install)
- [The log and the mark on the disk](#the-log-and-the-mark-on-the-disk)
- [The permission and the certificate](#the-permission-and-the-certificate)
- [Work on it](#work-on-it)
- [How it works](#how-it-works)
- [The Windows version](#the-windows-version)
- [Layout](#layout)

## Build and install

You need macOS 15 or later and Swift 6.1 or later. Apple's Command Line Tools are enough, Xcode is not needed: `xcode-select --install`.

Create the certificate that signs Tysha, once per Mac. Why it is needed is [below](#the-permission-and-the-certificate).

```bash
scripts/certificate.sh create
```

Build Tysha, install it and start it:

```bash
scripts/tysha.sh install
```

The first time macOS asks for the Accessibility permission. It may also say that Tysha can run in the background: that is the start at login.

From then on Tysha runs all the time and turns off your headphones in Discord **at every dictation to Claude**. It starts when you log in, and if it crashes, macOS starts it again in seconds. Its icon is in the menu bar, the [README](../README.md) tells what it means.

### Update

To install a new version, run the same command again. It puts the new version in place of the old one and starts it. If that happens in the middle of a dictation, the headphones are on for a moment and then off again until you finish.

### Look at it

See whether it is installed and running, which version it is, whether it has the permission, and the end of its log:

```bash
scripts/tysha.sh status
```

### Remove it

```bash
scripts/tysha.sh uninstall
```

It stops Tysha, which puts the headphones back first, and removes everything that the install has brought:

| | |
|---|---|
| `~/Applications/Tysha.app` | the program |
| `~/Library/LaunchAgents/dev.tysha.app.plist` | tells macOS to start it at login and after a crash |
| `~/Library/Logs/Tysha.log`, `Tysha.old.log` | its log |
| `~/Library/Application Support/Tysha` | where it remembers that it has turned the headphones off and that you have paused it |
| `~/Library/Preferences/dev.tysha.app.plist` | the language and the theme of its menu, and the place of its icon in the menu bar, saved by macOS |

The permission and the certificate stay, because only you can give them again. To remove them too:

```bash
tccutil reset Accessibility dev.tysha.app
```

```bash
security delete-identity -c "Tysha Local Signing"
```

### Stop and start it

To stop Tysha only until the next login, choose Quit in its menu, or:

```bash
pkill -x Tysha
```

To start it again, open Tysha like any other app: it is in the Applications folder of your home folder, and Spotlight finds it. When it is running already, it says so and offers to remove itself. Or:

```bash
open ~/Applications/Tysha.app
```

Either way it runs as it does after a login, with its log and with a new start after a crash: the Tysha you open only tells macOS to start the installed one, and ends.

What a copy of Tysha does when you open it depends on what is installed. Without an installed one it offers to install itself, over an older version it offers to update, and otherwise it starts the installed one. `scripts/tysha.sh` does the same without asking, through the same code.

## The log and the mark on the disk

While the headphones are off because of Tysha, there is a file that says so: `~/Library/Application Support/Tysha/headphones-off`. That is how the next run knows. If Tysha was not running for more than ten minutes, it does not trust the file: you may have turned the headphones off yourself since then.

Tysha writes what it does and why to `~/Library/Logs/Tysha.log`:

```
2026-12-19 19:46:08.221 Claude started listening (event)
2026-12-19 19:46:08.345 turn off: done, Discord switched in 44 ms
2026-12-19 19:46:31.017 Claude stopped listening (event)
2026-12-19 19:46:32.642 turn on: done, Discord switched in 45 ms
```

In brackets is how it found out about the microphone: from a macOS event, from the check it makes once a second in case an event is lost, or at launch. There is never any text of your dictations: Tysha does not have it. When the log gets larger than 1 MB, it becomes `Tysha.old.log` and a new one begins, so it never takes more than 2 MB.

## The permission and the certificate

Pressing a button in another app needs the macOS Accessibility permission, and it belongs to an app. macOS recognises the app by its signature, so every build is signed with the same certificate, and the permission is given only once.

`scripts/certificate.sh create` puts a self-signed certificate for signing code, `Tysha Local Signing`, and its private key into your login keychain. The system does not trust it, and Tysha does not need that. The first build asks for the password of your Mac to use the key. Choose Always Allow: after Allow every build asks again. From then on any program you run can sign with it too, which is the price of building without a question each time.

Without the permission macOS shows a dialog that leads to System Settings → Privacy & Security → Accessibility. Turn on Tysha there. Tysha waits, presses nothing and notices by itself when the permission is given, taken away or given back. It writes that to its log within five seconds. If you have removed Tysha from the list, install it again to see the dialog.

If the signature has changed, switching the old permission off and on does nothing. `scripts/tysha.sh status` then prints the command that forgets it.

## Work on it

```bash
swift build
```

```bash
swift test
```

`scripts/make-app.sh` builds and signs `build/Tysha.app` without installing it. Only one Tysha runs at a time, and a second one stops at once, so the simplest way to try a change is to install it.

### Draw the pictures of the README

```bash
scripts/readme-images.sh
```

It draws them into `docs/images` in both languages, for a light and for a dark page. The menu and the windows in them are the real ones, so run it again when they change. It shows nothing on the screen and leaves the installed Tysha alone.

### Make a release

1. Raise the version in `Sources/TyshaCore/Version.swift`: a copy with the same version does not offer to update. Write `docs/release/<version>.md`, the text for the release page. Commit.
2. `scripts/make-release.sh` makes `build/Tysha.dmg` for Apple silicon and Intel, looks into it and prints the commit it was built from. Do it on the Mac with the certificate of the earlier releases: with another one everybody has to give the permission again.
3. Push that commit. On GitHub make a release with the tag `v<version>` on exactly this commit, with that text and that file. Keep the name `Tysha.dmg`. Leave **Set as the latest release** ticked: `releases/latest` and the Mac button of the README lead to it.

### Make a release for Windows

The Windows version has releases of its own, with the tag `windows-v<version>`, so that the release for Mac stays the latest one.

1. Raise the version in `windows/TyshaCore/Version.cs`: a copy with the same version does not offer to update. Write `docs/release/windows-<version>.md`, the text for the release page, and change the version in the link of the Windows button in both halves of the README. Commit, and bring it to `main` through a pull request.
2. From that commit, `scripts/make-windows-release.sh` runs the tests, makes `build/Tysha-Setup.exe` and prints the commit and the SHA-256. It is `Tysha.exe` under the name of an installer: opened, it puts itself in its place as `Tysha.exe`. The build is deterministic: the same commit gives the same file, with the same SHA-256, on any system.
3. On GitHub make a release with the tag `windows-v<version>` on exactly this commit, with that text and that file. Keep the name `Tysha-Setup.exe`, which the Windows button of the README downloads. Untick **Set as the latest release**, or `releases/latest` leads to Windows and the Mac button finds no `Tysha.dmg`.

### Try the Discord part

Ask Tysha, and read the answer in `out.log`: are the headphones on, is the microphone on, are you in a voice channel.

```bash
open -n -g -W --stdout out.log --stderr out.log build/Tysha.app --args discord state
```

Instead of `state` you can say:

| | |
|---|---|
| `off`, `on` | turn the headphones off, put them back |
| `watch` | write every change until you stop it, press nothing |

When Tysha cannot tell the state, for example because the screen is locked, it presses nothing and says why. Discord shows its buttons only after its window has been visible at least once, and hides them while its settings are open.

## How it works

1. Core Audio tells Tysha that the Claude app has started or stopped using the microphone. Tysha never reads the sound itself.
2. The logic decides what to turn off and what to restore. It restores only what Tysha turned off itself.
3. Tysha presses the headphones button in Discord through the macOS Accessibility permission, which you grant yourself.

It sends nothing to the internet and does not read Discord messages.

## The Windows version

It has been tried on a real Windows laptop with the real Claude and Discord (DM-QA-002). `Tysha.exe` installs itself, starts with Windows, turns the headphones in Discord off at a dictation and puts them back as the Mac does, and has its icon and menu next to the clock. It is written in C# for .NET Framework 4.8, which every Windows 10 and 11 has, and takes nothing from outside Windows and .NET Framework into the program.

You need the .NET SDK 10 on any system. Run the commands in `windows/`, where `global.json` chooses SDK 10:

```bash
cd windows
```

```bash
dotnet test
```

It builds `Tysha/bin/Debug/net48/Tysha.exe` and runs the tests of the logic on .NET 10. Only Windows can start `Tysha.exe`. For the build alone, `dotnet build`. The build and the tests use NuGet packages of Microsoft and xUnit, which never get into `Tysha.exe`.

| | |
|---|---|
| `windows/TyshaCore/` | the logic, as `netstandard2.0`: no Windows API, a test checks that |
| `windows/Tysha/` | the program. It compiles the files of the logic itself, so that it is a single file |
| `windows/TyshaCore.Tests/` | the tests of the logic, with xUnit |
| `windows/FakeDiscord/` | the checks with a fake Discord on GitHub, see below. Never part of `Tysha.exe` |
| `windows/FakeMicrophone/` | Tysha with a microphone that is a file, for the checks on GitHub. Never part of `Tysha.exe` |
| `windows/MenuCheck/` | draws and clicks the menu on GitHub, and draws and measures the window of the installation. Never part of `Tysha.exe` |

### Install, update, remove

`Tysha.exe` is one file that installs itself, as an opened `Tysha.app` does on the Mac (DM-APP-006). Opened without arguments, it shows the window of the installation: Install, Update with both versions, or Tysha is running with Remove Tysha…, in Ukrainian or English; with the same or an older version while Tysha is not running, it only starts the installed one. Everything is for the current user only, so it asks for no administrator:

| | |
|---|---|
| the program | `%LOCALAPPDATA%\Programs\Tysha\Tysha.exe` |
| the start at login | the value `Tysha` of `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, which starts `Tysha.exe --watchdog` |
| Settings → Apps | `HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\Tysha`; Uninstall runs `Tysha.exe --remove`, which asks first |
| the Start menu | `%APPDATA%\Microsoft\Windows\Start Menu\Programs\Tysha.lnk` |
| the log, the marks, the language and the theme | `%LOCALAPPDATA%\Tysha`, as before |

The window is `windows/Tysha/Setup/`, drawn like the menu; what is on each of its pages is in `windows/TyshaCore/SetupPage.cs`. `--install` and `--uninstall` do the same without it, print what they did and end with 0, or with 1 and the reason. The watchdog, `--watchdog`, runs the normal run, `--run`, and starts it again by its exit code, as `launchd` does on the Mac: 0 is an ordinary stop and ends the watchdog too, 2 is the end of the session, after which it waits whether Windows really ends it, anything else is a crash and starts Tysha again, not more often than once in 10 s. The installation stops the running Tysha the ordinary way, through the event `Local\Tysha.Stop`, so it puts the headphones back first, also in the middle of a dictation. See `docs/specs/DM-APP-006.md`.

The icon that Windows shows for it everywhere is `windows/Tysha/Tysha.ico`, inside `Tysha.exe`. `scripts/windows-icon.sh` draws it from `Resources/icon.svg`: run it again when the icon changes, and commit the result.

`Tysha.exe` has no console: a double click and the login show no black window. So the diagnosis below prints only where its output is redirected. In PowerShell add `| Out-Host`.

### What it sees of the microphone

On a Windows, in PowerShell, in the folder of `Tysha.exe`:

```
.\Tysha.exe microphone state | Out-Host
.\Tysha.exe microphone watch | Out-Host
```

`state` looks once; `watch` writes every change until Ctrl+C, or for as many seconds as the number after it says. Both only look and write: capture devices, audio sessions, the processes behind them and which are Claude's, the events of Windows, and the ConsentStore keys of the registry. `watch` also keeps a copy in `%LOCALAPPDATA%\Tysha\microphone-<time>.log`. The way Tysha sees the microphone, the audio sessions of Windows, is one class, `windows/Tysha/AudioSessions.cs`, behind `IMicrophoneSource`; see `docs/specs/DM-CORE-005.md`.

### What it sees of Discord

On a Windows, in PowerShell, in the folder of `Tysha.exe`:

```
.\Tysha.exe discord state | Out-Host
.\Tysha.exe discord watch | Out-Host
```

`state` reads once: are the headphones on, is the microphone on, are you in a voice channel, and what Tysha sees of Discord's processes and windows, without their titles. `watch` writes every change until Ctrl+C, or for as many seconds as the number after it says, and keeps a copy in `%LOCALAPPDATA%\Tysha\discord-<time>.log`. Both press nothing. `discord off` and `discord on` turn the headphones off and put them back, as on the Mac, and say whether the window in front or the windows of Discord changed meanwhile.

Tysha reaches Discord through UI Automation of Windows, which shows the same buttons and classes as on the Mac (DM-RES-003). It never moves, shows or activates a window of Discord and sets the focus nowhere: a test checks that `Tysha.exe` does not even declare a function that could. When Discord runs as administrator, Windows keeps Tysha away from it, and Tysha says so instead of pressing. The way to Discord is one class, `windows/Tysha/UiaDiscord.cs`, behind `IDiscordWay`, and what it does with the button is in the logic; see `docs/specs/DM-CORE-006.md`.

### The same behaviour as on the Mac

The logic exists twice, in Swift and in C#, so the tests keep the two the same. A test of the Mac and its twin on Windows have the same suite and the same name, only C# writes it with a capital first letter. Tests that exist on one system only, or under another name, are listed with the reason in `windows/tests-on-one-system.md`. To see what is missing on each side:

```bash
scripts/compare-tests.py
```

With `--check` it ends with status 1 if anything is not explained.

### On GitHub

`.github/workflows/windows.yml` builds and tests the Windows version on `windows-latest` and starts `Tysha.exe` there, also its microphone diagnosis. The output of the diagnosis is in the summary of the run and in its notices, which GitHub shows without signing in, unlike the log of a step.

Then Tysha meets a fake Discord, since the real one needs a login. `windows/FakeDiscord/app` is a page with Discord's panel and its two switches, run by Electron 44.13.2, the runtime of Discord itself. The workflow downloads Electron from its official release on the runner only, checks its SHA-256 and renames it `Discord.exe`; nothing of it gets into `Tysha.exe`, and nothing is downloaded on your computer. `FakeDiscordCheck.exe` puts the window in front, behind Notepad, minimized, in the tray and on another desktop, and in each runs `discord state`, `off`, `off`, `on`, `on` while it watches the window every 5 ms. Its table is in the summary and the notices. The run fails if Tysha pressed where it must not, pressed twice, moved or raised the window, or could not even read and switch a Discord in front. It runs only for pushes to `dev-windows` that change `windows/` or the workflow itself: a change of the Mac version needs no run on Windows.

The step Install, start, update and remove does what the friend does (DM-APP-006): it opens a downloaded copy of `Tysha.exe`, chooses the language and presses the buttons of its window through UI Automation, tries Enter, Escape and Alt+F4, starts the command of the key Run as Windows does at login, kills Tysha to see the watchdog start it again, sends the messages of a cancelled and of a real end of the session, updates to `TyshaWithFakeMicrophone.exe` of the configuration `CheckNewer`, also in the middle of a dictation with the fake Discord, and removes Tysha through what Settings → Apps runs. GitHub cannot log off or in, so the start at login itself and Settings → Apps are left for a real Windows: the start after a restart worked in DM-QA-002, Settings → Apps has not been tried yet.

## Layout

| | |
|---|---|
| `Sources/Tysha/` | the program: startup, Core Audio, Discord, the icon |
| `Sources/TyshaCore/` | the logic, free of system APIs |
| `Tests/TyshaCoreTests/` | tests of the logic |
| `Resources/` | the icon, the cats of the menu and the small ones of the menu bar, as SVG; the help inside the disk image |
| `scripts/` | install and uninstall, the certificate, packing the program into an app and a release, comparing the tests of the Mac and Windows |
| `windows/` | the Windows version |
| `.github/workflows/` | the build and the tests of the Windows version on GitHub |
| `docs/release/` | the texts of the releases |
| `docs/images/` | the pictures of the README, drawn by `scripts/readme-images.sh` |
| `docs/specs/`, `docs/proofs/` | task specs in Ukrainian and raw measurements |

No third-party code in the program, on either system. The plan and the decision records live in a private Obsidian vault; [CLAUDE.md](../CLAUDE.md) says where.
