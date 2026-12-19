import Foundation
import TyshaCore

switch LaunchCommand(arguments: Array(CommandLine.arguments.dropFirst())) {
case .run:
    let settings = Settings()
    let listener = MicrophoneListener(
        settings: settings,
        onChange: { change, source in
            Log.write("Claude \(change == .started ? "started" : "stopped") listening (\(source.rawValue))")
        },
        onProblem: { Log.write("problem: \($0)") }
    )
    Log.write("Tysha \(tyshaVersion) started, watching \(settings.claudeBundleIDPrefix)")
    // Nothing else holds the listener, and the compiler may drop it after its last use.
    withExtendedLifetime(listener) {
        AccessibilityPermission.watch(settings: settings)
        listener.start()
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
    exit(AccessibilityPermission.statusOfNewProcess)
case .unknown(let arguments):
    FileHandle.standardError.write(Data("Tysha: unknown arguments: \(arguments)\n".utf8))
    exit(64)  // EX_USAGE
}
