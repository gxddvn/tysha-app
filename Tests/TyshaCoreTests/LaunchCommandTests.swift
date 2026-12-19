import Testing
import TyshaCore

struct LaunchCommandTests {
    @Test func noArgumentsStartTheNormalRun() {
        #expect(LaunchCommand(arguments: []) == .run)
    }

    @Test func versionFlagPrintsTheVersion() {
        #expect(LaunchCommand(arguments: ["--version"]) == .printVersion)
    }

    @Test(arguments: [["--verison"], ["--version", "extra"], [""]])
    func anythingElseIsUnknownAndNeverStartsTheRun(arguments: [String]) {
        #expect(LaunchCommand(arguments: arguments) == .unknown(arguments.joined(separator: " ")))
    }
}
