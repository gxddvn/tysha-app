public enum PermissionChange: Equatable, Sendable {
    /// Tysha started without the permission.
    case missing
    case given
    /// The owner, or macOS, has taken it away while Tysha is running.
    case takenAway
}

/// Turns repeated answers about the Accessibility permission into the moments when there is something to say.
public struct PermissionTracker: Sendable {
    /// `nil` before the first answer.
    public private(set) var isAllowed: Bool?

    public init() {}

    /// - Parameter isAllowedNow: `nil` when it could not be found out. That changes nothing.
    /// - Returns: `nil` when nothing changed. The first answer always tells something.
    public mutating func update(isAllowed isAllowedNow: Bool?) -> PermissionChange? {
        guard let isAllowedNow, isAllowedNow != isAllowed else { return nil }
        defer { isAllowed = isAllowedNow }
        if isAllowedNow { return .given }
        return isAllowed == nil ? .missing : .takenAway
    }
}

extension PermissionChange {
    /// - Parameter belongsToTysha: macOS gives the permission to the program that starts Tysha,
    ///   so from a terminal it would be the terminal's, and there is no Tysha to turn on in the settings.
    public func message(belongsToTysha: Bool) -> String {
        let whatToDo =
            belongsToTysha
            ? "turn on Tysha in System Settings → Privacy & Security → Accessibility. Tysha will notice by itself"
            : "Tysha was started from another program, and the permission would be that program's. "
                + "Build the app with scripts/make-app.sh and start it with: open -n build/Tysha.app"
        return switch self {
        case .given: "Accessibility permission: yes"
        case .missing: "Accessibility permission: no, so Tysha cannot press anything in Discord. What to do: \(whatToDo)"
        case .takenAway: "Accessibility permission: taken away, Tysha will press nothing. To go on: \(whatToDo)"
            + (belongsToTysha ? ". If it is not in the list, start it again" : "")
        }
    }
}
