import CoreAudio

/// Core Audio refused a call.
struct CoreAudioError: Error, Equatable {
    var status: OSStatus

    /// The process has quit since its object was listed.
    static let objectIsGone = CoreAudioError(status: kAudioHardwareBadObjectError)
}

/// The few things Tysha asks Core Audio. None of them gives access to the sound itself.
struct AudioObject: Hashable {
    static let system = AudioObject(id: AudioObjectID(kAudioObjectSystemObject))

    let id: AudioObjectID

    /// For the system object: every process that macOS knows as an audio client.
    func processes() throws(CoreAudioError) -> [AudioObject] {
        var property = Property.processList
        var size: UInt32 = 0
        try check(AudioObjectGetPropertyDataSize(id, &property, 0, nil, &size))
        var ids = [AudioObjectID](repeating: 0, count: Int(size) / MemoryLayout<AudioObjectID>.size)
        try check(AudioObjectGetPropertyData(id, &property, 0, nil, &size, &ids))
        // The list may have become shorter between the two calls.
        return ids.prefix(Int(size) / MemoryLayout<AudioObjectID>.size).map(AudioObject.init)
    }

    /// For a process: its bundle ID, empty when it has none.
    func bundleID() throws(CoreAudioError) -> String {
        var property = Property.bundleID
        var value: Unmanaged<CFString>?
        var size = UInt32(MemoryLayout<Unmanaged<CFString>?>.size)
        let status = withUnsafeMutablePointer(to: &value) {
            AudioObjectGetPropertyData(id, &property, 0, nil, &size, $0)
        }
        try check(status)
        return value.map { $0.takeRetainedValue() as String } ?? ""
    }

    /// For a process: whether it takes sound from a microphone now.
    func isUsingMicrophone() throws(CoreAudioError) -> Bool {
        var property = Property.isRunningInput
        var value: UInt32 = 0
        var size = UInt32(MemoryLayout<UInt32>.size)
        try check(AudioObjectGetPropertyData(id, &property, 0, nil, &size, &value))
        return value != 0
    }

    /// Calls `handler` on the main queue each time the property changes, until the object is gone.
    func onChange(
        of property: AudioObjectPropertyAddress, _ handler: @escaping @MainActor () -> Void
    ) throws(CoreAudioError) {
        var property = property
        try check(AudioObjectAddPropertyListenerBlock(id, &property, .main) { _, _ in
            MainActor.assumeIsolated(handler)
        })
    }

    private func check(_ status: OSStatus) throws(CoreAudioError) {
        guard status == noErr else { throw CoreAudioError(status: status) }
    }
}

enum Property {
    static let processList = address(kAudioHardwarePropertyProcessObjectList)
    static let bundleID = address(kAudioProcessPropertyBundleID)
    /// Good for reading only: in DM-RES-001 its change event never came.
    static let isRunningInput = address(kAudioProcessPropertyIsRunningInput)
    /// Changes when the process takes or releases a microphone. In DM-RES-001 the event came every time.
    static let inputDevices = address(kAudioProcessPropertyDevices, kAudioObjectPropertyScopeInput)

    private static func address(
        _ selector: AudioObjectPropertySelector,
        _ scope: AudioObjectPropertyScope = kAudioObjectPropertyScopeGlobal
    ) -> AudioObjectPropertyAddress {
        AudioObjectPropertyAddress(mSelector: selector, mScope: scope, mElement: kAudioObjectPropertyElementMain)
    }
}
