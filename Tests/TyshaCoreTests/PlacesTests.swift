import Foundation
import Testing
import TyshaCore

struct PlacesTests {
    private let places = Places(home: URL(filePath: "/Users/somebody"), settings: Settings())

    /// Where the versions before 1.0.0 are too, so that an update finds them.
    @Test func everythingIsWhereItHasAlwaysBeen() {
        #expect(places.app.path == "/Users/somebody/Applications/Tysha.app")
        #expect(places.agent.path == "/Users/somebody/Library/LaunchAgents/dev.tysha.app.plist")
        #expect(places.log.path == "/Users/somebody/Library/Logs/Tysha.log")
        #expect(places.oldLog.path == "/Users/somebody/Library/Logs/Tysha.old.log")
        #expect(places.folder.path == "/Users/somebody/Library/Application Support/Tysha")
        #expect(places.preferences.path == "/Users/somebody/Library/Preferences/dev.tysha.app.plist")
    }

    /// Removing Tysha deletes exactly these, so nothing that belongs to others may get in here.
    @Test func onlyOwnThingsAreRemoved() {
        #expect(places.all.count == 6)
        for place in places.all {
            #expect(place.lastPathComponent.hasPrefix("Tysha") || place.lastPathComponent == "dev.tysha.app.plist")
        }
    }

    @Test func launchdStartsItAtLoginAndAfterACrashOnly() throws {
        let contents = try PropertyListSerialization.propertyList(from: places.agentContents(), format: nil)
        let job = try #require(contents as? [String: Any])
        #expect(job["Label"] as? String == "dev.tysha.app")
        #expect(job["AssociatedBundleIdentifiers"] as? String == "dev.tysha.app")
        #expect(job["ProgramArguments"] as? [String] == ["/Users/somebody/Applications/Tysha.app/Contents/MacOS/Tysha"])
        #expect(job["RunAtLoad"] as? Bool == true)
        #expect(job["KeepAlive"] as? [String: Bool] == ["SuccessfulExit": false])
        #expect(job["ProcessType"] as? String == "Interactive")
        #expect(job["ExitTimeOut"] as? Int == 10)
        #expect(job["StandardOutPath"] as? String == places.log.path)
        #expect(job["StandardErrorPath"] as? String == places.log.path)
        #expect(job.count == 9)
    }
}
