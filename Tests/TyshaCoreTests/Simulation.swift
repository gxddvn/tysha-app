import Testing
import TyshaCore

/// Discord with two buttons and an owner who presses them.
struct PretendDiscord {
    private(set) var headphonesAreOff = false
    /// What the owner has chosen for the headphones. In the end it must be so, whatever Tysha did in between.
    private(set) var ownerWantsThemOff = false
    var microphoneIsOffByHand = false
    var isInVoice = true
    /// While it is not `nil`, Tysha cannot tell the state.
    var unknown: UnknownReason?
    /// Presses go nowhere until it is set back.
    var isDeaf = false
    private(set) var pressesByTysha = 0

    mutating func ownerPressesHeadphones() {
        headphonesAreOff.toggle()
        ownerWantsThemOff = headphonesAreOff
    }

    mutating func pressByTysha() {
        pressesByTysha += 1
        if !isDeaf { headphonesAreOff.toggle() }
    }

    /// The same two switches that the real window shows.
    var reading: DiscordReading {
        if let unknown { return DiscordReading(unknown: unknown) }
        let microphoneIsOff = headphonesAreOff || microphoneIsOffByHand
        return DiscordReading(
            buttons: [
                ButtonSigns(isPressed: microphoneIsOff, isRed: microphoneIsOff),
                ButtonSigns(isPressed: headphonesAreOff, isRed: headphonesAreOff),
            ],
            isInVoice: isInVoice)
    }
}

/// Claude, Discord, the disk and Tysha itself, with a clock that goes only when a test says so.
/// Tysha here is the real logic with the real decision about a press. Only the waiting is pretended.
struct Simulation {
    enum CrashPoint: CaseIterable {
        case beforeMark, beforePress, afterPress
    }

    var discord = PretendDiscord()
    /// When the mark on the disk was saved, `nil` when there is none.
    private(set) var markSavedAt: Double?
    /// The other file: the owner has paused Tysha.
    private(set) var isPausedOnDisk = false
    var diskIsFull = false
    /// How often Tysha has looked whether its trouble is over.
    private(set) var checks = 0
    /// Every message the owner has seen, one after another, as `DictationDriver` shows them.
    private(set) var shown: [Status.Message] = []
    /// Where Tysha crashes the next time it is about to press.
    var crashPoint: CrashPoint?
    private(set) var logic: DictationLogic?

    private(set) var now = 1000.0
    private var claudeIsListening = false
    /// The real ones usually take about as long, and up to a few seconds when Discord is slow.
    var stepSeconds = 0.1
    private var stepGoingOn: (step: DictationLogic.Step, endsAt: Double)?

    var isRunning: Bool { logic != nil }
    var phase: DictationLogic.Phase? { logic?.phase }

    /// What the owner sees in the end: everything is as they left it, and nothing is left on the disk.
    var isAsTheOwnerLeftIt: Bool {
        discord.headphonesAreOff == discord.ownerWantsThemOff && markSavedAt == nil
    }

    // MARK: - What happens

    mutating func launchTysha() {
        let age = markSavedAt.map { now - $0 }
        var logic = DictationLogic(settings: Settings(), markAgeSeconds: age, isPaused: isPausedOnDisk, at: now)
        if !logic.isTurnedOffByTysha { markSavedAt = nil }
        if claudeIsListening { logic.claude(.started, at: now) }
        self.logic = logic
        wait(0)
    }

    mutating func killTysha() {
        logic = nil
        stepGoingOn = nil
    }

    mutating func quitTysha() {
        logic?.quit()
        wait(5)
    }

    mutating func pauseTysha() {
        isPausedOnDisk = true
        logic?.pause(at: now)
        wait(0)
    }

    mutating func resumeTysha() {
        isPausedOnDisk = false
        logic?.resume(at: now)
        wait(0)
    }

    mutating func claudeStarts() {
        claudeIsListening = true
        logic?.claude(.started, at: now)
        wait(0)
    }

    mutating func claudeStops() {
        claudeIsListening = false
        logic?.claude(.stopped, at: now)
        wait(0)
    }

    mutating func dictate(seconds: Double) {
        claudeStarts()
        wait(seconds)
        claudeStops()
    }

    mutating func clockJumps(_ seconds: Double) {
        markSavedAt = markSavedAt.map { $0 - seconds }
    }

    /// Does the same as `DictationDriver`: one step at a time, and the mark goes away only between steps.
    mutating func wait(_ seconds: Double) {
        let end = now + seconds
        while logic != nil {
            if let (step, endsAt) = stepGoingOn {
                guard endsAt <= end else { break }
                now = max(now, endsAt)
                stepGoingOn = nil
                finish(step)
                continue
            }
            let step = logic!.nextStep(at: now)
            show()
            if case .wait(let time) = step {
                guard time <= end else { break }
                #expect(time > now, "Tysha would never wake up")
                now = max(now + 0.001, time)
            } else if step == .rest {
                break
            } else if step == .quit {
                logic = nil
            } else {
                stepGoingOn = (step, now + stepSeconds)
            }
        }
        now = max(now, end)
    }

    private mutating func show() {
        guard let message = logic?.status(isAllowed: true, before: shown.last).message else { return }
        if message != shown.last { shown.append(message) }
    }

    // MARK: - What Tysha does

    private mutating func finish(_ step: DictationLogic.Step) {
        switch step {
        case .turnOff:
            guard let result = carryOut(.turnOff) else { return }
            logic?.turnedOff(result, at: now)
        case .turnOn:
            guard let result = carryOut(.turnOn) else { return }
            logic?.turnedOn(result, at: now)
        case .check:
            checks += 1
            logic?.checked(discord.reading.headphones, at: now)
        default:
            let headphones = discord.reading.headphones
            logic?.looked(headphones, at: now)
            if headphones == .off, logic?.isTurnedOffByTysha == true { markSavedAt = now }
        }
        if logic?.isTurnedOffByTysha == false { markSavedAt = nil }
    }

    /// - Returns: `nil` when Tysha has crashed.
    private mutating func carryOut(_ command: HeadphonesCommand) -> HeadphonesResult? {
        if case .leaveAlone(let reason) = command.decision(for: discord.reading) { return .leftAlone(reason) }
        if crash(at: .beforeMark) { return nil }
        if command == .turnOff {
            if diskIsFull { return .leftAlone(.markNotSaved) }
            markSavedAt = now
        }
        if crash(at: .beforePress) { return nil }
        discord.pressByTysha()
        if crash(at: .afterPress) { return nil }
        let state = discord.reading.headphones
        return state == command.wantedState ? .switched(afterMilliseconds: 30) : .notConfirmed(state)
    }

    private mutating func crash(at point: CrashPoint) -> Bool {
        guard crashPoint == point else { return false }
        crashPoint = nil
        killTysha()
        return true
    }
}

/// Arguments for a test that tries every moment.
func moments(_ first: Double, _ last: Double, every step: Double) -> [Double] {
    Array(stride(from: first, through: last, by: step))
}
