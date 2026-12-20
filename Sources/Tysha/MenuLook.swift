import AppKit
import SwiftUI
import TyshaCore

/// The colours of the menu. They are also in docs/specs/DM-APP-004.md, because Windows has to look the same.
struct MenuLook {
    let isDark: Bool

    var panel: Color { isDark ? Color(hex: 0x2A2A2E) : Color(hex: 0xF6F6F8) }
    var text: Color { isDark ? Color(hex: 0xF5F5F5) : Color(hex: 0x1C1C1C) }
    var dimText: Color { isDark ? Color(hex: 0xA3A3A3) : Color(hex: 0x6B6B6B) }
    var smallButton: Color { isDark ? .white.opacity(0.08) : .black.opacity(0.055) }
    var edge: Color { isDark ? .white.opacity(0.16) : .black.opacity(0.14) }

    var green: Color { Color(hex: isDark ? 0x32D074 : 0x1FA85A) }
    var violet: Color { Color(hex: isDark ? 0x9A8CFF : 0x6A55E0) }
    var gray: Color { Color(hex: isDark ? 0x9AA3B2 : 0x707A8C) }
    var yellow: Color { Color(hex: isDark ? 0xFFB83D : 0xD98200) }
    var red: Color { Color(hex: isDark ? 0xFF6159 : 0xDB3A32) }

    /// The words and the drawings on the coloured part, which is the same on both backgrounds.
    static let ink = Color(hex: 0x1B2340)
    static let settingsButton = Color(hex: 0xF5AE32)
}

extension Status.Mood {
    /// The coloured part of the menu, from its top to its bottom.
    var scene: [Color] {
        switch self {
        case .active: [Color(hex: 0x9BF0D8), Color(hex: 0x2FB8A8)]
        case .soundOff: [Color(hex: 0xC3B8FF), Color(hex: 0x7B6AE0)]
        case .paused: [Color(hex: 0xD5DCE8), Color(hex: 0x98A5BA)]
        case .noPermission: [Color(hex: 0xFFE39A), Color(hex: 0xF5AE32)]
        case .error: [Color(hex: 0xFFBBA8), Color(hex: 0xEE6352)]
        }
    }

    /// From the folder Resources of this repository.
    var cat: NSImage {
        let name =
            switch self {
            case .active: "cat-active"
            case .soundOff: "cat-sound-off"
            case .paused: "cat-paused"
            case .noPermission: "cat-no-permission"
            case .error: "cat-error"
            }
        // None when Tysha runs outside its app. Then there is only no cat.
        return Bundle.main.image(forResource: name) ?? NSImage()
    }

    /// Next to the title. Every mood has a shape of its own, so nobody has to tell the colours apart.
    var signName: String {
        switch self {
        case .active: "circle.fill"
        case .soundOff: "moon.fill"
        case .paused: "pause.fill"
        case .noPermission: "exclamationmark.triangle.fill"
        case .error: "xmark.octagon.fill"
        }
    }

    func signColor(_ look: MenuLook) -> Color {
        switch self {
        case .active: look.green
        case .soundOff: look.violet
        case .paused: look.gray
        case .noPermission: look.yellow
        case .error: look.red
        }
    }

    /// In the menu bar. Filled are those with which friends hear a dictation.
    private var iconName: String {
        switch self {
        case .active: "headphones"
        case .soundOff: "headphones.slash"
        case .paused: "pause.circle.fill"
        case .noPermission, .error: signName
        }
    }

    /// Black or white like all the others in the menu bar. A colour means that the owner has to do something, and it is
    /// in the picture itself: macOS draws a tint of the button black there.
    var icon: NSImage? {
        let icon = NSImage(systemSymbolName: iconName, accessibilityDescription: "Tysha")
        let colors: [Color]
        switch self {
        case .active, .soundOff, .paused: return icon
        case .noPermission: colors = [MenuLook.ink, Color(hex: 0xF5AE32)]
        case .error: colors = [.white, Color(hex: 0xF0483E)]
        }
        let colored = icon?.withSymbolConfiguration(.init(paletteColors: colors.map { NSColor($0) }))
        colored?.isTemplate = false
        return colored
    }
}

extension Color {
    fileprivate init(hex: UInt32) {
        func part(_ shift: UInt32) -> Double { Double(hex >> shift & 0xFF) / 255 }
        self.init(.sRGB, red: part(16), green: part(8), blue: part(0))
    }
}
