import Testing
import TyshaCore

struct DiscordReadingTests {
    private func reading(
        microphoneOff: Bool? = false, pressed: Bool?, red: Bool, inVoice: Bool = true
    ) -> DiscordReading {
        DiscordReading(
            buttons: [ButtonSigns(isPressed: microphoneOff, isRed: false), ButtonSigns(isPressed: pressed, isRed: red)],
            isInVoice: inVoice)
    }

    @Test(arguments: [true, false])
    func bothSignsOfTheButtonGiveTheState(microphoneOff: Bool) {
        #expect(reading(microphoneOff: microphoneOff, pressed: false, red: false).headphones == .on)
        #expect(reading(microphoneOff: microphoneOff, pressed: true, red: true).headphones == .off)
    }

    /// What a button shows right after a press, before Discord reacts.
    @Test func thePressedButtonAloneIsNotBelieved() {
        #expect(reading(pressed: true, red: false).headphones == .unknown(.signsDisagree))
        #expect(reading(pressed: false, red: true).headphones == .unknown(.signsDisagree))
        #expect(reading(microphoneOff: true, pressed: false, red: true).headphones == .unknown(.signsDisagree))
    }

    @Test func withoutTheRedLookTheMicrophoneIsTheSecondSign() {
        #expect(reading(microphoneOff: true, pressed: true, red: false).headphones == .off)
    }

    @Test func tellsTheMicrophoneAndTheVoiceChannelApartFromTheHeadphones() {
        let microphoneOnly = reading(microphoneOff: true, pressed: false, red: false, inVoice: false)
        #expect(microphoneOnly.headphones == .on)
        #expect(microphoneOnly.isMicrophoneOff == true)
        #expect(microphoneOnly.isInVoice == false)
    }

    @Test(arguments: [0, 1, 3])
    func anotherNumberOfButtonsIsUnknown(count: Int) {
        let buttons = Array(repeating: ButtonSigns(isPressed: false, isRed: false), count: count)
        #expect(DiscordReading(buttons: buttons, isInVoice: true).headphones == .unknown(.buttonsNotRecognized))
    }

    @Test func aButtonThatCannotBeReadIsUnknown() {
        #expect(reading(microphoneOff: nil, pressed: true, red: true).headphones == .unknown(.buttonsNotRecognized))
        #expect(reading(pressed: nil, red: true).headphones == .unknown(.buttonsNotRecognized))
    }

    @Test func theLogLineNamesTheStateOrTheReason() {
        #expect("\(reading(pressed: false, red: false))" == "headphones on, microphone on, in voice")
        #expect("\(reading(microphoneOff: true, pressed: true, red: true, inVoice: false))"
            == "headphones off, microphone off, not in voice")
        #expect("\(DiscordReading(unknown: .screenLocked))" == "headphones unknown: the screen is locked")
    }
}
