import Testing
import TyshaCore

/// What the owner sees as an error, when it comes and when it goes, see docs/specs/DM-APP-004.md.
struct TroubleTests {
    var mac = Simulation()

    init() {
        mac.launchTysha()
    }

    private var message: Status.Message { mac.logic!.status(isAllowed: true).message }

    @Test(arguments: [
        (UnknownReason.buttonsNotVisible, Trouble.buttonsNotVisible),
        (.buttonsNotRecognized, .buttonsStrange),
        (.signsDisagree, .buttonsStrange),
        (.discordNotAnswering, .discordNotAnswering),
    ])
    mutating func aDictationThatFriendsHearIsAnError(reason: UnknownReason, trouble: Trouble) {
        mac.discord.unknown = reason
        mac.claudeStarts()
        mac.wait(0.2)
        #expect(message == .failed(trouble), "at once, a dictation may be short")
        mac.claudeStops()
        mac.wait(60)
        #expect(message == .failed(trouble), "the owner may look at it later")
        #expect(mac.discord.pressesByTysha == 0)
    }

    /// There is nothing to repair in any of these.
    @Test(arguments: [UnknownReason.discordNotRunning, .screenLocked, .notAllowed])
    mutating func anOrdinaryStateIsNotAnError(reason: UnknownReason) {
        mac.discord.unknown = reason
        mac.claudeStarts()
        mac.wait(5)
        #expect(message == .leavesDictationAlone)
        mac.claudeStops()
        mac.wait(5)
        #expect(message == .waiting)
        #expect(mac.checks == 0)
    }

    @Test mutating func outsideAVoiceChannelThereIsNoError() {
        mac.discord.isInVoice = false
        mac.claudeStarts()
        mac.wait(5)
        #expect(message == .leavesDictationAlone)
    }

    @Test mutating func itGoesAwayInTheSameDictation() {
        mac.discord.unknown = .buttonsNotVisible
        mac.claudeStarts()
        mac.wait(5)
        mac.discord.unknown = nil
        mac.wait(2)
        #expect(message == .keepsSoundOff)
        mac.claudeStops()
        mac.wait(5)
        #expect(message == .waiting)
        #expect(mac.checks == 0)
    }

    /// The owner opens the window of Discord and sees that it has helped.
    @Test mutating func itGoesAwayWithoutADictation() {
        mac.discord.unknown = .buttonsNotVisible
        mac.dictate(seconds: 5)
        mac.wait(30)
        #expect(message == .failed(.buttonsNotVisible))
        mac.discord.unknown = nil
        mac.wait(Settings().checkIntervalSeconds + 0.2)
        #expect(message == .waiting)
        let checks = mac.checks
        mac.wait(3600)
        #expect(mac.checks == checks, "without trouble Tysha leaves Discord alone")
        #expect(mac.discord.pressesByTysha == 0)
    }

    @Test mutating func aClosedDiscordEndsIt() {
        mac.discord.unknown = .discordNotAnswering
        mac.dictate(seconds: 5)
        mac.wait(5)
        mac.discord.unknown = .discordNotRunning
        mac.wait(10)
        #expect(message == .waiting)
    }

    @Test mutating func aLockedScreenDoesNotHideIt() {
        mac.discord.unknown = .buttonsNotVisible
        mac.dictate(seconds: 5)
        mac.discord.unknown = .screenLocked
        mac.wait(600)
        #expect(message == .failed(.buttonsNotVisible))
    }

    @Test mutating func aPauseLooksAtNothing() {
        mac.discord.unknown = .buttonsNotVisible
        mac.dictate(seconds: 5)
        mac.wait(5)
        mac.pauseTysha()
        let checks = mac.checks
        mac.wait(600)
        #expect(mac.checks == checks)
        #expect(message == .sleeps)
        mac.discord.unknown = nil
        mac.resumeTysha()
        mac.wait(1)
        #expect(message == .waiting)
    }

    /// A check is only a look. A dictation that starts in the middle of it goes on as always.
    @Test(arguments: moments(0.0, 6, every: 0.05))
    mutating func aDictationMayStartDuringACheck(moment: Double) {
        mac.discord.unknown = .buttonsNotVisible
        mac.dictate(seconds: 5)
        mac.wait(10)
        mac.discord.unknown = nil
        mac.wait(moment)
        mac.claudeStarts()
        mac.wait(0.2)
        #expect(mac.discord.headphonesAreOff)
        #expect(message == .keepsSoundOff)
        mac.claudeStops()
        mac.wait(5)
        #expect(mac.isAsTheOwnerLeftIt)
        #expect(mac.discord.pressesByTysha == 2)
    }

    /// A slow Discord holds a check up, and the new dictation waits for that one look, not longer.
    @Test(arguments: moments(0.0, 9, every: 0.25))
    mutating func aDictationWaitsForOneSlowCheckAtMost(moment: Double) {
        mac.discord.unknown = .discordNotAnswering
        mac.dictate(seconds: 5)
        mac.wait(10)
        mac.stepSeconds = 2
        mac.discord.unknown = nil
        mac.wait(moment)
        mac.claudeStarts()
        mac.wait(2 * mac.stepSeconds + 0.1)
        #expect(mac.discord.headphonesAreOff)
        mac.claudeStops()
        mac.wait(20)
        #expect(mac.isAsTheOwnerLeftIt)
        #expect(mac.discord.pressesByTysha == 2)
    }

    @Test(arguments: moments(0.0, 9, every: 0.25))
    mutating func aPauseMayComeInTheMiddleOfASlowCheck(moment: Double) {
        mac.discord.unknown = .buttonsNotVisible
        mac.dictate(seconds: 5)
        mac.stepSeconds = 2
        mac.wait(10 + moment)
        mac.pauseTysha()
        let checks = mac.checks
        mac.wait(600)
        #expect(mac.checks <= checks + 1)
        #expect(message == .sleeps)
        mac.resumeTysha()
        mac.wait(10)
        #expect(message == .failed(.buttonsNotVisible))
        mac.quitTysha()
        #expect(!mac.isRunning)
        #expect(mac.discord.pressesByTysha == 0)
    }

    @Test(arguments: [UnknownReason.buttonsNotVisible, .screenLocked])
    mutating func itLooksOnlyOnceInAWhile(then reason: UnknownReason) {
        mac.discord.unknown = .buttonsNotVisible
        mac.dictate(seconds: 5)
        mac.wait(5)
        mac.discord.unknown = reason
        let checks = mac.checks
        mac.wait(600)
        #expect((100...120).contains(mac.checks - checks))
    }

    /// The menu then speaks of the permission, and what was wrong before is seen anew at the next dictation.
    @Test mutating func aLostPermissionTakesItsPlace() {
        mac.discord.unknown = .buttonsNotVisible
        mac.dictate(seconds: 5)
        mac.discord.unknown = .notAllowed
        mac.wait(10)
        #expect(mac.logic!.status(isAllowed: false).message == .needsPermission)
        let checks = mac.checks
        mac.wait(600)
        #expect(mac.checks == checks)
    }

    @Test mutating func aPressThatDiscordIgnoresIsAnError() {
        mac.discord.isDeaf = true
        mac.claudeStarts()
        mac.wait(2)
        #expect(message == .failed(.pressIgnored))
        mac.discord.isDeaf = false
        mac.wait(15)
        #expect(message == .keepsSoundOff)
    }

    @Test mutating func headphonesThatDoNotComeBackAreAnError() {
        mac.claudeStarts()
        mac.wait(5)
        #expect(message == .keepsSoundOff)
        mac.discord.unknown = .discordNotAnswering
        mac.wait(5)
        #expect(message == .keepsSoundOff, "nothing has to be pressed yet")
        mac.claudeStops()
        mac.wait(5)
        #expect(message == .cannotBringSoundBack(.discordNotAnswering))
        mac.discord.unknown = nil
        mac.wait(2)
        #expect(message == .waiting)
        #expect(mac.isAsTheOwnerLeftIt)
    }

    /// Discord tells nothing about the disk, so only the next dictation can end this one.
    @Test mutating func aFullDiskIsAnErrorUntilTheNextDictation() {
        mac.diskIsFull = true
        mac.dictate(seconds: 5)
        mac.wait(60)
        #expect(message == .failed(.markNotSaved))
        #expect(mac.checks == 0)
        mac.diskIsFull = false
        mac.dictate(seconds: 5)
        mac.wait(5)
        #expect(message == .waiting)
    }

    @Test mutating func aQuitDoesNotWaitForTheCheck() {
        mac.discord.unknown = .buttonsNotVisible
        mac.dictate(seconds: 5)
        mac.wait(12)
        mac.quitTysha()
        #expect(!mac.isRunning)
    }
}
