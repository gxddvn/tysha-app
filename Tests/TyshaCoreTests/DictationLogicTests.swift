import Testing
import TyshaCore

private let unknownReasons: [UnknownReason] = [
    .discordNotRunning, .notAllowed, .screenLocked, .discordNotAnswering, .buttonsNotVisible, .buttonsNotRecognized,
    .signsDisagree,
]

/// The rows of the table Behaviour in design.md, in their order.
struct BehaviourTableTests {
    var mac = Simulation()

    init() {
        mac.launchTysha()
    }

    @Test mutating func aDictationTurnsTheHeadphonesOffAndPutsThemBack() {
        mac.claudeStarts()
        mac.wait(0.1)
        #expect(mac.discord.headphonesAreOff)
        mac.wait(20)
        #expect(mac.discord.headphonesAreOff)
        mac.claudeStops()
        mac.wait(1.4)
        #expect(mac.discord.headphonesAreOff)
        mac.wait(0.3)
        #expect(!mac.discord.headphonesAreOff)
        #expect(mac.isAsTheOwnerLeftIt)
        #expect(mac.discord.pressesByTysha == 2)
    }

    @Test mutating func headphonesTurnedOffByTheOwnerAreNotTouched() {
        mac.discord.ownerPressesHeadphones()
        mac.dictate(seconds: 10)
        mac.wait(30)
        #expect(mac.discord.pressesByTysha == 0)
        #expect(mac.discord.headphonesAreOff)
        #expect(mac.isAsTheOwnerLeftIt)
    }

    @Test mutating func aMicrophoneTurnedOffByTheOwnerStaysOff() {
        mac.discord.microphoneIsOffByHand = true
        mac.claudeStarts()
        mac.wait(5)
        #expect(mac.discord.headphonesAreOff)
        mac.claudeStops()
        mac.wait(5)
        #expect(mac.isAsTheOwnerLeftIt)
        #expect(mac.discord.reading.headphones == .on)
        #expect(mac.discord.reading.isMicrophoneOff == true)
    }

    @Test mutating func outsideAVoiceChannelNothingIsPressed() {
        mac.discord.isInVoice = false
        mac.dictate(seconds: 10)
        mac.wait(30)
        #expect(mac.discord.pressesByTysha == 0)
        #expect(mac.phase == .idle)
    }

    @Test mutating func withoutDiscordNothingIsPressed() {
        mac.discord.unknown = .discordNotRunning
        mac.dictate(seconds: 10)
        mac.wait(0.2)  // a try may be going on at this very moment
        mac.discord.unknown = nil
        mac.wait(30)
        #expect(mac.discord.pressesByTysha == 0)
        #expect(mac.phase == .idle)
    }

    @Test mutating func anOwnerWhoTurnsThemOnDuringADictationIsNotArguedWith() {
        mac.claudeStarts()
        mac.wait(5)
        mac.discord.ownerPressesHeadphones()
        mac.wait(2)
        #expect(mac.phase == .handsOff)
        #expect(mac.markSavedAt == nil)
        mac.wait(60)
        mac.claudeStops()
        mac.wait(10)
        #expect(mac.discord.pressesByTysha == 1)
        #expect(mac.isAsTheOwnerLeftIt)

        mac.claudeStarts()
        mac.wait(1)
        #expect(mac.discord.headphonesAreOff, "the next dictation is a new one")
    }

    /// Tysha has seen them on, so "off" is the owner's choice now.
    @Test mutating func anOwnerWhoTurnsThemOnAndOffAgainKeepsThemOff() {
        mac.claudeStarts()
        mac.wait(5)
        mac.discord.ownerPressesHeadphones()
        mac.wait(2)
        mac.discord.ownerPressesHeadphones()
        mac.wait(5)
        mac.claudeStops()
        mac.wait(30)
        #expect(mac.discord.headphonesAreOff)
        #expect(mac.isAsTheOwnerLeftIt)
    }

    /// 75 ms is a microphone that blinks at the start, 0.68 s is the shortest pause between two dictations ever measured.
    @Test(arguments: [0.075, 0.68, 1.4])
    mutating func aShortPauseDoesNotBringTheSoundBack(pause: Double) {
        mac.dictate(seconds: 5)
        mac.wait(pause)
        #expect(mac.discord.headphonesAreOff)
        mac.claudeStarts()
        mac.wait(5)
        #expect(mac.discord.pressesByTysha == 1)
        mac.claudeStops()
        mac.wait(5)
        #expect(mac.discord.pressesByTysha == 2)
        #expect(mac.isAsTheOwnerLeftIt)
    }

    /// The blink comes while Discord is still switching.
    @Test mutating func aMicrophoneThatBlinksAtTheStartChangesNothing() {
        mac.claudeStarts()
        mac.wait(0.02)
        mac.claudeStops()
        mac.wait(0.075)
        mac.claudeStarts()
        mac.wait(10)
        #expect(mac.discord.headphonesAreOff)
        #expect(mac.discord.pressesByTysha == 1)
    }

    @Test mutating func aShortPauseDoesNotEndThePeaceWithTheOwner() {
        mac.claudeStarts()
        mac.wait(5)
        mac.discord.ownerPressesHeadphones()
        mac.wait(2)
        mac.claudeStops()
        mac.wait(0.68)
        mac.claudeStarts()
        mac.wait(10)
        #expect(mac.discord.pressesByTysha == 1)
        #expect(!mac.discord.headphonesAreOff)
    }

    /// The listener reports the end in the same way, see `ListeningTrackerTests`.
    @Test mutating func claudeThatQuitsInTheMiddleEndsTheDictation() {
        var tracker = ListeningTracker()
        #expect(tracker.update(microphoneUse: [true]) == .started)
        mac.claudeStarts()
        mac.wait(5)
        #expect(tracker.update(microphoneUse: []) == .stopped)
        mac.claudeStops()
        mac.wait(5)
        #expect(mac.isAsTheOwnerLeftIt)
    }

    @Test mutating func afterACrashTheNextRunPutsThemBack() {
        mac.claudeStarts()
        mac.wait(5)
        mac.killTysha()
        mac.claudeStops()
        mac.wait(10)
        #expect(mac.discord.headphonesAreOff)
        mac.launchTysha()
        mac.wait(0.2)
        #expect(!mac.discord.headphonesAreOff)
        #expect(mac.isAsTheOwnerLeftIt)
    }

    @Test(arguments: unknownReasons)
    mutating func inAnUnknownStateNothingIsPressedAndItTriesAgain(reason: UnknownReason) {
        mac.discord.unknown = reason
        mac.claudeStarts()
        mac.wait(20)
        #expect(mac.discord.pressesByTysha == 0)
        #expect(mac.markSavedAt == nil)
        mac.discord.unknown = nil
        mac.wait(1.2)
        #expect(mac.discord.headphonesAreOff, "the dictation is still going on")
        mac.claudeStops()
        mac.wait(5)
        #expect(mac.isAsTheOwnerLeftIt)
    }

    @Test(arguments: unknownReasons)
    mutating func afterTheDictationItIsTooLateToTurnThemOff(reason: UnknownReason) {
        mac.discord.unknown = reason
        mac.dictate(seconds: 5)
        mac.wait(0.2)
        mac.discord.unknown = nil
        mac.wait(30)
        #expect(mac.discord.pressesByTysha == 0)
    }

    /// The screen, the permission or Discord itself goes away in the middle of a dictation, for any time.
    @Test(arguments: unknownReasons, [3.0, 60, 36000])
    mutating func puttingThemBackIsNeverGivenUp(reason: UnknownReason, seconds: Double) {
        mac.claudeStarts()
        mac.wait(5)
        mac.discord.unknown = reason
        mac.claudeStops()
        mac.wait(seconds)
        #expect(mac.discord.headphonesAreOff)
        #expect(mac.markSavedAt != nil)
        mac.discord.unknown = nil
        mac.wait(1.2)
        #expect(mac.isAsTheOwnerLeftIt)
        #expect(mac.discord.pressesByTysha == 2)
    }

    @Test mutating func anUnknownStateInTheMiddleIsNotTheOwner() {
        mac.claudeStarts()
        mac.wait(5)
        mac.discord.unknown = .buttonsNotVisible
        mac.wait(5)
        mac.discord.unknown = nil
        mac.wait(5)
        #expect(mac.phase == .keepingOff)
    }
}

/// The cases that the table does not have, see docs/specs/DM-CORE-003.md.
struct OtherCasesTests {
    var mac = Simulation()

    init() {
        mac.launchTysha()
    }

    @Test mutating func anOwnerWhoEntersAChannelDuringADictationIsNotHeard() {
        mac.discord.isInVoice = false
        mac.claudeStarts()
        mac.wait(10)
        mac.discord.isInVoice = true
        mac.wait(1.2)
        #expect(mac.discord.headphonesAreOff)
        mac.claudeStops()
        mac.wait(5)
        #expect(mac.isAsTheOwnerLeftIt)
    }

    @Test mutating func anOwnerWhoLeavesTheChannelGetsTheHeadphonesBack() {
        mac.claudeStarts()
        mac.wait(5)
        mac.discord.isInVoice = false
        mac.claudeStops()
        mac.wait(5)
        #expect(mac.isAsTheOwnerLeftIt)
    }

    /// Nothing could be put back after the first dictation, and the second has started.
    @Test mutating func aNewDictationBeforeTheyAreBackKeepsThemOff() {
        mac.claudeStarts()
        mac.wait(5)
        mac.discord.unknown = .screenLocked
        mac.claudeStops()
        mac.wait(10)
        mac.claudeStarts()
        mac.discord.unknown = nil
        mac.wait(5)
        #expect(mac.discord.headphonesAreOff)
        #expect(mac.phase == .keepingOff)
        #expect(mac.discord.pressesByTysha == 1)
        mac.claudeStops()
        mac.wait(5)
        #expect(mac.isAsTheOwnerLeftIt)
    }

    @Test mutating func aNewDictationTurnsThemOffAgainIfTheOwnerHasPutThemBack() {
        mac.claudeStarts()
        mac.wait(5)
        mac.discord.unknown = .notAllowed
        mac.claudeStops()
        mac.wait(10)
        mac.discord.ownerPressesHeadphones()
        mac.discord.unknown = nil
        mac.claudeStarts()
        mac.wait(1)
        #expect(mac.discord.headphonesAreOff)
        mac.claudeStops()
        mac.wait(5)
        #expect(mac.isAsTheOwnerLeftIt)
    }

    /// Step by step over the moment when they are being put back.
    @Test(arguments: moments(1.3, 1.8, every: 0.01))
    mutating func aNewDictationMayStartAtAnyMoment(pause: Double) {
        mac.dictate(seconds: 5)
        mac.wait(pause)
        mac.claudeStarts()
        mac.wait(1)
        #expect(mac.discord.headphonesAreOff)
        #expect(mac.phase == .keepingOff)
        #expect(mac.markSavedAt != nil)
        mac.claudeStops()
        mac.wait(5)
        #expect(mac.isAsTheOwnerLeftIt)
    }

    /// The owner turns them on at the last moment of the pause, perhaps while Tysha is looking. That belongs to the old
    /// dictation, and the new one starts from the beginning.
    @Test(arguments: moments(4, 5.2, every: 0.05))
    mutating func aLastLookAtTheOldDictationDoesNotSpoilTheNewOne(seconds: Double) {
        mac.dictate(seconds: seconds)
        mac.wait(1.49)
        mac.discord.ownerPressesHeadphones()
        mac.wait(0.03)
        mac.claudeStarts()
        mac.wait(3)
        #expect(mac.discord.headphonesAreOff)
        mac.claudeStops()
        mac.wait(5)
        #expect(mac.isAsTheOwnerLeftIt)
    }

    /// Discord remembers that they are off.
    @Test mutating func aRestartOfDiscordDoesNotLoseThem() {
        mac.claudeStarts()
        mac.wait(5)
        mac.discord.unknown = .discordNotRunning
        mac.wait(4)
        mac.discord.unknown = .buttonsNotVisible
        mac.discord.isInVoice = false
        mac.claudeStops()
        mac.wait(8)
        #expect(mac.discord.pressesByTysha == 1)
        mac.discord.unknown = nil
        mac.wait(1.2)
        #expect(mac.isAsTheOwnerLeftIt)
    }

    @Test mutating func aDiscordThatForgetsAfterARestartIsLeftAlone() {
        mac.claudeStarts()
        mac.wait(5)
        mac.claudeStops()
        mac.discord.unknown = .discordNotRunning
        mac.wait(5)
        mac.discord.ownerPressesHeadphones()  // the same button state as a Discord that starts with sound
        mac.discord.unknown = nil
        mac.wait(5)
        #expect(mac.discord.pressesByTysha == 1)
        #expect(mac.isAsTheOwnerLeftIt)
    }

    // MARK: - Tysha stops

    @Test mutating func aStoppedTyshaPutsThemBackEvenInTheMiddle() {
        mac.claudeStarts()
        mac.wait(5)
        mac.quitTysha()
        #expect(!mac.isRunning)
        #expect(mac.isAsTheOwnerLeftIt)
    }

    /// The stop comes while the button is being pressed.
    @Test(arguments: moments(0.0, 0.2, every: 0.02))
    mutating func aStopAtTheVeryStartLosesNothing(seconds: Double) {
        mac.claudeStarts()
        mac.wait(seconds)
        mac.quitTysha()
        #expect(!mac.isRunning)
        #expect(mac.isAsTheOwnerLeftIt)
    }

    @Test mutating func aStoppedTyshaTouchesNothingThatIsNotItsOwn() {
        mac.discord.ownerPressesHeadphones()
        mac.claudeStarts()
        mac.wait(5)
        mac.quitTysha()
        #expect(!mac.isRunning)
        #expect(mac.discord.pressesByTysha == 0)
    }

    /// At a logout Discord may be gone first.
    @Test mutating func ifItCannotPutThemBackBeforeStoppingTheNextRunDoes() {
        mac.claudeStarts()
        mac.wait(5)
        mac.discord.unknown = .discordNotRunning
        mac.quitTysha()
        #expect(!mac.isRunning)
        #expect(mac.markSavedAt != nil)
        mac.claudeStops()
        mac.wait(120)
        mac.launchTysha()
        mac.wait(10)
        mac.discord.unknown = nil
        mac.wait(1.2)
        #expect(mac.isAsTheOwnerLeftIt)
    }

    // MARK: - Tysha crashes

    /// Crashes everywhere: at any moment, before and after the mark and the press, and starts again during or after
    /// the dictation.
    @Test(arguments: [false, true], moments(0.0, 9.0, every: 0.05))
    func aCrashAtAnyMomentLosesNothing(headphonesAreOffByTheOwner: Bool, moment: Double) {
        for downtime in [0.0, 1, 5, 300] {
            var mac = Simulation()
            if headphonesAreOffByTheOwner { mac.discord.ownerPressesHeadphones() }
            mac.launchTysha()
            mac.claudeStarts()
            mac.wait(min(moment, 5))
            if moment > 5 {
                mac.claudeStops()
                mac.wait(moment - 5)
            }
            mac.killTysha()
            mac.wait(downtime)
            mac.launchTysha()
            mac.wait(3)
            if moment <= 5 {
                #expect(mac.discord.headphonesAreOff, "the dictation is still going on")
                mac.claudeStops()
                mac.wait(5)
            }
            #expect(mac.isAsTheOwnerLeftIt, "down for \(downtime) s")
            if headphonesAreOffByTheOwner { #expect(mac.discord.pressesByTysha == 0) }
        }
    }

    @Test(arguments: Simulation.CrashPoint.allCases)
    mutating func aCrashAroundThePressLosesNothing(point: Simulation.CrashPoint) {
        mac.crashPoint = point
        mac.claudeStarts()
        mac.wait(5)
        #expect(!mac.isRunning)
        mac.claudeStops()
        mac.wait(5)
        mac.launchTysha()
        mac.wait(5)
        #expect(mac.isAsTheOwnerLeftIt)
    }

    @Test(arguments: Simulation.CrashPoint.allCases)
    mutating func aCrashWhilePuttingThemBackLosesNothing(point: Simulation.CrashPoint) {
        mac.claudeStarts()
        mac.wait(5)
        mac.crashPoint = point
        mac.claudeStops()
        mac.wait(5)
        #expect(!mac.isRunning)
        mac.launchTysha()
        mac.wait(5)
        #expect(mac.isAsTheOwnerLeftIt)
    }

    @Test mutating func headphonesThatTheOwnerPutBackAfterACrashAreNotTouched() {
        mac.claudeStarts()
        mac.wait(5)
        mac.killTysha()
        mac.claudeStops()
        mac.discord.ownerPressesHeadphones()
        mac.launchTysha()
        mac.wait(5)
        #expect(mac.discord.pressesByTysha == 1)
        #expect(mac.isAsTheOwnerLeftIt)

        mac.discord.ownerPressesHeadphones()
        mac.dictate(seconds: 5)
        mac.wait(30)
        #expect(mac.discord.headphonesAreOff, "the old mark is gone, so this is the owner's choice")
        #expect(mac.discord.pressesByTysha == 1)
    }

    /// Nobody saw it, so only the age of the mark can tell.
    @Test mutating func afterALongTimeWithoutTyshaTheyBelongToTheOwner() {
        mac.claudeStarts()
        mac.wait(5)
        mac.killTysha()
        mac.claudeStops()
        mac.discord.ownerPressesHeadphones()
        mac.discord.ownerPressesHeadphones()
        mac.wait(Settings().oldestMarkSeconds + 2)
        mac.launchTysha()
        mac.wait(30)
        #expect(mac.discord.pressesByTysha == 1)
        #expect(mac.discord.headphonesAreOff)
        #expect(mac.isAsTheOwnerLeftIt)
    }

    /// The age counts from the last look, not from the press.
    @Test mutating func aLongDictationDoesNotMakeTheMarkOld() {
        mac.claudeStarts()
        mac.wait(3600)
        mac.killTysha()
        mac.claudeStops()
        mac.wait(30)
        mac.launchTysha()
        mac.wait(5)
        #expect(mac.discord.pressesByTysha == 2)
        #expect(mac.isAsTheOwnerLeftIt)
    }

    @Test(arguments: [(-3600.0, false), (-1, true), (3600, false)])
    mutating func aClockThatWasMovedMakesTheMarkUseless(seconds: Double, isStillGood: Bool) {
        mac.claudeStarts()
        mac.wait(5)
        mac.killTysha()
        mac.claudeStops()
        mac.clockJumps(seconds)
        mac.launchTysha()
        mac.wait(5)
        #expect(mac.discord.headphonesAreOff == !isStillGood)
        #expect(mac.markSavedAt == nil)
    }

    // MARK: - Discord or the disk does not do what it is told

    @Test mutating func withoutAMarkNothingIsPressed() {
        mac.diskIsFull = true
        mac.claudeStarts()
        mac.wait(5)
        #expect(mac.discord.pressesByTysha == 0)
        mac.diskIsFull = false
        mac.wait(1.2)
        #expect(mac.discord.headphonesAreOff)
    }

    @Test mutating func aPressThatWasNotConfirmedIsNotRepeatedAtOnce() {
        mac.discord.isDeaf = true
        mac.claudeStarts()
        mac.wait(9)
        #expect(mac.discord.pressesByTysha == 1)
        #expect(mac.markSavedAt != nil)
        mac.discord.isDeaf = false
        mac.wait(2)
        #expect(mac.discord.headphonesAreOff)
        mac.claudeStops()
        mac.wait(5)
        #expect(mac.isAsTheOwnerLeftIt)
    }

    /// Discord carries the press out only after the dictation.
    @Test mutating func aPressThatWorksLateIsStillUndone() {
        mac.discord.isDeaf = true
        mac.dictate(seconds: 2)
        mac.wait(4)
        mac.discord.isDeaf = false
        mac.discord.pressByTysha()
        #expect(mac.discord.headphonesAreOff)
        mac.wait(10)
        #expect(mac.isAsTheOwnerLeftIt)
    }

    /// The same, but the next dictation is already going on. Two presses in a row would undo each other.
    @Test mutating func aNewDictationDoesNotPressAgainBeforeDiscordHasSettled() {
        mac.discord.isDeaf = true
        mac.dictate(seconds: 2)
        mac.wait(2)
        mac.claudeStarts()
        mac.wait(3)
        #expect(mac.discord.pressesByTysha == 1)
        mac.discord.isDeaf = false
        mac.discord.pressByTysha()
        mac.wait(10)
        #expect(mac.discord.headphonesAreOff)
        #expect(mac.phase == .keepingOff)
        mac.claudeStops()
        mac.wait(5)
        #expect(mac.isAsTheOwnerLeftIt)
    }

    /// Discord is slow when they are being put back, and the next dictation has started.
    @Test mutating func aLatePressBackDoesNotSpoilTheNewDictation() {
        mac.claudeStarts()
        mac.wait(5)
        mac.discord.isDeaf = true
        mac.claudeStops()
        mac.wait(3)
        #expect(mac.discord.pressesByTysha == 2)
        mac.claudeStarts()
        mac.wait(2)
        mac.discord.isDeaf = false
        mac.discord.pressByTysha()
        #expect(!mac.discord.headphonesAreOff)
        mac.wait(10)
        #expect(mac.discord.headphonesAreOff)
        #expect(mac.phase == .keepingOff)
        mac.claudeStops()
        mac.wait(5)
        #expect(mac.isAsTheOwnerLeftIt)
    }

    // MARK: - Everything at once

    /// Ten thousand random stories. The owner presses only where Tysha can see it: what nobody saw, nobody knows.
    @Test func whateverHappensTheOwnerGetsWhatTheyLeft() {
        for seed in 0..<10_000 {
            var random = SeededRandom(state: UInt64(seed))
            var mac = Simulation()
            mac.stepSeconds = [0.1, 0.1, 0.4, 1.2].randomElement(using: &random)!
            mac.launchTysha()
            var isListening = false
            for _ in 0..<25 {
                switch Int.random(in: 0..<10, using: &random) {
                case 0...3:
                    isListening ? mac.claudeStops() : mac.claudeStarts()
                    isListening.toggle()
                case 4: mac.discord.unknown = mac.discord.unknown == nil ? unknownReasons.randomElement(using: &random) : nil
                case 5: mac.discord.isInVoice.toggle()
                case 6: mac.killTysha()
                case 7: if !mac.isRunning { mac.launchTysha() }
                default:
                    if mac.isRunning, mac.discord.unknown == nil {
                        mac.wait(2.5)
                        mac.discord.ownerPressesHeadphones()
                        mac.wait(2.5)
                    }
                }
                mac.wait([0, 0.03, 0.3, 1.45, 1.55, 4].randomElement(using: &random)!)
            }
            if isListening { mac.claudeStops() }
            mac.discord.unknown = nil
            if !mac.isRunning { mac.launchTysha() }
            mac.wait(15)
            #expect(mac.isAsTheOwnerLeftIt, "seed \(seed)")
            #expect(mac.phase == .idle, "seed \(seed)")
        }
    }

    /// The same with pauses. A second test, so that the stories above stay as they were.
    @Test func whateverHappensWithPausesTheOwnerGetsWhatTheyLeft() {
        for seed in 0..<10_000 {
            var random = SeededRandom(state: UInt64(seed))
            var mac = Simulation()
            mac.stepSeconds = [0.1, 0.1, 0.4, 1.2].randomElement(using: &random)!
            mac.launchTysha()
            var isListening = false
            for _ in 0..<25 {
                switch Int.random(in: 0..<12, using: &random) {
                case 0...3:
                    isListening ? mac.claudeStops() : mac.claudeStarts()
                    isListening.toggle()
                case 4: mac.discord.unknown = mac.discord.unknown == nil ? unknownReasons.randomElement(using: &random) : nil
                case 5: mac.discord.isInVoice.toggle()
                case 6: mac.killTysha()
                case 7: if !mac.isRunning { mac.launchTysha() }
                case 8...10: mac.isPausedOnDisk ? mac.resumeTysha() : mac.pauseTysha()
                default:
                    if mac.isRunning, mac.discord.unknown == nil {
                        mac.wait(2.5)
                        mac.discord.ownerPressesHeadphones()
                        mac.wait(2.5)
                        continue
                    }
                }
                mac.wait([0, 0.03, 0.3, 1.45, 1.55, 4].randomElement(using: &random)!)
                if mac.isPausedOnDisk, mac.isRunning, mac.discord.unknown == nil {
                    // At most a step that is going on, a second until the next try, and that try.
                    mac.wait(1.01 + 2 * mac.stepSeconds)
                    #expect(mac.isAsTheOwnerLeftIt, "seed \(seed), paused")
                }
            }
            if isListening { mac.claudeStops() }
            mac.discord.unknown = nil
            if !mac.isRunning { mac.launchTysha() }
            mac.wait(15)
            #expect(mac.isAsTheOwnerLeftIt, "seed \(seed)")
            #expect(mac.phase == .idle, "seed \(seed)")
        }
    }
}

private struct SeededRandom: RandomNumberGenerator {
    var state: UInt64

    mutating func next() -> UInt64 {
        state &+= 0x9E37_79B9_7F4A_7C15
        var z = state
        z = (z ^ (z >> 30)) &* 0xBF58_476D_1CE4_E5B9
        z = (z ^ (z >> 27)) &* 0x94D0_49BB_1331_11EB
        return z ^ (z >> 31)
    }
}
