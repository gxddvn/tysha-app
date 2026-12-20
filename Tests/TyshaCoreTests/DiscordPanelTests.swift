import Testing
import TyshaCore

/// A made-up window. Remembers what was looked at.
private final class FakeElement: WindowElement {
    struct NoAnswer: Error {}

    let classNames: [String]
    let isSwitch: Bool
    private let content: [FakeElement]
    private let answers: Bool
    private(set) var lookedInside = false

    init(_ classNames: String..., isSwitch: Bool = false, answers: Bool = true, content: [FakeElement] = []) {
        self.classNames = classNames
        self.isSwitch = isSwitch
        self.answers = answers
        self.content = content
    }

    var children: [FakeElement] {
        get throws {
            lookedInside = true
            guard answers else { throw NoAnswer() }
            return content
        }
    }
}

struct DiscordPanelTests {
    private let settings = Settings.Discord()
    private let microphone = FakeElement("button_Y-8oZW", isSwitch: true)
    private let headphones = FakeElement("button_Y-8oZW", isSwitch: true)
    private let chat = FakeElement("chat_f75fb0", content: [FakeElement("panels_fake")])

    /// The structure recorded in docs/proofs/DM-RES-002.log.
    private func panel(inVoice: Bool) -> FakeElement {
        let voice = FakeElement("rtcConnectionStatusConnected_4LJE6I", "rtcConnectionStatusLabel_4LJE6I")
        return FakeElement("panels_pog62O", content: [
            FakeElement("wrapper_9U6LUN", content: [FakeElement(content: inVoice ? [voice] : [])]),
            FakeElement("container_g6VwXp", content: [
                FakeElement("accountPopoutButtonWrapper_g6VwXp"),
                microphone, FakeElement("buttonChevron_gKpIZP"),
                headphones, FakeElement("buttonChevron_gKpIZP"),
            ]),
        ])
    }

    private func window(_ parts: FakeElement...) -> FakeElement {
        FakeElement("RootView", content: [FakeElement("appMount_gEkNtR", content: parts)])
    }

    @Test(arguments: [true, false])
    func findsTheSwitchesInTheirOrderAndTheVoiceConnection(inVoice: Bool) throws {
        let guilds = FakeElement("guilds_pog62O")
        let found = try #require(try settings.findPanel(in: window(guilds, panel(inVoice: inVoice), chat)))
        #expect(found.switches.map(ObjectIdentifier.init) == [microphone, headphones].map(ObjectIdentifier.init))
        #expect(found.isInVoice == inVoice)
    }

    @Test func switchesOutsideThePanelDoNotCount() throws {
        let other = FakeElement("settings_abc", content: [FakeElement(isSwitch: true)])
        let found = try #require(try settings.findPanel(in: window(other, panel(inVoice: true))))
        #expect(found.switches.count == 2)
    }

    @Test func neverLooksInsideTheChat() throws {
        #expect(try settings.findPanel(in: window(chat)) == nil)
        #expect(!chat.lookedInside)
        _ = try settings.findPanel(in: window(chat, panel(inVoice: true)))
        #expect(!chat.lookedInside)
    }

    @Test func aWindowWithoutThePanelGivesNothing() throws {
        #expect(try settings.findPanel(in: window(FakeElement("guilds_pog62O"))) == nil)
    }

    @Test func stopsWhenTheWindowHasTooManyElements() throws {
        var settings = settings
        settings.maximumElements = 3
        let far = window(FakeElement("a"), FakeElement("b"), panel(inVoice: true))
        #expect(try settings.findPanel(in: far) == nil)
    }

    /// Otherwise "Discord does not answer" would look like "there are no buttons".
    @Test func aSilentDiscordIsAnErrorAndNotAnEmptyWindow() {
        #expect(throws: FakeElement.NoAnswer.self) {
            try settings.findPanel(in: window(FakeElement("guilds_pog62O", answers: false)))
        }
    }
}
