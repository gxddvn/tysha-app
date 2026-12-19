// Spike DM-RES-002: can we deafen Discord, undo it and read the current state, whatever its window is doing?
// Looks only at the microphone and headphones switches and at the sign of a voice connection.
// Labels of other elements are never printed: the log says "label hidden" instead.
//
// Build: spikes/discord-deafen/build.sh   (makes build/Tysha Spike.app)
// Run:   open -n -g -W --stdout out.log --stderr out.log "build/Tysha Spike.app" --args <command> [options]
//
// Read only:
//   trust                 is Accessibility allowed; if not, macOS shows its own dialog
//   state                 window, switches, voice connection, audio
//   controls              structure of the bottom-left panel (roles and class names)
//   outline               structure of the whole window, class names only, without the chat
//   watch [seconds]       log every change of the state; prints the outline when the switches disappear
//   tree on|off           ask Discord to build or drop its accessibility tree
// These act on Discord:
//   deafen on|off         one change, measured
//   mic-only              mute the microphone, deafen, undeafen, look at the microphone
//   refresh               press the button and compare ways to make a hidden window report its real state
//   steps STEP ...        any sequence, see runSteps
//   matrix                every way x every window state, each result checked again from the front window
// Options:
//   --via press,key,key-pid          press = button, key = system-wide hotkey, key-pid = shortcut sent to Discord only
//   --states front,back,hidden,minimized,closed,space
//   --nudge none|scroll|hit|rebuild  how to make Discord refresh the tree (see "nudge")
//   --rounds N   --settle SECONDS    how many times; how long to look after each change
//   --hotkey ctrl+opt+shift+d        the one assigned in Discord, for "key"
//   --wait-trust SECONDS             wait until the owner allows Accessibility
//   --tap hid|session                where the system-wide hotkey is inserted
//   --shortcut cmd+shift+d           the built-in one, for "key-pid"

import AppKit
import ApplicationServices
import CoreAudio

let discordID = "com.hnc.Discord"
let claudeID = "com.anthropic.claudefordesktop"

// MARK: - Arguments

var command = "state"
var words: [String] = []
var options: [String: String] = [:]

var arguments = Array(CommandLine.arguments.dropFirst())
while !arguments.isEmpty {
    let argument = arguments.removeFirst()
    if argument.hasPrefix("--") {
        options[String(argument.dropFirst(2))] = arguments.isEmpty ? "" : arguments.removeFirst()
    } else {
        words.append(argument)
    }
}
if !words.isEmpty { command = words.removeFirst() }

func list(_ option: String, _ fallback: String) -> [String] {
    (options[option] ?? fallback).split(separator: ",").map(String.init)
}

let rounds = Int(options["rounds"] ?? "") ?? 3
let settle = Double(options["settle"] ?? "") ?? 1.0
let defaultNudge = options["nudge"] ?? "scroll"

// MARK: - Log

let clock: DateFormatter = {
    let formatter = DateFormatter()
    formatter.dateFormat = "HH:mm:ss.SSS"
    return formatter
}()

func log(_ text: String) {
    print("\(clock.string(from: Date())) \(text)")
    fflush(stdout)
}

func now() -> Double { ProcessInfo.processInfo.systemUptime }
func ms(_ value: Double?) -> String { value.map { String(format: "%.0f ms", $0 * 1000) } ?? "-" }
func word(_ value: Bool?) -> String { value.map { $0 ? "yes" : "no" } ?? "?" }
func pause(_ seconds: Double) { Thread.sleep(forTimeInterval: seconds) }

// MARK: - Accessibility

func attribute(_ element: AXUIElement, _ name: String) -> AnyObject? {
    var value: CFTypeRef?
    return AXUIElementCopyAttributeValue(element, name as CFString, &value) == .success ? value : nil
}

func children(_ element: AXUIElement) -> [AXUIElement] {
    attribute(element, kAXChildrenAttribute) as? [AXUIElement] ?? []
}

func classes(_ element: AXUIElement) -> [String] { attribute(element, "AXDOMClassList") as? [String] ?? [] }

func label(_ element: AXUIElement) -> String {
    for name in [kAXDescriptionAttribute, kAXTitleAttribute] {
        if let text = attribute(element, name) as? String, !text.isEmpty { return text }
    }
    return ""
}

func isSwitch(_ element: AXUIElement) -> Bool {
    attribute(element, kAXSubroleAttribute) as? String == kAXSwitchSubrole
}

let chatClasses = ["chat_", "chatContent", "messagesWrapper"]
let panelClass = "panels_"
let glowClass = "redGlow_"
let voiceClass = "rtcConnectionStatus"

func isInside(_ names: [String], _ prefixes: [String]) -> Bool {
    names.contains { name in prefixes.contains(where: name.hasPrefix) }
}

struct Controls {
    var mic: AXUIElement?
    var headphones: AXUIElement?
    var voice: String?
    var visited = 0
    var took = 0.0
}

func discord() -> NSRunningApplication? {
    NSRunningApplication.runningApplications(withBundleIdentifier: discordID).first
}

func application() -> AXUIElement? {
    guard let pid = discord()?.processIdentifier else { return nil }
    let element = AXUIElementCreateApplication(pid)
    AXUIElementSetMessagingTimeout(element, 2)
    return element
}

/// Electron builds the accessibility tree only after it is asked to.
@discardableResult
func setTree(_ on: Bool) -> AXError {
    guard let app = application() else { return .cannotComplete }
    return AXUIElementSetAttributeValue(app, "AXManualAccessibility" as CFString, on as CFBoolean)
}

/// The window list is empty while Discord is on another desktop, so the last seen window is kept.
var rememberedWindow: AXUIElement?
var windowSource = "none"

func windows() -> [AXUIElement] {
    guard let app = application() else { return [] }
    return attribute(app, kAXWindowsAttribute) as? [AXUIElement] ?? []
}

func mainWindow() -> AXUIElement? {
    let all = windows()
    if let window = all.first(where: { attribute($0, kAXSubroleAttribute) as? String == kAXStandardWindowSubrole }) ?? all.first {
        windowSource = "list"
        rememberedWindow = window
        return window
    }
    for name in [kAXMainWindowAttribute, kAXFocusedWindowAttribute] {
        if let app = application(), let window = attribute(app, name), CFGetTypeID(window) == AXUIElementGetTypeID() {
            windowSource = name
            return (window as! AXUIElement)
        }
    }
    windowSource = rememberedWindow == nil ? "none" : "remembered"
    return rememberedWindow
}

/// Walks the window, skips the chat, stops after the bottom-left panel.
/// The panel has exactly two switches: the microphone first, the headphones second. Their labels depend on the
/// language of Discord, so they are not used.
func findControls() -> Controls {
    var found = Controls()
    let started = now()

    func walk(_ element: AXUIElement, depth: Int, switches: inout [AXUIElement], inPanel: Bool) -> Bool {
        found.visited += 1
        guard depth < 80, found.visited < 20000 else { return false }
        let names = classes(element)
        if isInside(names, chatClasses) { return false }
        let isPanel = isInside(names, [panelClass])
        let inside = inPanel || isPanel
        if inside {
            if isSwitch(element) { switches.append(element) }
            if let name = names.first(where: { $0.hasPrefix(voiceClass) && !$0.contains("Label") }) {
                found.voice = String(name.dropFirst(voiceClass.count).prefix { $0 != "_" })
            }
        }
        for child in children(element) where walk(child, depth: depth + 1, switches: &switches, inPanel: inside) {
            return true
        }
        return isPanel
    }
    if let window = mainWindow() {
        var switches: [AXUIElement] = []
        _ = walk(window, depth: 0, switches: &switches, inPanel: false)
        if switches.count == 2 { (found.mic, found.headphones) = (switches[0], switches[1]) }
    }
    found.took = now() - started
    return found
}

func readSwitch(_ element: AXUIElement?) -> Bool? {
    element.flatMap { attribute($0, kAXValueAttribute) as? NSNumber }?.boolValue
}

/// Chromium changes the value of a pressed switch by itself, before Discord reacts.
/// The red look of the button comes from Discord, so it shows the real state.
func readGlow(_ element: AXUIElement?) -> Bool? {
    guard let element, let names = attribute(element, "AXDOMClassList") as? [String] else { return nil }
    return isInside(names, [glowClass])
}

/// A window that is not visible does not send changes to the accessibility tree until something asks for them.
/// Every variant here is harmless: it changes nothing in Discord.
@discardableResult
func nudge(_ kind: String, _ controls: Controls) -> AXError {
    guard let mic = controls.mic, let app = application() else { return .cannotComplete }
    switch kind {
    case "scroll":
        return AXUIElementPerformAction(mic, "AXScrollToVisible" as CFString)
    case "hit":
        guard let rect = frame(mic) else { return .cannotComplete }
        var hit: AXUIElement?
        return AXUIElementCopyElementAtPosition(app, Float(rect.midX), Float(rect.midY), &hit)
    case "rebuild":
        setTree(false)
        return setTree(true)
    default:
        return .success
    }
}

func press(_ element: AXUIElement) -> AXError { AXUIElementPerformAction(element, kAXPressAction as CFString) }

// MARK: - Audio (is Discord using the microphone or playing, never the sound itself)

func audioProperty(_ object: AudioObjectID, _ selector: AudioObjectPropertySelector) -> UInt32? {
    var property = AudioObjectPropertyAddress(
        mSelector: selector, mScope: kAudioObjectPropertyScopeGlobal, mElement: kAudioObjectPropertyElementMain)
    var value: UInt32 = 0
    var size = UInt32(MemoryLayout<UInt32>.size)
    return AudioObjectGetPropertyData(object, &property, 0, nil, &size, &value) == noErr ? value : nil
}

func discordAudioObjects() -> [AudioObjectID] {
    var property = AudioObjectPropertyAddress(
        mSelector: kAudioHardwarePropertyProcessObjectList, mScope: kAudioObjectPropertyScopeGlobal,
        mElement: kAudioObjectPropertyElementMain)
    let system = AudioObjectID(kAudioObjectSystemObject)
    var size: UInt32 = 0
    guard AudioObjectGetPropertyDataSize(system, &property, 0, nil, &size) == noErr else { return [] }
    var objects = [AudioObjectID](repeating: 0, count: Int(size) / MemoryLayout<AudioObjectID>.size)
    guard AudioObjectGetPropertyData(system, &property, 0, nil, &size, &objects) == noErr else { return [] }
    return objects.filter { object in
        guard let pid = audioProperty(object, kAudioProcessPropertyPID) else { return false }
        var path = [CChar](repeating: 0, count: 4096)
        proc_pidpath(Int32(bitPattern: pid), &path, UInt32(path.count))
        return String(cString: path).contains("/Discord.app/")
    }
}

struct Audio: Equatable {
    var mic = false
    var out = false
}

func readAudio(_ objects: [AudioObjectID]) -> Audio {
    Audio(
        mic: objects.contains { audioProperty($0, kAudioProcessPropertyIsRunningInput) == 1 },
        out: objects.contains { audioProperty($0, kAudioProcessPropertyIsRunningOutput) == 1 })
}

// MARK: - State

struct State: Equatable {
    var mic: Bool?
    var headphones: Bool?
    var glow: Bool?
    var voice: String?
    var audio: Audio
    var window: String

    var text: String {
        "mic muted=\(word(mic)) deafened=\(word(headphones)) red=\(word(glow)) voice=\(voice ?? "?") | "
            + "audio mic=\(audio.mic ? 1 : 0) out=\(audio.out ? 1 : 0) | \(window)"
    }
}

func windowText() -> String {
    guard let app = discord() else { return "Discord is not running" }
    _ = mainWindow()
    let all = windows()
    let minimized = all.filter { attribute($0, kAXMinimizedAttribute) as? Bool == true }.count
    let onScreen = (CGWindowListCopyWindowInfo([.optionOnScreenOnly], kCGNullWindowID) as? [[String: Any]] ?? [])
        .filter { $0[kCGWindowOwnerPID as String] as? pid_t == app.processIdentifier && $0[kCGWindowLayer as String] as? Int == 0 }
        .count
    return "windows=\(all.count) from=\(windowSource) minimized=\(minimized) on screen=\(onScreen) "
        + "active=\(word(app.isActive)) hidden=\(word(app.isHidden))"
}

func readState(nudged kind: String = defaultNudge) -> (State, Controls) {
    let first = findControls()
    nudge(kind, first)
    if kind != "none" { pause(0.05) }
    let controls = kind == "none" ? first : findControls()
    let state = State(
        mic: readSwitch(controls.mic), headphones: readSwitch(controls.headphones), glow: readGlow(controls.headphones),
        voice: controls.headphones == nil ? nil : controls.voice ?? "none",
        audio: readAudio(discordAudioObjects()), window: windowText())
    return (state, controls)
}

func printControls() {
    var panels = 0
    func show(_ element: AXUIElement, depth: Int) {
        let role = attribute(element, kAXRoleAttribute) as? String ?? "?"
        let subrole = attribute(element, kAXSubroleAttribute) as? String ?? ""
        let text = label(element)
        let shown = text.isEmpty ? "" : isSwitch(element) ? " \"\(text)\"" : " label hidden"
        let value = readSwitch(element).map { " on=\(word($0))" } ?? ""
        if role != kAXStaticTextRole {
            log("\(String(repeating: "  ", count: depth))\(role) \(subrole)\(shown)\(value) \(classes(element).joined(separator: "."))")
        }
        for child in children(element) { show(child, depth: depth + 1) }
    }
    func walk(_ element: AXUIElement, depth: Int) {
        let names = classes(element)
        if depth > 80 || isInside(names, chatClasses) { return }
        if isInside(names, [panelClass]) {
            panels += 1
            return show(element, depth: 0)
        }
        children(element).forEach { walk($0, depth: depth + 1) }
    }
    windows().forEach { walk($0, depth: 0) }
    log("panels found: \(panels)")
}

/// Roles and class names only. Used to see what Discord shows when the panel is missing.
func printOutline() {
    for window in windows() {
        let rect = frame(window) ?? .zero
        log("window \(attribute(window, kAXSubroleAttribute) as? String ?? "?") \(Int(rect.width))x\(Int(rect.height)) "
            + "full screen=\(word(attribute(window, "AXFullScreen") as? Bool)) modal=\(word(attribute(window, kAXModalAttribute) as? Bool))")
    }
    var lines = 0, total = 0, switches = 0
    func walk(_ element: AXUIElement, depth: Int, indent: Int) {
        total += 1
        guard depth < 100, total < 30000 else { return }
        let names = classes(element)
        let role = attribute(element, kAXRoleAttribute) as? String ?? "?"
        let subrole = attribute(element, kAXSubroleAttribute) as? String ?? ""
        let inside = children(element)
        if isSwitch(element) { switches += 1 }
        let worthIt = isSwitch(element) || role == "AXWebArea" || subrole.hasPrefix("AXLandmark")
            || subrole.contains("Dialog") || (!names.isEmpty && indent < 9)
        if worthIt, lines < 500 {
            lines += 1
            log("\(String(repeating: " ", count: indent))\(role) \(subrole) \(names.prefix(3).joined(separator: ".")) [\(inside.count)] at depth \(depth)")
        }
        if isInside(names, chatClasses) { return }
        inside.forEach { walk($0, depth: depth + 1, indent: worthIt ? indent + 1 : indent) }
    }
    if let window = mainWindow() { walk(window, depth: 0, indent: 0) }
    log("outline: \(total) elements, \(switches) switches")
}

// MARK: - Keys

let modifiers: [(String, CGEventFlags, CGKeyCode)] = [
    ("ctrl", .maskControl, 59), ("opt", .maskAlternate, 58), ("shift", .maskShift, 56), ("cmd", .maskCommand, 55),
]
let keyCodes: [String: CGKeyCode] = [
    "d": 2, "m": 46, "f13": 105, "f14": 107, "f15": 113, "f16": 106, "f17": 64, "f18": 79, "f19": 80,
]

/// Sends the keys the way a keyboard does: modifiers down, key down and up, modifiers up.
func send(_ combination: String, to pid: pid_t?) {
    let names = combination.lowercased().split(separator: "+").map(String.init)
    guard let name = names.last, let key = keyCodes[name] ?? CGKeyCode(name) else {
        return log("unknown key in \(combination)")
    }
    let held = modifiers.filter { names.contains($0.0) }
    let source = CGEventSource(stateID: .hidSystemState)
    var flags = CGEventFlags()

    func post(_ code: CGKeyCode, down: Bool) {
        guard let event = CGEvent(keyboardEventSource: source, virtualKey: code, keyDown: down) else { return }
        event.flags = flags
        if let pid { event.postToPid(pid) } else { event.post(tap: options["tap"] == "session" ? .cgSessionEventTap : .cghidEventTap) }
        usleep(5000)
    }
    for (_, flag, code) in held {
        flags.insert(flag)
        post(code, down: true)
    }
    post(key, down: true)
    usleep(30000)
    post(key, down: false)
    for (_, flag, code) in held.reversed() {
        flags.remove(flag)
        post(code, down: false)
    }
}

// MARK: - Window states

var cover: NSWindow?

func onMain(_ work: @escaping () -> Void) { DispatchQueue.main.sync(execute: work) }

func frontmost(_ bundleID: String) {
    guard let app = NSRunningApplication.runningApplications(withBundleIdentifier: bundleID).first else { return }
    AXUIElementSetAttributeValue(
        AXUIElementCreateApplication(app.processIdentifier), kAXFrontmostAttribute as CFString, kCFBooleanTrue)
}

func frame(_ window: AXUIElement) -> CGRect? {
    guard let position = attribute(window, kAXPositionAttribute), let size = attribute(window, kAXSizeAttribute) else {
        return nil
    }
    var rect = CGRect.zero
    AXValueGetValue(position as! AXValue, .cgPoint, &rect.origin)
    AXValueGetValue(size as! AXValue, .cgSize, &rect.size)
    return rect
}

/// Opaque window exactly over Discord, so "back" means fully covered and not just inactive.
func coverDiscord() {
    guard let window = mainWindow(), var rect = frame(window) else { return log("no Discord window to cover") }
    onMain {
        rect.origin.y = (NSScreen.screens.first?.frame.maxY ?? 0) - rect.maxY
        let panel = NSWindow(contentRect: rect, styleMask: .borderless, backing: .buffered, defer: false)
        panel.isReleasedWhenClosed = false
        panel.backgroundColor = .darkGray
        panel.level = .floating
        let text = NSTextField(labelWithString: "Tysha перевіряє Discord, це вікно зникне саме")
        text.textColor = .white
        text.frame = NSRect(x: 40, y: rect.height / 2, width: rect.width - 80, height: 24)
        panel.contentView?.addSubview(text)
        panel.orderFrontRegardless()
        cover = panel
    }
}

/// Puts a full-screen window of this program on a desktop of its own, so that Discord stays on another one.
func openOtherDesktop() {
    onMain {
        let window = NSWindow(
            contentRect: NSRect(x: 100, y: 100, width: 800, height: 600), styleMask: [.titled, .resizable],
            backing: .buffered, defer: false)
        window.isReleasedWhenClosed = false
        window.title = "Tysha перевіряє Discord, це вікно зникне саме"
        window.collectionBehavior = .fullScreenPrimary
        NSApp.activate(ignoringOtherApps: true)
        window.makeKeyAndOrderFront(nil)
        window.toggleFullScreen(nil)
        cover = window
    }
    pause(1.5)
}

func uncover() {
    var isFullScreen = false
    onMain { isFullScreen = cover?.styleMask.contains(.fullScreen) == true }
    if isFullScreen {
        onMain { cover?.toggleFullScreen(nil) }
        pause(1.5)
    }
    onMain {
        cover?.orderOut(nil)
        cover = nil
    }
}

func reopen() {
    guard let app = discord(), let url = app.bundleURL else { return }
    if app.isHidden { app.unhide() }
    for window in windows() { AXUIElementSetAttributeValue(window, kAXMinimizedAttribute as CFString, kCFBooleanFalse) }
    let configuration = NSWorkspace.OpenConfiguration()
    configuration.activates = true
    let done = DispatchSemaphore(value: 0)
    NSWorkspace.shared.openApplication(at: url, configuration: configuration) { _, error in
        if let error { log("reopen failed: \(error.localizedDescription)") }
        done.signal()
    }
    _ = done.wait(timeout: .now() + 5)
    pause(0.7)
}

func setWindow(_ state: String) {
    uncover()
    reopen()
    frontmost(discordID)
    pause(0.5)
    switch state {
    case "front":
        break
    case "back":
        coverDiscord()
        frontmost(claudeID)
    case "hidden":
        discord()?.hide()
    case "minimized":
        if let window = mainWindow() {
            AXUIElementSetAttributeValue(window, kAXMinimizedAttribute as CFString, kCFBooleanTrue)
        }
        frontmost(claudeID)
    case "space":
        openOtherDesktop()
    case "closed":
        if let window = mainWindow(), let button = attribute(window, kAXCloseButtonAttribute) {
            _ = press(button as! AXUIElement)
        }
        frontmost(claudeID)
    default:
        log("unknown window state \(state)")
    }
    pause(state == "front" ? 0.3 : 1.2)
}

// MARK: - Changing the state

struct Outcome {
    var worked: Bool?
    var glowAfter: Double?
}

/// One toggle. Returns the AX status for the button, nil when nothing could be sent.
func toggle(via way: String, _ target: AXUIElement?) -> String? {
    switch way {
    case "press":
        guard let target else { return nil }
        return ", status=\(press(target).rawValue)"
    case "key":
        send(options["hotkey"] ?? "ctrl+opt+shift+d", to: nil)
    case "key-pid":
        guard let pid = discord()?.processIdentifier else { return nil }
        send(options["shortcut"] ?? "cmd+shift+d", to: pid)
    default:
        log("unknown way \(way)")
        return nil
    }
    return ""
}

/// When each sign of the change was first seen, in seconds after the command.
struct Seen {
    var value: Double?
    var glow: Double?
    var mic: Double?
    var audioMic: Double?
    var audioOut: Double?

    var text: String {
        "value \(ms(value)), red \(ms(glow)), mic switch \(ms(mic)), audio mic \(ms(audioMic)), audio out \(ms(audioOut))"
    }
}

/// Sends one toggle and watches the switches and the audio, nudging the tree every 20 ms.
func sendAndWatch(_ wanted: Bool, via way: String, nudge kind: String, _ controls: Controls) -> (status: String, seen: Seen)? {
    let objects = discordAudioObjects()
    let audioBefore = readAudio(objects)
    let micBefore = readSwitch(controls.mic)
    var seen = Seen()
    var nudgedAt = 0.0
    var current = controls
    let started = now()
    guard let status = toggle(via: way, controls.headphones) else { return nil }
    while now() - started < settle {
        let time = now() - started
        if kind != "none", time - nudgedAt > (kind == "rebuild" ? 0.3 : 0.02) {
            nudge(kind, current)
            nudgedAt = time
            if kind == "rebuild" { current = findControls() }
        }
        if seen.value == nil, readSwitch(current.headphones) == wanted { seen.value = now() - started }
        if seen.glow == nil, readGlow(current.headphones) == wanted { seen.glow = now() - started }
        if seen.mic == nil, let mic = readSwitch(current.mic), mic != micBefore { seen.mic = now() - started }
        let audio = readAudio(objects)
        if seen.audioMic == nil, audio.mic != audioBefore.mic { seen.audioMic = now() - started }
        if seen.audioOut == nil, audio.out != audioBefore.out { seen.audioOut = now() - started }
        usleep(1000)
    }
    return (status, seen)
}

/// Changes "deafened" to the wanted value. Never acts when the state is unknown or already right,
/// because every way is a toggle.
func setDeafened(_ wanted: Bool, via way: String) -> Outcome {
    let (before, controls) = readState()
    let title = "\(way) deafen \(wanted ? "on" : "off")"
    guard let deafened = before.headphones, deafened == before.glow else {
        log("\(title): state unclear, nothing sent | \(before.text)")
        return Outcome()
    }
    guard deafened != wanted else {
        log("\(title): already so, nothing sent")
        return Outcome()
    }
    guard let (status, seen) = sendAndWatch(wanted, via: way, nudge: defaultNudge, controls) else { return Outcome() }
    let after = readState().0
    let worked = after.headphones == wanted && after.glow == wanted
    log("\(title): \(worked ? "OK" : "FAILED")\(status) | \(seen.text) | found in \(ms(controls.took)) | now \(after.text)")
    return Outcome(worked: worked, glowAfter: seen.glow)
}

/// The front window always shows the real state.
func truth() -> Bool? {
    setWindow("front")
    let state = readState(nudged: "none").0
    return state.headphones == state.glow ? state.headphones : nil
}

/// The button works in the front window, so it is the way to put things back.
func restore(mic: Bool?, headphones: Bool?) {
    setWindow("front")
    let controls = findControls()
    if let headphones, let button = controls.headphones, readSwitch(button) != headphones {
        _ = press(button)
        pause(1)
    }
    if let mic, headphones == false, let button = controls.mic, readSwitch(button) != mic {
        _ = press(button)
        pause(1)
    }
    log("restored: \(readState().0.text)")
}

func runRefresh() {
    setWindow("front")
    let initial = readState().0
    log("before: \(initial.text)")
    guard initial.headphones == false else { return log("switches not found or already deafened, nothing sent") }
    for state in list("states", "front,back,closed") {
        for kind in list("nudges", "none,scroll,hit,rebuild") {
            for wanted in [true, false] {
                setWindow(state)
                let controls = findControls()
                let status = nudge(kind, controls)
                pause(0.05)
                let seen = sendAndWatch(wanted, via: "press", nudge: kind, findControls())?.seen
                let shown = findControls()
                let there = "value \(word(readSwitch(shown.headphones))) red \(word(readGlow(shown.headphones)))"
                log("\(state), nudge \(kind) status=\(status.rawValue), deafen \(wanted ? "on" : "off"): "
                    + "\(seen?.text ?? "not sent") | shown there: \(there) | real: \(word(truth()))")
            }
        }
    }
    restore(mic: initial.mic, headphones: initial.headphones)
}

/// One round: deafen, look from the front, go back, undeafen, deafen, undeafen, look from the front.
func runMatrix() {
    setWindow("front")
    let initial = readState().0
    log("before: \(initial.text)")
    guard initial.headphones == false else { return log("switches not found or already deafened, nothing sent") }
    var table: [String] = []
    for way in list("via", "press,key,key-pid") {
        for state in list("states", "front,back,hidden,minimized,closed,space") {
            var outcomes: [Outcome] = []
            var honest = 0, checks = 0
            for round in 0..<rounds {
                for steps in [[true], [false, true, false]] {
                    setWindow(state)
                    if round == 0, steps.count == 1 { log("--- \(way), \(state): \(readState().0.text)") }
                    outcomes += steps.map { setDeafened($0, via: way) }
                    let seen = readState().0.headphones
                    let real = truth()
                    checks += 1
                    if seen != nil, seen == real { honest += 1 }
                    if seen != real { log("MISMATCH: there deafened=\(word(seen)), really \(word(real))") }
                }
            }
            let times = outcomes.compactMap(\.glowAfter).sorted()
            table.append("\(way) | \(state) | worked \(outcomes.filter { $0.worked == true }.count)/\(outcomes.count), "
                + "not sent \(outcomes.filter { $0.worked == nil }.count) | state read right \(honest)/\(checks) | "
                + "red after min \(ms(times.first)), median \(ms(times.isEmpty ? nil : times[times.count / 2])), max \(ms(times.last))")
            restore(mic: initial.mic, headphones: initial.headphones)
        }
    }
    log("=== way | window | result")
    table.forEach { log($0) }
}

func runMicOnly() {
    let (initial, controls) = readState()
    log("before: \(initial.text)")
    guard let mic = controls.mic, initial.headphones == false, let muted = initial.mic else {
        return log("switches not found or already deafened, nothing sent")
    }
    for start in [true, false] {
        if readState().0.mic != start {
            _ = press(mic)
            pause(settle)
        }
        let before = readState().0.mic
        _ = setDeafened(true, via: "press")
        _ = setDeafened(false, via: "press")
        log("mic muted before=\(word(before)) after=\(word(readState().0.mic))")
    }
    if readState().0.mic != muted { _ = press(mic) }
    pause(1)
    log("after: \(readState().0.text)")
}

/// Window states, press-headphones, press-mic, key, key-pid, nudge=KIND, wait=SECONDS, tree-on, tree-off,
/// forget (drop the remembered window), read (as is, without a nudge), truth (look from the front).
func runSteps() {
    var controls = findControls()
    for step in words {
        let parts = step.split(separator: "=", maxSplits: 1).map(String.init)
        let value = parts.count > 1 ? parts[1] : ""
        var note = ""
        switch parts[0] {
        case "front", "back", "hidden", "minimized", "closed", "space": setWindow(step)
        case "press-headphones", "press-mic":
            controls = findControls()
            let target = parts[0] == "press-mic" ? controls.mic : controls.headphones
            note = target.map { "status=\(press($0).rawValue)" } ?? "switch not found"
        case "key", "key-pid": note = toggle(via: step, nil) == nil ? "not sent" : "sent"
        case "nudge": note = "status=\(nudge(value, findControls()).rawValue)"
        case "wait": pause(Double(value) ?? 0)
        case "tree-on": note = "status=\(setTree(true).rawValue)"
        case "tree-off": note = "status=\(setTree(false).rawValue)"
        case "forget": rememberedWindow = nil
        case "read": note = readState(nudged: "none").0.text
        case "truth": note = "deafened=\(word(truth()))"
        default: note = "unknown step"
        }
        log("\(step) \(note)")
    }
    uncover()
}

func runWatch() {
    let end = now() + (Double(words.first ?? "") ?? 120)
    var last: State?
    var missingSince: Double?
    var outlined: Set<Bool> = []
    while now() < end {
        let state = readState().0
        if state != last {
            log(state.text)
            last = state
        }
        let isMissing = state.headphones == nil
        missingSince = isMissing ? missingSince ?? now() : nil
        if !outlined.contains(isMissing), !isMissing || now() - (missingSince ?? now()) > 3 {
            outlined.insert(isMissing)
            log("switches \(isMissing ? "missing" : "present"), outline:")
            printOutline()
        }
        usleep(50_000)
    }
}

// MARK: - Run

func run() {
    let prompt = [kAXTrustedCheckOptionPrompt.takeUnretainedValue() as String: command == "trust"] as CFDictionary
    var trusted = AXIsProcessTrustedWithOptions(prompt)
    let patience = now() + (Double(options["wait-trust"] ?? "") ?? 0)
    while !trusted, now() < patience {
        pause(1)
        trusted = AXIsProcessTrusted()
    }
    log("\(command), parent pid=\(getppid()), Accessibility allowed=\(word(trusted)), keys allowed=\(word(CGPreflightPostEventAccess()))")
    guard command != "trust" else { return }
    guard trusted else { return log("stopped: no Accessibility permission") }
    guard discord() != nil else { return log("stopped: Discord is not running") }
    if command == "tree", words.first == "off" { return log("tree off, status=\(setTree(false).rawValue)") }
    let started = now()
    let status = setTree(true)
    while findControls().headphones == nil, now() - started < 5 { pause(0.01) }
    log("tree on, status=\(status.rawValue), switches found after \(ms(now() - started))")

    switch command {
    case "tree": break
    case "state": log(readState().0.text)
    case "controls": printControls()
    case "outline": printOutline()
    case "watch": runWatch()
    case "deafen": _ = setDeafened(words.first != "off", via: list("via", "press").first ?? "press")
    case "mic-only": runMicOnly()
    case "refresh": runRefresh()
    case "steps": runSteps()
    case "matrix": runMatrix()
    default: log("unknown command \(command)")
    }
}

let app = NSApplication.shared
app.setActivationPolicy(.accessory)
DispatchQueue.global(qos: .userInitiated).async {
    run()
    log("end")
    exit(0)
}
app.run()
