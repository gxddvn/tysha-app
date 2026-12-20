import AppKit
import TyshaCore

/// Whether macOS lets Tysha use Accessibility.
///
/// The answer always comes from a new process, a second Tysha that only asks and quits. A running program cannot trust
/// its own answer: after the owner removes it from the list, macOS goes on saying yes to it and lets it press buttons,
/// and after the owner puts it back, it may go on hearing no.
enum AccessibilityPermission {
    private static let notAllowedStatus: Int32 = 77  // EX_NOPERM
    /// Usually it takes 20 ms.
    private static let longestWait = DispatchTimeInterval.seconds(1)

    /// Ask this before any question to Discord, not only before a press. Once Discord has refused a process, it goes on
    /// refusing it after the permission is back, and once it has let a process in, it never checks again.
    static var isGiven: Bool { answerOfNewProcess() == true }

    /// The same for another copy of Tysha.
    static func isGiven(to program: URL) -> Bool { answerOfNewProcess(of: program) == true }

    /// What the new process says.
    static var statusOfNewProcess: Int32 { AXIsProcessTrusted() ? EXIT_SUCCESS : notAllowedStatus }

    /// macOS starts an app itself. Otherwise another program has started Tysha, and the permission is that program's.
    static var belongsToTysha: Bool { getppid() == 1 }

    /// Shows the dialog of macOS with a button that opens the right place in the settings.
    /// - Returns: whether the permission is already there. Then there is no dialog.
    @discardableResult
    static func ask() -> Bool {
        AXIsProcessTrustedWithOptions(["AXTrustedCheckOptionPrompt": true] as CFDictionary)
    }

    /// The list where the owner turns Tysha on.
    @MainActor
    static func openSettings() {
        let place = "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility"
        if let url = URL(string: place) { NSWorkspace.shared.open(url) }
    }

    /// Tells whenever the permission comes or goes and writes that to the log, until the program ends.
    @MainActor
    static func watch(settings: Settings, onChange: @escaping (_ isAllowed: Bool) -> Void) {
        Task {
            var tracker = PermissionTracker()
            while true {
                let isAllowed = await Task.detached { answerOfNewProcess() }.value
                if let change = tracker.update(isAllowed: isAllowed) {
                    Log.write(change.message(belongsToTysha: belongsToTysha))
                    onChange(change == .given)
                    // Not when it was taken away: the owner has just done it.
                    if change == .missing, belongsToTysha { ask() }
                }
                try? await Task.sleep(for: .seconds(settings.permissionIntervalSeconds), tolerance: .seconds(1))
            }
        }
    }

    /// - Returns: `nil` when there is no answer, for example because the app has been deleted.
    private static func answerOfNewProcess(of program: URL? = Bundle.main.executableURL) -> Bool? {
        let process = Process()
        process.executableURL = program
        process.arguments = [LaunchCommand.tellPermissionArgument]
        process.standardOutput = FileHandle.nullDevice  // Its exit status is enough.
        let ended = DispatchSemaphore(value: 0)
        process.terminationHandler = { _ in ended.signal() }
        guard (try? process.run()) != nil else { return nil }
        guard ended.wait(timeout: .now() + longestWait) == .success else {
            process.terminate()
            return nil
        }
        return switch process.terminationStatus {
        case EXIT_SUCCESS: true
        case notAllowedStatus: false
        default: nil
        }
    }
}
