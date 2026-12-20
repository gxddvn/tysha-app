import Foundation

/// A file that is there exactly while the owner keeps Tysha paused, so that a restart does not end the pause in silence.
public struct PauseMark: Sendable {
    public let file: URL

    public init(folder: URL) {
        file = folder.appending(path: "paused")
    }

    public var isThere: Bool { FileManager.default.fileExists(atPath: file.path) }

    public func save() throws {
        try Data("The owner has paused Tysha and has not resumed it yet.\n".utf8).write(to: file)
    }

    public func remove() throws {
        try FileManager.default.removeItemIfThere(at: file)
    }
}

extension FileManager {
    func removeItemIfThere(at file: URL) throws {
        do {
            try removeItem(at: file)
        } catch CocoaError.fileNoSuchFile {
            // That is what was wanted.
        }
    }
}
