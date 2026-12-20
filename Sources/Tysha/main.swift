import Foundation
import TyshaCore

switch LaunchCommand(arguments: Array(CommandLine.arguments.dropFirst())) {
case .run:
    let settings = Settings()
    let driver: DictationDriver
    do {
        let mark = TurnedOffMark(folder: try OwnFolder.take(settings: settings))
        Log.write("Tysha \(tyshaVersion) started, watching \(settings.claudeBundleIDPrefix)")
        driver = try DictationDriver(settings: settings, mark: mark)
    } catch OwnFolder.Problem.anotherTyshaIsRunning {
        Log.write("another Tysha is already running, this one stops")
        // Not a failure: after one launchd would start it again and again.
        exit(EXIT_SUCCESS)
    } catch {
        Log.write("problem: cannot use the folder of Tysha, \(error.localizedDescription)")
        exit(EXIT_FAILURE)
    }
    let listener = MicrophoneListener(
        settings: settings,
        onChange: { change, source in
            Log.write("Claude \(change == .started ? "started" : "stopped") listening (\(source.rawValue))")
            driver.claude(change)
        },
        onProblem: { Log.write("problem: \($0)") }
    )
    StopSignals.onFirst { driver.quit() }
    // Nothing else holds the listener, and the compiler may drop it after its last use.
    withExtendedLifetime(listener) {
        AccessibilityPermission.watch(settings: settings)
        listener.start()
        Task { await driver.start() }
        dispatchMain()
    }
case .discord(let command):
    Task {
        await DiscordCheck.run(command, settings: Settings())
        exit(EXIT_SUCCESS)
    }
    dispatchMain()
case .printVersion:
    print("Tysha \(tyshaVersion)")
case .tellPermission:
    let status = AccessibilityPermission.statusOfNewProcess
    print(status == EXIT_SUCCESS ? "yes" : "no")
    exit(status)
case .unknown(let arguments):
    FileHandle.standardError.write(Data("Tysha: unknown arguments: \(arguments)\n".utf8))
    exit(64)  // EX_USAGE
}
