/// What the program was asked to do when it was started.
public enum LaunchCommand: Equatable, Sendable {
    /// No arguments: the normal background run.
    case run
    case printVersion
    /// An argument the program does not know. It must not start the background run by mistake.
    case unknown(String)

    /// - Parameter arguments: the command line without the program name.
    public init(arguments: [String]) {
        switch arguments {
        case []: self = .run
        case ["--version"]: self = .printVersion
        default: self = .unknown(arguments.joined(separator: " "))
        }
    }
}
