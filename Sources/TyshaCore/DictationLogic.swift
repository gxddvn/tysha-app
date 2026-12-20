/// Decides when to turn the headphones in Discord off and when to put them back.
///
/// It never waits and knows nothing about macOS. The program tells it what has happened, asks for the next step,
/// carries it out and tells how it ended, strictly one step at a time. The microphone may change in the middle of a step.
/// All times are seconds of one clock that only goes forward.
public struct DictationLogic: Sendable {
    public enum Step: Equatable, Sendable {
        /// Nothing to do until Claude starts listening.
        case rest
        case wait(until: Double)
        case turnOff
        /// Has the owner turned the headphones on?
        case look
        /// Is the trouble over? Only a look, between dictations and only while there is trouble.
        case check
        case turnOn
        case quit
    }

    public enum Phase: Equatable, Sendable {
        case idle
        /// Claude is listening, but the headphones are not off yet.
        case turningOff
        /// Tysha has turned them off.
        case keepingOff
        /// What the owner has chosen stays until the dictation ends.
        case handsOff
        /// The dictation is over, but the headphones are not back yet.
        case turningOn
    }

    public private(set) var phase: Phase
    /// Whether the headphones are off, or may be off, because of Tysha. The mark on the disk says the same.
    public private(set) var isTurnedOffByTysha: Bool
    /// The owner has paused Tysha: it turns nothing off until they resume it, but still puts back what it has turned off.
    public private(set) var isPaused: Bool
    /// Why the last try has failed, `nil` when it went well or nothing was wrong.
    public private(set) var trouble: Trouble?
    /// In `turningOff`: the first try has no answer yet, so nobody knows whether the headphones will go off.
    public private(set) var isFirstTry = false

    private enum Quitting {
        case no, afterOneTry, now
    }

    private let settings: Settings
    private var quitting = Quitting.no
    private var isListening = false
    /// When Claude stopped listening, while it may still be only a pause.
    private var silentSince: Double?
    private var nextTry: Double
    /// After a press that was not confirmed Discord may go on showing the old state and switch a moment later.
    /// Until this time its state means nothing, even if a new dictation starts.
    private var nextPress: Double

    /// - Parameter markAgeSeconds: how long ago the previous run saw the headphones that it had turned off,
    ///   `nil` when it has left no mark. Negative when the clock of the Mac was moved back.
    /// - Parameter isPaused: whether the owner has paused an earlier run and has not resumed it.
    public init(settings: Settings, markAgeSeconds: Double?, isPaused: Bool = false, at now: Double) {
        self.settings = settings
        self.isPaused = isPaused
        // Nobody watched since then. After a long time they may be off because the owner wants it.
        isTurnedOffByTysha = markAgeSeconds.map { abs($0) <= settings.oldestMarkSeconds } ?? false
        phase = isTurnedOffByTysha ? .turningOn : .idle
        nextTry = now
        nextPress = now
    }

    // MARK: - What to do

    public mutating func nextStep(at now: Double) -> Step {
        if quitting != .no { return isTurnedOffByTysha && quitting == .afterOneTry ? .turnOn : .quit }
        endDictationIfSilent(at: now)
        let end = silentSince.map { $0 + settings.pauseSeconds }
        let press = max(nextTry, nextPress)
        switch phase {
        case .idle:
            guard !isPaused, let trouble, trouble.isSeenInDiscord else { return .rest }
            return now >= nextTry ? .check : .wait(until: nextTry)
        case .handsOff: return end.map(Step.wait) ?? .rest
        case .turningOff:
            // Not in a pause: perhaps the dictation is already over.
            if let end { return .wait(until: end) }
            return now >= press ? .turnOff : .wait(until: press)
        case .keepingOff: return now >= nextTry ? .look : .wait(until: min(nextTry, end ?? nextTry))
        case .turningOn: return now >= press ? .turnOn : .wait(until: press)
        }
    }

    // MARK: - What has happened

    public mutating func claude(_ change: ListeningChange, at now: Double) {
        endDictationIfSilent(at: now)
        switch change {
        case .started:
            isListening = true
            silentSince = nil
            if !isPaused, phase == .idle || phase == .turningOn {
                startTurningOff(at: now)
            }
        case .stopped:
            isListening = false
            silentSince = now
        }
    }

    /// Puts the headphones back even in the middle of a dictation: after it nobody would.
    public mutating func pause(at now: Double) {
        guard !isPaused else { return }
        isPaused = true
        leaveTheDictation(at: now)
    }

    /// A dictation that is going on counts as one that starts now.
    public mutating func resume(at now: Double) {
        guard isPaused else { return }
        isPaused = false
        guard isListening else { return }
        startTurningOff(at: now)
    }

    /// Tysha is being stopped. It puts the headphones back even in the middle of a dictation, because there will be
    /// nobody to do it later. If one try is not enough, the next run goes on.
    public mutating func quit() {
        quitting = .afterOneTry
    }

    public mutating func turnedOff(_ result: HeadphonesResult, at now: Double) {
        nextTry = now + settings.lookIntervalSeconds
        isFirstTry = false
        learn(from: result)
        switch result {
        case .switched:
            isTurnedOffByTysha = true
            phase = .keepingOff
        case .leftAlone(.alreadySo):
            // Off since the last dictation or the last run, or else it was the owner.
            phase = isTurnedOffByTysha ? .keepingOff : .handsOff
        case .leftAlone(.notInVoice):
            // They are on, so there is nothing to put back any more. The owner may still enter a channel.
            isTurnedOffByTysha = false
        case .leftAlone(.unknown), .leftAlone(.markNotSaved):
            break
        case .notConfirmed:
            isTurnedOffByTysha = true
            nextPress = now + settings.pressAgainSeconds
        }
        // The owner has paused Tysha while the button was being pressed.
        if isPaused { leaveTheDictation(at: now) }
    }

    public mutating func looked(_ headphones: HeadphonesState, at now: Double) {
        // A new dictation may have started meanwhile, and that one decides for itself.
        guard phase == .keepingOff else { return }
        nextTry = now + settings.lookIntervalSeconds
        guard headphones == .on else { return }
        isTurnedOffByTysha = false
        phase = .handsOff
    }

    public mutating func turnedOn(_ result: HeadphonesResult, at now: Double) {
        if quitting != .no { quitting = .now }
        learn(from: result)
        switch result {
        case .switched, .leftAlone(.alreadySo):
            isTurnedOffByTysha = false
            // Otherwise a new dictation has started meanwhile, and they have to go off again.
            if phase == .turningOn { phase = .idle }
        case .leftAlone:
            nextTry = now + settings.lookIntervalSeconds
        case .notConfirmed:
            nextPress = now + settings.pressAgainSeconds
        }
    }

    public mutating func checked(_ headphones: HeadphonesState, at now: Double) {
        // A new dictation may have started meanwhile, and that one finds out for itself.
        guard phase == .idle else { return }
        nextTry = now + settings.checkIntervalSeconds
        if case .unknown(let reason) = headphones { learn(from: reason) } else { trouble = nil }
    }

    private mutating func learn(from result: HeadphonesResult) {
        switch result {
        case .switched, .leftAlone(.alreadySo), .leftAlone(.notInVoice): trouble = nil
        case .leftAlone(.unknown(let reason)): learn(from: reason)
        case .leftAlone(.markNotSaved): trouble = .markNotSaved
        case .notConfirmed: trouble = .pressIgnored
        }
    }

    private mutating func learn(from reason: UnknownReason) {
        // Behind a locked screen nothing can be seen, so what was known before still counts.
        if reason != .screenLocked { trouble = Trouble(reason) }
    }

    private mutating func startTurningOff(at now: Double) {
        phase = .turningOff
        nextTry = now
        isFirstTry = true
    }

    private mutating func endDictationIfSilent(at now: Double) {
        guard let silentSince, now >= silentSince + settings.pauseSeconds else { return }
        self.silentSince = nil
        leaveTheDictation(at: now)
    }

    private mutating func leaveTheDictation(at now: Double) {
        phase = isTurnedOffByTysha ? .turningOn : .idle
        nextTry = now
    }
}
