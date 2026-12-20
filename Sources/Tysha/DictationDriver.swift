import Foundation
import TyshaCore

/// Carries out the steps of the logic one by one, writes them to the log and keeps the mark on the disk in step.
@MainActor
final class DictationDriver {
    private let discord: DiscordHeadphones
    private let mark: TurnedOffMark
    private let pauseMark: PauseMark
    private var logic: DictationLogic
    private var isBusy = false
    private var waiting: Task<Void, Never>?
    /// What the log already says about Discord. A state that stays unknown gives one line, not one every second.
    private var lastLine = ""
    private var lastSeen = HeadphonesState.off
    /// Until macOS has said otherwise.
    private var isAllowed = true
    private var isMicrophoneVisible = true
    private var lastStatus: Status?
    /// Gets the status whenever it changes.
    var onStatus: (Status) -> Void = { _ in }
    var status: Status {
        logic.status(isAllowed: isAllowed, isMicrophoneVisible: isMicrophoneVisible, before: lastStatus?.message)
    }

    /// Throws when the mark of the last run is there but cannot be read: then it must stay.
    /// - Parameter folder: where the marks are.
    init(settings: Settings, folder: URL) throws {
        mark = TurnedOffMark(folder: folder)
        pauseMark = PauseMark(folder: folder)
        discord = DiscordHeadphones(settings: settings.discord)
        let age = try mark.ageSeconds()
        logic = DictationLogic(settings: settings, markAgeSeconds: age, isPaused: pauseMark.isThere, at: Self.now)
        if logic.isPaused { Log.write("still paused by the owner since an earlier run") }
        if let age {
            let decision = logic.isTurnedOffByTysha ? "will put them back" : "too long ago, leaving them as they are"
            Log.write("the last run turned the headphones off, seen so \(Int(age)) s ago: \(decision)")
        }
        updateMark()
    }

    /// Call it after the microphone listener has looked for the first time: a dictation may be going on already.
    func start() async {
        await discord.keepReady()
        proceed()
    }

    func claude(_ change: ListeningChange) {
        lastLine = ""
        logic.claude(change, at: Self.now)
        proceed()
    }

    func pause() {
        Log.write("paused by the owner, will turn nothing off")
        lastLine = ""
        logic.pause(at: Self.now)
        do { try pauseMark.save() } catch {
            Log.write("problem: cannot save the pause, it will end with this run, \(error.localizedDescription)")
        }
        proceed()
    }

    func resume() {
        Log.write("resumed by the owner")
        lastLine = ""
        logic.resume(at: Self.now)
        do { try pauseMark.remove() } catch {
            Log.write("problem: cannot remove the pause, the next run will be paused, \(error.localizedDescription)")
        }
        proceed()
    }

    /// Only for the status: before it asks Discord anything, Tysha looks at the permission itself.
    func permission(isAllowed: Bool) {
        self.isAllowed = isAllowed
        tellStatus()
    }

    /// Only for the status.
    func microphone(isVisible: Bool) {
        isMicrophoneVisible = isVisible
        tellStatus()
    }

    /// Puts the headphones back, if that is needed and possible, and ends the program.
    func quit() {
        logic.quit()
        proceed()
    }

    private func proceed() {
        // At the end: the next step itself may end the dictation.
        defer { tellStatus() }
        guard !isBusy else { return }
        waiting?.cancel()
        switch logic.nextStep(at: Self.now) {
        case .rest: break
        case .wait(let time):
            waiting = Task {
                guard (try? await Task.sleep(for: .seconds(time - Self.now))) != nil else { return }
                proceed()
            }
        case .turnOff:
            carryOut { [mark] driver in
                let result = await driver.discord.turnOff(beforePress: { try mark.save() })
                driver.logic.turnedOff(result, at: Self.now)
                driver.lastSeen = .off
                driver.write("turn off: \(result)\(driver.handsOff)")
            }
        case .look:
            carryOut { driver in
                let headphones = await driver.discord.read().headphones
                driver.logic.looked(headphones, at: Self.now)
                driver.writeIfNew(headphones)
                if headphones == .off { driver.renewMark() }
            }
        case .check:
            carryOut { driver in
                let headphones = await driver.discord.read().headphones
                driver.logic.checked(headphones, at: Self.now)
            }
        case .turnOn:
            carryOut { driver in
                let result = await driver.discord.turnOn()
                driver.logic.turnedOn(result, at: Self.now)
                driver.write("turn on: \(result)")
            }
        case .quit:
            Log.write("Tysha stopped")
            exit(EXIT_SUCCESS)
        }
    }

    private func carryOut(_ step: @escaping @MainActor (DictationDriver) async -> Void) {
        isBusy = true
        Task {
            await step(self)
            updateMark()
            isBusy = false
            proceed()
        }
    }

    private func tellStatus() {
        let status = status
        if status != lastStatus { onStatus(status) }
        lastStatus = status
    }

    // MARK: - The mark

    /// It appears in `turnOff`, right before the press. Here it only goes away, and never while a step is going on.
    private func updateMark() {
        guard !logic.isTurnedOffByTysha else { return }
        do { try mark.remove() } catch { write("problem: cannot remove the mark, \(error.localizedDescription)") }
    }

    private func renewMark() {
        guard logic.isTurnedOffByTysha else { return }
        do { try mark.save() } catch { write("problem: cannot renew the mark, \(error.localizedDescription)") }
    }

    // MARK: - The log

    private func write(_ line: String) {
        if line != lastLine { Log.write(line) }
        lastLine = line
    }

    private func writeIfNew(_ headphones: HeadphonesState) {
        guard headphones != lastSeen else { return }
        lastSeen = headphones
        Log.write("look: \(headphones)\(handsOff)")
    }

    private var handsOff: String {
        logic.phase == .handsOff ? ". The owner's choice, so hands off until the end of the dictation" : ""
    }

    /// Goes on only while the Mac is awake, which does no harm: nobody dictates in its sleep.
    private static var now: Double { ProcessInfo.processInfo.systemUptime }
}
