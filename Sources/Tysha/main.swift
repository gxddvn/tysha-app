import Foundation
import TyshaCore

switch LaunchCommand(arguments: Array(CommandLine.arguments.dropFirst())) {
case .run:
    print("Tysha \(tyshaVersion): nothing to do yet, the microphone listener comes with DM-CORE-001")
case .printVersion:
    print("Tysha \(tyshaVersion)")
case .unknown(let arguments):
    FileHandle.standardError.write(Data("Tysha: unknown arguments: \(arguments)\n".utf8))
    exit(64)  // EX_USAGE
}
