import Foundation

/// Keeps the log of a program that runs for months from growing without end.
///
/// The program writes to standard output and does not choose where that goes: `launchd`, `open` or a terminal does. So
/// this looks at the file behind the output. When it is too large, `Tysha.log` becomes `Tysha.old.log` in place of the
/// previous old one, and the output goes on in a new `Tysha.log`.
public enum LogLimit {
    /// Does nothing when the output is not a file. When a new file cannot be started, the output stays in the old one.
    /// - Parameter errors: goes to the new file too, if it shares the old one with the output.
    public static func startNewFile(
        ifLargerThan limit: Int, output: Int32 = STDOUT_FILENO, errors: Int32 = STDERR_FILENO
    ) {
        guard let old = file(behind: output), old.st_mode & S_IFMT == S_IFREG, old.st_size > limit else { return }
        var buffer = [UInt8](repeating: 0, count: Int(PATH_MAX))
        guard fcntl(output, F_GETPATH, &buffer) == 0 else { return }
        let path = URL(filePath: String(decoding: buffer.prefix { $0 != 0 }, as: UTF8.self))
        let oldPath = path.deletingPathExtension().appendingPathExtension("old").appendingPathExtension(path.pathExtension)

        guard rename(path.path, oldPath.path) == 0 else { return }
        let new = open(path.path, O_WRONLY | O_APPEND | O_CREAT, 0o644)
        guard new >= 0 else {
            // Otherwise the next try would move the old file once more, to another name.
            rename(oldPath.path, path.path)
            return
        }
        if let shared = file(behind: errors), shared.st_dev == old.st_dev, shared.st_ino == old.st_ino { dup2(new, errors) }
        dup2(new, output)
        close(new)
    }

    private static func file(behind descriptor: Int32) -> stat? {
        var status = stat()
        return fstat(descriptor, &status) == 0 ? status : nil
    }
}
