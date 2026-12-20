/// Something that Tysha had to do and could not, and that will hardly pass by itself. The owner sees it as an error.
///
/// A closed Discord, a locked screen or an owner outside a voice channel are not trouble. Neither is a missing
/// permission: the owner sees that separately.
public enum Trouble: CaseIterable, Equatable, Sendable {
    case buttonsNotVisible
    /// They are there, but do not look or behave the way Tysha knows.
    case buttonsStrange
    case discordNotAnswering
    /// Tysha has pressed the button, and Discord has not shown any change.
    case pressIgnored
    /// Without the mark nobody would put the headphones back after a crash, so Tysha does not turn them off.
    case markNotSaved
    /// macOS does not tell who is using the microphone, so Tysha cannot notice a dictation.
    case microphoneNotVisible

    /// - Returns: `nil` when this is nothing to worry about.
    public init?(_ reason: UnknownReason) {
        switch reason {
        case .buttonsNotVisible: self = .buttonsNotVisible
        case .buttonsNotRecognized, .signsDisagree: self = .buttonsStrange
        case .discordNotAnswering: self = .discordNotAnswering
        case .discordNotRunning, .notAllowed, .screenLocked: return nil
        }
    }

    /// Whether a look at Discord can tell that it is over.
    var isSeenInDiscord: Bool {
        switch self {
        case .buttonsNotVisible, .buttonsStrange, .discordNotAnswering, .pressIgnored: true
        case .markNotSaved, .microphoneNotVisible: false
        }
    }
}
