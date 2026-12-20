import Testing
import TyshaCore

struct PermissionTrackerTests {
    var tracker = PermissionTracker()

    @Test mutating func saysAtLaunchThatThePermissionIsMissing() {
        #expect(tracker.isAllowed == nil)
        #expect(tracker.update(isAllowed: false) == .missing)
        #expect(tracker.isAllowed == false)
    }

    @Test mutating func saysAtLaunchThatThePermissionIsThere() {
        #expect(tracker.update(isAllowed: true) == .given)
    }

    @Test mutating func waitsInSilenceAndNoticesThePermission() {
        _ = tracker.update(isAllowed: false)
        #expect(tracker.update(isAllowed: false) == nil)
        #expect(tracker.update(isAllowed: false) == nil)
        #expect(tracker.update(isAllowed: true) == .given)
        #expect(tracker.update(isAllowed: true) == nil)
    }

    /// `missing` shows a dialog. The owner who has just turned the permission off must not get it.
    @Test mutating func takingThePermissionAwayIsNotTheSameAsStartingWithoutIt() {
        _ = tracker.update(isAllowed: true)
        #expect(tracker.update(isAllowed: false) == .takenAway)
        #expect(tracker.update(isAllowed: false) == nil)
        #expect(tracker.update(isAllowed: true) == .given)
        #expect(tracker.update(isAllowed: false) == .takenAway)
    }

    @Test mutating func anUnknownAnswerKeepsTheLastOne() {
        #expect(tracker.update(isAllowed: nil) == nil)
        #expect(tracker.update(isAllowed: true) == .given)
        #expect(tracker.update(isAllowed: nil) == nil)
        #expect(tracker.isAllowed == true)
        #expect(tracker.update(isAllowed: false) == .takenAway)
    }

    @Test(arguments: [PermissionChange.missing, .takenAway])
    func saysWhereToGiveThePermission(change: PermissionChange) {
        let message = change.message(belongsToTysha: true)
        #expect(message.contains("turn on Tysha in System Settings → Privacy & Security → Accessibility"))
    }

    @Test(arguments: [PermissionChange.missing, .takenAway])
    func fromATerminalItSendsToTheInstallInsteadOfTheSettings(change: PermissionChange) {
        let message = change.message(belongsToTysha: false)
        #expect(message.contains("scripts/tysha.sh install"))
        #expect(!message.contains("System Settings"))
    }
}
