import Testing
import TyshaCore

/// Which icon and which words the owner sees in the menu bar.
struct StatusTests {
    var mac = Simulation()

    init() {
        mac.launchTysha()
    }

    private func status(isAllowed: Bool = true) -> Status { mac.logic!.status(isAllowed: isAllowed) }

    @Test mutating func followsAnOrdinaryDictation() {
        #expect(status().icon == .waiting)
        #expect(status().text == "Чекаю на диктовку")
        mac.claudeStarts()
        #expect(status().icon == .waiting, "they are not off yet")
        mac.wait(5)
        #expect(status().icon == .turnedOff)
        #expect(status().text == "Вимкнула звук у Discord до кінця диктовки")
        mac.discord.unknown = .discordNotAnswering
        mac.claudeStops()
        mac.wait(5)
        #expect(status().icon == .turnedOff)
        #expect(status().text == "Повертаю звук у Discord")
        mac.discord.unknown = nil
        mac.wait(5)
        #expect(status().icon == .waiting)
        #expect(status().text == "Чекаю на диктовку")
    }

    @Test mutating func saysThatItLeavesADictationAlone() {
        mac.discord.ownerPressesHeadphones()
        mac.claudeStarts()
        mac.wait(5)
        #expect(status().icon == .waiting)
        #expect(status().text == "Диктовка йде, звук у Discord не чіпаю")
        mac.claudeStops()
        mac.wait(5)
        #expect(status().text == "Чекаю на диктовку")
    }

    @Test mutating func aPauseIsSeenAllTheTime() {
        mac.pauseTysha()
        #expect(status().icon == .paused)
        #expect(status().isPaused)
        mac.claudeStarts()
        mac.wait(5)
        #expect(status().icon == .paused)
        #expect(status().text == "Пауза: під час диктовки звук не вимикаю")
        mac.resumeTysha()
        mac.wait(1)
        #expect(status().icon == .turnedOff)
        #expect(!status().isPaused)
    }

    @Test mutating func headphonesThatAreStillOffComeBeforeEverythingElse() {
        mac.claudeStarts()
        mac.wait(5)
        mac.discord.unknown = .notAllowed
        mac.pauseTysha()
        mac.wait(5)
        #expect(status(isAllowed: true).icon == .turnedOff)
        #expect(status(isAllowed: true).text == "Повертаю звук у Discord")
        #expect(status(isAllowed: false).icon == .turnedOff)
        #expect(status(isAllowed: false).text == "Немає дозволу, тому не можу повернути звук у Discord")
        #expect(status(isAllowed: false).isPaused, "the menu offers to resume")
        mac.discord.unknown = nil
        mac.wait(5)
        #expect(status().icon == .paused)
    }

    @Test mutating func withoutThePermissionItSaysSo() {
        #expect(status(isAllowed: false).icon == .noPermission)
        #expect(status(isAllowed: false).text == "Немає дозволу, тому звук у Discord не вимикаю")
        #expect(!status(isAllowed: false).isAllowed)
        mac.pauseTysha()
        #expect(status(isAllowed: false).icon == .paused, "in a pause the permission is not needed")
        #expect(!status(isAllowed: false).isAllowed, "but the menu still says where to give it")
    }
}
