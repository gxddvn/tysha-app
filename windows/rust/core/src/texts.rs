//! The words of the menu and of the window of the installation, in both languages. They are the words of Texts.cs, and
//! tests/texts.rs fails when the two drift apart.

use crate::language::Language;
use crate::opening::InstallationProblem;
use crate::status::{Message, Mood};
use crate::theme::Theme;
use crate::trouble::Trouble;

#[derive(Clone, Copy, Debug)]
pub struct Texts {
    pub language: Language,
}

impl Texts {
    pub fn new(language: Language) -> Self {
        Self { language }
    }

    fn say(&self, ukrainian: &'static str, english: &'static str) -> &'static str {
        match self.language {
            Language::Ukrainian => ukrainian,
            Language::English => english,
        }
    }

    // The status

    pub fn title(&self, mood: Mood) -> &'static str {
        match mood {
            Mood::Active => self.say("Активна", "Active"),
            Mood::SoundOff => self.say("Звук вимкнено", "Sound is off"),
            Mood::Paused => self.say("Пауза", "Paused"),
            // Windows: in place of "No permission".
            Mood::NoAccess => self.say("Немає доступу", "No access"),
            Mood::Error => self.say("Помилка", "Error"),
        }
    }

    /// What the cat says. It has room for about 60 letters.
    pub fn text(&self, message: Message) -> String {
        match message {
            Message::Waiting => self.say("Чекаю, коли почнеш диктувати", "Waiting for you to start dictating").to_owned(),
            Message::LeavesDictationAlone => self
                .say("Диктуєш, а звук у Discord не чіпаю", "You’re dictating. I’m leaving the sound in Discord alone")
                .to_owned(),
            Message::KeepsSoundOff => self
                .say("Тсс… Друзі тебе не чують. Звук поверну сама", "Shh… Friends can’t hear you. I’ll bring the sound back")
                .to_owned(),
            Message::BringsSoundBack => self.say("Повертаю звук у Discord", "Bringing the sound in Discord back").to_owned(),
            Message::Sleeps => {
                self.say("Сплю і звук не чіпаю, доки не розбудиш", "Asleep. I won’t touch the sound until you wake me").to_owned()
            }
            // Windows: the next three stand in place of the missing permission of the Mac.
            Message::SleepsWithoutAccess => self
                .say(
                    "Сплю. Щоб працювати далі, мені потрібен доступ до Discord",
                    "Asleep. To work again I’ll need to reach Discord",
                )
                .to_owned(),
            Message::NeedsAccess => self
                .say(
                    "Discord запущено від адміністратора, я до нього не дістаюся",
                    "Discord runs as administrator, and I can’t reach it",
                )
                .to_owned(),
            Message::NeedsAccessToBringSoundBack => self
                .say(
                    "Не можу повернути звук: Discord запущено від адміністратора",
                    "I can’t bring the sound back: Discord runs as administrator",
                )
                .to_owned(),
            Message::Failed(trouble) => self.say("Ой! ", "Oops! ").to_owned() + self.name(trouble),
            Message::CannotBringSoundBack(trouble) => {
                self.say("Не можу повернути звук. ", "Can’t bring the sound back. ").to_owned() + self.name(trouble)
            }
        }
    }

    /// What has happened, why, and what to do: behind "Details" for an error, behind "How to fix" while Tysha cannot reach
    /// Discord. None when the cat has already said everything.
    pub fn details(&self, message: Message) -> Option<String> {
        let (first, second) = match message {
            Message::Failed(trouble) => (self.explanation(trouble), self.meanwhile(trouble)),
            Message::CannotBringSoundBack(trouble) => (self.explanation(trouble), self.keeps_trying()),
            Message::NeedsAccess | Message::SleepsWithoutAccess => return Some(self.how_to_reach_discord().to_owned()),
            Message::NeedsAccessToBringSoundBack => (self.how_to_reach_discord(), self.keeps_trying()),
            _ => return None,
        };
        Some(format!("{first} {second}"))
    }

    fn keeps_trying(&self) -> &'static str {
        self.say(
            "Я пробую далі, але можеш увімкнути навушники в Discord і вручну.",
            "I keep trying, but you can also turn the headphones in Discord on by hand.",
        )
    }

    /// Windows only. The names of the settings are those of Windows in each language.
    fn how_to_reach_discord(&self) -> &'static str {
        self.say(
            "Windows не пускає звичайні програми до тих, що запущені від адміністратора. Закрий Discord повністю: \
             клацни правою кнопкою на його значку біля годинника й вибери вихід. Потім відкрий його як завжди. Якщо \
             він знову запускається від адміністратора, зніми позначку «від імені адміністратора» в ярлику Discord: \
             Властивості → Сумісність.",
            "Windows keeps ordinary programs away from those run as administrator. Close Discord completely: \
             right-click its icon near the clock and choose Quit. Then open it as usual. If it runs as administrator \
             again, untick “as an administrator” in the shortcut of Discord: Properties → Compatibility.",
        )
    }

    fn name(&self, trouble: Trouble) -> &'static str {
        match trouble {
            Trouble::ButtonsNotVisible => self.say("Не бачу кнопок Discord", "I can’t see the Discord buttons"),
            Trouble::ButtonsStrange => self.say("Не впізнаю кнопок Discord", "I don’t recognize the Discord buttons"),
            Trouble::DiscordNotAnswering => self.say("Discord мені не відповідає", "Discord doesn’t answer me"),
            Trouble::PressIgnored => self.say("Discord мене не послухався", "Discord didn’t listen to me"),
            Trouble::MarkNotSaved => self.say("Не можу записати свій файл", "I can’t save my file"),
            Trouble::MicrophoneNotVisible => self.say("Не бачу, коли ти диктуєш", "I can’t see when you dictate"),
        }
    }

    fn explanation(&self, trouble: Trouble) -> &'static str {
        match trouble {
            Trouble::ButtonsNotVisible => self.say(
                "Discord працює, але кнопки навушників не видно. Так буває, якщо його вікно ще не відкривали після \
                 запуску або оновлення змінило вигляд. Відкрий вікно Discord один раз.",
                "Discord is running, but its headphones button can’t be seen. This happens when its window hasn’t been \
                 opened since the start, or when an update has changed its look. Open the Discord window once.",
            ),
            Trouble::ButtonsStrange => self.say(
                "Кнопки мікрофона й навушників у Discord не такі, як я знаю, тому незрозуміло, чи ввімкнено звук. Мабуть, \
                 Discord оновився, тоді й мене треба оновити.",
                "The microphone and headphones buttons in Discord are not the ones I know, so I can’t tell whether the \
                 sound is on. Discord has probably been updated, and then I need an update too.",
            ),
            Trouble::DiscordNotAnswering => self.say(
                "Discord працює, але не відповідає. Можливо, він завис. Зачекай трохи, а якщо не мине, перезапусти його.",
                "Discord is running but doesn’t answer. Perhaps it is stuck. Wait a little, and if that doesn’t help, \
                 restart it.",
            ),
            Trouble::PressIgnored => self.say(
                "Я натиснула кнопку навушників, але Discord не показав, що щось змінилося. Глянь, чи навушники в Discord \
                 зараз увімкнені.",
                "I pressed the headphones button, but Discord didn’t show any change. Please check whether the headphones \
                 in Discord are on now.",
            ),
            Trouble::MarkNotSaved => self.say(
                "Перед тим як вимкнути звук, я записую на диск позначку, щоб повернути його навіть після збою. Зараз вона \
                 не записується. Перевір, чи є на диску вільне місце.",
                "Before I turn the sound off, I save a mark on the disk, to bring the sound back even after a crash. Now \
                 it can’t be saved. Check that the disk has free space.",
            ),
            // Windows: the system and the computer are named in place of macOS and the Mac.
            Trouble::MicrophoneNotVisible => self.say(
                "Windows не каже, хто користується мікрофоном, тому я не помічу початку диктовки. Вийди й відкрий мене \
                 знову. Якщо не допоможе, перезавантаж комп’ютер.",
                "Windows doesn’t tell me who is using the microphone, so I won’t notice a dictation. Quit and open me \
                 again. If that doesn’t help, restart the computer.",
            ),
        }
    }

    fn meanwhile(&self, trouble: Trouble) -> &'static str {
        match trouble {
            Trouble::PressIgnored => self.say("За кілька секунд спробую ще раз.", "I’ll try again in a few seconds."),
            Trouble::MicrophoneNotVisible => self.say("Доти вимикай звук вручну.", "Until then turn the sound off by hand."),
            _ => self.say(
                "Доти я нічого не натискаю, тож вимикай звук вручну.",
                "Until then I press nothing, so turn the sound off by hand.",
            ),
        }
    }

    // The buttons

    pub fn pause(&self) -> &'static str {
        self.say("Пауза", "Pause")
    }

    pub fn pause_hint(&self) -> &'static str {
        self.say("Пауза: доки не натиснеш «Продовжити»", "Pause: until you choose Resume")
    }

    pub fn resume(&self) -> &'static str {
        self.say("Продовжити", "Resume")
    }

    pub fn resume_hint(&self) -> &'static str {
        self.say("Знову вимикати звук на час диктовки", "Turn the sound off for dictations again")
    }

    pub fn quit(&self) -> &'static str {
        self.say("Вийти", "Quit")
    }

    pub fn quit_hint(&self) -> &'static str {
        self.say("Вийти: запуститься знову після входу в систему", "Quit: starts again when you log in")
    }

    /// What a click on the sun or the moon brings.
    pub fn theme_hint(&self, theme: Theme, is_system: bool) -> String {
        let name = match theme {
            Theme::Light => self.say("Світла тема", "Light theme"),
            Theme::Dark => self.say("Темна тема", "Dark theme"),
        };
        name.to_owned() + if is_system { self.say(", як у Windows", ", like Windows") } else { "" }
    }

    pub fn choose_language(&self) -> &'static str {
        self.say("Мова", "Language")
    }

    /// Windows only: the yellow button in place of "Open Settings" on the Mac. It shows how to reach Discord.
    pub fn how_to_fix(&self) -> &'static str {
        self.say("Як виправити", "How to fix")
    }

    pub fn show_details(&self) -> &'static str {
        self.say("Докладніше", "Details")
    }

    pub fn hide_details(&self) -> &'static str {
        self.say("Згорнути", "Hide details")
    }

    // The windows of an opened copy. Windows asks for no permission, so the window "One step left" of the Mac is not here,
    // and the windows tell about the arrow ^ next to the clock, the owner's choice in DM-APP-005.

    /// The name of the window on the taskbar while Tysha is not in its place yet: the downloaded file is called
    /// Tysha-Setup.exe. Otherwise it is just Tysha.
    pub fn setup_window(&self) -> &'static str {
        self.say("Встановлення Tysha", "Tysha Setup")
    }

    /// Under the name of Tysha, above the cat.
    pub fn setup(&self) -> &'static str {
        self.say("Встановлення", "Setup")
    }

    pub fn updates(&self) -> &'static str {
        self.say("Оновлення", "Update")
    }

    pub fn removal(&self) -> &'static str {
        self.say("Видалення", "Removal")
    }

    pub fn install_title(&self) -> &'static str {
        self.say("Встановити Tysha?", "Install Tysha?")
    }

    pub fn install_points(&self) -> Vec<String> {
        vec![
            self.say("Вимикаю навушники в Discord, поки ти диктуєш", "I turn off the headphones while you dictate").to_owned(),
            self.say("Повертаю їх одразу після диктовки", "I put them back right after it").to_owned(),
            self.say("Запускаюся з Windows, дозволів не треба", "I start with Windows, no permission needed").to_owned(),
        ]
    }

    pub fn install(&self) -> &'static str {
        self.say("Встановити", "Install")
    }

    pub fn installing(&self) -> &'static str {
        self.say("Встановлюю…", "Installing…")
    }

    pub fn update_title(&self) -> &'static str {
        self.say("Оновити Tysha?", "Update Tysha?")
    }

    pub fn update_points(&self, old: &str, next: &str) -> Vec<String> {
        vec![
            self.fill(
                "Замість версії {old} буде {next}",
                "Version {next} takes the place of {old}",
                &[("old", old), ("next", next)],
            ),
            self.say("Мова, тема й пауза залишаться, як були", "The language, the theme and the pause will stay").to_owned(),
        ]
    }

    pub fn update(&self) -> &'static str {
        self.say("Оновити", "Update")
    }

    pub fn updating(&self) -> &'static str {
        self.say("Оновлюю…", "Updating…")
    }

    pub fn cancel(&self) -> &'static str {
        self.say("Скасувати", "Cancel")
    }

    pub fn close(&self) -> &'static str {
        self.say("Закрити", "Close")
    }

    /// While Tysha is being installed or removed. Usually a second or two, but Discord may be slow to answer.
    pub fn not_long(&self) -> &'static str {
        self.say("Це недовго.", "It won’t take long.")
    }

    pub fn one_moment(&self) -> &'static str {
        self.say("Хвилинку", "One moment")
    }

    pub fn installed_title(&self) -> &'static str {
        self.say("Готово!", "All set!")
    }

    pub fn installed_steps(&self) -> Vec<String> {
        vec![
            self.say("Шукай кицю біля годинника", "Look for the cat near the clock").to_owned(),
            self.say("Не видно? Натисни там стрілку ^", "Not there? Click the ^ arrow next to it").to_owned(),
            self.say("Зайди в голосовий канал і диктуй Claude", "Join a voice channel and dictate to Claude").to_owned(),
        ]
    }

    pub fn updated_title(&self) -> &'static str {
        self.say("Оновлено", "Updated")
    }

    pub fn updated_text(&self, version: &str) -> String {
        self.fill(
            "Тепер працює версія {version}. Завантажений файл уже не потрібен.",
            "Version {version} is running now. You don’t need the downloaded file any more.",
            &[("version", version)],
        )
    }

    pub fn fine(&self) -> &'static str {
        self.say("Гаразд", "OK")
    }

    pub fn running_title(&self, version: &str) -> String {
        self.fill("Tysha {version} працює", "Tysha {version} is running", &[("version", version)])
    }

    pub fn running_text(&self) -> &'static str {
        self.say(
            "Я на панелі задач біля годинника. Натисни там на мій значок, щоб відкрити меню. Якщо його не видно, він під \
             стрілкою ^.",
            "I’m on the taskbar near the clock. Click my icon there to open the menu. If you can’t see it, it’s under the ^ \
             arrow.",
        )
    }

    pub fn remove(&self) -> &'static str {
        self.say("Прибрати Tysha…", "Remove Tysha…")
    }

    pub fn remove_title(&self) -> &'static str {
        self.say("Прибрати Tysha з цього комп’ютера?", "Remove Tysha from this computer?")
    }

    pub fn remove_steps(&self) -> Vec<String> {
        vec![
            self.say("Спершу поверну навушники, якщо треба", "First I’ll put the headphones back, if needed").to_owned(),
            self.say("Приберу програму й запуск разом із Windows", "I’ll remove the app and its start with Windows").to_owned(),
            self.say("Зітру налаштування й журнал", "I’ll erase the settings and the log").to_owned(),
        ]
    }

    pub fn remove_now(&self) -> &'static str {
        self.say("Прибрати", "Remove")
    }

    pub fn removing(&self) -> &'static str {
        self.say("Прибираю…", "Removing…")
    }

    pub fn removed_title(&self) -> &'static str {
        self.say("Tysha прибрано", "Tysha has been removed")
    }

    /// `leaves_headphones_off`: Tysha has turned them off and could not put them back.
    pub fn removed_text(&self, leaves_headphones_off: bool) -> &'static str {
        if leaves_headphones_off {
            self.say(
                "Повернути навушники в Discord мені не вдалося. Увімкни їх, будь ласка, вручну.",
                "I couldn’t put the headphones in Discord back. Please turn them on by hand.",
            )
        } else {
            self.say("Бувай! Щоб повернути мене, завантаж Tysha знову.", "Bye! To get me back, download Tysha again.")
        }
    }

    pub fn problem_title(&self) -> &'static str {
        self.say("Не вийшло", "That didn’t work")
    }

    pub fn problem(&self, problem: &InstallationProblem) -> String {
        match problem {
            InstallationProblem::DoesNotStop => self
                .say(
                    "Tysha, яка зараз працює, не зупиняється. Вийди з неї в її меню й спробуй ще раз.",
                    "The Tysha that is running now doesn’t stop. Quit it in its menu and try again.",
                )
                .to_owned(),
            InstallationProblem::DoesNotStart => self
                .say(
                    "Я на місці, але не запускаюся. Причина може бути в журналі: %LOCALAPPDATA%\\Tysha\\Tysha.log.",
                    "I’m in my place, but I don’t start. The reason may be in the log: %LOCALAPPDATA%\\Tysha\\Tysha.log.",
                )
                .to_owned(),
            InstallationProblem::Other(reason) => self.say("Windows каже: ", "Windows says: ").to_owned() + reason,
        }
    }

    /// A text with something put in place of each {name}.
    fn fill(&self, ukrainian: &'static str, english: &'static str, values: &[(&str, &str)]) -> String {
        values
            .iter()
            .fold(self.say(ukrainian, english).to_owned(), |text, (name, value)| text.replace(&format!("{{{name}}}"), value))
    }
}
