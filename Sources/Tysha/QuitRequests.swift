import AppKit

/// What to do when macOS asks Tysha to quit, for example at a logout. By default an app ends at once, and the headphones
/// would stay off.
@MainActor
final class QuitRequests: NSObject, NSApplicationDelegate {
    private let onRequest: () -> Void

    /// - Parameter onRequest: ends the program by itself, when it is ready.
    init(onRequest: @escaping () -> Void) {
        self.onRequest = onRequest
    }

    func applicationShouldTerminate(_ sender: NSApplication) -> NSApplication.TerminateReply {
        onRequest()
        return .terminateLater
    }
}
