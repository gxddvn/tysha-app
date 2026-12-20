/// The language of the menu. The log is always in English.
public enum Language: String, CaseIterable, Sendable {
    case ukrainian = "uk"
    case english = "en"

    /// - Parameter saved: what the owner has chosen in the menu, `nil` when nothing yet.
    /// - Parameter preferred: the languages of macOS in their order, such as `uk-UA`. Ukrainian counts at any place:
    ///   many people keep macOS itself in English.
    public init(saved: String?, preferred: [String]) {
        if let chosen = saved.flatMap(Language.init(rawValue:)) {
            self = chosen
        } else {
            let hasUkrainian = preferred.contains { $0 == "uk" || $0.hasPrefix("uk-") || $0.hasPrefix("uk_") }
            self = hasUkrainian ? .ukrainian : .english
        }
    }

    public var flag: String {
        switch self {
        case .ukrainian: "🇺🇦"
        case .english: "🇬🇧"
        }
    }

    /// In the language itself, so that everyone finds theirs.
    public var name: String {
        switch self {
        case .ukrainian: "Українська"
        case .english: "English"
        }
    }
}
