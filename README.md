# Tysha

A small background program for macOS. When you start dictating to Claude, Tysha turns off your headphones in Discord, and your microphone there goes off with them. When you finish, it puts everything back. Friends do not hear the dictation, and you do not hear them while you think.

It restores only what it turned off itself: if you were already deafened, it touches nothing. The Discord window stays where it was.

**Status:** works. A week of everyday use is under way until 2026-12-27. The start after a real restart of the Mac has not been checked yet.

## Just use it

Open [the latest release](https://github.com/gxddvn/tysha-app/releases/latest), download **Tysha.dmg** and open Tysha in it. It installs itself, and no terminal is needed. You need macOS 15 or later, on Apple silicon or Intel, and the Claude and Discord apps.

The first time macOS does not let Tysha open, because it does not know the developer. Allow it once in System Settings → Privacy & Security → Open Anyway. Then Tysha asks for the Accessibility permission, which it needs to press the button in Discord. The release page has every click, also in Ukrainian.

- **Update**: download the new file and open it the same way.
- **Remove**: open Tysha once more and choose Remove Tysha. Do not just drag it to the Trash: the job that starts it at login would stay.

## Build it yourself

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

From then on Tysha runs all the time and turns off your headphones in Discord **at every dictation to Claude**. It starts when you log in, and if it crashes, macOS starts it again in seconds. [Its icon](#the-icon-in-the-menu-bar) is in the menu bar.

To install a new version, run the same command again. It puts the new version in place of the old one and starts it. If that happens in the middle of a dictation, the headphones are on for a moment and then off again until you finish.

See whether it is installed and running, which version it is, whether it has the permission, and the end of its log:

```bash
scripts/tysha.sh status
```

Remove it:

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

## The icon in the menu bar

![The menu in four states](docs/proofs/DM-APP-004-menu.png)

| Icon | In the menu | What it means |
|---|---|---|
| headphones | Active | waits for a dictation |
| crossed out headphones | Sound is off | the headphones in Discord are off because of Tysha |
| a filled circle with a pause sign | Paused | you have paused it |
| a yellow triangle with an exclamation mark | No permission | no Accessibility permission, so it can press nothing. The button in the menu opens the right place in System Settings |
| a red octagon with a cross | Error | it had to switch the headphones and could not, for example because it does not see the buttons of Discord. Details in the menu says what to do |

With the last three your friends will hear a dictation. If the headphones were already off because of Tysha, the yellow and the red one mean that it cannot put them back, and the menu says so.

- **Pause**: Tysha turns nothing off until you choose Resume, even after a restart of Tysha or of the Mac. If it has turned the headphones off just now, it puts them back at once. Resume in the middle of a dictation turns them off.
- **Quit**: puts the headphones back and stops Tysha until you log in again or open it yourself.
- **The moon or the sun** in the corner: a dark or a light menu. At first it looks like macOS, and a second click brings that back.
- **The flag**: the menu is in Ukrainian or in English. At first it is in Ukrainian if that is among the languages of your Mac. The log is always in English.

A click anywhere else closes the menu. It does not listen to the keyboard, so that Claude never loses it in the middle of a dictation.

If there is no room in the menu bar, macOS hides icons from the left, on a MacBook behind the notch. So Tysha asks for a place nearer to the clock. To move its icon, hold ⌘ and drag it.

## What it does

| | |
|---|---|
| You start dictating in a voice channel | turns the headphones off |
| You finish | waits 1.5 s, in case you start again, and puts them back |
| The headphones are already off, or you turn them on during the dictation | touches nothing until the dictation ends |
| Only your microphone is off | it is off afterwards too |
| You enter a channel in the middle of a dictation | turns them off then |
| It cannot tell the state of Discord, for example the screen is locked | presses nothing and tries again every second |
| Tysha crashes or is killed | macOS starts it again, and it puts them back |
| You stop Tysha, log out or pause it | puts them back first |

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

### Make a release

1. Raise the version in `Sources/TyshaCore/Version.swift`: a copy with the same version does not offer to update. Write `docs/release/<version>.md`, the text for the release page. Commit.
2. `scripts/make-release.sh` makes `build/Tysha.dmg` for Apple silicon and Intel, looks into it and prints the commit it was built from. Do it on the Mac with the certificate of the earlier releases: with another one everybody has to give the permission again.
3. Push that commit. On GitHub make a release with the tag `v<version>` on exactly this commit, with that text and that file. Keep the name `Tysha.dmg`.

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

## Layout

| | |
|---|---|
| `Sources/Tysha/` | the program: startup, Core Audio, Discord, the icon |
| `Sources/TyshaCore/` | the logic, free of system APIs |
| `Tests/TyshaCoreTests/` | tests of the logic |
| `Resources/` | the icon and the cats of the menu, as SVG; the help inside the disk image |
| `scripts/` | install and uninstall, the certificate, packing the program into an app and a release |
| `docs/release/` | the texts of the releases |
| `docs/specs/`, `docs/proofs/` | task specs in Ukrainian and raw measurements |

No third-party dependencies. The plan and the decision records live in a private Obsidian vault; [CLAUDE.md](CLAUDE.md) says where.

## License

[MIT](LICENSE)
