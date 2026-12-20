import Testing
import TyshaCore

struct OpeningTests {
    private func opening(
        _ version: String, installed: String?, startsAtLogin: Bool = true, isRunning: Bool = true
    ) -> Opening {
        Opening(version: version, installedVersion: installed, startsAtLogin: startsAtLogin, isRunning: isRunning)
    }

    @Test(arguments: [true, false])
    func withoutAnInstalledOneItOffersToInstall(isRunning: Bool) {
        #expect(opening("1.0.0", installed: nil, startsAtLogin: false, isRunning: isRunning) == .install)
    }

    /// The job may have stayed after someone has thrown the app away.
    @Test func theJobAloneIsNotAnInstallation() {
        #expect(opening("1.0.0", installed: nil) == .install)
    }

    /// Someone has copied the app into its place by hand: it would not start at login.
    @Test func theAppAloneIsNotAnInstallation() {
        #expect(opening("1.0.0", installed: "1.0.0", startsAtLogin: false) == .install)
    }

    @Test(arguments: [("1.0.1", "1.0.0"), ("1.10.0", "1.9.0"), ("2.0.0", "1.99.99"), ("1.0.0", "0.1.0")], [true, false])
    func aNewerOneOffersToUpdate(versions: (new: String, old: String), isRunning: Bool) {
        #expect(
            opening(versions.new, installed: versions.old, isRunning: isRunning) == .update(installed: versions.old))
    }

    @Test(arguments: [("1.0.0", "1.0.0"), ("1.9.0", "1.10.0"), ("0.1.0", "1.0.0")])
    func theSameOrAnOlderOneChangesNothing(versions: (opened: String, installed: String)) {
        let installed = versions.installed
        #expect(opening(versions.opened, installed: installed, isRunning: false) == .startInstalled)
        #expect(opening(versions.opened, installed: installed, isRunning: true) == .tellItRuns(version: installed))
    }
}
