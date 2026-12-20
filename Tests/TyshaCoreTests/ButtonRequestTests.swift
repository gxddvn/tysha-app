import Testing
import TyshaCore

struct ButtonRequestTests {
    var request = ButtonRequest(repeatSeconds: 10)

    @Test mutating func asksOnceAndLeavesDiscordInPeace() {
        #expect(request.isDue(for: 1, at: 100))
        request.wasMade(to: 1, at: 100)
        #expect(!request.isDue(for: 1, at: 100.25))
        #expect(!request.isDue(for: 1, at: 109.9))
    }

    @Test mutating func asksAgainMuchLaterInCaseTheRequestGotLost() {
        request.wasMade(to: 1, at: 100)
        #expect(request.isDue(for: 1, at: 110))
        request.wasMade(to: 1, at: 110)
        #expect(!request.isDue(for: 1, at: 111))
    }

    @Test mutating func aNewDiscordProcessIsAskedAtOnce() {
        request.wasMade(to: 1, at: 100)
        #expect(request.isDue(for: 2, at: 101))
    }
}
