/// When to ask Discord to show its buttons.
///
/// One request is enough. Each new one makes Discord start over, and it needs a few quiet seconds to finish,
/// so asking at every look means never seeing the buttons. The repeat is for a request that got lost.
public struct ButtonRequest: Sendable {
    private let repeatSeconds: Double
    private var last: (process: Int32, seconds: Double)?

    public init(repeatSeconds: Double) {
        self.repeatSeconds = repeatSeconds
    }

    /// - Parameter seconds: any clock that only goes forward.
    public func isDue(for process: Int32, at seconds: Double) -> Bool {
        guard let last, last.process == process else { return true }
        return seconds - last.seconds >= repeatSeconds
    }

    public mutating func wasMade(to process: Int32, at seconds: Double) {
        last = (process, seconds)
    }
}
