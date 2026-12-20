import Testing
import TyshaCore

struct SettingsTests {
    @Test(arguments: ["com.anthropic.claudefordesktop", "com.anthropic.claudefordesktop.helper"])
    func everyClaudeProcessCounts(bundleID: String) {
        #expect(Settings().isClaude(bundleID))
    }

    /// An empty bundle ID is what command line tools have.
    @Test(arguments: ["com.hnc.Discord", "com.hnc.Discord.helper.Renderer", "com.anthropic.other", "com.google.Chrome", ""])
    func otherAppsDoNotCount(bundleID: String) {
        #expect(!Settings().isClaude(bundleID))
    }
}
