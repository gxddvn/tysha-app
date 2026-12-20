public enum HeadphonesState: Equatable, Sendable {
    case on
    /// Nobody is heard, and Discord keeps the microphone off as well.
    case off
    case unknown(UnknownReason)
}

/// Why Tysha cannot tell the state. In all these cases it presses nothing.
public enum UnknownReason: Equatable, Sendable {
    case discordNotRunning
    /// macOS does not allow Tysha to use Accessibility.
    case notAllowed
    case screenLocked
    case discordNotAnswering
    /// Discord has not shown its window since it started, is still starting, or looks different after an update.
    case buttonsNotVisible
    /// The panel is there, but not with the two buttons Tysha expects.
    case buttonsNotRecognized
    case signsDisagree
}

/// What one button of the panel shows. Pressed means that it has turned its microphone or headphones off.
public struct ButtonSigns: Equatable, Sendable {
    /// `nil` when it could not be read.
    public var isPressed: Bool?
    public var isRed: Bool

    public init(isPressed: Bool?, isRed: Bool) {
        self.isPressed = isPressed
        self.isRed = isRed
    }
}

/// Everything Tysha knows about Discord at one moment.
public struct DiscordReading: Equatable, Sendable {
    public let headphones: HeadphonesState
    /// `nil` when unknown, the same for `isInVoice`.
    public let isMicrophoneOff: Bool?
    public let isInVoice: Bool?

    public init(unknown reason: UnknownReason) {
        headphones = .unknown(reason)
        isMicrophoneOff = nil
        isInVoice = nil
    }

    /// - Parameter buttons: the switches of the panel in their order.
    public init(buttons: [ButtonSigns], isInVoice: Bool) {
        self.isInVoice = isInVoice
        guard buttons.count == 2, let microphoneIsOff = buttons[0].isPressed, let isPressed = buttons[1].isPressed
        else {
            headphones = .unknown(.buttonsNotRecognized)
            isMicrophoneOff = nil
            return
        }
        isMicrophoneOff = microphoneIsOff
        // Right after a press the button changes by itself, before Discord does anything. So "off" needs a second
        // sign that comes from Discord: the red look, or the microphone, which goes off with the headphones.
        // The microphone is enough: if an update renames the red look, Tysha can still undo what it did.
        headphones = switch (isPressed, buttons[1].isRed) {
        case (false, false): .on
        case (true, true): .off
        case (true, false) where microphoneIsOff: .off
        default: .unknown(.signsDisagree)
        }
    }
}

extension UnknownReason: CustomStringConvertible {
    public var description: String {
        switch self {
        case .discordNotRunning: "Discord is not running"
        case .notAllowed: "no Accessibility permission"
        case .screenLocked: "the screen is locked"
        case .discordNotAnswering: "Discord does not answer"
        case .buttonsNotVisible: "the buttons are not visible"
        case .buttonsNotRecognized: "the buttons are not the expected ones"
        case .signsDisagree: "the signs of the button disagree"
        }
    }
}

extension HeadphonesState: CustomStringConvertible {
    public var description: String {
        switch self {
        case .on: "headphones on"
        case .off: "headphones off"
        case .unknown(let reason): "headphones unknown: \(reason)"
        }
    }
}

extension DiscordReading: CustomStringConvertible {
    public var description: String {
        var parts = ["\(headphones)"]
        if let isMicrophoneOff { parts.append("microphone \(isMicrophoneOff ? "off" : "on")") }
        if let isInVoice { parts.append(isInVoice ? "in voice" : "not in voice") }
        return parts.joined(separator: ", ")
    }
}
