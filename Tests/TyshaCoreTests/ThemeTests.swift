import Testing
import TyshaCore

struct ThemeTests {
    @Test(arguments: [nil, "", "something else"])
    func withoutAChoiceItLooksLikeMacOS(saved: String?) {
        let choice = ThemeChoice(saved: saved)
        for system in Theme.allCases { #expect(choice.theme(system: system) == system) }
    }

    @Test(arguments: Theme.allCases)
    func everyClickChangesWhatIsSeen(system: Theme) {
        var choice = ThemeChoice(saved: nil)
        choice.toggle(system: system)
        #expect(choice.theme(system: system) == system.other)
        choice.toggle(system: system)
        #expect(choice.theme(system: system) == system)
        #expect(choice.chosen == nil, "it follows macOS again")
        #expect(choice.theme(system: system.other) == system.other)
    }

    /// macOS may change from light to dark in the evening.
    @Test(arguments: Theme.allCases)
    func theChoiceStaysWhenMacOSChanges(system: Theme) {
        var choice = ThemeChoice(saved: nil)
        choice.toggle(system: system)
        let chosen = system.other
        #expect(choice.theme(system: chosen) == chosen)
        #expect(choice.theme(system: system) == chosen)
        // A click while macOS happens to look the same still changes what is seen.
        choice.toggle(system: chosen)
        #expect(choice.theme(system: chosen) == system)
    }

    @Test(arguments: Theme.allCases)
    func theChoiceSurvivesARestart(chosen: Theme) {
        let choice = ThemeChoice(saved: chosen.rawValue)
        for system in Theme.allCases { #expect(choice.theme(system: system) == chosen) }
    }
}
