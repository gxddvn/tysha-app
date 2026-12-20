/// What the owner sees in the menu bar: an icon and, in the menu, the same in words.
public struct Status: Equatable, Sendable {
    public enum Icon: CaseIterable, Sendable {
        case waiting
        /// The headphones are off because of Tysha.
        case turnedOff
        case paused
        case noPermission
    }

    public let icon: Icon
    public let text: String
    public let isPaused: Bool
    /// Without it Tysha cannot press anything.
    public let isAllowed: Bool
}

extension DictationLogic {
    /// Headphones that are still off come first: the owner must not think that everything is as they left it.
    /// Then the pause, because while it lasts the permission is not needed.
    /// - Parameter isAllowed: whether Tysha has the Accessibility permission.
    public func status(isAllowed: Bool) -> Status {
        let (icon, text): (Status.Icon, String) =
            switch (isTurnedOffByTysha, isAllowed) {
            case (true, false): (.turnedOff, "Немає дозволу, тому не можу повернути звук у Discord")
            case (true, true) where phase == .turningOn: (.turnedOff, "Повертаю звук у Discord")
            case (true, true): (.turnedOff, "Вимкнула звук у Discord до кінця диктовки")
            case (false, _) where isPaused: (.paused, "Пауза: під час диктовки звук не вимикаю")
            case (false, false): (.noPermission, "Немає дозволу, тому звук у Discord не вимикаю")
            case (false, true) where phase == .idle: (.waiting, "Чекаю на диктовку")
            case (false, true): (.waiting, "Диктовка йде, звук у Discord не чіпаю")
            }
        return Status(icon: icon, text: text, isPaused: isPaused, isAllowed: isAllowed)
    }
}
