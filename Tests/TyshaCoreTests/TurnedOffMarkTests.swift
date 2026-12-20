import Foundation
import Testing
import TyshaCore

/// The real file, in a temporary folder.
final class TurnedOffMarkTests {
    private let folder = URL.temporaryDirectory.appending(path: "tysha-tests-\(UUID().uuidString)")
    private var mark: TurnedOffMark { TurnedOffMark(folder: folder) }

    init() throws {
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
    }

    deinit {
        try? FileManager.default.removeItem(at: folder)
    }

    @Test func isThereOnlyBetweenSaveAndRemove() throws {
        #expect(try mark.ageSeconds() == nil)
        try mark.save()
        #expect(try mark.ageSeconds() != nil)
        try mark.remove()
        #expect(try mark.ageSeconds() == nil)
        #expect(try FileManager.default.contentsOfDirectory(atPath: folder.path).isEmpty)
    }

    @Test func removingWhatIsNotThereIsFine() throws {
        try mark.remove()
    }

    @Test func tellsItsAgeAndGetsYoungAgain() throws {
        try mark.save()
        let hourAgo = Date(timeIntervalSinceNow: -3600)
        try FileManager.default.setAttributes([.modificationDate: hourAgo], ofItemAtPath: mark.file.path)
        let old = try #require(try mark.ageSeconds())
        #expect(abs(old - 3600) < 60)
        try mark.save()
        let young = try #require(try mark.ageSeconds())
        #expect(abs(young) < 60)
    }

    @Test func saysWhenItCannotBeSaved() throws {
        try FileManager.default.removeItem(at: folder)
        #expect(throws: (any Error).self) { try self.mark.save() }
    }
}
