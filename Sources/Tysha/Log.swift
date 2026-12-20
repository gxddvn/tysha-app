import Foundation
import TyshaCore

/// Writes one line with the local time to standard output.
@MainActor
enum Log {
    private static let clock: DateFormatter = {
        let formatter = DateFormatter()
        formatter.locale = Locale(identifier: "en_US_POSIX")
        formatter.dateFormat = "yyyy-MM-dd HH:mm:ss.SSS"
        return formatter
    }()
    private static let largestFile = Settings().largestLogBytes

    static func write(_ text: String) {
        LogLimit.startNewFile(ifLargerThan: largestFile)
        // Not `print`: it holds lines back when the output is a file.
        FileHandle.standardOutput.write(Data("\(clock.string(from: Date())) \(text)\n".utf8))
    }
}
