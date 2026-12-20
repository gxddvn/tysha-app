import Foundation

/// Where everything of the installed Tysha is. `scripts/tysha.sh status` looks in the same places.
public struct Places: Sendable {
    /// The folder of this user and not of the whole Mac: the job of `launchd` is only theirs too, and nobody has to ask
    /// for the password of an administrator.
    public let app: URL
    /// Inside the app.
    public let program: URL
    /// Tells `launchd` to start Tysha at login and after a crash.
    public let agent: URL
    public let log: URL
    public let oldLog: URL
    /// The marks of Tysha.
    public let folder: URL
    /// The language and the theme of the menu, and where the icon stands in the menu bar: that macOS saves by itself.
    public let preferences: URL

    private let label: String

    public init(home: URL, settings: Settings) {
        let name = settings.name
        let library = home.appending(path: "Library")
        app = home.appending(path: "Applications/\(name).app")
        program = app.appending(path: "Contents/MacOS/\(name)")
        agent = library.appending(path: "LaunchAgents/\(settings.bundleID).plist")
        log = library.appending(path: "Logs/\(name).log")
        oldLog = library.appending(path: "Logs/\(name).old.log")
        folder = library.appending(path: "Application Support/\(settings.folderName)")
        preferences = library.appending(path: "Preferences/\(settings.bundleID).plist")
        label = settings.bundleID
    }

    /// All that an installed Tysha leaves on the disk.
    public var all: [URL] { [agent, app, folder, log, oldLog, preferences] }

    /// What is written in `agent`.
    public func agentContents() throws -> Data {
        let job: [String: Any] = [
            "Label": label,
            "AssociatedBundleIdentifiers": label,
            "ProgramArguments": [program.path],
            "RunAtLoad": true,
            // Start it again only after a failure: an ordinary stop ends with the status 0.
            "KeepAlive": ["SuccessfulExit": false],
            // Otherwise launchd holds back its processor time.
            "ProcessType": "Interactive",
            // By default launchd kills it after 5 s, and a slow Discord may need more to put the headphones back.
            "ExitTimeOut": 10,
            "StandardOutPath": log.path,
            "StandardErrorPath": log.path,
        ]
        return try PropertyListSerialization.data(fromPropertyList: job, format: .xml, options: 0)
    }
}
