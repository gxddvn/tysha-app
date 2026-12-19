/// Everything that may need changing without touching the logic. The only place for such values.
public struct Settings: Sendable {
    /// Claude uses the microphone from a helper process, so every process whose bundle ID starts with this counts.
    public var claudeBundleIDPrefix = "com.anthropic.claudefordesktop"

    /// How often to look at the microphone in case Core Audio sent no event.
    public var pollIntervalSeconds = 1.0

    public init() {}

    public func isClaude(_ bundleID: String) -> Bool {
        bundleID.hasPrefix(claudeBundleIDPrefix)
    }
}
