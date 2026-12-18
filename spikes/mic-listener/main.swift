// Spike DM-RES-001: can we see when an app starts and stops using the microphone, and how fast?
// Polling and Core Audio change events are tracked separately, so the log shows which one saw each change first.
// Reads only "is this process using audio input/output" and the time since the last click or key press
// (never which key). Never touches the audio itself.
//
// Build: swiftc -O main.swift -o /tmp/mic-listener
// Run:   /tmp/mic-listener [seconds] [--poll-ms N] [bundle-id prefix ...]

import CoreAudio
import CoreGraphics
import Foundation

var duration = 300.0
var pollMilliseconds = 20
var prefixes: [String] = []

var arguments = Array(CommandLine.arguments.dropFirst())
while !arguments.isEmpty {
    let argument = arguments.removeFirst()
    if argument == "--poll-ms", let value = arguments.first.flatMap(Int.init), value > 0 {
        pollMilliseconds = value
        arguments.removeFirst()
    } else if let value = Double(argument) {
        duration = value
    } else {
        prefixes.append(argument)
    }
}
if prefixes.isEmpty { prefixes = ["com.anthropic.claudefordesktop", "com.hnc.Discord"] }

let queue = DispatchQueue(label: "mic-listener")
let system = AudioObjectID(kAudioObjectSystemObject)

// MARK: - Core Audio

func address(
    _ selector: AudioObjectPropertySelector,
    _ scope: AudioObjectPropertyScope = kAudioObjectPropertyScopeGlobal
) -> AudioObjectPropertyAddress {
    AudioObjectPropertyAddress(mSelector: selector, mScope: scope, mElement: kAudioObjectPropertyElementMain)
}

func readUInt32(_ object: AudioObjectID, _ selector: AudioObjectPropertySelector) -> UInt32? {
    var property = address(selector)
    var value: UInt32 = 0
    var size = UInt32(MemoryLayout<UInt32>.size)
    return AudioObjectGetPropertyData(object, &property, 0, nil, &size, &value) == noErr ? value : nil
}

func readBundleID(_ object: AudioObjectID) -> String {
    var property = address(kAudioProcessPropertyBundleID)
    var value: Unmanaged<CFString>?
    var size = UInt32(MemoryLayout<Unmanaged<CFString>?>.size)
    let status = withUnsafeMutablePointer(to: &value) {
        AudioObjectGetPropertyData(object, &property, 0, nil, &size, $0)
    }
    return status == noErr ? (value?.takeRetainedValue() as String? ?? "") : ""
}

func processObjects() -> [AudioObjectID] {
    var property = address(kAudioHardwarePropertyProcessObjectList)
    var size: UInt32 = 0
    guard AudioObjectGetPropertyDataSize(system, &property, 0, nil, &size) == noErr else { return [] }
    var objects = [AudioObjectID](repeating: 0, count: Int(size) / MemoryLayout<AudioObjectID>.size)
    guard AudioObjectGetPropertyData(system, &property, 0, nil, &size, &objects) == noErr else { return [] }
    return objects
}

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

func seconds(_ value: Double) -> String { String(format: "%.3f s", value) }

func sinceLastInput() -> String {
    let kinds: [(String, CGEventType)] = [
        ("click", .leftMouseDown), ("key down", .keyDown), ("key up", .keyUp), ("modifier", .flagsChanged),
    ]
    return kinds
        .map { ($0.0, CGEventSource.secondsSinceLastEventType(.combinedSessionState, eventType: $0.1)) }
        .filter { $0.1 < 10 }
        .sorted { $0.1 < $1.1 }
        .map { "\($0.0) \(seconds($0.1)) ago" }
        .joined(separator: ", ")
}

// MARK: - Watched processes

/// What one source (polling or events) knows about the microphone of one process.
struct MicHistory {
    var isOn = false
    var changedAt: Date?
    var onAt: Date?
    var offAt: Date?
    var cycles = 0
}

final class Watched {
    let object: AudioObjectID
    let name: String
    var isPlaying = false
    var mic: [String: MicHistory] = ["poll": MicHistory(), "event": MicHistory()]

    init(object: AudioObjectID, name: String) {
        self.object = object
        self.name = name
    }
}

var watched: [AudioObjectID: Watched] = [:]

func read(_ object: AudioObjectID) -> (mic: Bool, out: Bool)? {
    guard let input = readUInt32(object, kAudioProcessPropertyIsRunningInput),
          let output = readUInt32(object, kAudioProcessPropertyIsRunningOutput) else { return nil }
    return (input != 0, output != 0)
}

/// Logs a microphone change the first time the given source sees it.
func noteMic(_ isOn: Bool, source: String, detail: String, _ process: Watched) {
    guard var history = process.mic[source], history.isOn != isOn else { return }
    let now = Date()
    var parts = ["\(source) MIC \(isOn ? "ON" : "OFF") \(process.name)"]
    if !detail.isEmpty { parts.append("via \(detail)") }
    if isOn {
        if let off = history.offAt { parts.append("\(seconds(now.timeIntervalSince(off))) after previous off") }
        history.onAt = now
    } else {
        history.cycles += 1
        if let on = history.onAt { parts.append("cycle \(history.cycles) lasted \(seconds(now.timeIntervalSince(on)))") }
        history.offAt = now
    }
    history.isOn = isOn
    history.changedAt = now
    process.mic[source] = history

    let other = source == "poll" ? "event" : "poll"
    if let seen = process.mic[other], seen.isOn == isOn, let at = seen.changedAt {
        parts.append("\(seconds(now.timeIntervalSince(at))) after \(other)")
    }
    let input = sinceLastInput()
    if !input.isEmpty { parts.append(input) }
    log(parts.joined(separator: " | "))
}

func poll(_ process: Watched) {
    guard let now = read(process.object) else { return }
    if now.out != process.isPlaying {
        process.isPlaying = now.out
        log("poll sound \(now.out ? "on" : "off") \(process.name)")
    }
    noteMic(now.mic, source: "poll", detail: "", process)
}

func handleEvent(_ property: String, _ process: Watched) {
    guard let now = read(process.object) else { return }
    log("event \(property): mic=\(now.mic ? 1 : 0) out=\(now.out ? 1 : 0) \(process.name)")
    noteMic(now.mic, source: "event", detail: property, process)
}

let listened: [(String, AudioObjectPropertyAddress)] = [
    ("running-input", address(kAudioProcessPropertyIsRunningInput)),
    ("running-output", address(kAudioProcessPropertyIsRunningOutput)),
    ("running", address(kAudioProcessPropertyIsRunning)),
    ("devices-input", address(kAudioProcessPropertyDevices, kAudioObjectPropertyScopeInput)),
    ("devices-output", address(kAudioProcessPropertyDevices, kAudioObjectPropertyScopeOutput)),
]

func refreshProcesses() {
    let current = processObjects()
    for (object, process) in watched where !current.contains(object) {
        log("gone  \(process.name)")
        watched[object] = nil
    }
    for object in current where watched[object] == nil {
        let bundleID = readBundleID(object)
        guard prefixes.contains(where: bundleID.hasPrefix) else { continue }
        let process = Watched(object: object, name: "\(bundleID) pid=\(readUInt32(object, kAudioProcessPropertyPID) ?? 0)")
        watched[object] = process
        if let now = read(object) {
            process.isPlaying = now.out
            for source in process.mic.keys { process.mic[source]?.isOn = now.mic }
            log("found mic=\(now.mic ? 1 : 0) out=\(now.out ? 1 : 0) \(process.name)")
        }
        for (label, property) in listened {
            var property = property
            let status = AudioObjectAddPropertyListenerBlock(object, &property, queue) { _, _ in handleEvent(label, process) }
            if status != noErr { log("listener \(label) failed status=\(status) \(process.name)") }
        }
    }
}

// MARK: - Run

queue.sync {
    log("start, parent pid=\(getppid()), poll every \(pollMilliseconds) ms for \(Int(duration)) s: \(prefixes.joined(separator: ", "))")
    refreshProcesses()
}

var listProperty = address(kAudioHardwarePropertyProcessObjectList)
let listStatus = AudioObjectAddPropertyListenerBlock(system, &listProperty, queue) { _, _ in refreshProcesses() }
if listStatus != noErr { log("process list listener failed status=\(listStatus)") }

let timer = DispatchSource.makeTimerSource(queue: queue)
timer.schedule(deadline: .now(), repeating: .milliseconds(pollMilliseconds))
timer.setEventHandler { watched.values.forEach(poll) }
timer.resume()

func finish() {
    for process in watched.values {
        let cycles = process.mic.mapValues(\.cycles)
        guard cycles.values.contains(where: { $0 > 0 }) else { continue }
        log("total mic cycles: poll \(cycles["poll"] ?? 0), event \(cycles["event"] ?? 0) \(process.name)")
    }
    log("end")
    exit(0)
}

signal(SIGTERM, SIG_IGN)
let terminate = DispatchSource.makeSignalSource(signal: SIGTERM, queue: queue)
terminate.setEventHandler(handler: finish)
terminate.resume()
queue.asyncAfter(deadline: .now() + duration, execute: finish)
dispatchMain()
