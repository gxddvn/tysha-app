/// Everything that may need changing without touching the logic. The only place for such values.
public struct Settings: Sendable {
    /// Claude uses the microphone from a helper process, so every process whose bundle ID starts with this counts.
    public var claudeBundleIDPrefix = "com.anthropic.claudefordesktop"

    /// How often to look at the microphone in case Core Audio sent no event.
    public var pollIntervalSeconds = 1.0

    /// How often to look whether the owner has given or taken away the Accessibility permission. One look takes about
    /// 20 ms. This is only for the log: before it asks Discord anything, Tysha looks anyway.
    public var permissionIntervalSeconds = 5.0

    public var discord = Discord()

    public init() {}

    public func isClaude(_ bundleID: String) -> Bool {
        bundleID.hasPrefix(claudeBundleIDPrefix)
    }

    /// What Tysha knows about Discord. Seen in versions 0.0.421 and 0.0.429, another update may change any of it.
    /// Class names there end with random letters, so only their beginnings are used.
    public struct Discord: Sendable {
        public var bundleID = "com.hnc.Discord"

        /// The bottom-left panel: voice connection, microphone and headphones.
        public var panelClassPrefix = "panels_"
        /// The look of a button that has turned something off.
        public var redClassPrefix = "redGlow"
        /// In the panel only while the owner is in a voice channel or is connecting to one.
        public var voiceClassPrefix = "rtcConnectionStatus"
        /// Parts of the window that Tysha never looks into.
        public var chatClassPrefixes = ["chat_", "chatContent", "messagesWrapper"]
        /// The whole window has about 450 elements. Behind a locked screen macOS gives an endless one.
        public var maximumElements = 5000

        /// How long Discord needs to show the real state of a window that is not visible.
        public var refreshSeconds = 0.05
        /// How long to wait until Discord shows that it has switched. It took 12–50 ms.
        public var confirmSeconds = 1.0
        /// How long one question to Discord may take.
        public var answerSeconds = 1.0
        /// How often to look for a new Discord process.
        public var readyIntervalSeconds = 2.0
        /// How long to wait for the buttons before asking for them again. They took 1–5 s.
        public var askAgainSeconds = 10.0

        public init() {}
    }
}
