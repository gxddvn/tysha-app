/// What the owner sees in the menu bar and in the menu. The words for it are in `Texts`.
public struct Status: Equatable, Sendable {
    /// The icon in the menu bar, the colour of the menu and the face of the cat.
    public enum Mood: CaseIterable, Sendable {
        case active
        /// The headphones are off because of Tysha.
        case soundOff
        case paused
        case noPermission
        case error
    }

    /// What exactly the cat says.
    public enum Message: Equatable, Sendable {
        case waiting
        case leavesDictationAlone
        case keepsSoundOff
        case bringsSoundBack
        case sleeps
        case sleepsWithoutPermission
        case needsPermission
        case needsPermissionToBringSoundBack
        case failed(Trouble)
        case cannotBringSoundBack(Trouble)
    }

    public let message: Message
    public let isPaused: Bool
    /// Without it Tysha cannot press anything.
    public let isAllowed: Bool

    public var mood: Mood {
        switch message {
        case .waiting, .leavesDictationAlone: .active
        case .keepsSoundOff, .bringsSoundBack: .soundOff
        case .sleeps, .sleepsWithoutPermission: .paused
        case .needsPermission, .needsPermissionToBringSoundBack: .noPermission
        case .failed, .cannotBringSoundBack: .error
        }
    }
}

extension DictationLogic {
    /// Headphones that are still off come first: the owner must not think that everything is as they left it.
    /// Then the pause, because while it lasts nothing else is needed.
    /// - Parameter isAllowed: whether Tysha has the Accessibility permission.
    /// - Parameter isMicrophoneVisible: whether macOS tells who is using the microphone.
    /// - Parameter before: what the cat says now. It stays while Discord is being asked for the first time in a
    ///   dictation: that takes a moment, and any other answer would only flash.
    public func status(isAllowed: Bool, isMicrophoneVisible: Bool = true, before: Status.Message? = nil) -> Status {
        let message: Status.Message =
            if isTurnedOffByTysha {
                if !isAllowed {
                    .needsPermissionToBringSoundBack
                } else if let trouble {
                    phase == .turningOn ? .cannotBringSoundBack(trouble) : .failed(trouble)
                } else {
                    phase == .turningOn ? .bringsSoundBack : .keepsSoundOff
                }
            } else if isPaused {
                isAllowed ? .sleeps : .sleepsWithoutPermission
            } else if !isAllowed {
                .needsPermission
            } else if !isMicrophoneVisible {
                .failed(.microphoneNotVisible)
            } else if let trouble {
                .failed(trouble)
            } else {
                switch phase {
                case .idle: .waiting
                case .turningOff where isFirstTry: before ?? .waiting
                default: .leavesDictationAlone
                }
            }
        return Status(message: message, isPaused: isPaused, isAllowed: isAllowed)
    }
}
