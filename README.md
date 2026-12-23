<p align="center">
  <img src="docs/images/hero-en.png" width="100%" alt="Tysha. Talk to Claude, friends hear silence. Next to it the menu of Tysha: a cat in headphones holds a paw to its mouth, Sound is off.">
</p>

<p align="center">
  <img src="https://img.shields.io/badge/macOS-15%20or%20later-2FB8A8?style=flat-square&logo=apple&logoColor=white" alt="macOS 15 or later">
  <img src="https://img.shields.io/badge/Apple%20silicon%20%2B%20Intel-7B6AE0?style=flat-square" alt="Apple silicon and Intel">
  <img src="https://img.shields.io/badge/Windows-10%20or%2011-0078D4?style=flat-square" alt="Windows 10 or 11">
  <img src="https://img.shields.io/badge/Swift-6-FF8B3D?style=flat-square&logo=swift&logoColor=white" alt="Swift 6">
  <img src="https://img.shields.io/badge/C%23-.NET%20Framework%204.8-512BD4?style=flat-square" alt="C# and .NET Framework 4.8">
  <img src="https://img.shields.io/badge/dependencies-none-1B2340?style=flat-square" alt="No dependencies">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-98A5BA?style=flat-square" alt="MIT license"></a>
</p>

<p align="center">
  🇬🇧 <b>English</b> &nbsp;·&nbsp; 🇺🇦 <a href="#tysha-українською">Українською</a>
</p>

# Tysha

You are in a voice channel with friends, and you want to dictate something to Claude. Now everybody has to listen to it, unless you remember to switch yourself off in Discord first, and back on afterwards.

**Tysha does that for you.** It is a small app for Mac and Windows that turns off your headphones in Discord while you dictate to Claude, and puts them back when you finish. Your microphone in Discord goes off together with the headphones, so friends do not hear the dictation, and you do not hear them while you think. *Tysha* (тиша) is Ukrainian for *silence*.

<p align="center">
  <a href="https://github.com/gxddvn/tysha-app/releases/latest/download/Tysha.dmg"><img src="https://img.shields.io/badge/Download_for_Mac-Tysha.dmg-2FB8A8?style=for-the-badge&logo=apple&logoColor=white" alt="Download for Mac: Tysha.dmg"></a>
  &nbsp;
  <a href="https://github.com/gxddvn/tysha-app/releases/download/windows-v1.0.1/Tysha-Setup.exe"><img src="https://img.shields.io/badge/Download_for_Windows-Tysha--Setup.exe-0078D4?style=for-the-badge" alt="Download for Windows: Tysha-Setup.exe"></a>
</p>

[How it works](#how-it-works) · [The menu](#the-menu) · [Install](#install) · [Privacy](#privacy) · [Good to know](#good-to-know) · [Build it yourself](#build-it-yourself)

## How it works

<p align="center">
  <img src="docs/images/steps-en.png" width="100%" alt="1. You start dictating: Claude turns the microphone on, and Tysha notices. 2. The headphones go off: friends don't hear you, and you don't hear them. 3. You finish: a second and a half later everything is back.">
</p>

- 🪄 **By itself.** No hotkey and nothing to remember. Tysha sees that the Claude app is using the microphone.
- 🤝 **Puts back only its own.** If the headphones were off before the dictation, they stay off. If only your microphone was off, it is off afterwards too.
- 👻 **Out of the way.** The Discord window stays where it was, and Claude never loses the keyboard.
- 🛟 **Survives a crash.** Tysha starts again by itself in seconds and puts the headphones back.
- 🔒 **Private.** It sends nothing to the internet, records no sound and reads no messages.

> [!TIP]
> The sound goes off about half a second after you start a dictation. Wait for that moment, and friends will not hear even the first word.

## The menu

Tysha lives in the menu bar near the clock. Click its icon, and the cat tells you what is going on. On Windows it lives near the clock too, and its menu is the same.

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/menu-en-dark.png">
    <img src="docs/images/menu-en-light.png" width="100%" alt="The menu in three states: Active, Sound is off and Paused">
  </picture>
</p>

| Icon | In the menu | What it means |
|:---:|---|---|
| <img src="docs/images/icon-active.png" width="44" alt="a cat"> | **Active** | Waits for a dictation |
| <img src="docs/images/icon-sound-off.png" width="44" alt="the cat in headphones, its eyes closed"> | **Sound&nbsp;is&nbsp;off** | The headphones in Discord are off because of Tysha |
| <img src="docs/images/icon-paused.png" width="44" alt="the cat asleep"> | **Paused** | You have paused it, friends will hear a dictation |
| <img src="docs/images/icon-no-permission.png" width="44" alt="a yellow cat with an exclamation mark"> | **No&nbsp;permission** | macOS does not let Tysha press the button. *Open Settings* leads to the right place. On Windows it is **No&nbsp;access**: Discord runs as administrator, and *How to fix* says what to do |
| <img src="docs/images/icon-error.png" width="44" alt="a red cat with its ears down"> | **Error** | It had to switch the headphones and could not. *Details* says why and what to do |

When something is wrong, the menu says so in plain words:

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/problems-en-dark.png">
    <img src="docs/images/problems-en-light.png" width="100%" alt="The menu without the permission, with an error, and with the details of the error">
  </picture>
</p>

- **Pause** turns Tysha off until you choose **Resume**, even after a restart of the computer. In the middle of a dictation it puts the headphones back at once.
- **Quit** puts the headphones back and stops Tysha until you log in again or open it yourself.
- **The flag** switches between Ukrainian and English, **the sun or the moon** between a light and a dark menu.

<details>
<summary><b>What exactly it does, case by case</b></summary>

<br>

| What happens | What Tysha does |
|---|---|
| You start dictating in a voice channel | Turns the headphones off |
| You finish | Waits 1.5 s, in case you start again, and puts them back |
| The headphones are already off, or you turn them on during the dictation | Touches nothing until the dictation ends |
| Only your microphone is off | It is off afterwards too |
| You enter a channel in the middle of a dictation | Turns them off then |
| It cannot tell the state of Discord, for example the screen is locked | Presses nothing and tries again every second |
| Tysha crashes or is killed | It starts again by itself and puts them back |
| You stop Tysha, log out or pause it | Puts them back first |

There is no room for the icon? macOS hides icons from the left, on a MacBook behind the notch. Hold <kbd>⌘</kbd> and drag it nearer to the clock. Windows hides new icons behind the **^** arrow next to the clock: drag Tysha from there to the clock.

</details>

## Install

You need macOS 15 or later and the [Claude](https://claude.com/download) and [Discord](https://discord.com/download) apps for Mac. In a browser it does not work. You do not need a terminal.

1. Download **Tysha.dmg** from [the latest release](https://github.com/gxddvn/tysha-app/releases/latest) and open it.
2. Double-click **Tysha**. macOS says that it was "Not Opened", because it does not know the developer. Click **Done**.
3. Open **System Settings → Privacy & Security**, scroll down to Security and click **Open Anyway** next to Tysha. Click it once more and enter the password of your Mac or use Touch ID.
4. Click **Install**, then **Open Settings**, and turn on **Tysha** in the **Accessibility** list. It needs this permission to press the headphones button in Discord.

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/install-en-dark.png">
    <img src="docs/images/install-en-light.png" width="100%" alt="The windows of the installation: Install Tysha?, One step left, All set">
  </picture>
</p>

That is all. Join a voice channel and start dictating to Claude. From now on Tysha starts together with your Mac.

- **Update:** download the new Tysha.dmg and open it the same way. The Accessibility permission stays, but macOS will most likely ask for step 3 again.
- **Remove:** open Tysha once more, for example with Spotlight, and click **Remove Tysha…**. Do not just drag it to the Trash: what starts it at login would stay.

### On Windows

You need Windows 10 or 11 and the [Claude](https://claude.com/download) and [Discord](https://discord.com/download) apps for Windows. You need no administrator password and no terminal.

1. Download **Tysha-Setup.exe** with the button at the top of this page, or from the release for Windows on [the Releases page](https://github.com/gxddvn/tysha-app/releases). If the browser asks whether to keep the file, choose **Keep**.
2. Double-click it. Windows shows a blue window, "Windows protected your PC", because Tysha has no signature of a known publisher. Click **More info** under the text, then **Run anyway** at the bottom.
3. Choose Ukrainian or English at the top of the window and click **Install**. Tysha appears near the clock as headphones. If it is not there, click the **^** arrow next to the clock: Windows hides new icons there, and you can drag Tysha from there to the clock.

That is all. From now on Tysha starts with Windows, and again by itself if it ever crashes. You can delete the downloaded file.

- **Update:** download the new Tysha-Setup.exe, open it the same way and click **Update**. Windows will most likely show the blue window of step 2 again.
- **Remove:** open **Settings → Apps**, find Tysha among the installed apps and choose **Uninstall**. Tysha puts the headphones back first and leaves nothing behind.
- **Smart App Control** of Windows 11, if it is on, blocks apps without a signature and offers no button to run them anyway. Then Tysha opens only if you turn it off in **Windows Security → App & browser control**. That is your choice, and it has not been tried with Tysha.

## Privacy

- **It does not listen to you.** macOS and Windows tell Tysha only *that* Claude is using the microphone. The sound and the text of a dictation never reach it.
- **It does not read Discord.** It looks for the microphone and headphones buttons, sees whether you are in a voice channel, and never asks for a message, a name or any other text.
- **It sends nothing to the internet.** Its log, `~/Library/Logs/Tysha.log`, stays on your Mac and never takes more than 2 MB. On Windows it is `%LOCALAPPDATA%\Tysha\Tysha.log`, with the same limit.

## Good to know

> [!NOTE]
> Tysha presses a button in Discord for you. The rules of Discord do not mention such a case, but they frown on automated account actions. Whether Discord could limit an account for it is not known.

Tysha is young, and some things have not been checked yet:

- So far it has run on only one Mac: a MacBook Air M4 with macOS 15.5. A Mac with Intel has been tried only under Rosetta, and a newer macOS not at all.
- A week of everyday use is under way until 2026-12-27. The start after a real restart of the Mac is still to be checked.
- An update of Discord may change its buttons. Then Tysha presses nothing and shows an error in its menu.
- On Windows it has run on only one laptop, its owner's. A week of everyday use there goes on until 2026-12-28, and on another person's computer it has not been tried yet.

If something is wrong, [open an issue](https://github.com/gxddvn/tysha-app/issues) with what the menu says under *Details* and the end of the log.

## Build it yourself

You need Swift 6.1 or later, Apple's Command Line Tools are enough. The first command creates the certificate that signs Tysha, once per Mac. The second one builds, installs and starts it.

```bash
scripts/certificate.sh create
```

```bash
scripts/tysha.sh install
```

For Windows you need the .NET SDK 10 on any system: `dotnet test` in the folder `windows` builds Tysha.exe and runs the tests, but only Windows can start it.

Everything else, from the tests and the log to making a release, is in [docs/development.md](docs/development.md).

## License

[MIT](LICENSE)

<br>

---

<br>

<p align="center">
  <img src="docs/images/hero-uk.png" width="100%" alt="Tysha. Диктуй Claude, друзі чують тишу. Поруч меню Tysha: киця в навушниках приклала лапку до рота, Звук вимкнено.">
</p>

<p align="center">
  🇬🇧 <a href="#tysha">English</a> &nbsp;·&nbsp; 🇺🇦 <b>Українською</b>
</p>

# Tysha українською

Ти сидиш із друзями в голосовому каналі й хочеш щось надиктувати Claude. І тепер це слухають усі, хіба що ти не забудеш спершу вимкнути себе в Discord, а потім увімкнути назад.

**Tysha робить це за тебе.** Це маленька програма для Mac і Windows: вона вимикає твої навушники в Discord, поки ти диктуєш Claude, і повертає їх, коли закінчиш. Разом із навушниками Discord вимикає й мікрофон, тож друзі не чують диктовки, а ти не чуєш друзів, поки думаєш. *Tysha* — це просто *тиша*.

<p align="center">
  <a href="https://github.com/gxddvn/tysha-app/releases/latest/download/Tysha.dmg"><img src="https://img.shields.io/badge/%D0%97%D0%B0%D0%B2%D0%B0%D0%BD%D1%82%D0%B0%D0%B6%D0%B8%D1%82%D0%B8_%D0%B4%D0%BB%D1%8F_Mac-Tysha.dmg-2FB8A8?style=for-the-badge&logo=apple&logoColor=white" alt="Завантажити для Mac: Tysha.dmg"></a>
  &nbsp;
  <a href="https://github.com/gxddvn/tysha-app/releases/download/windows-v1.0.1/Tysha-Setup.exe"><img src="https://img.shields.io/badge/%D0%97%D0%B0%D0%B2%D0%B0%D0%BD%D1%82%D0%B0%D0%B6%D0%B8%D1%82%D0%B8_%D0%B4%D0%BB%D1%8F_Windows-Tysha--Setup.exe-0078D4?style=for-the-badge" alt="Завантажити для Windows: Tysha-Setup.exe"></a>
</p>

[Як це працює](#як-це-працює) · [Меню](#меню) · [Встановлення](#встановлення) · [Приватність](#приватність) · [Що варто знати](#що-варто-знати) · [Зібрати самому](#зібрати-самому)

## Як це працює

<p align="center">
  <img src="docs/images/steps-uk.png" width="100%" alt="1. Ти починаєш диктувати: Claude вмикає мікрофон, і Tysha це помічає. 2. Навушники вимкнено: друзі не чують тебе, а ти не чуєш друзів. 3. Ти закінчуєш: за півтори секунди все знову як було.">
</p>

- 🪄 **Сама.** Жодних гарячих клавіш, і нічого не треба пам'ятати. Tysha бачить, що програма Claude користується мікрофоном.
- 🤝 **Повертає лише своє.** Якщо навушники були вимкнені ще до диктовки, вони такими й лишаться. Якщо був вимкнений тільки мікрофон, він буде вимкнений і після неї.
- 👻 **Не заважає.** Вікно Discord лишається там, де було, а Claude не втрачає клавіатури.
- 🛟 **Переживає збій.** Tysha сама запускається знову за кілька секунд і повертає навушники.
- 🔒 **Приватна.** Нічого не надсилає в інтернет, не записує звук і не читає повідомлень.

> [!TIP]
> Звук вимикається приблизно через пів секунди після того, як ти почав диктовку. Почекай цю мить, і друзі не почують навіть першого слова.

## Меню

Tysha живе у верхньому рядку біля годинника. Натисни на її значок, і киця розкаже, що відбувається. На Windows вона теж біля годинника, і меню там те саме.

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/menu-uk-dark.png">
    <img src="docs/images/menu-uk-light.png" width="100%" alt="Меню в трьох станах: Активна, Звук вимкнено, Пауза">
  </picture>
</p>

| Значок | У меню | Що це означає |
|:---:|---|---|
| <img src="docs/images/icon-active.png" width="44" alt="киця"> | **Активна** | Чекає на диктовку |
| <img src="docs/images/icon-sound-off.png" width="44" alt="киця в навушниках із заплющеними очима"> | **Звук&nbsp;вимкнено** | Навушники в Discord вимкнула Tysha |
| <img src="docs/images/icon-paused.png" width="44" alt="киця спить"> | **Пауза** | Ти поставив її на паузу, друзі почують диктовку |
| <img src="docs/images/icon-no-permission.png" width="44" alt="жовта киця зі знаком оклику"> | **Немає&nbsp;дозволу** | macOS не дає Tysha натискати кнопку. *Відкрити налаштування* веде одразу куди треба. На Windows це **Немає&nbsp;доступу**: Discord запущено від адміністратора, і *Як виправити* пояснює, що робити |
| <img src="docs/images/icon-error.png" width="44" alt="червона киця з притиснутими вухами"> | **Помилка** | Треба було перемкнути навушники, а не вийшло. *Докладніше* пояснює, чому і що робити |

Якщо щось не так, меню каже про це простими словами:

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/problems-uk-dark.png">
    <img src="docs/images/problems-uk-light.png" width="100%" alt="Меню без дозволу, з помилкою та з поясненням помилки">
  </picture>
</p>

- **Пауза** вимикає Tysha, доки не натиснеш **Продовжити**, навіть після перезавантаження комп'ютера. Посеред диктовки вона одразу повертає навушники.
- **Вийти** повертає навушники й зупиняє Tysha до наступного входу в систему або доки ти не відкриєш її сам.
- **Прапор** перемикає українську й англійську, **сонце чи місяць** — світле й темне меню.

<details>
<summary><b>Що саме вона робить у кожному випадку</b></summary>

<br>

| Що сталося | Що робить Tysha |
|---|---|
| Ти почав диктувати в голосовому каналі | Вимикає навушники |
| Ти закінчив | Чекає 1,5 с, раптом почнеш знову, і повертає їх |
| Навушники вже вимкнені, або ти сам увімкнув їх під час диктовки | Нічого не чіпає до кінця диктовки |
| Вимкнений лише мікрофон | Після диктовки він теж вимкнений |
| Ти зайшов у канал посеред диктовки | Вимикає навушники тоді |
| Незрозуміло, у якому стані Discord, наприклад екран заблоковано | Нічого не натискає і пробує щосекунди |
| Tysha впала або її примусово завершили | Вона сама запускається знову й повертає навушники |
| Ти зупинив її, вийшов із системи чи поставив паузу | Спершу повертає навушники |

Немає місця для значка? macOS ховає значки зліва, на MacBook — за вирізом камери. Затисни <kbd>⌘</kbd> і перетягни його ближче до годинника. Windows ховає нові значки під стрілку **^** поруч із годинником: перетягни Tysha звідти до годинника.

</details>

## Встановлення

Потрібні macOS 15 або новіша та програми [Claude](https://claude.com/download) і [Discord](https://discord.com/download) для Mac. У браузері не працює. Термінал не потрібен.

1. Завантаж **Tysha.dmg** з [останнього релізу](https://github.com/gxddvn/tysha-app/releases/latest) і відкрий його.
2. Двічі клікни **Tysha**. macOS скаже, що її «не відкрито», бо не знає розробника. Натисни **Готово** (Done).
3. Відкрий **System Settings** (Системні параметри) → **Privacy & Security** (Приватність і безпека), прогорни вниз до розділу Security і біля Tysha натисни **Open Anyway** (Все одно відкрити). Ще раз те саме, потім пароль твого Mac або Touch ID.
4. Натисни **Встановити**, тоді **Відкрити налаштування** і ввімкни **Tysha** у списку **Accessibility** (Доступність). Цей дозвіл потрібен, щоб натискати кнопку навушників у Discord.

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/install-uk-dark.png">
    <img src="docs/images/install-uk-light.png" width="100%" alt="Вікна встановлення: Встановити Tysha?, Лишився один крок, Готово">
  </picture>
</p>

Це все. Зайди в голосовий канал і почни диктувати Claude. Далі Tysha сама запускатиметься разом із Mac.

- **Оновити:** завантаж новий Tysha.dmg і відкрий його так само. Дозвіл у списку Accessibility лишиться, а крок 3 macOS, найімовірніше, попросить знову.
- **Прибрати:** відкрий Tysha ще раз, наприклад через Spotlight, і натисни **Прибрати Tysha…**. Не перетягуй її просто в смітник: тоді лишиться її завдання автозапуску.

### На Windows

Потрібні Windows 10 або 11 і програми [Claude](https://claude.com/download) і [Discord](https://discord.com/download) для Windows. Ні пароля адміністратора, ні термінала не треба.

1. Завантаж **Tysha-Setup.exe** кнопкою вгорі цієї сторінки або з релізу для Windows на [сторінці релізів](https://github.com/gxddvn/tysha-app/releases). Якщо браузер питає, чи зберегти файл, обери **Зберегти** (Keep).
2. Двічі клікни його. Windows покаже синє вікно «Windows захистила ваш ПК» (Windows protected your PC), бо Tysha не має підпису відомого видавця. Натисни посилання **Докладніше** (More info) під текстом, потім кнопку **Усе одно запустити** (Run anyway) внизу.
3. Угорі вікна вибери українську чи англійську й натисни **Встановити**. Tysha з'явиться біля годинника як навушники. Якщо її там нема, натисни стрілку **^** поруч із годинником: Windows ховає туди нові значки, і звідти Tysha можна перетягнути до годинника.

Це все. Далі Tysha сама запускатиметься разом із Windows і знову, якщо раптом впаде. Завантажений файл можна видалити.

- **Оновити:** завантаж новий Tysha-Setup.exe, відкрий його так само й натисни **Оновити**. Синє вікно з кроку 2 Windows, найімовірніше, покаже знову.
- **Прибрати:** відкрий **Параметри → Програми**, знайди Tysha серед установлених програм і обери **Видалити**. Tysha спершу поверне навушники й нічого по собі не лишить.
- **Smart App Control** (Інтелектуальне керування програмами) у Windows 11, якщо він увімкнений, блокує програми без підпису й не дає кнопки, щоб усе одно запустити. Тоді Tysha відкриється, лише якщо вимкнути його в **Безпека Windows → Керування програмами й браузером**. Це твій вибір, і з Tysha це ще не пробували.

## Приватність

- **Вона тебе не слухає.** macOS і Windows кажуть Tysha лише те, *що* Claude користується мікрофоном. Ні звук, ні текст диктовки до неї не потрапляють.
- **Вона не читає Discord.** Вона шукає кнопки мікрофона й навушників, бачить, чи ти в голосовому каналі, і ніколи не питає про повідомлення, імена чи будь-який інший текст.
- **Вона нічого не надсилає в інтернет.** Журнал `~/Library/Logs/Tysha.log` лежить лише на твоєму Mac і не займає більш як 2 МБ. На Windows це `%LOCALAPPDATA%\Tysha\Tysha.log`, з тією самою межею.

## Що варто знати

> [!NOTE]
> Tysha натискає кнопку в Discord замість тебе. Правила Discord прямо про таке не кажуть, але автоматичних дій з акаунтом не схвалюють. Чи може Discord за це обмежити акаунт, невідомо.

Tysha ще молода, і дещо досі не перевірено:

- Вона працювала лише на одному Mac: MacBook Air M4, macOS 15.5. Mac з Intel пробували тільки через Rosetta, а новішу macOS — ні.
- До 27 грудня 2026 триває тиждень щоденного користування. Запуск після справжнього перезавантаження Mac ще треба перевірити.
- Оновлення Discord може змінити кнопки. Тоді Tysha нічого не натискає й показує помилку в меню.
- На Windows вона працювала лише на одному ноутбуці, у власника. До 28 грудня 2026 там триває тиждень щоденного користування, а на чужому комп'ютері її ще не пробували.

Якщо щось не так, [створи issue](https://github.com/gxddvn/tysha-app/issues): додай те, що меню пише під *Докладніше*, і кінець журналу.

## Зібрати самому

Потрібен Swift 6.1 або новіший, досить Command Line Tools від Apple. Перша команда створює сертифікат, яким підписано Tysha, один раз на Mac. Друга збирає її, встановлює й запускає.

```bash
scripts/certificate.sh create
```

```bash
scripts/tysha.sh install
```

Для Windows потрібен .NET SDK 10 на будь-якій системі: `dotnet test` у теці `windows` збирає Tysha.exe і запускає тести, але запустити її може лише Windows.

Решта, від тестів і журналу до випуску релізу, — у [docs/development.md](docs/development.md), англійською.

## Ліцензія

[MIT](LICENSE)
