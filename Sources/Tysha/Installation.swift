import Foundation
import TyshaCore

/// Puts Tysha in its place, has `launchd` run it, and takes it away again.
///
/// Both ways of installing end here, the window of an opened copy and `scripts/tysha.sh`, so they cannot drift apart.
/// Everything takes its time, up to half a minute when Discord is slow, and must not run in the Tysha that turns off
/// the headphones: it would have to stop itself.
struct Installation {
    private let settings: Settings
    let places: Places
    private let domain = "gui/\(getuid())"
    private var job: String { "\(domain)/\(settings.bundleID)" }

    init(settings: Settings = Settings()) {
        self.settings = settings
        places = Places(home: .homeDirectory, settings: settings)
    }

    /// `nil` when none is installed or what is there cannot be read.
    var installedVersion: String? {
        let info = NSDictionary(contentsOf: places.app.appending(path: "Contents/Info.plist"))
        return info?["CFBundleShortVersionString"] as? String
    }

    var startsAtLogin: Bool { FileManager.default.fileExists(atPath: places.agent.path) }

    var isRunning: Bool { OwnFolder.isTaken(settings: settings) }

    /// Installs the app that this program belongs to, also over another version.
    func install() throws {
        let opened = Bundle.main.bundleURL
        guard Bundle.main.bundleIdentifier == settings.bundleID, opened.pathExtension == "app" else {
            throw InstallationProblem.notAnApp
        }
        // Everything that may fail comes before the stop: then the installed version just goes on.
        for place in [places.app, places.agent, places.log] {
            try FileManager.default.createDirectory(
                at: place.deletingLastPathComponent(), withIntermediateDirectories: true)
        }
        let isInItsPlace = opened.resolvingSymlinksInPath().path == places.app.resolvingSymlinksInPath().path
        let newApp = places.app.appendingPathExtension("new")
        let newAgent = places.agent.appendingPathExtension("new")
        defer { for new in [newApp, newAgent] { try? FileManager.default.removeItem(at: new) } }
        if !isInItsPlace {
            try? FileManager.default.removeItem(at: newApp)
            try FileManager.default.copyItem(at: opened, to: newApp)
        }
        forgetDownload(isInItsPlace ? places.app : newApp)
        try places.agentContents().write(to: newAgent)

        try stop()
        do {
            if !isInItsPlace { try put(newApp, inPlaceOf: places.app) }
            try put(newAgent, inPlaceOf: places.agent)
        } catch {
            _ = start()  // Whatever is in its place now has to go on.
            throw error
        }
        guard start() else { throw InstallationProblem.doesNotStart }
        Thread.sleep(forTimeInterval: 1)  // Enough to see one that ends at once.
        guard waitUntil({ isRunning }) else { throw InstallationProblem.doesNotStart }
    }

    /// Has `launchd` run the installed Tysha. When it is running already, this changes nothing.
    /// - Returns: whether `launchd` agreed.
    func start() -> Bool {
        if !isLoaded { run("/bin/launchctl", "bootstrap", domain, places.agent.path) }
        return run("/bin/launchctl", "kickstart", job)
    }

    struct Removed {
        let files: [URL]
        /// Tysha has turned them off and could not put them back.
        let leavesHeadphonesOff: Bool
    }

    /// Stops Tysha, so that it puts the headphones back, and removes everything that the installation has brought.
    /// - Parameter withPermission: the permission for Accessibility too. Only the owner can give it again.
    func remove(withPermission: Bool) throws -> Removed {
        try stop()
        let leavesHeadphonesOff = FileManager.default.fileExists(atPath: TurnedOffMark(folder: places.folder).file.path)
        // macOS also has the preferences in memory, and without this it would write the file again.
        run("/usr/bin/defaults", "delete", settings.bundleID)
        // While the app is still there: otherwise macOS does not know whose permission it is.
        if withPermission { run("/usr/bin/tccutil", "reset", "Accessibility", settings.bundleID) }
        let files = places.all.filter { FileManager.default.fileExists(atPath: $0.path) }
        for file in files { try FileManager.default.removeItem(at: file) }
        return Removed(files: files, leavesHeadphonesOff: leavesHeadphonesOff)
    }

    // MARK: -

    private var isLoaded: Bool { run("/bin/launchctl", "print", job) }

    /// Never by force: Tysha puts the headphones back before it ends.
    private func stop() throws {
        if isLoaded { run("/bin/launchctl", "bootout", job) }
        _ = waitUntil { !isLoaded }
        // Another one may have been started by hand. `pkill` leaves out the process that has called it.
        run("/usr/bin/pkill", "-U", "\(getuid())", "-x", settings.name)
        guard waitUntil({ !isRunning }) else {
            _ = start()  // Otherwise launchd would not know about Tysha until the next login.
            throw InstallationProblem.doesNotStop
        }
    }

    /// In one move, so there is always one of the two. The old one is then where the new one was.
    private func put(_ new: URL, inPlaceOf old: URL) throws {
        let isThere = FileManager.default.fileExists(atPath: old.path)
        guard renamex_np(new.path, old.path, isThere ? UInt32(RENAME_SWAP) : 0) == 0 else {
            throw POSIXError(POSIXErrorCode(rawValue: errno) ?? .EIO)
        }
    }

    /// Takes away the mark "downloaded from the internet" from our own copy. By now the owner has told macOS to open
    /// Tysha anyway. With the mark macOS would run it from a random folder and not from its place.
    private func forgetDownload(_ app: URL) {
        let inside = FileManager.default.enumerator(at: app, includingPropertiesForKeys: nil)?.compactMap { $0 as? URL }
        for file in [app] + (inside ?? []) { removexattr(file.path, "com.apple.quarantine", XATTR_NOFOLLOW) }
    }

    /// Usually 0.3 s is enough, but Discord may be slow to answer.
    private func waitUntil(_ isSo: () -> Bool) -> Bool {
        for _ in 0..<150 {
            if isSo() { return true }
            Thread.sleep(forTimeInterval: 0.1)
        }
        return false
    }

    @discardableResult
    private func run(_ program: String, _ arguments: String...) -> Bool {
        let process = Process()
        process.executableURL = URL(filePath: program)
        process.arguments = arguments
        process.standardOutput = FileHandle.nullDevice
        process.standardError = FileHandle.nullDevice
        guard (try? process.run()) != nil else { return false }
        process.waitUntilExit()
        return process.terminationStatus == EXIT_SUCCESS
    }
}
