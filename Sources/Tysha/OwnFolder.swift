import Foundation
import TyshaCore

/// The folder of Tysha in Application Support. One Tysha at a time may have it: two would press the same button twice.
enum OwnFolder {
    enum Problem: Error {
        case anotherTyshaIsRunning
    }

    /// Creates the folder and holds it until the program ends, even by force.
    static func take(settings: Settings) throws -> URL {
        let folder = place(settings)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        // Never closed on purpose. The processes that Tysha starts do not get it.
        let descriptor = open(folder.path, O_RDONLY | O_CLOEXEC)
        guard descriptor >= 0 else { throw POSIXError(POSIXErrorCode(rawValue: errno) ?? .EIO) }
        // More than once: `isTaken` in another process may be holding it for a moment.
        for _ in 0..<5 {
            if flock(descriptor, LOCK_EX | LOCK_NB) == 0 { return folder }
            guard errno == EWOULDBLOCK else { throw POSIXError(POSIXErrorCode(rawValue: errno) ?? .EIO) }
            Thread.sleep(forTimeInterval: 0.02)
        }
        throw Problem.anotherTyshaIsRunning
    }

    /// Whether a Tysha has it now, that is, whether one is running.
    static func isTaken(settings: Settings) -> Bool {
        let descriptor = open(place(settings).path, O_RDONLY | O_CLOEXEC)
        guard descriptor >= 0 else { return false }
        defer { close(descriptor) }
        return flock(descriptor, LOCK_EX | LOCK_NB) != 0 && errno == EWOULDBLOCK
    }

    private static func place(_ settings: Settings) -> URL {
        Places(home: .homeDirectory, settings: settings).folder
    }
}
