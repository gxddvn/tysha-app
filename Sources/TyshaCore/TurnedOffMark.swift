import Foundation

/// A file that is there exactly while the headphones are off because of Tysha, so that the next run can put them back
/// after a crash. Its date is the last moment when Tysha saw them off.
public struct TurnedOffMark: Sendable {
    public let file: URL

    public init(folder: URL) {
        file = folder.appending(path: "headphones-off")
    }

    /// Creates it or renews its date.
    public func save() throws {
        try Data("Tysha has turned the headphones in Discord off and has not put them back yet.\n".utf8).write(to: file)
    }

    public func remove() throws {
        do {
            try FileManager.default.removeItem(at: file)
        } catch CocoaError.fileNoSuchFile {
            // That is what was wanted.
        }
    }

    /// `nil` when there is no mark.
    public func ageSeconds(at date: Date = Date()) throws -> Double? {
        do {
            let attributes = try FileManager.default.attributesOfItem(atPath: file.path)
            return (attributes[.modificationDate] as? Date).map { date.timeIntervalSince($0) }
        } catch CocoaError.fileReadNoSuchFile {
            return nil
        }
    }
}
