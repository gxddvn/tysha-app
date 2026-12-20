import Foundation
import TyshaCore

/// Carries out the steps of the logic one by one, writes them to the log and keeps the mark on the disk in step.
@MainActor
final class DictationDriver {
    private let discord: DiscordHeadphones
    private let mark: TurnedOffMark
    private var logic: DictationLogic
    private var isBusy = false
    private var waiting: Task<Void, Never>?
    /// What the log already says about Discord. A state that stays unknown gives one line, not one every second.
    private var lastLine = ""
    private var lastSeen = HeadphonesState.off

    /// Throws when the mark of the last run is there but cannot be read: then it must stay.
    init(settings: Settings, mark: TurnedOffMark) throws {
        self.mark = mark
        discord = DiscordHeadphones(settings: settings.discord)
        let age = try mark.ageSeconds()
        logic = DictationLogic(settings: settings, markAgeSeconds: age, at: Self.now)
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

    /// Puts the headphones back, if that is needed and possible, and ends the program.
    func quit() {
        logic.quit()
        proceed()
    }

    private func proceed() {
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
