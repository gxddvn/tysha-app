import AppKit
import TyshaCore

switch LaunchCommand(arguments: Array(CommandLine.arguments.dropFirst())) {
case .run:
    if Handover.toLaunchd() {
        Log.write("opened as an app, launchd runs Tysha instead of this one")
        exit(EXIT_SUCCESS)
    }
    let settings = Settings()
    let driver: DictationDriver
    do {
        let folder = try OwnFolder.take(settings: settings)
        Log.write("Tysha \(tyshaVersion) started, watching \(settings.claudeBundleIDPrefix)")
        driver = try DictationDriver(settings: settings, folder: folder)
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
        onVisible: { driver.microphone(isVisible: $0) },
        onProblem: { Log.write("problem: \($0)") }
    )

    let app = NSApplication.shared
    // Without an icon in the Dock, also when it runs outside its app.
    app.setActivationPolicy(.accessory)
    // At login launchd starts it. macOS would open a second one, because it was running at the logout.
    app.disableRelaunchOnLogin()
    let quitRequests = QuitRequests { driver.quit() }
    app.delegate = quitRequests
    // Otherwise macOS may slow down an app without windows, and the headphones would go off late.
    let activity = ProcessInfo.processInfo.beginActivity(
        options: .userInitiatedAllowingIdleSystemSleep, reason: "waits for a dictation")
    let icon = MenuBarIcon(
        settings: settings, status: driver.status,
        onPause: { driver.pause() },
        onResume: { driver.resume() },
        onQuit: {
            Log.write("the owner quits Tysha from the menu")
            driver.quit()
        }
    )
    driver.onStatus = { icon.show($0) }
    StopSignals.onFirst { driver.quit() }

    // Nothing else holds these, and the compiler may drop them after their last use.
    withExtendedLifetime((listener, quitRequests, activity)) {
        AccessibilityPermission.watch(settings: settings, onChange: { driver.permission(isAllowed: $0) })
        listener.start()
        Task { await driver.start() }
        app.run()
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
