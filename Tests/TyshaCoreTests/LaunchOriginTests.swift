import Testing
import TyshaCore

struct LaunchOriginTests {
    private func isOpenedAsApp(_ name: String?) -> Bool {
        LaunchOrigin.isOpenedAsApp(environment: name.map { ["XPC_SERVICE_NAME": $0] } ?? [:], bundleID: "dev.tysha.app")
    }

    @Test func anAppOpenedByHandIsRecognised() {
        #expect(isOpenedAsApp("application.dev.tysha.app.103556699.103556704"))
    }

    /// Otherwise the Tysha of `launchd` would end at once, and none would run.
    @Test func theJobOfLaunchdIsNotAnAppOpenedByHand() {
        #expect(!isOpenedAsApp("dev.tysha.app"))
    }

    /// From a terminal it is "0", or the name of the terminal.
    @Test(arguments: [nil, "", "0", "application.com.apple.Terminal.1.2", "application.dev.tysha.app2.1.2"])
    func neitherIsAnythingElse(name: String?) {
        #expect(!isOpenedAsApp(name))
    }
}
