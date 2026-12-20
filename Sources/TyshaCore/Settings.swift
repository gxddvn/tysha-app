/// Everything that may need changing without touching the logic. The only place for such values.
public struct Settings: Sendable {
    /// The app, its program and its log are called so. `scripts/make-app.sh` and `scripts/tysha.sh` have both too.
    public var name = "Tysha"
    /// The permission belongs to it, and the job of `launchd` has the same name.
    public var bundleID = "dev.tysha.app"

    /// Claude uses the microphone from a helper process, so every process whose bundle ID starts with this counts.
    public var claudeBundleIDPrefix = "com.anthropic.claudefordesktop"

    /// How often to look at the microphone in case Core Audio sent no event.
    public var pollIntervalSeconds = 1.0

    /// How often to look whether the owner has given or taken away the Accessibility permission. One look takes about
    /// 20 ms. This is only for the log: before it asks Discord anything, Tysha looks anyway.
    public var permissionIntervalSeconds = 5.0

    /// How long Claude must be silent before the dictation counts as over. At the start of a dictation the microphone may
    /// go away for 75 ms, and the shortest pause between two dictations in a row was 0.68 s.
    public var pauseSeconds = 1.5
    /// How often to look at Discord while the headphones are off because of Tysha, and to try again while its state is
    /// unknown.
    public var lookIntervalSeconds = 1.0
    /// How often to look whether the trouble is over, between dictations and only while there is trouble.
    public var checkIntervalSeconds = 5.0
    /// How long to wait after a press that Discord did not confirm: a slow Discord may still carry it out.
    public var pressAgainSeconds = 10.0
    /// If Tysha has not been running for longer than this, it no longer knows who has turned the headphones off.
    public var oldestMarkSeconds = 600.0

    /// Where the icon stands until the owner moves it: the distance from the right edge of the screen. On a MacBook with a
    /// full menu bar the usual place of a new icon is behind the notch, where nobody sees it.
    public var menuBarPlace = 450.0

    /// The folder in Application Support where Tysha keeps its marks.
    public var folderName = "Tysha"
    /// When the log gets larger, it becomes the old one and a new one begins, so there are at most two of this size.
    /// One dictation takes about 300 bytes.
    public var largestLogBytes = 1_000_000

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
