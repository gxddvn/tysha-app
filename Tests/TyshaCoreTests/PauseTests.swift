import Foundation
import Testing
import TyshaCore

/// The pause that the owner chooses in the menu, see docs/specs/DM-APP-003.md.
struct PauseTests {
    var mac = Simulation()

    init() {
        mac.launchTysha()
    }

    @Test mutating func aPausedTyshaTurnsNothingOff() {
        mac.pauseTysha()
        for _ in 0..<3 {
            mac.dictate(seconds: 10)
            mac.wait(10)
        }
        #expect(mac.discord.pressesByTysha == 0)
        #expect(mac.isAsTheOwnerLeftIt)
    }

    @Test mutating func afterThePauseTheNextDictationTurnsThemOff() {
        mac.pauseTysha()
        mac.dictate(seconds: 10)
        mac.wait(10)
        mac.resumeTysha()
        mac.wait(60)
        #expect(mac.discord.pressesByTysha == 0, "nobody is dictating")
        mac.claudeStarts()
        mac.wait(0.1)
        #expect(mac.discord.headphonesAreOff)
        mac.claudeStops()
        mac.wait(5)
        #expect(mac.isAsTheOwnerLeftIt)
    }

    /// Every moment of a dictation: while the button is being pressed, while they are off, in the silence after it and
    /// while they are being put back.
    @Test(arguments: moments(0.0, 7, every: 0.05))
    mutating func aPauseAtAnyMomentPutsThemBackAtOnce(moment: Double) {
        mac.claudeStarts()
        mac.wait(min(moment, 5))
        if moment > 5 {
            mac.claudeStops()
            mac.wait(moment - 5)
        }
        mac.pauseTysha()
        mac.wait(0.21)  // a step that is going on, and one more
        #expect(mac.isAsTheOwnerLeftIt)
        let presses = mac.discord.pressesByTysha
        mac.wait(5)
        mac.claudeStops()
        mac.wait(5)
        #expect(mac.discord.pressesByTysha == presses)
        #expect(mac.phase == .idle)
    }

    @Test mutating func aPauseDoesNotTouchWhatTheOwnerHasTurnedOff() {
        mac.discord.ownerPressesHeadphones()
        mac.claudeStarts()
        mac.wait(5)
        mac.pauseTysha()
        mac.wait(5)
        mac.resumeTysha()
        mac.wait(5)
        mac.claudeStops()
        mac.wait(5)
        #expect(mac.discord.pressesByTysha == 0)
        #expect(mac.isAsTheOwnerLeftIt)
    }

    @Test(arguments: [UnknownReason.screenLocked, .notAllowed, .discordNotRunning], [3.0, 3600])
    mutating func aPauseNeverGivesUpPuttingThemBack(reason: UnknownReason, seconds: Double) {
        mac.claudeStarts()
        mac.wait(5)
        mac.discord.unknown = reason
        mac.pauseTysha()
        mac.wait(seconds)
        #expect(mac.discord.headphonesAreOff)
        #expect(mac.markSavedAt != nil)
        mac.discord.unknown = nil
        mac.wait(1.2)
        #expect(mac.isAsTheOwnerLeftIt, "the dictation is still going on")
    }

    /// The press has gone out, and Discord carries it out only after the pause.
    @Test mutating func aPressThatWorksLateIsStillUndoneInAPause() {
        mac.discord.isDeaf = true
        mac.claudeStarts()
        mac.wait(0.05)
        mac.pauseTysha()
        mac.wait(3)
        mac.discord.isDeaf = false
        mac.discord.pressByTysha()
        #expect(mac.discord.headphonesAreOff)
        mac.wait(10)
        #expect(mac.isAsTheOwnerLeftIt)
    }

    @Test(arguments: moments(0.0, 0.5, every: 0.05))
    mutating func resumingInTheMiddleOfADictationTurnsThemOff(pause: Double) {
        mac.claudeStarts()
        mac.wait(5)
        mac.pauseTysha()
        mac.wait(pause)
        mac.resumeTysha()
        mac.wait(0.4)
        #expect(mac.discord.headphonesAreOff)
        #expect(mac.phase == .keepingOff)
        mac.claudeStops()
        mac.wait(5)
        #expect(mac.isAsTheOwnerLeftIt)
    }

    @Test mutating func aDictationThatHasBegunInAPauseIsTurnedOffWhenResumed() {
        mac.pauseTysha()
        mac.claudeStarts()
        mac.wait(5)
        #expect(!mac.discord.headphonesAreOff)
        mac.resumeTysha()
        mac.wait(0.1)
        #expect(mac.discord.headphonesAreOff)
        mac.claudeStops()
        mac.wait(5)
        #expect(mac.isAsTheOwnerLeftIt)
    }

    /// Resuming must not do what a pause between two phrases does not do either.
    @Test mutating func resumingInTheSilenceAfterADictationWaitsForTheNextOne() {
        mac.pauseTysha()
        mac.dictate(seconds: 5)
        mac.wait(0.3)
        mac.resumeTysha()
        mac.wait(0.3)
        #expect(mac.discord.pressesByTysha == 0)
        mac.claudeStarts()
        mac.wait(0.1)
        #expect(mac.discord.headphonesAreOff)
    }

    @Test mutating func choosingTheSameTwiceChangesNothing() {
        mac.claudeStarts()
        mac.wait(5)
        mac.resumeTysha()
        mac.wait(5)
        #expect(mac.discord.pressesByTysha == 1)
        mac.pauseTysha()
        mac.wait(1)
        mac.pauseTysha()
        mac.wait(5)
        #expect(mac.discord.pressesByTysha == 2)
        #expect(mac.isAsTheOwnerLeftIt)
    }

    // MARK: - Tysha stops or crashes

    @Test mutating func aRestartDoesNotEndThePause() {
        mac.pauseTysha()
        mac.killTysha()
        mac.wait(3600)
        mac.launchTysha()
        #expect(mac.logic?.isPaused == true)
        mac.dictate(seconds: 5)
        mac.wait(5)
        #expect(mac.discord.pressesByTysha == 0)
        mac.resumeTysha()
        mac.quitTysha()
        mac.launchTysha()
        #expect(mac.logic?.isPaused == false)
    }

    /// The pause could not put them back before the crash.
    @Test mutating func afterACrashAPausedRunStillPutsThemBack() {
        mac.claudeStarts()
        mac.wait(5)
        mac.discord.unknown = .buttonsNotVisible
        mac.pauseTysha()
        mac.wait(3)
        mac.killTysha()
        mac.discord.unknown = nil
        mac.wait(5)
        mac.launchTysha()
        mac.wait(0.2)
        #expect(mac.isAsTheOwnerLeftIt, "the dictation is still going on")
        mac.wait(10)
        #expect(mac.discord.pressesByTysha == 2)
    }

    @Test(arguments: moments(0.0, 0.4, every: 0.02))
    mutating func quittingRightAfterAPauseLosesNothing(seconds: Double) {
        mac.claudeStarts()
        mac.wait(5)
        mac.pauseTysha()
        mac.wait(seconds)
        mac.quitTysha()
        #expect(!mac.isRunning)
        #expect(mac.isAsTheOwnerLeftIt)
    }
}

struct PauseMarkTests {
    @Test func isThereOnlyBetweenSavingAndRemoving() throws {
        let folder = FileManager.default.temporaryDirectory.appending(path: "TyshaTests-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: folder) }
        let mark = PauseMark(folder: folder)

        #expect(!mark.isThere)
        try mark.save()
        try mark.save()
        #expect(PauseMark(folder: folder).isThere, "the next run sees it")
        #expect(mark.file != TurnedOffMark(folder: folder).file)
        try mark.remove()
        #expect(!mark.isThere)
        try mark.remove()
    }

    @Test func saysWhenItCannotBeSaved() {
        let mark = PauseMark(folder: URL(filePath: "/nowhere/at/all"))
        #expect(throws: (any Error).self) { try mark.save() }
    }
}
