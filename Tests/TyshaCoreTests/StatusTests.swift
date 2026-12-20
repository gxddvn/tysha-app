import Testing
import TyshaCore

/// Which icon and which message the owner sees.
struct StatusTests {
    var mac = Simulation()

    init() {
        mac.launchTysha()
    }

    private func status(isAllowed: Bool = true) -> Status { mac.logic!.status(isAllowed: isAllowed) }

    @Test mutating func followsAnOrdinaryDictation() {
        #expect(status().mood == .active)
        #expect(status().message == .waiting)
        mac.claudeStarts()
        #expect(status().mood == .active, "they are not off yet")
        mac.wait(5)
        #expect(status().mood == .soundOff)
        #expect(status().message == .keepsSoundOff)
        mac.claudeStops()
        mac.wait(1.55)
        #expect(status().message == .bringsSoundBack)
        mac.wait(5)
        #expect(status().mood == .active)
        #expect(status().message == .waiting)
    }

    /// Between the choice of the owner and the answer of Discord goes a moment. Nothing may flash in the menu then.
    @Test mutating func nothingFlashesWhileDiscordIsBeingAsked() {
        mac.claudeStarts()
        mac.wait(5)
        mac.pauseTysha()
        mac.wait(5)
        mac.resumeTysha()
        mac.wait(5)
        mac.claudeStops()
        mac.wait(5)
        #expect(mac.shown == [
            .waiting, .keepsSoundOff, .bringsSoundBack, .sleeps, .keepsSoundOff, .bringsSoundBack, .waiting,
        ])
    }

    @Test mutating func aDictationToLeaveAloneIsNamedOnceThatIsKnown() {
        mac.discord.isInVoice = false
        mac.claudeStarts()
        mac.wait(0.05)
        #expect(mac.shown == [.waiting])
        mac.wait(60)
        #expect(mac.shown == [.waiting, .leavesDictationAlone])
        mac.pauseTysha()
        mac.resumeTysha()
        mac.wait(60)
        #expect(mac.shown == [.waiting, .leavesDictationAlone, .sleeps, .leavesDictationAlone])
    }

    /// The button changes at once, only the cat wakes up a moment later.
    @Test mutating func resumeIsSeenAtOnceOnTheButton() {
        mac.pauseTysha()
        mac.claudeStarts()
        mac.resumeTysha()
        #expect(!mac.logic!.status(isAllowed: true, before: .sleeps).isPaused)
        #expect(mac.logic!.status(isAllowed: false, before: .sleeps).message == .needsPermission)
    }

    /// The next dictation starts right when the sound comes back: it goes off again, and green is never seen.
    @Test mutating func aDictationThatStartsAtTheEndOfAnotherDoesNotFlash() {
        mac.claudeStarts()
        mac.wait(5)
        mac.claudeStops()
        mac.wait(1.55)
        mac.claudeStarts()
        mac.wait(5)
        #expect(mac.shown == [.waiting, .keepsSoundOff, .bringsSoundBack, .keepsSoundOff])
    }

    @Test mutating func saysThatItLeavesADictationAlone() {
        mac.discord.ownerPressesHeadphones()
        mac.claudeStarts()
        mac.wait(5)
        #expect(status().mood == .active)
        #expect(status().message == .leavesDictationAlone)
        mac.claudeStops()
        mac.wait(5)
        #expect(status().message == .waiting)
    }

    @Test mutating func aPauseIsSeenAllTheTime() {
        mac.pauseTysha()
        #expect(status().mood == .paused)
        #expect(status().isPaused)
        mac.claudeStarts()
        mac.wait(5)
        #expect(status().message == .sleeps)
        mac.resumeTysha()
        mac.wait(1)
        #expect(status().mood == .soundOff)
        #expect(!status().isPaused)
    }

    @Test mutating func headphonesThatAreStillOffComeBeforeThePause() {
        mac.claudeStarts()
        mac.wait(5)
        mac.discord.unknown = .screenLocked
        mac.pauseTysha()
        mac.wait(5)
        #expect(status().message == .bringsSoundBack)
        #expect(status().isPaused, "the menu offers to resume")
        mac.discord.unknown = .buttonsNotVisible
        mac.wait(5)
        #expect(status().message == .cannotBringSoundBack(.buttonsNotVisible))
        #expect(status(isAllowed: false).message == .needsPermissionToBringSoundBack)
        #expect(status(isAllowed: false).mood == .noPermission)
        mac.discord.unknown = nil
        mac.wait(5)
        #expect(status().mood == .paused)
    }

    @Test mutating func withoutThePermissionItSaysSo() {
        #expect(status(isAllowed: false).message == .needsPermission)
        #expect(status(isAllowed: false).mood == .noPermission)
        #expect(!status(isAllowed: false).isAllowed)
        mac.pauseTysha()
        #expect(status(isAllowed: false).mood == .paused, "in a pause the permission is not needed")
        #expect(status(isAllowed: false).message == .sleepsWithoutPermission, "but the menu still says where to give it")
    }

    @Test mutating func withoutTheMicrophoneItSaysSo() {
        #expect(mac.logic!.status(isAllowed: true, isMicrophoneVisible: false).message == .failed(.microphoneNotVisible))
        #expect(mac.logic!.status(isAllowed: false, isMicrophoneVisible: false).mood == .noPermission)
        mac.pauseTysha()
        #expect(mac.logic!.status(isAllowed: true, isMicrophoneVisible: false).mood == .paused)
    }
}
