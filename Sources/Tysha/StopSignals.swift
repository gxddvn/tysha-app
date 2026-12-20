import Dispatch

/// Lets Tysha put everything back before it ends: on Ctrl-C, a closed terminal, `pkill`, a logout.
@MainActor
enum StopSignals {
    private static var sources: [DispatchSourceSignal] = []
    /// Only keeps macOS from ending the program. Not SIG_IGN: the processes that Tysha starts would ignore the signal too.
    /// Runs on any thread, so it must not belong to the main actor.
    private nonisolated static let doNothing: @convention(c) (Int32) -> Void = { _ in }

    static func onFirst(_ handler: @escaping @MainActor () -> Void) {
        sources = [SIGINT, SIGTERM, SIGHUP].map { number in
            signal(number, doNothing)
            let source = DispatchSource.makeSignalSource(signal: number, queue: .main)
            source.setEventHandler { MainActor.assumeIsolated(handler) }
            source.resume()
            return source
        }
    }
}
