import Foundation
import Testing
import TyshaCore

/// Real files in a temporary folder, with descriptors of their own instead of the standard ones.
final class LogLimitTests {
    private let folder = URL.temporaryDirectory.appending(path: "tysha-tests-\(UUID().uuidString)")
    private var log: URL { folder.appending(path: "Tysha.log") }
    private var descriptors: [Int32] = []

    init() throws {
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
    }

    deinit {
        descriptors.forEach { close($0) }
        chmod(folder.path, 0o700)
        try? FileManager.default.removeItem(at: folder)
    }

    /// The way `launchd` opens a log.
    private func openLog(_ url: URL) throws -> Int32 {
        let descriptor = open(url.path, O_WRONLY | O_APPEND | O_CREAT, 0o644)
        try #require(descriptor >= 0)
        descriptors.append(descriptor)
        return descriptor
    }

    private func write(_ text: String, to descriptor: Int32) {
        FileHandle(fileDescriptor: descriptor).write(Data(text.utf8))
    }

    private func text(_ name: String) throws -> String {
        try String(contentsOf: folder.appending(path: name), encoding: .utf8)
    }

    private var files: [String] {
        get throws { try FileManager.default.contentsOfDirectory(atPath: folder.path).sorted() }
    }

    @Test func aFileWithinTheLimitStays() throws {
        let output = try openLog(log)
        write("12345", to: output)
        LogLimit.startNewFile(ifLargerThan: 5, output: output, errors: output)
        write("6", to: output)
        #expect(try text("Tysha.log") == "123456")
        #expect(try files == ["Tysha.log"])
    }

    @Test func aLargerFileBecomesTheOldOne() throws {
        let output = try openLog(log)
        write("first", to: output)
        LogLimit.startNewFile(ifLargerThan: 4, output: output, errors: output)
        write("second", to: output)
        #expect(try text("Tysha.old.log") == "first")
        #expect(try text("Tysha.log") == "second")
        // Somebody empties the log while Tysha is running.
        truncate(log.path, 0)
        write("third", to: output)
        #expect(try text("Tysha.log") == "third")
    }

    @Test func errorsThatShareTheFileMoveWithIt() throws {
        // Two descriptors opened one after another, like the output and the errors of a `launchd` job.
        let (output, errors) = (try openLog(log), try openLog(log))
        write("first", to: output)
        LogLimit.startNewFile(ifLargerThan: 4, output: output, errors: errors)
        write("crash ", to: errors)
        write("line", to: output)
        #expect(try text("Tysha.log") == "crash line")
        #expect(try text("Tysha.old.log") == "first")
    }

    @Test func errorsWithAPlaceOfTheirOwnStayThere() throws {
        let output = try openLog(log)
        let errors = try openLog(folder.appending(path: "errors.log"))
        write("first", to: output)
        LogLimit.startNewFile(ifLargerThan: 4, output: output, errors: errors)
        write("crash", to: errors)
        #expect(try text("errors.log") == "crash")
        #expect(try text("Tysha.log") == "")
    }

    @Test func thereAreNeverMoreThanTwoFiles() throws {
        let output = try openLog(log)
        for number in 1000..<2000 {
            LogLimit.startNewFile(ifLargerThan: 100, output: output, errors: output)
            write("\(number)\n", to: output)
        }
        #expect(try files == ["Tysha.log", "Tysha.old.log"])
        // Nothing is lost or written twice between the two.
        let lines = try (text("Tysha.old.log") + text("Tysha.log")).split(separator: "\n").compactMap { Int($0) }
        #expect(lines == Array((2000 - lines.count)..<2000))
        #expect(try text("Tysha.log").utf8.count <= 105)
        #expect(try text("Tysha.old.log").utf8.count == 105)
    }

    @Test func goesOnInTheSameFileWhenItCannotStartANewOne() throws {
        let output = try openLog(log)
        write("first", to: output)
        chmod(folder.path, 0o500)
        LogLimit.startNewFile(ifLargerThan: 4, output: output, errors: output)
        write(" second", to: output)
        #expect(try text("Tysha.log") == "first second")
        #expect(try files == ["Tysha.log"])
    }

    @Test func aPipeIsLeftAlone() throws {
        let pipe = Pipe()
        let output = pipe.fileHandleForWriting.fileDescriptor
        write("first", to: output)
        LogLimit.startNewFile(ifLargerThan: 0, output: output, errors: output)
        write(" second", to: output)
        try pipe.fileHandleForWriting.close()
        #expect(try pipe.fileHandleForReading.readToEnd() == Data("first second".utf8))
    }
}
