# Tysha

A small background program for macOS. When you start dictating to Claude, Tysha turns off your headphones in Discord, and your microphone there goes off with them. When you finish, it puts everything back. Friends do not hear the dictation, and you do not hear them while you think.

It restores only what it turned off itself: if you were already deafened, it touches nothing. The Discord window stays where it was.

**Status:** in progress. Both halves work on their own: the program sees when Claude starts and stops listening, and it can turn the headphones in Discord off and on. They are not connected yet.

## Build

You need macOS 15 or later and Swift 6.1 or later. Apple's Command Line Tools are enough, Xcode is not needed: `xcode-select --install`.

```bash
swift build
```

Run the tests:

```bash
swift test
```

Run it, and stop it with Ctrl-C:

```bash
swift run Tysha
```

It writes a line each time Claude starts or stops using the microphone, and how it found out: from a macOS event, from the check it makes once a second in case an event is lost, or at launch.

```
2026-12-19 14:05:10.456 Claude started listening (event)
2026-12-19 14:05:31.789 Claude stopped listening (event)
```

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

To stop Tysha: `pkill -x Tysha`. To remove everything:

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

## How it will work

1. Core Audio tells Tysha that the Claude app has started or stopped using the microphone. Tysha never reads the sound itself.
2. The logic decides what to turn off and what to restore.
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
