import SwiftUI
import TyshaCore

/// What the menu shows and what the owner has opened in it.
@MainActor
final class MenuModel: ObservableObject {
    @Published var status: Status
    @Published var language: Language
    /// The theme of macOS. The one of the menu itself is in its environment.
    @Published var systemTheme: Theme
    @Published var showsDetails = false
    @Published var showsLanguages = false

    var onPause: () -> Void = {}
    var onResume: () -> Void = {}
    var onQuit: () -> Void = {}
    var onLanguage: (Language) -> Void = { _ in }
    var onTheme: () -> Void = {}
    var onSettings: () -> Void = {}

    init(status: Status, language: Language, systemTheme: Theme) {
        self.status = status
        self.language = language
        self.systemTheme = systemTheme
    }

    var texts: Texts { Texts(language) }
}

/// The menu: the cat with the status above, the buttons below, and between them what to do about a problem.
/// The sizes are in docs/specs/DM-APP-004.md.
struct MenuView: View {
    @ObservedObject var model: MenuModel
    /// Tells the panel how large it has to be.
    let onSize: (CGSize) -> Void

    @Environment(\.colorScheme) private var colorScheme
    @State private var isQuitHovered = false
    @State private var isThemeHovered = false

    static let width = 300.0
    private static let corners = RoundedRectangle(cornerRadius: 16, style: .continuous)

    private var theme: Theme { colorScheme == .dark ? .dark : .light }
    private var look: MenuLook { MenuLook(isDark: theme == .dark) }
    private var status: Status { model.status }
    private var texts: Texts { model.texts }

    var body: some View {
        VStack(spacing: 0) {
            CatScene(status: status, texts: texts).overlay(alignment: .topTrailing) { themeButton }
            VStack(spacing: 0) {
                whatToDo
                buttons
                Text(hint)
                    .font(.system(size: 10.5, design: .rounded))
                    .foregroundStyle(look.dimText)
                    .padding(.top, 8)
            }
            .padding(.vertical, 12)
            .overlay(alignment: .bottomLeading) { languages }
        }
        .frame(width: Self.width)
        .background(look.panel)
        .clipShape(Self.corners)
        .overlay { Self.corners.strokeBorder(look.edge, lineWidth: 0.7) }
        .fixedSize()
        .onGeometryChange(for: CGSize.self, of: \.size, action: onSize)
    }

    // MARK: - The theme

    /// Shows the theme of the menu now, and the last line says what a click brings.
    private var themeButton: some View {
        Button(action: model.onTheme) {
            Image(systemName: theme == .dark ? "moon.stars.fill" : "sun.max.fill")
                .font(.system(size: 11, weight: .semibold))
                .foregroundStyle(MenuLook.ink.opacity(0.75))
                .frame(width: 22, height: 22)
                .background(.white.opacity(0.45), in: .circle)
                .padding(8)
                .contentShape(.rect)
        }
        .buttonStyle(MenuButtonStyle())
        .onHover { isThemeHovered = $0 }
        .accessibilityLabel(themeHint)
    }

    private var themeHint: String { texts.themeHint(theme.other, isSystem: theme.other == model.systemTheme) }

    // MARK: - What to do about a problem

    @ViewBuilder private var whatToDo: some View {
        if !status.isAllowed {
            Button(action: model.onSettings) {
                Label(texts.openSettings, systemImage: "lock.open.fill")
                    .font(.system(size: 13, weight: .semibold, design: .rounded))
                    .foregroundStyle(MenuLook.ink)
                    .frame(maxWidth: .infinity)
                    .frame(height: 30)
                    .background(MenuLook.settingsButton, in: .rect(cornerRadius: 8, style: .continuous))
            }
            .buttonStyle(MenuButtonStyle())
            .padding(.horizontal, 12)
            .padding(.bottom, 12)
        } else if let details = texts.details(status.message) {
            VStack(alignment: .leading, spacing: 6) {
                if model.showsDetails {
                    Text(details)
                        .font(.system(size: 12, design: .rounded))
                        .lineSpacing(1.5)
                        .foregroundStyle(look.text)
                        .fixedSize(horizontal: false, vertical: true)
                }
                Button { model.showsDetails.toggle() } label: {
                    HStack(spacing: 4) {
                        Text(model.showsDetails ? texts.hideDetails : texts.showDetails)
                            .font(.system(size: 12, weight: .semibold, design: .rounded))
                        Image(systemName: model.showsDetails ? "chevron.up" : "chevron.down")
                            .font(.system(size: 9, weight: .bold))
                    }
                    .foregroundStyle(look.red)
                    .contentShape(.rect)
                }
                .buttonStyle(MenuButtonStyle())
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            .padding(.horizontal, 14)
            .padding(.bottom, 10)
        }
    }

    // MARK: - The buttons

    private var buttons: some View {
        HStack(alignment: .top, spacing: 14) {
            small(texts.chooseLanguage, action: { model.showsLanguages.toggle() }) {
                Text(model.language.flag).font(.system(size: 19))
            }
            .accessibilityValue(model.language.name)
            Button(action: status.isPaused ? model.onResume : model.onPause) {
                VStack(spacing: 5) {
                    Image(systemName: status.isPaused ? "play.fill" : "pause.fill")
                        .font(.system(size: 22, weight: .bold))
                        .foregroundStyle(.white)
                        .offset(x: status.isPaused ? 2 : 0)  // Otherwise a triangle does not look centred.
                        .frame(width: 58, height: 58)
                        .background(status.isPaused ? look.green : look.violet, in: .circle)
                    Text(status.isPaused ? texts.resume : texts.pause)
                        .font(.system(size: 12, weight: .semibold, design: .rounded))
                        .foregroundStyle(look.text)
                }
                .frame(width: 84)
            }
            .buttonStyle(MenuButtonStyle())
            .accessibilityHint(status.isPaused ? texts.resumeHint : texts.pauseHint)
            small(texts.quit, action: model.onQuit) {
                Image(systemName: "power").font(.system(size: 15, weight: .bold)).foregroundStyle(look.text)
            }
            .onHover { isQuitHovered = $0 }
            .accessibilityHint(texts.quitHint)
        }
    }

    private func small(_ title: String, action: @escaping () -> Void, sign: () -> some View) -> some View {
        Button(action: action) {
            VStack(spacing: 5) {
                sign().frame(width: 38, height: 38).background(look.smallButton, in: .circle)
                Text(title)
                    .font(.system(size: 10.5, weight: .medium, design: .rounded))
                    .foregroundStyle(look.dimText)
            }
            .frame(width: 74)
            .contentShape(.rect)
        }
        .buttonStyle(MenuButtonStyle())
        .padding(.top, 10)
    }

    private var hint: String {
        if isQuitHovered { return texts.quitHint }
        if isThemeHovered { return themeHint }
        return status.isPaused ? texts.resumeHint : texts.pauseHint
    }

    // MARK: - The languages

    /// Inside the menu and not a menu of macOS: that one would keep the main queue waiting while it is open.
    @ViewBuilder private var languages: some View {
        if model.showsLanguages {
            VStack(spacing: 0) {
                ForEach(Language.allCases, id: \.self) { language in
                    LanguageRow(language: language, isChosen: language == model.language, look: look) {
                        model.showsLanguages = false
                        model.onLanguage(language)
                    }
                }
            }
            .padding(5)
            .frame(width: 158)
            .background(look.panel, in: .rect(cornerRadius: 8, style: .continuous))
            .overlay { RoundedRectangle(cornerRadius: 8, style: .continuous).strokeBorder(look.edge, lineWidth: 0.7) }
            .compositingGroup()
            .shadow(color: .black.opacity(0.3), radius: 8, y: 3)
            .padding(.leading, 36)
            .padding(.bottom, 9)
        }
    }
}

/// The coloured part: the status, the words of the cat and the cat itself.
private struct CatScene: View {
    let status: Status
    let texts: Texts

    private var mood: Status.Mood { status.mood }

    var body: some View {
        ZStack(alignment: .topLeading) {
            LinearGradient(colors: mood.scene, startPoint: .top, endPoint: .bottom)
            Circle().fill(.white.opacity(0.25)).frame(width: 170, height: 170).offset(x: 152, y: 20)
            Image(nsImage: mood.cat).resizable().scaledToFit().frame(width: 134).offset(x: 160, y: 24)
            if mood == .paused { snore }
            VStack(alignment: .leading, spacing: 8) {
                HStack(spacing: 5) {
                    Image(systemName: mood.signName)
                        .font(.system(size: mood == .active ? 9 : 10.5, weight: .bold))
                        .foregroundStyle(mood.signColor(MenuLook(isDark: false)))
                    Text(texts.title(mood)).font(.system(size: 12, weight: .bold, design: .rounded))
                }
                .padding(.horizontal, 9)
                .frame(height: 23)
                .background(.white.opacity(0.92), in: .capsule)
                Text(texts.text(status.message))
                    .font(.system(size: 13, weight: .semibold, design: .rounded))
                    .fixedSize(horizontal: false, vertical: true)
                    .frame(width: 142, alignment: .leading)
            }
            .foregroundStyle(MenuLook.ink)
            .padding(12)
        }
        .frame(width: MenuView.width, height: 136, alignment: .topLeading)
        .clipped()
        .accessibilityElement(children: .ignore)
        .accessibilityLabel("Tysha. \(texts.title(mood)). \(texts.text(status.message))")
    }

    @ViewBuilder private var snore: some View {
        Text(verbatim: "z").letter(size: 13, opacity: 0.55).offset(x: 219, y: 30)
        Text(verbatim: "z").letter(size: 18, opacity: 0.7).offset(x: 231, y: 16)
        Text(verbatim: "Z").letter(size: 23, opacity: 0.85).offset(x: 246, y: 2)
    }
}

extension Text {
    fileprivate func letter(size: Double, opacity: Double) -> some View {
        font(.system(size: size, weight: .heavy, design: .rounded)).foregroundStyle(MenuLook.ink.opacity(opacity))
    }
}

private struct LanguageRow: View {
    let language: Language
    let isChosen: Bool
    let look: MenuLook
    let action: () -> Void

    @State private var isHovered = false

    var body: some View {
        Button(action: action) {
            HStack(spacing: 6) {
                Image(systemName: "checkmark").font(.system(size: 10, weight: .bold)).opacity(isChosen ? 1 : 0).frame(width: 12)
                Text(language.flag).font(.system(size: 14))
                Text(language.name).font(.system(size: 13))
                Spacer(minLength: 0)
            }
            .foregroundStyle(look.text)
            .padding(.horizontal, 5)
            .frame(height: 24)
            .background(isHovered ? look.smallButton : .clear, in: .rect(cornerRadius: 5))
            .contentShape(.rect)
        }
        .buttonStyle(MenuButtonStyle())
        .onHover { isHovered = $0 }
        .accessibilityAddTraits(isChosen ? .isSelected : [])
    }
}

/// Only a little lighter under the pointer and darker while it is pressed: macOS gives a plain button no sign at all.
private struct MenuButtonStyle: ButtonStyle {
    @State private var isHovered = false

    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .brightness(configuration.isPressed ? -0.1 : isHovered ? 0.06 : 0)
            .onHover { isHovered = $0 }
    }
}
