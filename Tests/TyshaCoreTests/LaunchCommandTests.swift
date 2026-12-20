import Testing
import TyshaCore

struct LaunchCommandTests {
    @Test func noArgumentsStartTheNormalRun() {
        #expect(LaunchCommand(arguments: []) == .run)
    }

    @Test func versionFlagPrintsTheVersion() {
        #expect(LaunchCommand(arguments: ["--version"]) == .printVersion)
    }

    @Test func aNewProcessCanBeAskedAboutThePermission() {
        #expect(LaunchCommand(arguments: [LaunchCommand.tellPermissionArgument]) == .tellPermission)
    }

    @Test func theScriptCanInstallAndUninstall() {
        #expect(LaunchCommand(arguments: ["--install"]) == .install)
        #expect(LaunchCommand(arguments: ["--uninstall"]) == .uninstall)
    }

    @Test(arguments: ["allow", "state", "off", "on", "watch"])
    func discordTakesOneKnownWord(word: String) throws {
        let command = try #require(DiscordCheckCommand(rawValue: word))
        #expect(LaunchCommand(arguments: ["discord", word]) == .discord(command))
    }

    @Test(arguments: [
        ["--verison"], ["--version", "extra"], [""], ["discord"], ["discord", "toggle"], ["discord", "off", "now"], ["off"],
        ["--uninstall", "now"],
    ])
    func anythingElseIsUnknownAndNeverStartsTheRun(arguments: [String]) {
        #expect(LaunchCommand(arguments: arguments) == .unknown(arguments.joined(separator: " ")))
    }
}
