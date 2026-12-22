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
| `PlacesTests.launchdStartsItAtLoginAndAfterACrashOnly` | `PlacesTests.WindowsStartsTheWatchdogAtLogin` | the name says who starts Tysha: `launchd` on the Mac; on Windows the key Run starts the watchdog, whose tests are `WatchdogTests` (DM-APP-006) |
| `ButtonRequestTests.*` | | on the Mac a request for the buttons builds Discord's page anew, so Tysha makes one only now and then; on Windows any question builds it and one more changes nothing (DM-RES-003), so there is nothing to limit (DM-CORE-006) |
| `StatusTests.withoutThePermissionItSaysSo` | `StatusTests.WithoutAccessToDiscordItSaysSo` | Windows has no permission to give; a Discord run as administrator is what keeps Tysha away from it (DM-CORE-006), and the status says so in the same place (DM-CORE-007) |
| `TroubleTests.aLostPermissionTakesItsPlace` | `TroubleTests.ALostAccessToDiscordTakesItsPlace` | the same: a Discord run as administrator takes the place of the lost permission |
| `LogLimitTests.errorsThatShareTheFileMoveWithIt` | | on the Mac `launchd` sends the output and the errors of Tysha to its log, and the limit has to move them along; on Windows Tysha writes its log itself, one line at a time, and nothing else writes there (DM-CORE-007) |
| `LogLimitTests.errorsWithAPlaceOfTheirOwnStayThere` | | the same: there is no second output to keep apart on Windows |
| `LogLimitTests.aPipeIsLeftAlone` | | the same: the log of Windows is always a file of Tysha's own, never a pipe |
| `TextsTests.onlyAnErrorHasDetails` | `TextsTests.OnlyAnErrorOrAMissingAccessHasDetails` | on the Mac a missing permission has the button Open Settings instead; Windows has no setting to open, so its yellow button How to fix shows how to reach a Discord run as administrator, the owner's choice in DM-APP-005 |
| `LanguageTests.theFirstRunLooksAtTheLanguagesOfMacOS` | `LanguageTests.TheFirstRunLooksAtTheLanguagesOfWindows` | the name says which system's languages are read (DM-APP-005) |
| `ThemeTests.withoutAChoiceItLooksLikeMacOS` | `ThemeTests.WithoutAChoiceItLooksLikeWindows` | the name says which system the menu follows (DM-APP-005) |
| `ThemeTests.theChoiceStaysWhenMacOSChanges` | `ThemeTests.TheChoiceStaysWhenWindowsChanges` | the same |
| `LaunchCommandTests.noArgumentsStartTheNormalRun` | `LaunchCommandTests.NoArgumentsAreACopyOpenedByHand` | on the Mac `launchd` starts Tysha without words, and `LaunchOrigin` tells a person's double click from it; Windows has no `launchd`, so no words mean a person, and the watchdog starts the normal run with `--run` (DM-APP-006) |
| `LaunchOriginTests.theJobOfLaunchdIsNotAnAppOpenedByHand` | `LaunchOriginTests.TheAutostartIsNotAnAppOpenedByHand` | the name says who starts Tysha at login: `launchd` on the Mac, the key Run and the watchdog on Windows (DM-APP-006) |
| | `LaunchCommandTests.TheRunAndTheWatchdogHaveWordsOfTheirOwn` | the Mac needs no words for them: `launchd` runs Tysha and starts it again itself (DM-APP-006) |
| | `LaunchCommandTests.SettingsRemoveItWithTheWindows` | only Windows has Settings → Apps → Uninstall, which runs `--remove`; on the Mac the removal is a button of the window (DM-APP-006) |
| | `PlacesTests.SettingsShowTysha` | the same: what Settings → Apps shows and runs exists only on Windows |
| | `PlacesTests.TheIconOfTyshaIsKnownByItsProgram` | Windows 11 remembers each icon next to the clock by the path of its program, and the removal takes that away too; macOS keeps no such list (DM-APP-006) |
| | `SetupPageTests.*` | on the Mac the windows of an opened copy are alerts of macOS; Windows has a window of its own with pages, cats and points, the owner's choice of 2026-12-22 (DM-APP-006) |
| | `WatchdogTests.*` | on the Mac `launchd` starts Tysha again after a crash, and the end of the session cannot be cancelled once Tysha has stopped; on Windows the watchdog does the first and starts Tysha again after a cancelled end of the session (DM-APP-006) |
| | `LogicBoundaryTests.*` | on the Mac the rule that the logic does not touch the system lives only in `CLAUDE.md` |
| | `MicrophoneUseTests.*` | macOS tells for each process whether it uses the microphone; Windows tells it for each session on each microphone, and Tysha joins them (DM-CORE-005) |
| | `MicrophoneListenerTests.*` | on the Mac the listener lives next to Core Audio and was checked live in DM-CORE-001; on Windows it is apart from the system, so that the way to see the microphone can be replaced, and it is not checked live before DM-QA-002 |
| | `ReadFailuresTests.*` | the Mac reads one list of processes or nothing; Windows reads each microphone apart, and one that never answers must not keep the headphones off for good (DM-CORE-005) |
| | `SettingsTests.WithoutTheFolderOfTheUserOnlyThePackageTells` | the Mac knows Claude by its bundle ID alone; Windows also by folders (DM-CORE-005) |
| | `ChromiumProcessTests.*` | only for the microphone diagnosis of Windows, which the Mac does not need (DM-CORE-005) |
| | `LaunchCommandTests.TheMicrophoneCanBeLookedAtOnceOrWatched` | the microphone diagnosis exists only on Windows, for the first try in DM-QA-002 (DM-CORE-005) |
| | `LaunchCommandTests.WatchingTheMicrophoneMayEndAfterSomeSeconds` | the same diagnosis; GitHub needs it to end by itself |
| | `LaunchCommandTests.AnythingElseAboutTheMicrophoneIsUnknown` | the same diagnosis |
| | `DiscordPanelTests.TheClassAttributeGivesTheClassNames` | macOS gives the classes of an element as a list; UI Automation gives the `class` attribute as one text, which Tysha splits (DM-CORE-006) |
| | `DiscordPanelTests.OnlyTheBeginningOfAClassCounts` | the same splitting |
| | `DiscordReadingTests.ADiscordThatRunsAsAdministratorHasAReasonOfItsOwn` | only Windows keeps a program away from Discord run as administrator; the Mac has the permission instead (DM-CORE-006) |
| | `DiscordReadingTests.TheSameReadingIsEqual` | Swift compares such values by itself; in C# the record must, because the watch writes only changes |
| | `DiscordWindowsTests.*` | on the Mac Discord's page is one element of its app; on Windows Tysha looks for the window of the page among all windows of all Discord processes and checks the rights and the lock of the screen first (DM-CORE-006) |
| | `HeadphonesSwitchTests.*` | on the Mac pressing and confirming live next to Accessibility and were checked on a real Discord in DM-CORE-002; on Windows they are apart from UI Automation, so that the way to Discord can be replaced, and a real Discord sees them first in DM-QA-002 |
| | `LaunchCommandTests.WatchingDiscordMayEndAfterSomeSeconds` | the Mac's `discord watch` runs until it is stopped; GitHub needs it to end by itself (DM-CORE-006) |
| | `LaunchCommandTests.AnythingElseAboutDiscordIsUnknown` | the Mac checks such words among all the others; on Windows `discord allow` must be unknown too, as there is no permission (DM-CORE-006) |
| | `ProgramBoundaryTests.*` | on the Mac the rule that Discord is never raised lives in `CLAUDE.md` and was checked live; on Windows the program must not even declare a function that raises a window or presses a key (DM-CORE-006) |
| | `TextsTests.TheWordsAreTheSameAsOnTheMac` | Windows copies the words of the Mac and reads `Texts.swift` to prove it; the Mac has nothing to compare with (DM-APP-005) |
| | `MenuPicturesTests.*` | the Mac draws its menu with SwiftUI and SF Symbols; Windows draws the same cats from `Resources` and its own pictures with the colours of `MenuLook.swift`, and checks that they are there and the same (DM-APP-005) |
| | `SvgTests.*` | macOS reads SVG itself; Windows has a small reader of its own in TyshaCore, which must refuse what it cannot draw (DM-APP-005) |
| | `PreferencesTests.*` | the Mac keeps the choices of the menu in its defaults; Windows in `%LOCALAPPDATA%\Tysha\preferences.ini` (DM-APP-005) |
| | `MenuPlacementTests.*` | the menu bar of the Mac is always at the top; the taskbar of Windows may be at any edge, and the icon may hide under the arrow (DM-APP-005) |

The logic, its simulation and its marks came over in DM-CORE-007, test by test, the words, the language and the theme of the menu in DM-APP-005, and the installation, its places and its windows in DM-APP-006.
