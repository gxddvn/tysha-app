# Tests on one system only

The Mac and Windows versions must behave the same (ADR-006). So every test of the Mac, in `Tests/TyshaCoreTests`, has a twin on Windows, in `windows/TyshaCore.Tests`: the same suite and the same name, only with a capital first letter, as C# has it. `scripts/compare-tests.py` pairs them and lists what is missing.

This table explains the tests that have no twin with the same name. The script reads it, so keep its form: one row each, the test as `Suite.name`, or a whole suite as `Suite.*`.

- Only **Mac** filled: the test exists only on the Mac.
- Only **Windows** filled: the test exists only on Windows.
- Both filled: twins whose names differ, because the name says which system it is about.

| Mac | Windows | Why |
|---|---|---|
| `PermissionTrackerTests.*` | | Windows needs no permission to press a button in another app (ADR-006) |
| `LaunchCommandTests.aNewProcessCanBeAskedAboutThePermission` | | Windows needs no such permission, so there is nothing to ask about |
| `PlacesTests.launchdStartsItAtLoginAndAfterACrashOnly` | | launchd is only on macOS; Windows starts Tysha in its own way (DM-RES-003), with tests of their own |
| `ThemeTests.withoutAChoiceItLooksLikeMacOS` | `ThemeTests.WithoutAChoiceItLooksLikeWindows` | the name says the system |
| `ThemeTests.theChoiceStaysWhenMacOSChanges` | `ThemeTests.TheChoiceStaysWhenWindowsChanges` | the name says the system |
| `LanguageTests.theFirstRunLooksAtTheLanguagesOfMacOS` | `LanguageTests.TheFirstRunLooksAtTheLanguagesOfWindows` | the name says the system |
| | `LogicBoundaryTests.*` | on the Mac the rule that the logic does not touch the system lives only in `CLAUDE.md` |
| | `MicrophoneUseTests.*` | macOS tells for each process whether it uses the microphone; Windows tells it for each session on each microphone, and Tysha joins them (DM-CORE-005) |
| | `MicrophoneListenerTests.*` | on the Mac the listener lives next to Core Audio and was checked live in DM-CORE-001; on Windows it is apart from the system, so that the way to see the microphone can be replaced, and it is not checked live before DM-QA-002 |
| | `ReadFailuresTests.*` | the Mac reads one list of processes or nothing; Windows reads each microphone apart, and one that never answers must not keep the headphones off for good (DM-CORE-005) |
| | `SettingsTests.WithoutTheFolderOfTheUserOnlyThePackageTells` | the Mac knows Claude by its bundle ID alone; Windows also by folders (DM-CORE-005) |
| | `ChromiumProcessTests.*` | only for the microphone diagnosis of Windows, which the Mac does not need (DM-CORE-005) |
| | `LaunchCommandTests.TheMicrophoneCanBeLookedAtOnceOrWatched` | the microphone diagnosis exists only on Windows, for the first try in DM-QA-002 (DM-CORE-005) |
| | `LaunchCommandTests.WatchingTheMicrophoneMayEndAfterSomeSeconds` | the same diagnosis; GitHub needs it to end by itself |
| | `LaunchCommandTests.AnythingElseAboutTheMicrophoneIsUnknown` | the same diagnosis |

Which other tests stay on the Mac is decided by DM-CORE-007, which brings the logic over, and by DM-APP-005 for a Discord run as administrator, the state that Windows has instead of the missing permission.
