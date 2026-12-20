import AppKit
import TyshaCore

/// The icon in the menu bar with its menu. It only shows what it is told and passes on what the owner chooses.
@MainActor
final class MenuBarIcon: NSObject {
    /// In the preferences of Tysha, next to the place of the icon that macOS keeps there.
    private static let languageKey = "language"
    private static let themeKey = "theme"

    private let item: NSStatusItem
    private let model: MenuModel
    private let menu: MenuPanel
    private var themeChoice: ThemeChoice
    private var systemThemeObserver: NSKeyValueObservation?

    init(
        settings: Settings, status: Status,
        onPause: @escaping () -> Void, onResume: @escaping () -> Void, onQuit: @escaping () -> Void
    ) {
        // macOS keeps the place under this key. Only a default: it gives way to the place that the owner has chosen.
        UserDefaults.standard.register(defaults: ["NSStatusItem Preferred Position Item-0": settings.menuBarPlace])
        item = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        let saved = UserDefaults.standard.string(forKey: Self.languageKey)
        model = MenuModel(
            status: status, language: Language(saved: saved, preferred: Locale.preferredLanguages),
            systemTheme: Self.systemTheme)
        menu = MenuPanel(model: model)
        themeChoice = ThemeChoice(saved: UserDefaults.standard.string(forKey: Self.themeKey))
        menu.theme = themeChoice.chosen
        super.init()

        model.onPause = onPause
        model.onResume = onResume
        model.onQuit = { [menu] in
            menu.close()
            onQuit()
        }
        model.onLanguage = { [weak self] in self?.choose($0) }
        model.onTheme = { [weak self] in self?.toggleTheme() }
        systemThemeObserver = NSApp.observe(\.effectiveAppearance) { [model] _, _ in
            MainActor.assumeIsolated { model.systemTheme = Self.systemTheme }
        }
        model.onSettings = { [menu] in
            menu.close()
            AccessibilityPermission.openSettings()
        }
        menu.onClose = { [item] in item.button?.highlight(false) }
        item.button?.target = self
        item.button?.action = #selector(clicked)
        item.button?.sendAction(on: [.leftMouseUp, .rightMouseUp])
        show(status)
    }

    func show(_ status: Status) {
        if status.message != model.status.message { model.showsDetails = false }
        model.status = status
        let image = status.mood.icon
        item.button?.image = image
        item.button?.title = image == nil ? "Tysha" : ""
        nameIcon()
    }

    private func choose(_ language: Language) {
        model.language = language
        UserDefaults.standard.set(language.rawValue, forKey: Self.languageKey)
        nameIcon()
    }

    /// The menu only: the icon is as light or dark as the menu bar.
    private func toggleTheme() {
        themeChoice.toggle(system: Self.systemTheme)
        menu.theme = themeChoice.chosen
        UserDefaults.standard.set(themeChoice.chosen?.rawValue, forKey: Self.themeKey)
    }

    private static var systemTheme: Theme {
        NSApp.effectiveAppearance.bestMatch(from: [.aqua, .darkAqua]) == .darkAqua ? .dark : .light
    }

    private func nameIcon() {
        let texts = model.texts
        item.button?.toolTip = "\(texts.title(model.status.mood)). \(texts.text(model.status.message))"
    }

    @objc private func clicked() {
        guard !menu.isOpen else { return menu.close() }
        guard let button = item.button, let window = button.window else { return }
        menu.open(under: window)
        // Right after this click macOS takes the highlight away.
        DispatchQueue.main.async { [menu] in button.highlight(menu.isOpen) }
    }
}
