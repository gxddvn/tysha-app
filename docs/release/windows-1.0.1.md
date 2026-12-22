**[Українською](#українською) · [In English](#in-english)**

## Українською

Поки ти диктуєш Claude, Tysha вимикає твої навушники в Discord, а після диктовки повертає їх. Друзі не чують диктовки, а ти не чуєш друзів. Якщо навушники вимкнув ти сам, вона їх не чіпає. Це версія для Windows; версія для Mac — в окремому релізі.

### Що нового в 1.0.1

- Встановлення, оновлення й видалення мають власне вікно в стилі Tysha. Мову, українську чи англійську, можна вибрати одразу в ньому.
- У Tysha з'явилася іконка: у завантаженому файлі, у меню «Пуск» і в **Параметри → Програми**.
- Файл для встановлення тепер називається Tysha-Setup.exe.

Маєш 1.0.0? Відкрий новий файл і натисни **Оновити**. Налаштування залишаться.

### Що треба

- Windows 10 або 11. Ні пароля адміністратора, ні термінала не треба.
- Програми [Claude](https://claude.com/download) і [Discord](https://discord.com/download) для Windows. У браузері не працює.

### Як поставити

1. Завантаж **Tysha-Setup.exe** нижче, у розділі Assets. «Source code» не потрібен. Якщо браузер питає, чи зберегти файл, обери **Зберегти** (Keep).
2. Двічі клікни його. Windows покаже синє вікно «Windows захистила ваш ПК» (Windows protected your PC), бо Tysha не має підпису відомого видавця. Натисни посилання **Докладніше** (More info) під текстом, потім кнопку **Усе одно запустити** (Run anyway) внизу.
3. Угорі вікна вибери мову й натисни **Встановити**.

Біля годинника з'явиться значок із навушниками. Якщо його там нема, натисни стрілку **^** поруч із годинником: Windows ховає туди нові значки, і звідти Tysha можна перетягнути до годинника. Зайди в голосовий канал і почни диктувати Claude. Tysha сама запускатиметься разом із Windows і знову, якщо раптом впаде. Завантажений файл можна видалити.

**Нова версія:** завантаж новий Tysha-Setup.exe і відкрий його так само. Синє вікно з кроку 2 Windows, найімовірніше, покаже знову.

### Як прибрати

Відкрий **Параметри → Програми**, знайди Tysha серед установлених програм і обери **Видалити**. Tysha спершу поверне навушники й нічого по собі не лишить.

### Що варто знати

- Tysha нічого не надсилає в інтернет, не записує звук і не читає повідомлень. Журнал лежить лише на твоєму комп'ютері: `%LOCALAPPDATA%\Tysha\Tysha.log`.
- Вона натискає кнопку в Discord замість тебе. Правила Discord прямо про таке не кажуть, але автоматичних дій з акаунтом не схвалюють. Чи може Discord за це обмежити акаунт, невідомо.
- Звук вимикається приблизно через пів секунди після того, як ти почав диктовку. Почекай цю мить, і друзі не почують навіть першого слова.
- Якщо Discord запущено від імені адміністратора, Windows не пускає до нього Tysha. Тоді вона показує «Немає доступу», а «Як виправити» пояснює, що робити.

### Що не перевірено

- **Досі Tysha для Windows працювала лише на одному ноутбуці**, у власника. На чужому комп'ютері її ще ніхто не запускав.
- Тиждень щоденного користування на тому ноутбуці триває до 28 грудня 2026.
- **Smart App Control** (Інтелектуальне керування програмами) у Windows 11, якщо він увімкнений, блокує програми без підпису й не дає кнопки, щоб усе одно запустити. Тоді Tysha відкриється, лише якщо вимкнути його в **Безпека Windows → Керування програмами й браузером**. З Tysha це не пробували.
- Видалення через Параметри → Програми на справжньому Windows.
- Оновлення Discord може змінити кнопки. Тоді Tysha нічого не натискає й показує помилку в меню.

Якщо щось не так, надішли власникові те, що Tysha пише в меню під «Докладніше», і файл `%LOCALAPPDATA%\Tysha\Tysha.log`.

## In English

While you dictate to Claude, Tysha turns off your headphones in Discord and puts them back afterwards. Friends don't hear the dictation, and you don't hear them. If you have turned the headphones off yourself, it leaves them alone. This is the version for Windows; the version for Mac is in a release of its own.

### What's new in 1.0.1

- Installing, updating and removing have a window of their own in the look of Tysha. You can choose the language, Ukrainian or English, right in it.
- Tysha has its icon now: on the downloaded file, in the Start menu and in **Settings → Apps**.
- The file to install is now called Tysha-Setup.exe.

Have 1.0.0? Open the new file and click **Update**. The settings will stay.

### What you need

- Windows 10 or 11. You need no administrator password and no terminal.
- The [Claude](https://claude.com/download) and [Discord](https://discord.com/download) apps for Windows. It does not work in a browser.

### Install

1. Download **Tysha-Setup.exe** below, under Assets. You don't need "Source code". If the browser asks whether to keep the file, choose **Keep**.
2. Double-click it. Windows shows a blue window, "Windows protected your PC", because Tysha has no signature of a known publisher. Click **More info** under the text, then **Run anyway** at the bottom.
3. Choose the language at the top of the window and click **Install**.

An icon with headphones appears near the clock. If it is not there, click the **^** arrow next to the clock: Windows hides new icons there, and you can drag Tysha from there to the clock. Join a voice channel and start dictating to Claude. From now on Tysha starts with Windows, and again by itself if it ever crashes. You can delete the downloaded file.

**A new version:** download the new Tysha-Setup.exe and open it the same way. Windows will most likely show the blue window of step 2 again.

### Remove

Open **Settings → Apps**, find Tysha among the installed apps and choose **Uninstall**. Tysha puts the headphones back first and leaves nothing behind.

### Good to know

- Tysha sends nothing to the internet, records no sound and reads no messages. Its log stays on your computer: `%LOCALAPPDATA%\Tysha\Tysha.log`.
- It presses a button in Discord for you. The rules of Discord don't mention such a case, but they frown on automated account actions. Whether Discord could limit an account for it is not known.
- The sound goes off about half a second after you start a dictation. Wait for that moment, and friends won't hear even the first word.
- If Discord runs as administrator, Windows keeps Tysha away from it. Then Tysha shows "No access", and "How to fix" says what to do.

### Not tested

- **So far Tysha for Windows has only run on one laptop**, its owner's. Nobody has tried it on another computer.
- A week of everyday use on that laptop goes on until 2026-12-28.
- **Smart App Control** of Windows 11, if it is on, blocks apps without a signature and offers no button to run them anyway. Then Tysha opens only if you turn it off in **Windows Security → App & browser control**. It has not been tried with Tysha.
- Removing it through Settings → Apps on a real Windows.
- An update of Discord may change its buttons. Then Tysha presses nothing and shows an error in its menu.

If something is wrong, send the owner what Tysha says in its menu under Details, and the file `%LOCALAPPDATA%\Tysha\Tysha.log`.
