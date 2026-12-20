/// What the program was asked to do when it was started.
public enum LaunchCommand: Equatable, Sendable {
    /// No arguments: the normal background run.
    case run
    case printVersion
    /// For Tysha itself and `scripts/tysha.sh status`: tells, in a word and by the exit status, whether macOS gives a new
    /// process the Accessibility permission.
    case tellPermission
    /// For `scripts/tysha.sh`: what the windows of Tysha do, without the windows.
    case install
    case uninstall
    /// One action with Discord by hand, without the microphone.
    case discord(DiscordCheckCommand)
    /// An argument the program does not know. It must not start the background run by mistake.
    case unknown(String)

    public static let tellPermissionArgument = "--has-permission"

    /// - Parameter arguments: the command line without the program name.
    public init(arguments: [String]) {
        switch arguments {
        case []: self = .run
        case ["--version"]: self = .printVersion
        case [Self.tellPermissionArgument]: self = .tellPermission
        case ["--install"]: self = .install
        case ["--uninstall"]: self = .uninstall
        default:
            if arguments.count == 2, arguments[0] == "discord", let command = DiscordCheckCommand(rawValue: arguments[1]) {
                self = .discord(command)
            } else {
                self = .unknown(arguments.joined(separator: " "))
            }
        }
    }
}

public enum DiscordCheckCommand: String, Sendable {
    /// Asks macOS to show its dialog about the Accessibility permission.
    case allow
    case state
    case off
    case on
    /// Writes every change of the state until stopped. Presses nothing.
    case watch
}
