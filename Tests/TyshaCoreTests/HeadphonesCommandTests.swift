import Testing
import TyshaCore

struct HeadphonesCommandTests {
    private func reading(off: Bool, inVoice: Bool = true, microphoneOff: Bool = false) -> DiscordReading {
        DiscordReading(
            buttons: [ButtonSigns(isPressed: off || microphoneOff, isRed: off), ButtonSigns(isPressed: off, isRed: off)],
            isInVoice: inVoice)
    }

    @Test func pressesOnlyToChangeTheState() {
        #expect(HeadphonesCommand.turnOff.decision(for: reading(off: false)) == .press)
        #expect(HeadphonesCommand.turnOn.decision(for: reading(off: true)) == .press)
    }

    @Test func aRepeatedCommandDoesNotToggleBack() {
        #expect(HeadphonesCommand.turnOff.decision(for: reading(off: true)) == .leaveAlone(.alreadySo))
        #expect(HeadphonesCommand.turnOn.decision(for: reading(off: false)) == .leaveAlone(.alreadySo))
    }

    @Test func aMicrophoneTurnedOffByHandChangesNothing() {
        #expect(HeadphonesCommand.turnOff.decision(for: reading(off: false, microphoneOff: true)) == .press)
    }

    @Test func outsideAVoiceChannelOnlyTurningOnWorks() {
        #expect(HeadphonesCommand.turnOff.decision(for: reading(off: false, inVoice: false)) == .leaveAlone(.notInVoice))
        #expect(HeadphonesCommand.turnOn.decision(for: reading(off: true, inVoice: false)) == .press)
    }

    @Test(arguments: [
        UnknownReason.discordNotRunning, .notAllowed, .screenLocked, .discordNotAnswering, .buttonsNotVisible,
        .buttonsNotRecognized, .signsDisagree,
    ])
    func anUnknownStateNeverLeadsToAPress(reason: UnknownReason) {
        for command in [HeadphonesCommand.turnOff, .turnOn] {
            #expect(command.decision(for: DiscordReading(unknown: reason)) == .leaveAlone(.unknown(reason)))
        }
    }

    /// The value changes at once by itself, the red look only together with Discord.
    @Test func aPressCountsOnlyWhenDiscordShowsIt() {
        #expect(!HeadphonesCommand.turnOff.isConfirmed(by: ButtonSigns(isPressed: true, isRed: false)))
        #expect(HeadphonesCommand.turnOff.isConfirmed(by: ButtonSigns(isPressed: true, isRed: true)))
        #expect(!HeadphonesCommand.turnOn.isConfirmed(by: ButtonSigns(isPressed: false, isRed: true)))
        #expect(HeadphonesCommand.turnOn.isConfirmed(by: ButtonSigns(isPressed: false, isRed: false)))
        #expect(!HeadphonesCommand.turnOff.isConfirmed(by: ButtonSigns(isPressed: nil, isRed: true)))
    }

    @Test func theLogLineSaysWhatHappenedAndWhy() {
        #expect("\(HeadphonesResult.switched(afterMilliseconds: 27))" == "done, Discord switched in 27 ms")
        #expect("\(HeadphonesResult.leftAlone(.unknown(.notAllowed)))"
            == "nothing pressed, state unknown: no Accessibility permission")
        #expect("\(HeadphonesResult.notConfirmed(.on))" == "pressed, but Discord did not confirm, now headphones on")
    }
}
