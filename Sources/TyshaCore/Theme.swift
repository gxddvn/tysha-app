/// Whether the menu is light or dark.
public enum Theme: String, CaseIterable, Sendable {
    case light, dark

    public var other: Theme { self == .light ? .dark : .light }
}

/// What the owner has chosen with the small button in the menu. Until then the menu looks like macOS.
public struct ThemeChoice: Equatable, Sendable {
    /// `nil`: as macOS, also when that changes in the evening.
    public private(set) var chosen: Theme?

    /// - Parameter saved: what an earlier run has saved, `nil` when the owner has not chosen.
    public init(saved: String?) {
        chosen = saved.flatMap(Theme.init)
    }

    public func theme(system: Theme) -> Theme { chosen ?? system }

    /// Changes what the owner sees. Back at the theme of macOS the menu follows macOS again: the button has only two
    /// pictures, and otherwise there would be no way back.
    public mutating func toggle(system: Theme) {
        let next = theme(system: system).other
        chosen = next == system ? nil : next
    }
}
