public enum HeadphonesCommand: Equatable, Sendable {
    case turnOff
    case turnOn
}

public enum HeadphonesDecision: Equatable, Sendable {
    case press
    case leaveAlone(LeaveAloneReason)
}

public enum LeaveAloneReason: Equatable, Sendable {
    case alreadySo
    /// Only for `turnOff`: nobody is heard, so there is nothing to turn off.
    case notInVoice
    case unknown(UnknownReason)
    /// Only for `turnOff`: after a crash nobody would know that Tysha did it.
    case markNotSaved
}

/// How a command ended.
public enum HeadphonesResult: Equatable, Sendable {
    /// Tysha pressed the button and Discord has switched.
    case switched(afterMilliseconds: Int)
    /// Nothing was pressed.
    case leftAlone(LeaveAloneReason)
    /// The button was pressed, but Discord has not shown the change. The headphones may be in either state.
    case notConfirmed(HeadphonesState)
}

extension HeadphonesCommand {
    public var wantedState: HeadphonesState {
        self == .turnOff ? .off : .on
    }

    /// The button is a toggle: a press in the wrong state does the opposite of what is wanted.
    public func decision(for reading: DiscordReading) -> HeadphonesDecision {
        if case .unknown(let reason) = reading.headphones { return .leaveAlone(.unknown(reason)) }
        if reading.headphones == wantedState { return .leaveAlone(.alreadySo) }
        // Turning on works outside a channel too: the owner may have left it during the dictation.
        if self == .turnOff, reading.isInVoice != true { return .leaveAlone(.notInVoice) }
        return .press
    }

    /// Whether Discord has switched, judging by the headphones button right after a press.
    /// The red look comes from Discord itself, the rest may be ahead of it.
    public func isConfirmed(by headphones: ButtonSigns) -> Bool {
        headphones == ButtonSigns(isPressed: self == .turnOff, isRed: self == .turnOff)
    }
}

extension LeaveAloneReason: CustomStringConvertible {
    public var description: String {
        switch self {
        case .alreadySo: "already so"
        case .notInVoice: "not in voice"
        case .unknown(let reason): "state unknown: \(reason)"
        case .markNotSaved: "cannot save the mark on the disk"
        }
    }
}

extension HeadphonesResult: CustomStringConvertible {
    public var description: String {
        switch self {
        case .switched(let milliseconds): "done, Discord switched in \(milliseconds) ms"
        case .leftAlone(let reason): "nothing pressed, \(reason)"
        case .notConfirmed(let state): "pressed, but Discord did not confirm, now \(state)"
        }
    }
}
