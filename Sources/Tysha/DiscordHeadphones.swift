import AppKit
import TyshaCore

/// Reads and switches the headphones in Discord through the button in its window, wherever that window is.
/// Never raises or shows it.
///
/// Waiting for Discord blocks, so everything runs on a queue of its own. No method suspends, so commands go strictly
/// one after another: the second one cannot read the state while the first is changing it.
actor DiscordHeadphones {
    private let settings: Settings.Discord
    private let queue = DispatchSerialQueue(label: "dev.tysha.discord")
    private var readyTimer: DispatchSourceTimer?
    /// The Discord process in which the buttons were seen the last time.
    private var readyProcess: pid_t?
    private var request: ButtonRequest

    nonisolated var unownedExecutor: UnownedSerialExecutor { queue.asUnownedSerialExecutor() }

    init(settings: Settings.Discord) {
        self.settings = settings
        request = ButtonRequest(repeatSeconds: settings.askAgainSeconds)
    }

    func read() -> DiscordReading {
        look().reading
    }

    /// - Parameter beforePress: called only when the button is about to be pressed. If it throws, nothing is pressed.
    func turnOff(beforePress: @Sendable () throws -> Void = {}) -> HeadphonesResult {
        carryOut(.turnOff, beforePress: beforePress)
    }

    func turnOn() -> HeadphonesResult {
        carryOut(.turnOn, beforePress: {})
    }

    /// Discord shows the buttons only after it was asked to, and only once its window has been visible.
    /// So every new Discord process has to be asked early, not when a dictation starts.
    func keepReady() {
        let timer = DispatchSource.makeTimerSource(queue: queue)
        timer.schedule(deadline: .now(), repeating: settings.readyIntervalSeconds, leeway: .milliseconds(200))
        timer.setEventHandler { [weak self] in
            self?.assumeIsolated { discord in
                if let process = discord.process(), process != discord.readyProcess { _ = discord.look() }
            }
        }
        timer.resume()
        readyTimer = timer
    }

    private func carryOut(_ command: HeadphonesCommand, beforePress: () throws -> Void) -> HeadphonesResult {
        let (reading, panel) = look()
        if case .leaveAlone(let reason) = command.decision(for: reading) { return .leftAlone(reason) }
        guard let panel, let button = panel.headphones else { return .leftAlone(.unknown(.buttonsNotRecognized)) }

        guard (try? beforePress()) != nil else { return .leftAlone(.markNotSaved) }
        let pressed = ContinuousClock.now
        button.press()
        while pressed.duration(to: .now) < .seconds(settings.confirmSeconds) {
            refresh(panel)
            Thread.sleep(forTimeInterval: 0.01)
            if let signs = try? signs(of: button), command.isConfirmed(by: signs) { return .switched(since: pressed) }
        }
        // Perhaps the button was replaced or has lost its red look: what does a fresh look say?
        let state = look().reading.headphones
        return state == command.wantedState ? .switched(since: pressed) : .notConfirmed(state)
    }

    // MARK: - Looking

    private typealias Panel = DiscordPanel<AccessibilityElement>

    private func look() -> (reading: DiscordReading, panel: Panel?) {
        func unknown(_ reason: UnknownReason) -> (DiscordReading, Panel?) { (DiscordReading(unknown: reason), nil) }

        guard let process = process() else { return unknown(.discordNotRunning) }
        // Before the permission: this costs nothing, and the screen may stay locked all night.
        guard !isScreenLocked else { return unknown(.screenLocked) }
        guard AccessibilityPermission.isGiven else { return unknown(.notAllowed) }
        let discord = AccessibilityElement(processID: process, answerSeconds: settings.answerSeconds)
        do {
            guard let panel = try freshPanel(of: discord) else {
                readyProcess = nil
                let now = ProcessInfo.processInfo.systemUptime
                if request.isDue(for: process, at: now), discord.askToShowElements() {
                    request.wasMade(to: process, at: now)
                }
                return unknown(.buttonsNotVisible)
            }
            readyProcess = process
            return (DiscordReading(buttons: try panel.switches.map(signs), isInVoice: panel.isInVoice), panel)
        } catch AccessibilityError.notAllowed {
            return unknown(.notAllowed)
        } catch {
            return unknown(.discordNotAnswering)
        }
    }

    /// A window that is not visible shows its state one change late, until something asks it to catch up.
    private func freshPanel(of discord: AccessibilityElement) throws -> Panel? {
        guard let panel = try findPanel(in: discord) else { return nil }
        refresh(panel)
        Thread.sleep(forTimeInterval: settings.refreshSeconds)
        let fresh = try settings.readPanel(panel.element)
        // Otherwise the panel itself was replaced meanwhile.
        return fresh.switches.count == panel.switches.count ? fresh : try findPanel(in: discord)
    }

    private func findPanel(in discord: AccessibilityElement) throws -> Panel? {
        for window in try discord.windows {
            if let panel = try settings.findPanel(in: window) { return panel }
        }
        return nil
    }

    private func refresh(_ panel: Panel) {
        panel.switches.first?.scrollToVisible()
    }

    private func signs(of button: AccessibilityElement) throws -> ButtonSigns {
        ButtonSigns(
            isPressed: try button.isPressed,
            isRed: try button.classNames.contains { $0.hasPrefix(settings.redClassPrefix) })
    }

    private func process() -> pid_t? {
        NSRunningApplication.runningApplications(withBundleIdentifier: settings.bundleID)
            .first { !$0.isTerminated }?.processIdentifier
    }

    private var isScreenLocked: Bool {
        let session = CGSessionCopyCurrentDictionary() as? [String: Any]
        return session?["CGSSessionScreenIsLocked"] as? Bool == true
    }
}

extension HeadphonesResult {
    fileprivate static func switched(since start: ContinuousClock.Instant) -> HeadphonesResult {
        .switched(afterMilliseconds: Int(start.duration(to: .now) / .milliseconds(1)))
    }
}
