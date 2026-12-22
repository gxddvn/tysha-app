using System.Collections.Generic;

namespace TyshaCore
{
    /// <summary>
    /// All the words of the menu, in both languages: the only place for them on Windows. They are the words of Texts.swift,
    /// and TextsTests.TheWordsAreTheSameAsOnTheMac fails when the two drift apart. Only what is about Windows itself differs:
    /// the names of the system and its settings, and the Discord run as administrator, which stands where the Mac has the
    /// missing permission (DM-APP-005), and in the windows of an opened copy the installation of Windows (DM-APP-006).
    /// </summary>
    public sealed class Texts
    {
        public Texts(Language language)
        {
            Language = language;
        }

        public Language Language { get; }

        private string Say(string ukrainian, string english) => Language == Language.Ukrainian ? ukrainian : english;

        // The status

        public string Title(Mood mood) => mood switch
        {
            Mood.Active => Say("Активна", "Active"),
            Mood.SoundOff => Say("Звук вимкнено", "Sound is off"),
            Mood.Paused => Say("Пауза", "Paused"),
            // Windows: in place of "No permission".
            Mood.NoAccess => Say("Немає доступу", "No access"),
            _ => Say("Помилка", "Error"),
        };

        /// <summary>What the cat says. It has room for about 60 letters.</summary>
        public string Text(StatusMessage message) => message.Kind switch
        {
            MessageKind.Waiting =>
                Say("Чекаю, коли почнеш диктувати", "Waiting for you to start dictating"),
            MessageKind.LeavesDictationAlone =>
                Say("Диктуєш, а звук у Discord не чіпаю", "You’re dictating. I’m leaving the sound in Discord alone"),
            MessageKind.KeepsSoundOff =>
                Say("Тсс… Друзі тебе не чують. Звук поверну сама", "Shh… Friends can’t hear you. I’ll bring the sound back"),
            MessageKind.BringsSoundBack =>
                Say("Повертаю звук у Discord", "Bringing the sound in Discord back"),
            MessageKind.Sleeps =>
                Say("Сплю і звук не чіпаю, доки не розбудиш", "Asleep. I won’t touch the sound until you wake me"),
            // Windows: the next three stand in place of the missing permission of the Mac.
            MessageKind.SleepsWithoutAccess =>
                Say("Сплю. Щоб працювати далі, мені потрібен доступ до Discord", "Asleep. To work again I’ll need to reach Discord"),
            MessageKind.NeedsAccess =>
                Say("Discord запущено від адміністратора, я до нього не дістаюся", "Discord runs as administrator, and I can’t reach it"),
            MessageKind.NeedsAccessToBringSoundBack =>
                Say("Не можу повернути звук: Discord запущено від адміністратора",
                    "I can’t bring the sound back: Discord runs as administrator"),
            MessageKind.Failed =>
                Say("Ой! ", "Oops! ") + Name(message.Trouble!.Value),
            _ =>
                Say("Не можу повернути звук. ", "Can’t bring the sound back. ") + Name(message.Trouble!.Value),
        };

        /// <summary>What has happened, why, and what to do: behind "Details" for an error, behind "How to fix" while Tysha
        /// cannot reach Discord. Null when the cat has already said everything.</summary>
        public string? Details(StatusMessage message) => message.Kind switch
        {
            MessageKind.Failed => Explanation(message.Trouble!.Value) + " " + Meanwhile(message.Trouble.Value),
            MessageKind.CannotBringSoundBack => Explanation(message.Trouble!.Value) + " " + KeepsTrying,
            MessageKind.NeedsAccess => HowToReachDiscord,
            MessageKind.SleepsWithoutAccess => HowToReachDiscord,
            MessageKind.NeedsAccessToBringSoundBack => HowToReachDiscord + " " + KeepsTrying,
            _ => null,
        };

        private string KeepsTrying =>
            Say("Я пробую далі, але можеш увімкнути навушники в Discord і вручну.",
                "I keep trying, but you can also turn the headphones in Discord on by hand.");

        /// <summary>Windows only. The names of the settings are those of Windows in each language.</summary>
        private string HowToReachDiscord =>
            Say("Windows не пускає звичайні програми до тих, що запущені від адміністратора. Закрий Discord повністю: "
                + "клацни правою кнопкою на його значку біля годинника й вибери вихід. Потім відкрий його як завжди. Якщо "
                + "він знову запускається від адміністратора, зніми позначку «від імені адміністратора» в ярлику Discord: "
                + "Властивості → Сумісність.",
                "Windows keeps ordinary programs away from those run as administrator. Close Discord completely: right-click "
                + "its icon near the clock and choose Quit. Then open it as usual. If it runs as administrator again, untick "
                + "“as an administrator” in the shortcut of Discord: Properties → Compatibility.");

        private string Name(Trouble trouble) => trouble switch
        {
            Trouble.ButtonsNotVisible => Say("Не бачу кнопок Discord", "I can’t see the Discord buttons"),
            Trouble.ButtonsStrange => Say("Не впізнаю кнопок Discord", "I don’t recognize the Discord buttons"),
            Trouble.DiscordNotAnswering => Say("Discord мені не відповідає", "Discord doesn’t answer me"),
            Trouble.PressIgnored => Say("Discord мене не послухався", "Discord didn’t listen to me"),
            Trouble.MarkNotSaved => Say("Не можу записати свій файл", "I can’t save my file"),
            _ => Say("Не бачу, коли ти диктуєш", "I can’t see when you dictate"),
        };

        private string Explanation(Trouble trouble) => trouble switch
        {
            Trouble.ButtonsNotVisible =>
                Say("Discord працює, але кнопки навушників не видно. Так буває, якщо його вікно ще не відкривали після "
                    + "запуску або оновлення змінило вигляд. Відкрий вікно Discord один раз.",
                    "Discord is running, but its headphones button can’t be seen. This happens when its window hasn’t been "
                    + "opened since the start, or when an update has changed its look. Open the Discord window once."),
            Trouble.ButtonsStrange =>
                Say("Кнопки мікрофона й навушників у Discord не такі, як я знаю, тому незрозуміло, чи ввімкнено звук. "
                    + "Мабуть, Discord оновився, тоді й мене треба оновити.",
                    "The microphone and headphones buttons in Discord are not the ones I know, so I can’t tell whether the "
                    + "sound is on. Discord has probably been updated, and then I need an update too."),
            Trouble.DiscordNotAnswering =>
                Say("Discord працює, але не відповідає. Можливо, він завис. Зачекай трохи, а якщо не мине, перезапусти його.",
                    "Discord is running but doesn’t answer. Perhaps it is stuck. Wait a little, and if that doesn’t help, "
                    + "restart it."),
            Trouble.PressIgnored =>
                Say("Я натиснула кнопку навушників, але Discord не показав, що щось змінилося. Глянь, чи навушники в "
                    + "Discord зараз увімкнені.",
                    "I pressed the headphones button, but Discord didn’t show any change. Please check whether the "
                    + "headphones in Discord are on now."),
            Trouble.MarkNotSaved =>
                Say("Перед тим як вимкнути звук, я записую на диск позначку, щоб повернути його навіть після збою. Зараз "
                    + "вона не записується. Перевір, чи є на диску вільне місце.",
                    "Before I turn the sound off, I save a mark on the disk, to bring the sound back even after a crash. "
                    + "Now it can’t be saved. Check that the disk has free space."),
            // Windows: the system and the computer are named in place of macOS and the Mac.
            _ =>
                Say("Windows не каже, хто користується мікрофоном, тому я не помічу початку диктовки. Вийди й відкрий мене "
                    + "знову. Якщо не допоможе, перезавантаж комп’ютер.",
                    "Windows doesn’t tell me who is using the microphone, so I won’t notice a dictation. Quit and open me "
                    + "again. If that doesn’t help, restart the computer."),
        };

        private string Meanwhile(Trouble trouble) => trouble switch
        {
            Trouble.PressIgnored =>
                Say("За кілька секунд спробую ще раз.", "I’ll try again in a few seconds."),
            Trouble.MicrophoneNotVisible =>
                Say("Доти вимикай звук вручну.", "Until then turn the sound off by hand."),
            _ =>
                Say("Доти я нічого не натискаю, тож вимикай звук вручну.",
                    "Until then I press nothing, so turn the sound off by hand."),
        };

        // The buttons

        public string Pause => Say("Пауза", "Pause");
        public string PauseHint => Say("Пауза: доки не натиснеш «Продовжити»", "Pause: until you choose Resume");
        public string Resume => Say("Продовжити", "Resume");
        public string ResumeHint =>
            Say("Знову вимикати звук на час диктовки", "Turn the sound off for dictations again");
        public string Quit => Say("Вийти", "Quit");
        public string QuitHint =>
            Say("Вийти: запуститься знову після входу в систему", "Quit: starts again when you log in");

        /// <summary>What a click on the sun or the moon brings.</summary>
        public string ThemeHint(Theme theme, bool isSystem) => theme == Theme.Light
            ? Say("Світла тема", "Light theme") + (isSystem ? Say(", як у Windows", ", like Windows") : "")
            : Say("Темна тема", "Dark theme") + (isSystem ? Say(", як у Windows", ", like Windows") : "");

        public string ChooseLanguage => Say("Мова", "Language");

        /// <summary>Windows only: the yellow button in place of "Open Settings" on the Mac. It shows how to reach
        /// Discord.</summary>
        public string HowToFix => Say("Як виправити", "How to fix");
        public string ShowDetails => Say("Докладніше", "Details");
        public string HideDetails => Say("Згорнути", "Hide details");

        // The windows of an opened copy: Texts.swift after the same MARK. Windows asks for no permission, so the window
        // "One step left" is not here, and the windows tell about the arrow ^ next to the clock, the owner's choice in
        // DM-APP-005. TheWordsAreTheSameAsOnTheMac knows each difference.

        /// <summary>The name of the window on the taskbar while Tysha is not in its place yet: the downloaded file is called
        /// Tysha-Setup.exe. Otherwise it is just Tysha.</summary>
        public string SetupWindow => Say("Встановлення Tysha", "Tysha Setup");

        /// <summary>Under the name of Tysha, above the cat.</summary>
        public string Setup => Say("Встановлення", "Setup");
        public string Updates => Say("Оновлення", "Update");
        public string Removal => Say("Видалення", "Removal");

        public string InstallTitle => Say("Встановити Tysha?", "Install Tysha?");
        public IReadOnlyList<string> InstallPoints => new[]
        {
            Say("Вимикаю навушники в Discord, поки ти диктуєш", "I turn off the headphones while you dictate"),
            Say("Повертаю їх одразу після диктовки", "I put them back right after it"),
            Say("Запускаюся з Windows, дозволів не треба", "I start with Windows, no permission needed"),
        };
        public string Install => Say("Встановити", "Install");
        public string Installing => Say("Встановлюю…", "Installing…");

        public string UpdateTitle => Say("Оновити Tysha?", "Update Tysha?");
        public IReadOnlyList<string> UpdatePoints(string old, string next) => new[]
        {
            Say($"Замість версії {old} буде {next}", $"Version {next} takes the place of {old}"),
            Say("Мова, тема й пауза залишаться, як були", "The language, the theme and the pause will stay"),
        };
        public string Update => Say("Оновити", "Update");
        public string Updating => Say("Оновлюю…", "Updating…");

        public string Cancel => Say("Скасувати", "Cancel");
        public string Close => Say("Закрити", "Close");

        /// <summary>While Tysha is being installed or removed. Usually a second or two, but Discord may be slow to
        /// answer.</summary>
        public string NotLong => Say("Це недовго.", "It won’t take long.");
        public string OneMoment => Say("Хвилинку", "One moment");

        public string InstalledTitle => Say("Готово!", "All set!");
        public IReadOnlyList<string> InstalledSteps => new[]
        {
            Say("Шукай навушники біля годинника", "Look for the headphones near the clock"),
            Say("Не видно? Натисни там стрілку ^", "Not there? Click the ^ arrow next to it"),
            Say("Зайди в голосовий канал і диктуй Claude", "Join a voice channel and dictate to Claude"),
        };
        public string UpdatedTitle => Say("Оновлено", "Updated");
        public string UpdatedText(string version) =>
            Say($"Тепер працює версія {version}. Завантажений файл уже не потрібен.",
                $"Version {version} is running now. You don’t need the downloaded file any more.");
        public string Fine => Say("Гаразд", "OK");

        public string RunningTitle(string version) => Say($"Tysha {version} працює", $"Tysha {version} is running");
        public string RunningText =>
            Say("Я на панелі задач біля годинника. Натисни там на мій значок, щоб відкрити меню. Якщо його не видно, він "
                + "під стрілкою ^.",
                "I’m on the taskbar near the clock. Click my icon there to open the menu. If you can’t see it, it’s under "
                + "the ^ arrow.");
        public string Remove => Say("Прибрати Tysha…", "Remove Tysha…");

        public string RemoveTitle => Say("Прибрати Tysha з цього комп’ютера?", "Remove Tysha from this computer?");
        public IReadOnlyList<string> RemoveSteps => new[]
        {
            Say("Спершу поверну навушники, якщо треба", "First I’ll put the headphones back, if needed"),
            Say("Приберу програму й запуск разом із Windows", "I’ll remove the app and its start with Windows"),
            Say("Зітру налаштування й журнал", "I’ll erase the settings and the log"),
        };
        public string RemoveNow => Say("Прибрати", "Remove");
        public string Removing => Say("Прибираю…", "Removing…");
        public string RemovedTitle => Say("Tysha прибрано", "Tysha has been removed");

        /// <param name="leavesHeadphonesOff">Tysha has turned them off and could not put them back.</param>
        public string RemovedText(bool leavesHeadphonesOff) => leavesHeadphonesOff
            ? Say("Повернути навушники в Discord мені не вдалося. Увімкни їх, будь ласка, вручну.",
                "I couldn’t put the headphones in Discord back. Please turn them on by hand.")
            : Say("Бувай! Щоб повернути мене, завантаж Tysha знову.", "Bye! To get me back, download Tysha again.");

        public string ProblemTitle => Say("Не вийшло", "That didn’t work");

        public string Text(InstallationProblem problem) => problem.Kind switch
        {
            InstallationProblemKind.DoesNotStop =>
                Say("Tysha, яка зараз працює, не зупиняється. Вийди з неї в її меню й спробуй ще раз.",
                    "The Tysha that is running now doesn’t stop. Quit it in its menu and try again."),
            InstallationProblemKind.DoesNotStart =>
                Say("Я на місці, але не запускаюся. Причина може бути в журналі: %LOCALAPPDATA%\\Tysha\\Tysha.log.",
                    "I’m in my place, but I don’t start. The reason may be in the log: %LOCALAPPDATA%\\Tysha\\Tysha.log."),
            _ => Say("Windows каже: ", "Windows says: ") + problem.Reason,
        };
    }
}
