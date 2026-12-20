/// All the words that the owner sees, in both languages. The only place for them: Windows takes them from here too.
public struct Texts: Sendable {
    public let language: Language

    public init(_ language: Language) {
        self.language = language
    }

    private func say(_ ukrainian: String, _ english: String) -> String {
        switch language {
        case .ukrainian: ukrainian
        case .english: english
        }
    }

    // MARK: - The status

    public func title(_ mood: Status.Mood) -> String {
        switch mood {
        case .active: say("Активна", "Active")
        case .soundOff: say("Звук вимкнено", "Sound is off")
        case .paused: say("Пауза", "Paused")
        case .noPermission: say("Немає дозволу", "No permission")
        case .error: say("Помилка", "Error")
        }
    }

    /// What the cat says. It has room for about 60 letters.
    public func text(_ message: Status.Message) -> String {
        switch message {
        case .waiting:
            say("Чекаю, коли почнеш диктувати", "Waiting for you to start dictating")
        case .leavesDictationAlone:
            say("Диктуєш, а звук у Discord не чіпаю", "You’re dictating. I’m leaving the sound in Discord alone")
        case .keepsSoundOff:
            say("Тсс… Друзі тебе не чують. Звук поверну сама", "Shh… Friends can’t hear you. I’ll bring the sound back")
        case .bringsSoundBack:
            say("Повертаю звук у Discord", "Bringing the sound in Discord back")
        case .sleeps:
            say("Сплю і звук не чіпаю, доки не розбудиш", "Asleep. I won’t touch the sound until you wake me")
        case .sleepsWithoutPermission:
            say("Сплю. Щоб працювати далі, мені потрібен дозвіл", "Asleep. To work again I’ll need the permission")
        case .needsPermission:
            say("macOS не пускає мене до Discord. Увімкни мене в налаштуваннях",
                "macOS won’t let me near Discord. Turn me on in Settings")
        case .needsPermissionToBringSoundBack:
            say("Не можу повернути звук без дозволу. Увімкни мене в налаштуваннях",
                "I can’t bring the sound back without permission. Turn me on in Settings")
        case .failed(let trouble):
            say("Ой! ", "Oops! ") + name(trouble)
        case .cannotBringSoundBack(let trouble):
            say("Не можу повернути звук. ", "Can’t bring the sound back. ") + name(trouble)
        }
    }

    /// What has happened, why, and what to do. `nil` when the cat has already said everything.
    public func details(_ message: Status.Message) -> String? {
        switch message {
        case .failed(let trouble): explanation(trouble) + " " + meanwhile(trouble)
        case .cannotBringSoundBack(let trouble):
            explanation(trouble) + " "
                + say("Я пробую далі, але можеш увімкнути навушники в Discord і вручну.",
                      "I keep trying, but you can also turn the headphones in Discord on by hand.")
        default: nil
        }
    }

    private func name(_ trouble: Trouble) -> String {
        switch trouble {
        case .buttonsNotVisible: say("Не бачу кнопок Discord", "I can’t see the Discord buttons")
        case .buttonsStrange: say("Не впізнаю кнопок Discord", "I don’t recognize the Discord buttons")
        case .discordNotAnswering: say("Discord мені не відповідає", "Discord doesn’t answer me")
        case .pressIgnored: say("Discord мене не послухався", "Discord didn’t listen to me")
        case .markNotSaved: say("Не можу записати свій файл", "I can’t save my file")
        case .microphoneNotVisible: say("Не бачу, коли ти диктуєш", "I can’t see when you dictate")
        }
    }

    private func explanation(_ trouble: Trouble) -> String {
        switch trouble {
        case .buttonsNotVisible:
            say("Discord працює, але кнопки навушників не видно. Так буває, якщо його вікно ще не відкривали після "
                + "запуску або оновлення змінило вигляд. Відкрий вікно Discord один раз.",
                "Discord is running, but its headphones button can’t be seen. This happens when its window hasn’t been "
                + "opened since the start, or when an update has changed its look. Open the Discord window once.")
        case .buttonsStrange:
            say("Кнопки мікрофона й навушників у Discord не такі, як я знаю, тому незрозуміло, чи ввімкнено звук. "
                + "Мабуть, Discord оновився, тоді й мене треба оновити.",
                "The microphone and headphones buttons in Discord are not the ones I know, so I can’t tell whether the "
                + "sound is on. Discord has probably been updated, and then I need an update too.")
        case .discordNotAnswering:
            say("Discord працює, але не відповідає. Можливо, він завис. Зачекай трохи, а якщо не мине, перезапусти його.",
                "Discord is running but doesn’t answer. Perhaps it is stuck. Wait a little, and if that doesn’t help, "
                + "restart it.")
        case .pressIgnored:
            say("Я натиснула кнопку навушників, але Discord не показав, що щось змінилося. Глянь, чи навушники в "
                + "Discord зараз увімкнені.",
                "I pressed the headphones button, but Discord didn’t show any change. Please check whether the "
                + "headphones in Discord are on now.")
        case .markNotSaved:
            say("Перед тим як вимкнути звук, я записую на диск позначку, щоб повернути його навіть після збою. Зараз "
                + "вона не записується. Перевір, чи є на диску вільне місце.",
                "Before I turn the sound off, I save a mark on the disk, to bring the sound back even after a crash. "
                + "Now it can’t be saved. Check that the disk has free space.")
        case .microphoneNotVisible:
            say("macOS не каже, хто користується мікрофоном, тому я не помічу початку диктовки. Вийди й відкрий мене "
                + "знову. Якщо не допоможе, перезавантаж Mac.",
                "macOS doesn’t tell me who is using the microphone, so I won’t notice a dictation. Quit and open me "
                + "again. If that doesn’t help, restart the Mac.")
        }
    }

    private func meanwhile(_ trouble: Trouble) -> String {
        switch trouble {
        case .pressIgnored:
            say("За кілька секунд спробую ще раз.", "I’ll try again in a few seconds.")
        case .microphoneNotVisible:
            say("Доти вимикай звук вручну.", "Until then turn the sound off by hand.")
        case .buttonsNotVisible, .buttonsStrange, .discordNotAnswering, .markNotSaved:
            say("Доти я нічого не натискаю, тож вимикай звук вручну.",
                "Until then I press nothing, so turn the sound off by hand.")
        }
    }

    // MARK: - The buttons

    public var pause: String { say("Пауза", "Pause") }
    public var pauseHint: String { say("Пауза: доки не натиснеш «Продовжити»", "Pause: until you choose Resume") }
    public var resume: String { say("Продовжити", "Resume") }
    public var resumeHint: String {
        say("Знову вимикати звук на час диктовки", "Turn the sound off for dictations again")
    }
    public var quit: String { say("Вийти", "Quit") }
    public var quitHint: String {
        say("Вийти: запуститься знову після входу в систему", "Quit: starts again when you log in")
    }
    /// What a click on the sun or the moon brings.
    public func themeHint(_ theme: Theme, isSystem: Bool) -> String {
        switch theme {
        case .light: say("Світла тема", "Light theme") + (isSystem ? say(", як у macOS", ", like macOS") : "")
        case .dark: say("Темна тема", "Dark theme") + (isSystem ? say(", як у macOS", ", like macOS") : "")
        }
    }
    public var chooseLanguage: String { say("Мова", "Language") }
    public var openSettings: String { say("Відкрити налаштування", "Open Settings") }
    public var showDetails: String { say("Докладніше", "Details") }
    public var hideDetails: String { say("Згорнути", "Hide details") }

    // MARK: - The windows of an opened copy

    public var installTitle: String { say("Встановити Tysha?", "Install Tysha?") }
    public var installText: String {
        say("Поки ти диктуєш Claude, я вимикаю навушники в Discord, а потім повертаю їх. Друзі не чують диктовки, а ти "
            + "не чуєш друзів.\n\nЯ житиму у верхньому рядку біля годинника й запускатимуся разом із Mac. Далі macOS "
            + "запитає про дозвіл «Доступність» (Accessibility): без нього я не натисну кнопку в Discord.",
            "While you dictate to Claude, I turn off your headphones in Discord and put them back afterwards. Friends "
            + "don’t hear the dictation, and you don’t hear them.\n\nI’ll live in the menu bar near the clock and start "
            + "with your Mac. Next macOS will ask about the Accessibility permission: without it I can’t press the "
            + "button in Discord.")
    }
    public var install: String { say("Встановити", "Install") }
    public var updateTitle: String { say("Оновити Tysha?", "Update Tysha?") }
    public func updateText(from old: String, to new: String) -> String {
        say("Зараз стоїть версія \(old), а це \(new). Дозвіл і налаштування залишаться.",
            "You have version \(old), and this is \(new). The permission and the settings will stay.")
    }
    public var update: String { say("Оновити", "Update") }
    public var cancel: String { say("Скасувати", "Cancel") }

    public var permissionTitle: String { say("Лишився один крок", "One step left") }
    public var permissionText: String {
        say("Я вже встановлена, але ще не маю дозволу. Відкрий налаштування й увімкни Tysha у списку «Доступність» "
            + "(Accessibility). Щойно дозвіл з’явиться, я скажу.",
            "I’m installed, but I don’t have the permission yet. Open Settings and turn on Tysha in the Accessibility "
            + "list. I’ll tell you as soon as it works.")
    }
    public var later: String { say("Пізніше", "Later") }

    public var installedTitle: String { say("Готово", "All set") }
    public var installedText: String {
        say("Я у верхньому рядку біля годинника, шукай навушники. Зайди в голосовий канал Discord і почни диктувати "
            + "Claude: звук вимкнеться сам.\n\nЗавантажений файл уже не потрібен. Щоб прибрати мене, відкрий Tysha ще "
            + "раз.",
            "I’m in the menu bar near the clock, look for the headphones. Join a voice channel in Discord and start "
            + "dictating to Claude: the sound will go off by itself.\n\nYou don’t need the downloaded file any more. To "
            + "remove me, open Tysha again.")
    }
    public var updatedTitle: String { say("Оновлено", "Updated") }
    public func updatedText(_ version: String) -> String {
        say("Тепер працює версія \(version). Завантажений файл уже не потрібен.",
            "Version \(version) is running now. You don’t need the downloaded file any more.")
    }
    public var fine: String { say("Гаразд", "OK") }

    public func runningTitle(_ version: String) -> String {
        say("Tysha \(version) працює", "Tysha \(version) is running")
    }
    public var runningText: String {
        say("Я у верхньому рядку біля годинника. Натисни там на мій значок, щоб відкрити меню.",
            "I’m in the menu bar near the clock. Click my icon there to open the menu.")
    }
    public var remove: String { say("Прибрати Tysha…", "Remove Tysha…") }
    public var removeTitle: String { say("Прибрати Tysha з цього Mac?", "Remove Tysha from this Mac?") }
    public var removeText: String {
        say("Якщо навушники в Discord зараз вимкнула я, то спершу поверну їх. Потім зникнуть програма, запуск разом із "
            + "Mac, дозвіл, налаштування й журнал.",
            "If the headphones in Discord are off because of me, I’ll put them back first. Then the app, the start with "
            + "your Mac, the permission, the settings and the log will be gone.")
    }
    public var removeNow: String { say("Прибрати", "Remove") }
    public var removedTitle: String { say("Tysha прибрано", "Tysha has been removed") }
    /// - Parameter leavesHeadphonesOff: Tysha has turned them off and could not put them back.
    public func removedText(leavesHeadphonesOff: Bool) -> String {
        leavesHeadphonesOff
            ? say("Повернути навушники в Discord мені не вдалося. Увімкни їх, будь ласка, вручну.",
                  "I couldn’t put the headphones in Discord back. Please turn them on by hand.")
            : say("Бувай! Щоб повернути мене, завантаж Tysha знову.", "Bye! To get me back, download Tysha again.")
    }

    public var problemTitle: String { say("Не вийшло", "That didn’t work") }
    public func text(_ problem: InstallationProblem) -> String {
        switch problem {
        case .doesNotStop:
            say("Tysha, яка зараз працює, не зупиняється. Вийди з неї в її меню й спробуй ще раз.",
                "The Tysha that is running now doesn’t stop. Quit it in its menu and try again.")
        case .doesNotStart:
            say("Я на місці, але не запускаюся. Глянь у System Settings → General → Login Items & Extensions, чи мені "
                + "дозволено працювати у фоні. Причина може бути й у журналі: ~/Library/Logs/Tysha.log.",
                "I’m in my place, but I don’t start. Check in System Settings → General → Login Items & Extensions that "
                + "I may run in the background. The reason may also be in the log: ~/Library/Logs/Tysha.log.")
        case .notAnApp:
            say("Це не програма Tysha.app, тому встановлювати нічого.",
                "This is not Tysha.app, so there is nothing to install.")
        case .other(let reason):
            say("macOS каже: ", "macOS says: ") + reason
        }
    }
}
