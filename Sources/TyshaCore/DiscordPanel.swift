/// One element of a window, and all that Tysha may ask about it: never a label or a text.
public protocol WindowElement {
    var classNames: [String] { get throws }
    var isSwitch: Bool { get throws }
    var children: [Self] { get throws }
}

/// The bottom-left panel of Discord, the only part of its window that Tysha uses.
public struct DiscordPanel<Element: WindowElement> {
    public let element: Element
    /// The microphone, then the headphones. Found by their place: the labels depend on the language of Discord.
    public let switches: [Element]
    public let isInVoice: Bool

    public var headphones: Element? { switches.count == 2 ? switches[1] : nil }
}

extension Settings.Discord {
    /// Goes through the window in order and stops at the panel. The chat comes after it and is skipped anyway.
    public func findPanel<Element: WindowElement>(in window: Element) throws -> DiscordPanel<Element>? {
        var waiting = [window]
        var visited = 0
        while let element = waiting.popLast(), visited < maximumElements {
            visited += 1
            let names = try element.classNames
            if names.contains(where: { $0.hasPrefix(panelClassPrefix) }) { return try readPanel(element) }
            if names.contains(where: { name in chatClassPrefixes.contains(where: name.hasPrefix) }) { continue }
            waiting += try element.children.reversed()
        }
        return nil
    }

    /// Reads the panel again without looking for it.
    public func readPanel<Element: WindowElement>(_ panel: Element) throws -> DiscordPanel<Element> {
        var waiting = [panel]
        var visited = 0
        var switches: [Element] = []
        var isInVoice = false
        while let element = waiting.popLast(), visited < maximumElements {
            visited += 1
            if try element.isSwitch { switches.append(element) }
            if try element.classNames.contains(where: { $0.hasPrefix(voiceClassPrefix) }) { isInVoice = true }
            waiting += try element.children.reversed()
        }
        return DiscordPanel(element: panel, switches: switches, isInVoice: isInVoice)
    }
}
