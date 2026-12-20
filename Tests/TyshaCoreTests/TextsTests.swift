import Testing
import TyshaCore

struct TextsTests {
    private static let messages: [Status.Message] =
        [
            .waiting, .leavesDictationAlone, .keepsSoundOff, .bringsSoundBack, .sleeps, .sleepsWithoutPermission,
            .needsPermission, .needsPermissionToBringSoundBack,
        ] + Trouble.allCases.flatMap { [.failed($0), .cannotBringSoundBack($0)] }

    private static func all(_ language: Language) -> [String] {
        let texts = Texts(language)
        return Status.Mood.allCases.map(texts.title) + messages.map(texts.text) + messages.compactMap(texts.details) + [
            texts.pause, texts.pauseHint, texts.resume, texts.resumeHint, texts.quit, texts.quitHint,
            texts.themeHint(.light, isSystem: true), texts.themeHint(.dark, isSystem: false),
            texts.chooseLanguage, texts.openSettings, texts.showDetails, texts.hideDetails,
        ] + windows(texts)
    }

    private static func windows(_ texts: Texts) -> [String] {
        let problems: [InstallationProblem] = [.doesNotStop, .doesNotStart, .notAnApp, .other("1")]
        return problems.map(texts.text) + [
            texts.installTitle, texts.installText, texts.install, texts.updateTitle,
            texts.updateText(from: "1", to: "2"), texts.update, texts.cancel, texts.permissionTitle,
            texts.permissionText, texts.later, texts.installedTitle, texts.installedText, texts.updatedTitle,
            texts.updatedText("2"), texts.fine, texts.runningTitle("1"), texts.runningText, texts.remove,
            texts.removeTitle, texts.removeText, texts.removeNow, texts.removedTitle,
            texts.removedText(leavesHeadphonesOff: true), texts.removedText(leavesHeadphonesOff: false),
            texts.problemTitle,
        ]
    }

    private static func isCyrillic(_ text: String) -> Bool {
        text.unicodeScalars.contains { (0x400...0x4FF).contains($0.value) }
    }

    @Test func everyTextIsInItsLanguage() {
        for text in Self.all(.ukrainian) { #expect(Self.isCyrillic(text), "\(text)") }
        for text in Self.all(.english) { #expect(!Self.isCyrillic(text) && !text.isEmpty, "\(text)") }
    }

    @Test(arguments: Language.allCases)
    func onlyAnErrorHasDetails(language: Language) {
        for message in Self.messages {
            let status = Texts(language).details(message)
            switch message {
            case .failed, .cannotBringSoundBack: #expect(status != nil)
            default: #expect(status == nil)
            }
        }
    }

    /// Five lines next to the cat. A longer one would run into the buttons.
    @Test(arguments: Language.allCases)
    func theCatHasRoomForItsWords(language: Language) {
        for message in Self.messages { #expect(Texts(language).text(message).count <= 75, "\(message)") }
    }
}

struct LanguageTests {
    @Test func theChoiceOfTheOwnerComesFirst() {
        #expect(Language(saved: "en", preferred: ["uk-UA"]) == .english)
        #expect(Language(saved: "uk", preferred: ["en-US"]) == .ukrainian)
    }

    @Test(arguments: [
        (["uk-UA"], Language.ukrainian), (["en-US", "uk-ME", "ru-ME"], .ukrainian), (["uk"], .ukrainian),
        (["en-US", "de-DE"], .english), (["ukx-XX"], .english), ([], .english),
    ])
    func theFirstRunLooksAtTheLanguagesOfMacOS(preferred: [String], language: Language) {
        #expect(Language(saved: nil, preferred: preferred) == language)
        #expect(Language(saved: "something else", preferred: preferred) == language)
    }
}
