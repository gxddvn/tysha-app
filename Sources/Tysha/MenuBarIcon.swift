import AppKit
import TyshaCore

/// The icon in the menu bar with its menu. It only shows what it is told and passes on what the owner chooses.
///
/// Never open the menu from here: if a block of the main queue does that, the queue stands still until the menu closes,
/// and a dictation that starts meanwhile turns nothing off. While the owner has opened it, the queue goes on.
@MainActor
final class MenuBarIcon: NSObject {
    private let item: NSStatusItem
    private let text = NSMenuItem()
    private let givePermission = NSMenuItem()
    private let pause = NSMenuItem()
    private let resume = NSMenuItem()
    private let quit = NSMenuItem()

    private let onPause: () -> Void
    private let onResume: () -> Void
    private let onQuit: () -> Void

    init(
        settings: Settings,
        onPause: @escaping () -> Void, onResume: @escaping () -> Void, onQuit: @escaping () -> Void
    ) {
        self.onPause = onPause
        self.onResume = onResume
        self.onQuit = onQuit
        // macOS keeps the place under this key. Only a default: it gives way to the place that the owner has chosen.
        UserDefaults.standard.register(defaults: ["NSStatusItem Preferred Position Item-0": settings.menuBarPlace])
        item = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        super.init()

        let menu = NSMenu()
        menu.autoenablesItems = false
        text.isEnabled = false
        menu.addItem(text)
        add(givePermission, to: menu, "Дати дозвіл…", "System Settings → Privacy & Security → Accessibility", #selector(giveChosen))
        menu.addItem(.separator())
        add(pause, to: menu, "Пауза", "Триватиме, доки не натиснути «Продовжити»", #selector(pauseChosen))
        add(resume, to: menu, "Продовжити", nil, #selector(resumeChosen))
        menu.addItem(.separator())
        add(quit, to: menu, "Вийти", "Запуститься знову після входу в систему", #selector(quitChosen))
        item.menu = menu
    }

    func show(_ status: Status) {
        let image = NSImage(systemSymbolName: status.icon.symbolName, accessibilityDescription: "Tysha")
        item.button?.image = image
        item.button?.title = image == nil ? "Tysha" : ""
        item.button?.toolTip = status.text
        text.title = status.text
        givePermission.isHidden = status.isAllowed
        pause.isHidden = status.isPaused
        resume.isHidden = !status.isPaused
    }

    private func add(_ item: NSMenuItem, to menu: NSMenu, _ title: String, _ subtitle: String?, _ action: Selector) {
        item.title = title
        item.subtitle = subtitle
        item.target = self
        item.action = action
        menu.addItem(item)
    }

    @objc private func pauseChosen() { onPause() }
    @objc private func resumeChosen() { onResume() }
    @objc private func quitChosen() { onQuit() }

    @objc private func giveChosen() {
        let place = "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility"
        if let url = URL(string: place) { NSWorkspace.shared.open(url) }
    }
}

extension Status.Icon {
    /// Filled are the two with which friends hear a dictation.
    fileprivate var symbolName: String {
        switch self {
        case .waiting: "headphones"
        case .turnedOff: "headphones.slash"
        case .paused: "pause.circle.fill"
        case .noPermission: "exclamationmark.triangle.fill"
        }
    }
}
