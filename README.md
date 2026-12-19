# Tysha

A small background program for macOS. When you start dictating to Claude, Tysha turns off your headphones in Discord, and your microphone there goes off with them. When you finish, it puts everything back. Friends do not hear the dictation, and you do not hear them while you think.

It restores only what it turned off itself: if you were already deafened, it touches nothing. The Discord window stays where it was.

**Status:** in progress. The program sees when Claude starts and stops listening and writes it to its log. It does not control Discord yet.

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
| `spikes/` | test programs from the research phase, not part of the build |
| `docs/specs/`, `docs/proofs/` | task specs in Ukrainian and raw measurements |

No third-party dependencies. The plan and the decision records live in a private Obsidian vault; [CLAUDE.md](CLAUDE.md) says where.

## License

[MIT](LICENSE)
