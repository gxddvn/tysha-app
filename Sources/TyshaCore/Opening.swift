import Foundation

/// What has to happen when a person opens a copy of Tysha like any other app: the downloaded or the installed one.
public enum Opening: Equatable, Sendable {
    case install
    /// - Parameter installed: the version that is there now.
    case update(installed: String)
    case startInstalled
    /// - Parameter version: the one that is running.
    case tellItRuns(version: String)

    /// - Parameter version: of the opened copy.
    /// - Parameter installedVersion: `nil` when none is installed or what is there cannot be read.
    /// - Parameter startsAtLogin: whether `launchd` has been told to start it.
    public init(version: String, installedVersion: String?, startsAtLogin: Bool, isRunning: Bool) {
        // Without the job the installation is not complete, for example when someone has copied the app by hand.
        guard let installedVersion, startsAtLogin else {
            self = .install
            return
        }
        // An older copy changes nothing, and neither does another build of the same version.
        if version.compare(installedVersion, options: .numeric) == .orderedDescending {
            self = .update(installed: installedVersion)
        } else if isRunning {
            self = .tellItRuns(version: installedVersion)
        } else {
            self = .startInstalled
        }
    }
}

/// Why Tysha could not be installed or removed.
public enum InstallationProblem: Error, Equatable, Sendable {
    /// The one that is running has not ended. Never by force: it puts the headphones back first.
    case doesNotStop
    case doesNotStart
    /// The program was not started from its app, so there is nothing to copy.
    case notAnApp
    /// In the words of macOS.
    case other(String)

    public init(_ error: any Error) {
        self = error as? Self ?? .other(error.localizedDescription)
    }
}
