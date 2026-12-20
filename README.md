# Tysha

A small background program for macOS. When you start dictating to Claude, Tysha turns off your headphones in Discord, and your microphone there goes off with them. When you finish, it puts everything back. Friends do not hear the dictation, and you do not hear them while you think.

It restores only what it turned off itself: if you were already deafened, it touches nothing. The Discord window stays where it was.

**Status:** in progress. The program does its job while it is running. It does not start together with the Mac yet, you start it yourself.

## Build

You need macOS 15 or later and Swift 6.1 or later. Apple's Command Line Tools are enough, Xcode is not needed: `xcode-select --install`.

```bash
swift build
```

Run the tests:

```bash
swift test
```

To use it, build the app and give it its permission, see below. `swift run Tysha` works as well, but there it has only the permission of your terminal, and without one it presses nothing.

## What it does

| | |
|---|---|
| You start dictating in a voice channel | turns the headphones off |
| You finish | waits 1.5 s, in case you start again, and puts them back |
| The headphones are already off, or you turn them on during the dictation | touches nothing until the dictation ends |
| Only your microphone is off | it is off afterwards too |
| You enter a channel in the middle of a dictation | turns them off then |
| It cannot tell the state of Discord, for example the screen is locked | presses nothing and tries again every second |
| Tysha crashes or is killed | the next run puts them back |
| You stop Tysha | puts them back first |

While the headphones are off because of Tysha, there is a file that says so: `~/Library/Application Support/Tysha/headphones-off`. That is how the next run knows. If Tysha was not running for more than ten minutes, it does not trust the file: you may have turned the headphones off yourself since then.

Tysha writes what it does and why:

```
2026-12-19 19:46:08.221 Claude started listening (event)
2026-12-19 19:46:08.345 turn off: done, Discord switched in 44 ms
2026-12-19 19:46:31.017 Claude stopped listening (event)
2026-12-19 19:46:32.642 turn on: done, Discord switched in 45 ms
```

In brackets is how it found out about the microphone: from a macOS event, from the check it makes once a second in case an event is lost, or at launch.

## The app and its permission

Pressing a button in another app needs the macOS Accessibility permission, and it belongs to an app. macOS recognises the app by its signature, so every build is signed with the same certificate, and the permission is given only once.

Create the certificate, once per Mac:

```bash
scripts/certificate.sh create
```

It puts a self-signed certificate for signing code, `Tysha Local Signing`, and its private key into your login keychain. The system does not trust it, and Tysha does not need that. The first build asks for the password of your Mac to use the key. Choose Always Allow: after Allow every build asks again. From then on any program you run can sign with it too, which is the price of building without a question each time.

Build the app:

```bash
scripts/make-app.sh
```

Start it:

```bash
open -n -g --stdout out.log --stderr out.log build/Tysha.app
```

Without the permission macOS shows a dialog that leads to System Settings → Privacy & Security → Accessibility. Turn on Tysha there. Tysha waits, presses nothing and notices by itself when the permission is given, taken away or given back. It writes that to its log within five seconds. If you have removed Tysha from the list, start it again to see the dialog.

If the signature has changed, switching the old permission off and on does nothing. `make-app.sh` then prints the command that forgets it.

To stop Tysha: `pkill -x Tysha`. Only one runs at a time, a second one stops at once. To remove everything:

```bash
rm -r ~/Library/Application\ Support/Tysha
```

```bash
tccutil reset Accessibility dev.tysha.app
```

```bash
security delete-identity -c "Tysha Local Signing"
```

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
| `Sources/Tysha/` | the program: startup, Core Audio, Discord |
| `Sources/TyshaCore/` | the logic, free of system APIs |
| `Tests/TyshaCoreTests/` | tests of the logic |
| `scripts/` | the certificate, packing the program into an app |
| `docs/specs/`, `docs/proofs/` | task specs in Ukrainian and raw measurements |

No third-party dependencies. The plan and the decision records live in a private Obsidian vault; [CLAUDE.md](CLAUDE.md) says where.

## License

[MIT](LICENSE)
