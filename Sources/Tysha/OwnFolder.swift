import Foundation
import TyshaCore

/// The folder of Tysha in Application Support. One Tysha at a time may have it: two would press the same button twice.
enum OwnFolder {
    enum Problem: Error {
        case anotherTyshaIsRunning
    }

    /// Creates the folder and holds it until the program ends, even by force.
    static func take(settings: Settings) throws -> URL {
        let folder = URL.applicationSupportDirectory.appending(path: settings.folderName)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        // Never closed on purpose. The processes that Tysha starts do not get it.
        let descriptor = open(folder.path, O_RDONLY | O_CLOEXEC)
        guard descriptor >= 0, flock(descriptor, LOCK_EX | LOCK_NB) == 0 else {
            throw errno == EWOULDBLOCK ? Problem.anotherTyshaIsRunning : POSIXError(POSIXErrorCode(rawValue: errno) ?? .EIO)
        }
        return folder
    }
}
