namespace TyshaCore
{
    /// <summary>
    /// All the words of the menu, in both languages: the only place for them on Windows. They are the words of Texts.swift,
    /// and TextsTests.TheWordsAreTheSameAsOnTheMac fails when the two drift apart. Only what is about Windows itself differs:
    /// the names of the system and its settings, and the Discord run as administrator, which stands where the Mac has the
    /// missing permission (DM-APP-005). The windows of an opened copy come with the installation, in DM-APP-006.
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
    }
}
