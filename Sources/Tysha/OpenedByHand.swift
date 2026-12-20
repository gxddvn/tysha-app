import AppKit
import TyshaCore

/// What a person gets who opens Tysha like any other app: the downloaded copy, or the installed one from Finder or
/// Spotlight.
///
/// Such a process writes its log nowhere, and nobody starts it again after a crash, so `launchd` has to run Tysha and
/// not this one. The windows are only here: while one is open, the Tysha that turns off the headphones must go on.
@MainActor
enum OpenedByHand {
    static var isSo: Bool {
        guard let bundleID = Bundle.main.bundleIdentifier else { return false }
        return LaunchOrigin.isOpenedAsApp(environment: ProcessInfo.processInfo.environment, bundleID: bundleID)
    }

    private static let installation = Installation()
    private static let texts = Texts(
        Language(
            saved: UserDefaults.standard.string(forKey: MenuBarIcon.languageKey), preferred: Locale.preferredLanguages))

    /// Installs, updates or starts Tysha, or tells that it is running.
    /// - Returns: whether this process may end. Otherwise `launchd` could not run the installed Tysha, and this one has
    ///   to do its work.
    static func handle() -> Bool {
        NSApplication.shared.setActivationPolicy(.accessory)
        let opening = Opening(
            version: tyshaVersion, installedVersion: installation.installedVersion,
            startsAtLogin: installation.startsAtLogin, isRunning: installation.isRunning)
        switch opening {
        case .install:
            guard ask(texts.installTitle, texts.installText, yes: texts.install, no: texts.cancel) else { break }
            tellProblems {
                try installation.install()
                if waitForPermission() { tell(texts.installedTitle, texts.installedText) }
            }
        case .update(let installed):
            let text = texts.updateText(from: installed, to: tyshaVersion)
            guard ask(texts.updateTitle, text, yes: texts.update, no: texts.cancel) else { break }
            tellProblems {
                try installation.install()
                if waitForPermission() { tell(texts.updatedTitle, texts.updatedText(tyshaVersion)) }
            }
        case .startInstalled:
            return installation.start()
        case .tellItRuns(let version):
            let alert = window(texts.runningTitle(version), texts.runningText, buttons: [texts.fine, texts.remove])
            guard show(alert) == .alertSecondButtonReturn else { break }
            guard ask(texts.removeTitle, texts.removeText, yes: texts.removeNow, no: texts.cancel, isDestructive: true)
            else { break }
            tellProblems {
                let removed = try installation.remove(withPermission: true)
                tell(texts.removedTitle, texts.removedText(leavesHeadphonesOff: removed.leavesHeadphonesOff))
            }
        }
        return true
    }

    /// For the running Tysha, which has no windows of its own: opens one more, and that one tells that Tysha is running.
    static func openAnother() {
        let configuration = NSWorkspace.OpenConfiguration()
        configuration.createsNewApplicationInstance = true
        NSWorkspace.shared.openApplication(at: Bundle.main.bundleURL, configuration: configuration)
    }

    // MARK: - The windows

    private static func tellProblems(_ work: () throws -> Void) {
        do { try work() } catch { tell(texts.problemTitle, texts.text(InstallationProblem(error))) }
    }

    private static func tell(_ title: String, _ text: String) {
        let alert = window(title, text, buttons: [texts.fine])
        // It may come while the owner is in the settings, and macOS does not let it take the place in front.
        alert.window.level = .floating
        show(alert)
    }

    /// - Parameter isDestructive: then Return does not mean "yes".
    private static func ask(
        _ title: String, _ text: String, yes: String, no: String, isDestructive: Bool = false
    ) -> Bool {
        let alert = window(title, text, buttons: [yes, no])
        if isDestructive {
            alert.buttons[0].hasDestructiveAction = true
            alert.buttons[0].keyEquivalent = ""
        }
        alert.buttons[1].keyEquivalent = "\u{1b}"  // Escape. macOS does that only for an English "Cancel".
        return show(alert) == .alertFirstButtonReturn
    }

    /// Stays open until the permission is there. The running Tysha has asked macOS for it, and that has put Tysha in the
    /// list.
    /// - Returns: whether it is there. Otherwise the owner does not want to wait.
    private static func waitForPermission() -> Bool {
        // Not this copy: the installation may have just replaced it, and then it can start nothing.
        let program = installation.places.program
        if AccessibilityPermission.isGiven(to: program) { return true }
        let alert = window(texts.permissionTitle, texts.permissionText, buttons: [texts.openSettings, texts.later])
        // A target of its own, so that this button does not close the window.
        let settings = SettingsButton()
        alert.buttons[0].target = settings
        alert.buttons[0].action = #selector(SettingsButton.open)
        let timer = Timer(timeInterval: 1, repeats: true) { _ in
            MainActor.assumeIsolated {
                guard AccessibilityPermission.isGiven(to: program) else { return }
                NSApp.stopModal(withCode: .OK)
                // The window sees that only after its next event.
                NSApp.postEvent(.nothing, atStart: true)
            }
        }
        RunLoop.main.add(timer, forMode: .modalPanel)
        defer { timer.invalidate() }
        return withExtendedLifetime(settings) { show(alert) == .OK }
    }

    private final class SettingsButton: NSObject {
        @MainActor @objc func open() { AccessibilityPermission.openSettings() }
    }

    private static func window(_ title: String, _ text: String, buttons: [String]) -> NSAlert {
        let alert = NSAlert()
        alert.messageText = title
        alert.informativeText = text
        for button in buttons { alert.addButton(withTitle: button) }
        return alert
    }

    @discardableResult
    private static func show(_ alert: NSAlert) -> NSApplication.ModalResponse {
        NSApp.activate()
        return alert.runModal()
    }
}

extension NSEvent {
    fileprivate static var nothing: NSEvent {
        otherEvent(
            with: .applicationDefined, location: .zero, modifierFlags: [], timestamp: 0, windowNumber: 0, context: nil,
            subtype: 0, data1: 0, data2: 0)!
    }
}
