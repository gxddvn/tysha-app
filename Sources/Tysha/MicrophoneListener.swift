import Foundation
import TyshaCore

/// Tells when Claude starts and stops using the microphone.
///
/// Core Audio events tell it when to look, and a slow poll covers an event that never came.
/// Every look starts from the current list of processes, so Claude may quit and start again at any moment.
@MainActor
final class MicrophoneListener {
    /// What made the listener look.
    enum Source: String {
        case launch, event, poll
    }

    private let settings: Settings
    private let onChange: (ListeningChange, Source) -> Void
    private let onVisible: (Bool) -> Void
    private let onProblem: (String) -> Void

    private var tracker = ListeningTracker()
    /// Every process seen so far that still exists.
    private var isClaude: [AudioObject: Bool] = [:]
    private var lastListError: CoreAudioError?
    private let pollTimer = DispatchSource.makeTimerSource(queue: .main)

    /// - Parameter onVisible: whether macOS tells who is using the microphone. May tell the same again.
    init(
        settings: Settings,
        onChange: @escaping (ListeningChange, Source) -> Void,
        onVisible: @escaping (Bool) -> Void,
        onProblem: @escaping (String) -> Void
    ) {
        self.settings = settings
        self.onChange = onChange
        self.onVisible = onVisible
        self.onProblem = onProblem
    }

    func start() {
        do {
            try AudioObject.system.onChange(of: Property.processList) { [weak self] in self?.look(.event) }
        } catch {
            onProblem("no events about new processes, Core Audio status \(error.status)")
        }
        look(.launch)

        let interval = settings.pollIntervalSeconds
        pollTimer.schedule(deadline: .now() + interval, repeating: interval, leeway: .milliseconds(200))
        pollTimer.setEventHandler { [weak self] in
            MainActor.assumeIsolated { self?.look(.poll) }
        }
        pollTimer.resume()
    }

    private func look(_ source: Source) {
        let objects: [AudioObject]
        do {
            objects = try AudioObject.system.processes()
            if lastListError != nil { onVisible(true) }
            lastListError = nil
        } catch {
            // One failure may be only a moment, for example when the Mac wakes up.
            if lastListError != nil { onVisible(false) }
            if error != lastListError { onProblem("cannot list audio processes, Core Audio status \(error.status)") }
            lastListError = error
            return
        }

        isClaude = isClaude.filter { objects.contains($0.key) }
        for object in objects where isClaude[object] == nil { identify(object) }

        // Only Claude's processes: each question costs the macOS audio service about 0.2 ms.
        var microphoneUse: [Bool?] = []
        for object in objects where isClaude[object] == true {
            do {
                microphoneUse.append(try object.isUsingMicrophone())
            } catch .objectIsGone {
                continue
            } catch {
                microphoneUse.append(nil)
            }
        }
        if let change = tracker.update(microphoneUse: microphoneUse) { onChange(change, source) }
    }

    /// Remembers whether a new process is Claude's and, if so, subscribes to its microphone.
    private func identify(_ object: AudioObject) {
        // No name, or it could not be read: ask again at the next look.
        guard let bundleID = try? object.bundleID(), !bundleID.isEmpty else { return }
        isClaude[object] = settings.isClaude(bundleID)
        guard settings.isClaude(bundleID) else { return }
        do {
            try object.onChange(of: Property.inputDevices) { [weak self] in self?.look(.event) }
        } catch .objectIsGone {
            // It has quit already, there is nothing to listen to.
        } catch {
            onProblem("no microphone events from \(bundleID), Core Audio status \(error.status)")
        }
    }
}
