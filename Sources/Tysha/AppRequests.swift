import AppKit

/// What macOS may ask of the running Tysha.
@MainActor
final class AppRequests: NSObject, NSApplicationDelegate {
    private let onQuit: () -> Void
    private let onOpenedAgain: () -> Void

    /// - Parameter onQuit: ends the program by itself, when it is ready.
    init(onQuit: @escaping () -> Void, onOpenedAgain: @escaping () -> Void) {
        self.onQuit = onQuit
        self.onOpenedAgain = onOpenedAgain
    }

    /// For example at a logout. By default an app ends at once, and the headphones would stay off.
    func applicationShouldTerminate(_ sender: NSApplication) -> NSApplication.TerminateReply {
        onQuit()
        return .terminateLater
    }

    /// The owner has opened the installed Tysha, and macOS sees that it is running already.
    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows: Bool) -> Bool {
        onOpenedAgain()
        return false
    }
}
