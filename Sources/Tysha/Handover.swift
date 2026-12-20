import Foundation
import TyshaCore

/// What Tysha does when it was opened like any other app.
///
/// Such a process writes its log nowhere, and nobody starts it again after a crash. So it has `launchd` start the
/// installed Tysha in its place.
enum Handover {
    /// - Returns: whether Tysha runs under `launchd` now, so this process has to end. `false` also when Tysha is not
    ///   installed: then this process goes on by itself.
    static func toLaunchd() -> Bool {
        guard let bundleID = Bundle.main.bundleIdentifier,
            LaunchOrigin.isOpenedAsApp(environment: ProcessInfo.processInfo.environment, bundleID: bundleID)
        else { return false }

        let process = Process()
        process.executableURL = URL(filePath: "/bin/launchctl")
        // `scripts/tysha.sh` calls the job like the app. When the job runs already, this changes nothing.
        process.arguments = ["kickstart", "gui/\(getuid())/\(bundleID)"]
        process.standardOutput = FileHandle.nullDevice
        process.standardError = FileHandle.nullDevice
        guard (try? process.run()) != nil else { return false }
        process.waitUntilExit()
        return process.terminationStatus == EXIT_SUCCESS
    }
}
