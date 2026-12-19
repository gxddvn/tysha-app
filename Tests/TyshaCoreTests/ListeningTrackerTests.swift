import Testing
import TyshaCore

struct ListeningTrackerTests {
    var tracker = ListeningTracker()

    @Test mutating func reportsTheStartAndTheEnd() {
        #expect(tracker.update(microphoneUse: [false]) == nil)
        #expect(tracker.update(microphoneUse: [true]) == .started)
        #expect(tracker.isListening)
        #expect(tracker.update(microphoneUse: [false]) == .stopped)
        #expect(!tracker.isListening)
    }

    @Test mutating func reportsTheStartWhenClaudeWasAlreadyListeningAtLaunch() {
        #expect(tracker.update(microphoneUse: [true]) == .started)
    }

    @Test mutating func oneListeningProcessOfSeveralIsEnough() {
        #expect(tracker.update(microphoneUse: [false, true, false]) == .started)
    }

    @Test mutating func movingTheMicrophoneBetweenProcessesChangesNothing() {
        _ = tracker.update(microphoneUse: [true, false])
        #expect(tracker.update(microphoneUse: [true, true]) == nil)
        #expect(tracker.update(microphoneUse: [false, true]) == nil)
        #expect(tracker.update(microphoneUse: [false, false]) == .stopped)
    }

    @Test mutating func aProcessThatQuitsWhileListeningEndsTheDictation() {
        _ = tracker.update(microphoneUse: [false, true])
        #expect(tracker.update(microphoneUse: [false]) == .stopped)
    }

    @Test mutating func seesADictationAfterClaudeRestarts() {
        _ = tracker.update(microphoneUse: [true])
        #expect(tracker.update(microphoneUse: []) == .stopped)
        #expect(tracker.update(microphoneUse: []) == nil)
        #expect(tracker.update(microphoneUse: [false]) == nil)
        #expect(tracker.update(microphoneUse: [true]) == .started)
    }

    @Test mutating func repeatedReadingsAreReportedOnce() {
        #expect(tracker.update(microphoneUse: [true]) == .started)
        #expect(tracker.update(microphoneUse: [true]) == nil)
        #expect(tracker.update(microphoneUse: [false]) == .stopped)
        #expect(tracker.update(microphoneUse: [false]) == nil)
    }

    @Test mutating func aBlinkIsReportedAsItIs() {
        #expect(tracker.update(microphoneUse: [true]) == .started)
        #expect(tracker.update(microphoneUse: [false]) == .stopped)
        #expect(tracker.update(microphoneUse: [true]) == .started)
    }

    @Test mutating func anUnknownStateKeepsTheLastAnswer() {
        #expect(tracker.update(microphoneUse: [nil]) == nil)
        #expect(tracker.update(microphoneUse: [nil, true]) == .started)
        #expect(tracker.update(microphoneUse: [nil, false]) == nil)
        #expect(tracker.isListening)
        #expect(tracker.update(microphoneUse: [false, false]) == .stopped)
    }
}
