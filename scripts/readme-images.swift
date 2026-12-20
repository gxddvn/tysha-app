// Draws the pictures of the README. The menu in them is the real one: its view from Sources/Tysha, filled with the
// statuses of TyshaCore. Started by readme-images.sh. Touches neither Discord nor the installed Tysha.
import AppKit
import SwiftUI
@testable import TyshaCore

@main
@MainActor
enum ReadmeImages {
    static func main() throws {
        guard CommandLine.arguments.count == 3, let icon = NSImage(contentsOfFile: CommandLine.arguments[1]) else {
            FileHandle.standardError.write(Data("usage: readme-images icon.svg folder\n".utf8))
            exit(64)
        }
        let folder = URL(filePath: CommandLine.arguments[2])
        // For the windows of macOS. No Dock icon, and nothing is ever shown on the screen.
        NSApplication.shared.setActivationPolicy(.prohibited)

        for language in Language.allCases {
            let words = Words(language)
            let code = language == .english ? "en" : "uk"
            try save(Hero(words: words, icon: icon), as: "hero-\(code)", in: folder)
            try save(Steps(words: words), as: "steps-\(code)", in: folder)
            for isDark in [false, true] {
                let theme = isDark ? "dark" : "light"
                try save(
                    Menus(words: words, isDark: isDark, statuses: [.waiting, .soundOff, .paused]),
                    as: "menu-\(code)-\(theme)", in: folder)
                try save(
                    Menus(
                        words: words, isDark: isDark, statuses: [.notAllowed, .broken, .broken],
                        showsDetailsOfLast: true),
                    as: "problems-\(code)-\(theme)", in: folder)
                try save(
                    Windows(words: words, icon: icon, isDark: isDark), as: "install-\(code)-\(theme)", in: folder)
            }
        }
        for (name, status) in [
            ("active", Status.waiting), ("sound-off", .soundOff), ("paused", .paused), ("no-permission", .notAllowed),
            ("error", .broken),
        ] {
            try save(MenuBarSign(mood: status.mood), as: "icon-\(name)", in: folder)
        }
    }

    /// Twice as many pixels as points, for the screens of today.
    private static func save(_ picture: some View, as name: String, in folder: URL) throws {
        let renderer = ImageRenderer(content: picture)
        renderer.scale = 2
        var data: Data?
        // SwiftUI gives 16 bits in the colours of this screen. A web page needs 8 in sRGB, and that is ten times smaller.
        renderer.render { size, draw in
            let width = Int(size.width * 2)
            let height = Int(size.height * 2)
            let context = CGContext(
                data: nil, width: width, height: height, bitsPerComponent: 8, bytesPerRow: 0,
                space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
            context.scaleBy(x: 2, y: 2)
            draw(context)
            data = NSBitmapImageRep(cgImage: context.makeImage()!).representation(using: .png, properties: [:])
        }
        guard let data else { throw CocoaError(.fileWriteUnknown) }
        try data.write(to: folder.appending(path: name + ".png"))
    }
}

// MARK: - The words that are only in the pictures

@MainActor
private struct Words {
    let language: Language
    var texts: Texts { Texts(language) }

    init(_ language: Language) { self.language = language }

    private func say(_ ukrainian: String, _ english: String) -> String { language == .ukrainian ? ukrainian : english }

    var slogan: String { say("Диктуй Claude.\nДрузі чують тишу.", "Talk to Claude.\nFriends hear silence.") }
    var subtitle: String {
        say("Вимикає навушники в Discord, поки ти диктуєш,\nі повертає їх, щойно закінчиш.",
            "Turns off your Discord headphones while you dictate\nand puts them back when you finish.")
    }
    var steps: [(Status.Mood, String, String)] {
        [
            (.active, say("Ти починаєш диктувати", "You start dictating"),
             say("Claude вмикає мікрофон,\nі Tysha це помічає", "Claude turns the microphone on,\nand Tysha notices")),
            (.soundOff, say("Навушники вимкнено", "The headphones go off"),
             say("Друзі не чують тебе,\nа ти не чуєш друзів", "Friends don’t hear you,\nand you don’t hear them")),
            (.active, say("Ти закінчуєш", "You finish"),
             say("За півтори секунди\nвсе знову як було", "A second and a half later\neverything is back")),
        ]
    }
}

extension Status {
    fileprivate static let waiting = Status(message: .waiting, isPaused: false, isAllowed: true)
    fileprivate static let soundOff = Status(message: .keepsSoundOff, isPaused: false, isAllowed: true)
    fileprivate static let paused = Status(message: .sleeps, isPaused: true, isAllowed: true)
    fileprivate static let notAllowed = Status(message: .needsPermission, isPaused: false, isAllowed: false)
    fileprivate static let broken = Status(message: .failed(.buttonsNotVisible), isPaused: false, isAllowed: true)
}

// MARK: - The pictures

/// The real menu.
private struct Menu: View {
    let words: Words
    let status: Status
    let isDark: Bool
    var showsDetails = false

    private var model: MenuModel {
        let model = MenuModel(status: status, language: words.language, systemTheme: isDark ? .dark : .light)
        model.showsDetails = showsDetails
        return model
    }

    var body: some View {
        MenuView(model: model, onSize: { _ in })
            .environment(\.colorScheme, isDark ? .dark : .light)
            .compositingGroup()
            .shadow(color: .black.opacity(isDark ? 0.45 : 0.22), radius: 12, y: 6)
    }
}

private struct Menus: View {
    let words: Words
    let isDark: Bool
    let statuses: [Status]
    var showsDetailsOfLast = false

    var body: some View {
        HStack(alignment: .top, spacing: 28) {
            ForEach(statuses.indices, id: \.self) { index in
                Menu(
                    words: words, status: statuses[index], isDark: isDark,
                    showsDetails: showsDetailsOfLast && index == statuses.indices.last)
            }
        }
        .padding(EdgeInsets(top: 10, leading: 20, bottom: 26, trailing: 20))
    }
}

private struct Hero: View {
    let words: Words
    let icon: NSImage

    private static let night = [Color(.sRGB, red: 0.21, green: 0.2, blue: 0.43), MenuLook.ink]

    var body: some View {
        ZStack(alignment: .topLeading) {
            LinearGradient(colors: Self.night, startPoint: .topTrailing, endPoint: .bottomLeading)
            RadialGradient(
                colors: [Status.Mood.soundOff.scene[1].opacity(0.55), .clear], center: UnitPoint(x: 0.82, y: 0.45),
                startRadius: 0, endRadius: 420)
            Wave().frame(width: 1000, height: 110).offset(y: 322)
            VStack(alignment: .leading, spacing: 0) {
                HStack(spacing: 14) {
                    Image(nsImage: icon).resizable().frame(width: 92, height: 92)
                    Text(verbatim: "Tysha").font(.system(size: 58, weight: .heavy, design: .rounded))
                }
                .padding(.leading, -8)
                Text(words.slogan)
                    .font(.system(size: 34, weight: .bold, design: .rounded))
                    .padding(.top, 22)
                Text(words.subtitle)
                    .font(.system(size: 17, weight: .medium, design: .rounded))
                    .lineSpacing(4)
                    .foregroundStyle(.white.opacity(0.75))
                    .padding(.top, 14)
            }
            .foregroundStyle(.white)
            .padding(EdgeInsets(top: 58, leading: 56, bottom: 0, trailing: 0))
            menuBar.offset(x: 586)
            Menu(words: words, status: .soundOff, isDark: true).scaleEffect(1.12, anchor: .top).offset(x: 622, y: 56)
        }
        .frame(width: 1000, height: 460, alignment: .topLeading)
        .clipShape(.rect(cornerRadius: 26, style: .continuous))
    }

    private var menuBar: some View {
        HStack(spacing: 18) {
            sign(.soundOff)
                .padding(.horizontal, 7)
                .frame(height: 24)
                .background(.white.opacity(0.22), in: .rect(cornerRadius: 5))
            Image(systemName: "wifi")
            Image(systemName: "battery.75percent")
            Image(systemName: "switch.2")
            Text(verbatim: "21:07")
        }
        .font(.system(size: 14, weight: .semibold))
        .foregroundStyle(.white.opacity(0.92))
        .padding(.leading, 168)
        .frame(width: 414, height: 34, alignment: .leading)
        .background(.black.opacity(0.22), in: UnevenRoundedRectangle(bottomLeadingRadius: 12))
    }
}

/// The sound of a voice that becomes silence.
private struct Wave: View {
    var body: some View {
        HStack(spacing: 8) {
            ForEach(0..<72, id: \.self) { index in
                let x = Double(index) / 71
                let fade = pow(max(0, 1 - x * 1.75), 1.4)
                let voice = abs(sin(Double(index) * 0.9) * 0.65 + sin(Double(index) * 2.3) * 0.35)
                Capsule().fill(.white.opacity(0.07 + 0.06 * fade)).frame(width: 6, height: 6 + 100 * voice * fade)
            }
        }
    }
}

private struct Steps: View {
    let words: Words

    var body: some View {
        HStack(spacing: 14) {
            ForEach(words.steps.indices, id: \.self) { index in
                if index > 0 {
                    Image(systemName: "arrow.right")
                        .font(.system(size: 20, weight: .heavy))
                        .foregroundStyle(Color(.sRGB, red: 0.5, green: 0.5, blue: 0.62))
                }
                card(index + 1, words.steps[index])
            }
        }
    }

    private func card(_ number: Int, _ step: (mood: Status.Mood, title: String, text: String)) -> some View {
        ZStack(alignment: .topLeading) {
            LinearGradient(colors: step.mood.scene, startPoint: .top, endPoint: .bottom)
            Circle().fill(.white.opacity(0.25)).frame(width: 210, height: 210).offset(x: 46, y: 106)
            Image(nsImage: step.mood.cat).resizable().scaledToFit().frame(width: 160).offset(x: 71, y: 124)
            VStack(alignment: .leading, spacing: 5) {
                HStack(spacing: 8) {
                    Text(verbatim: "\(number)")
                        .font(.system(size: 14, weight: .heavy, design: .rounded))
                        .frame(width: 24, height: 24)
                        .background(.white.opacity(0.92), in: .circle)
                    Text(step.title).font(.system(size: 18, weight: .bold, design: .rounded))
                }
                Text(step.text)
                    .font(.system(size: 14, weight: .medium, design: .rounded))
                    .lineSpacing(2)
                    .opacity(0.85)
            }
            .foregroundStyle(MenuLook.ink)
            .padding(16)
        }
        .frame(width: 302, height: 262, alignment: .topLeading)
        .clipShape(.rect(cornerRadius: 22, style: .continuous))
    }
}

/// The icon as it looks in a dark menu bar.
private struct MenuBarSign: View {
    let mood: Status.Mood

    var body: some View {
        sign(mood)
            .font(.system(size: 17, weight: .medium))
            .foregroundStyle(.white)
            .frame(width: 44, height: 30)
            .background(Color(.sRGB, red: 0.2, green: 0.2, blue: 0.34), in: .rect(cornerRadius: 8, style: .continuous))
    }
}

/// The picture that Tysha puts into the menu bar.
@MainActor
private func sign(_ mood: Status.Mood) -> some View {
    let icon = mood.icon ?? NSImage()
    return Image(nsImage: icon).renderingMode(icon.isTemplate ? .template : .original)
}

/// The windows that Tysha shows while it installs itself. They are made by macOS, as in OpenedByHand.swift.
private struct Windows: View {
    let words: Words
    let icon: NSImage
    let isDark: Bool

    var body: some View {
        let texts = words.texts
        HStack(alignment: .top, spacing: 24) {
            window(texts.installTitle, texts.installText, [texts.install, texts.cancel])
            window(texts.permissionTitle, texts.permissionText, [texts.openSettings, texts.later])
            window(texts.installedTitle, texts.installedText, [texts.fine])
        }
        .padding(EdgeInsets(top: 10, leading: 20, bottom: 26, trailing: 20))
    }

    private func window(_ title: String, _ text: String, _ buttons: [String]) -> some View {
        let shape = RoundedRectangle(cornerRadius: 12, style: .continuous)
        return Image(nsImage: picture(title, text, buttons))
            .background(isDark ? Color(.sRGB, white: 0.17) : Color(.sRGB, white: 0.95))
            .clipShape(shape)
            .overlay { shape.strokeBorder(isDark ? .white.opacity(0.18) : .black.opacity(0.14), lineWidth: 0.7) }
            .compositingGroup()
            .shadow(color: .black.opacity(isDark ? 0.45 : 0.22), radius: 12, y: 6)
    }

    private func picture(_ title: String, _ text: String, _ buttons: [String]) -> NSImage {
        let alert = NSAlert()
        alert.messageText = title
        alert.informativeText = text
        alert.icon = icon
        for button in buttons { alert.addButton(withTitle: button) }
        alert.window.appearance = NSAppearance(named: isDark ? .darkAqua : .aqua)
        alert.layout()
        guard let view = alert.window.contentView else { return NSImage() }
        let size = view.bounds.size
        let bitmap = NSBitmapImageRep(
            bitmapDataPlanes: nil, pixelsWide: Int(size.width * 2), pixelsHigh: Int(size.height * 2), bitsPerSample: 8,
            samplesPerPixel: 4, hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0,
            bitsPerPixel: 0)!
        bitmap.size = size
        view.cacheDisplay(in: view.bounds, to: bitmap)
        let image = NSImage(size: size)
        image.addRepresentation(bitmap)
        return image
    }
}
