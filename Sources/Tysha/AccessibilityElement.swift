import ApplicationServices
import TyshaCore

/// Why it makes no sense to go on asking. Anything else, such as a missing attribute or an element that is gone,
/// is an ordinary empty answer.
enum AccessibilityError: Error {
    case notAllowed
    /// The app was silent for the whole allowed time.
    case noAnswer
}

/// The few things Tysha asks another app through Accessibility, and the two it may do there.
struct AccessibilityElement: WindowElement, Equatable {
    private let element: AXUIElement
    private let answerSeconds: Double

    /// - Parameter answerSeconds: how long one question may take.
    init(processID: pid_t, answerSeconds: Double) {
        self.init(AXUIElementCreateApplication(processID), answerSeconds)
        // On the system-wide element it counts for every element this program asks.
        AXUIElementSetMessagingTimeout(AXUIElementCreateSystemWide(), Float(answerSeconds))
    }

    private init(_ element: AXUIElement, _ answerSeconds: Double) {
        self.element = element
        self.answerSeconds = answerSeconds
    }

    var classNames: [String] {
        get throws { try attribute("AXDOMClassList") as? [String] ?? [] }
    }

    var isSwitch: Bool {
        get throws { try attribute(kAXSubroleAttribute) as? String == kAXSwitchSubrole }
    }

    var children: [AccessibilityElement] {
        get throws { try elements(kAXChildrenAttribute) }
    }

    /// For a switch: whether it is pressed.
    var isPressed: Bool? {
        get throws { (try attribute(kAXValueAttribute) as? NSNumber)?.boolValue }
    }

    /// For an app: its windows. The list is empty while they are on another desktop, but the main one is still known.
    var windows: [AccessibilityElement] {
        get throws {
            var windows: [AccessibilityElement] = []
            for name in [kAXWindowsAttribute, kAXMainWindowAttribute, kAXFocusedWindowAttribute] {
                for window in try elements(name) where !windows.contains(window) {
                    // Behind a locked screen macOS gives the app itself instead of its window.
                    if try window.attribute(kAXRoleAttribute) as? String == kAXWindowRole { windows.append(window) }
                }
            }
            return windows
        }
    }

    /// For an Electron app: asks it to build the elements of its windows, which it does not do by itself.
    /// - Returns: whether the app has received it.
    func askToShowElements() -> Bool {
        AXUIElementSetAttributeValue(element, "AXManualAccessibility" as CFString, kCFBooleanTrue) == .success
    }

    /// Changes nothing in a panel that is always in its place, but makes the app send the changes it has kept back.
    func scrollToVisible() {
        AXUIElementPerformAction(element, "AXScrollToVisible" as CFString)
    }

    func press() {
        AXUIElementPerformAction(element, kAXPressAction as CFString)
    }

    /// One element or a list of them.
    private func elements(_ name: String) throws -> [AccessibilityElement] {
        guard let value = try attribute(name) else { return [] }
        let values = value as? [AnyObject] ?? [value]
        return values.filter { CFGetTypeID($0) == AXUIElementGetTypeID() }
            .map { AccessibilityElement($0 as! AXUIElement, answerSeconds) }
    }

    private func attribute(_ name: String) throws(AccessibilityError) -> AnyObject? {
        let started = ContinuousClock.now
        var value: CFTypeRef?
        switch AXUIElementCopyAttributeValue(element, name as CFString, &value) {
        case .success: return value
        case .apiDisabled: throw .notAllowed
        // The same error also comes at once for an app that has just quit, and that is not silence.
        case .cannotComplete where started.duration(to: .now) > .seconds(answerSeconds / 2): throw .noAnswer
        default: return nil
        }
    }
}
