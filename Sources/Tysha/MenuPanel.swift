import AppKit
import SwiftUI
import TyshaCore

/// The small window under the icon in the menu bar.
///
/// It never becomes the active window, and Tysha never becomes the active program: if Claude lost the keyboard in the
/// middle of a dictation, the dictation could break off. That is why it does not listen to the keyboard at all.
@MainActor
final class MenuPanel {
    private final class Panel: NSPanel {
        override var canBecomeKey: Bool { false }
        override var canBecomeMain: Bool { false }
    }

    /// Otherwise the first click would only wake the window up, and this one is never awake.
    private final class HostingView: NSHostingView<MenuView> {
        override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    }

    private static let gapUnderIcon = 5.0
    private static let gapAtScreenEdge = 8.0

    private let model: MenuModel
    private let panel: Panel
    private weak var icon: NSWindow?
    private var mouse: Any?
    private var observers: [NSObjectProtocol] = []

    /// Also when the owner has clicked somewhere else.
    var onClose: () -> Void = {}
    var isOpen: Bool { panel.isVisible }
    /// `nil`: as macOS.
    var theme: Theme? {
        didSet { panel.appearance = theme.flatMap { NSAppearance(named: $0 == .dark ? .darkAqua : .aqua) } }
    }

    init(model: MenuModel) {
        self.model = model
        panel = Panel(
            contentRect: .zero, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: true)
        panel.level = .popUpMenu
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .ignoresCycle]
        panel.backgroundColor = .clear
        panel.isOpaque = false
        panel.hasShadow = true
        panel.hidesOnDeactivate = false
        panel.isReleasedWhenClosed = false
        panel.animationBehavior = .none
    }

    /// - Parameter icon: the window of the icon in the menu bar.
    func open(under icon: NSWindow) {
        self.icon = icon
        // Only while it is open: a closed menu has nothing to draw.
        let content = HostingView(rootView: MenuView(model: model, onSize: { [weak self] in self?.fit($0) }))
        panel.contentView = content
        fit(content.fittingSize)
        panel.orderFrontRegardless()
        watchForTheEnd()
    }

    func close() {
        guard isOpen else { return }
        stopWatching()
        panel.orderOut(nil)
        panel.contentView = nil
        model.showsDetails = false
        model.showsLanguages = false
        onClose()
    }

    /// Keeps the top in its place, right under the icon.
    private func fit(_ size: CGSize) {
        guard let icon, let screen = icon.screen ?? NSScreen.main else { return }
        let edges = screen.visibleFrame.insetBy(dx: Self.gapAtScreenEdge, dy: 0)
        let x = max(edges.minX, min(icon.frame.midX - size.width / 2, edges.maxX - size.width))
        let top = icon.frame.minY - Self.gapUnderIcon
        panel.setFrame(NSRect(x: x, y: top - size.height, width: size.width, height: size.height), display: true)
        panel.invalidateShadow()
    }

    /// A click anywhere else, another program or another desktop.
    private func watchForTheEnd() {
        stopWatching()
        // macOS tells about clicks in other programs without any permission.
        mouse = NSEvent.addGlobalMonitorForEvents(matching: [.leftMouseDown, .rightMouseDown, .otherMouseDown]) {
            [weak self] _ in
            MainActor.assumeIsolated {
                // The icon closes the menu itself.
                guard let self, self.icon?.frame.contains(NSEvent.mouseLocation) != true else { return }
                self.close()
            }
        }
        let names = [NSWorkspace.didActivateApplicationNotification, NSWorkspace.activeSpaceDidChangeNotification]
        observers = names.map { name in
            NSWorkspace.shared.notificationCenter.addObserver(forName: name, object: nil, queue: .main) {
                [weak self] _ in
                MainActor.assumeIsolated { self?.close() }
            }
        }
    }

    private func stopWatching() {
        if let mouse { NSEvent.removeMonitor(mouse) }
        mouse = nil
        observers.forEach(NSWorkspace.shared.notificationCenter.removeObserver)
        observers = []
    }
}
