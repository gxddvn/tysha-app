public enum ListeningChange: Equatable, Sendable {
    case started
    case stopped
}

/// Turns what macOS says about Claude's separate processes into one answer: is Claude listening.
///
/// Changes are reported as they come. A microphone that blinks at the start of a dictation
/// gives `started`, `stopped`, `started`: waiting it out is not this type's job.
public struct ListeningTracker: Sendable {
    public private(set) var isListening = false

    public init() {}

    /// - Parameter microphoneUse: one value for each Claude process that exists now: whether it uses
    ///   the microphone, `nil` when macOS could not tell. A process that has quit is simply not here.
    /// - Returns: `nil` when nothing changed.
    public mutating func update(microphoneUse: [Bool?]) -> ListeningChange? {
        let isListeningNow: Bool
        if microphoneUse.contains(true) {
            isListeningNow = true
        } else if microphoneUse.contains(nil) {
            return nil  // Not a reason to end a dictation: the next look will tell.
        } else {
            isListeningNow = false
        }
        guard isListeningNow != isListening else { return nil }
        isListening = isListeningNow
        return isListeningNow ? .started : .stopped
    }
}
