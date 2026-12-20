# DM-RES-003 · Windows: чи видно мікрофон Claude і кнопку Discord

Фаза Ф3 · must · M · після [DM-TECH-002](DM-TECH-002.md) · відкриває DM-DOC-004

## Goal

Дізнатися, чи можна на Windows зробити те саме, що на Mac: побачити, що Claude слухає мікрофон, і натиснути навушники в Discord, не показуючи його вікна. І з'ясувати, з чого почати перенос.

## What the owner has decided

2026-12-20: ноутбука з Windows зараз немає, тому вся жива перевірка, разом із першою пробою, переїхала в останню задачу DM-QA-002, перед злиттям у `main`. Слова власника: «давай це відкладати на потім. Тобто під кінець».

Тому відповіді тут узято з документації, з коду Chromium і з чужих вимірів, а не з власного виміру, як у [DM-RES-001](DM-RES-001.md) і [DM-RES-002](DM-RES-002.md). Пункт нотатки «з виміром, а не з документації» закриває DM-QA-002.

## Approach

- **Джерела:** документація Microsoft; код Chromium тих самих версій, що в Discord і Claude на цьому Mac; код самих Discord і Claude (лише код програм, не їхні дані); відкриті програми, які вже роблять щось подібне на Windows; звіти людей, які міряли Electron на Windows 11.
- **Проби на цьому Mac:** зібрати програму для Windows, яка користується потрібними частинами Windows, і прогнати тести логіки. Запустити програму для Windows тут не можна.
- **Певність у таблицях:**
  - **доведено** — перевірено тут, на цьому Mac;
  - **за документацією** — так написано в документації Microsoft, у коді Chromium тієї самої версії або в чужому вимірі на Windows, є посилання;
  - **припущення** — мій висновок, якого прямо не написано ніде.

  Про сам Windows нічого не «доведено»: його тут не запускали.

## Out of scope

- Сама програма й каркас: DM-TECH-003 і далі.
- Рішення про мову й місце коду, ADR-006: його приймає власник у DM-DOC-004. Тут лише порада.
- Натискання в Discord, будь-які зміни встановленої Tysha.
- Пуш і запуск чогось на GitHub.

## How it is checked

1. Кожен висновок має посилання або сирі дані в [DM-RES-003.log](../proofs/DM-RES-003.log).
2. Посилання відкриваються, перевірено 2026-12-20.
3. На справжньому Windows — у DM-QA-002, за розділом «Перша проба в DM-QA-002».

## Done when

- [x] На обидва головні питання є відповідь із джерелом і певністю
- [x] Для мікрофона й для Discord названо основний і запасний способи та як розділити код
- [x] Відомо, де збирати й перевіряти без ноутбука, що безкоштовно, а що ні
- [x] Перелічено, що з Mac-версії переноситься прямо, а що інакше
- [x] Є перелік для першої проби в DM-QA-002 і опис вбудованої діагностики
- [x] Порада для DM-DOC-004: три шляхи з причинами
- [ ] Вимір на справжньому Windows: перенесено в DM-QA-002 рішенням власника

## Result

Досліджено 2026-12-20 на Mac власника, macOS 15.5. Windows ніде не запускали, у Discord нічого не натискали. Сирі дані: [DM-RES-003.log](../proofs/DM-RES-003.log).

**Висновок: перенос схожий на можливий.**

- **Мікрофон.** Windows сам каже, який процес тримає мікрофон, і повідомляє подією, коли той почав і перестав. Відкрита програма OpenWhispr слухає мікрофон саме так. Claude можна впізнати за його пакетом Windows.
- **Discord.** Electron на Windows віддає те саме дерево кнопок, що й на Mac, з тими самими класами `panels_`, `redGlow`, `rtcConnectionStatus`, і вмикається воно навіть простіше. Натиснути можна, не чіпаючи вікна. Правило з Mac лишається: дерево вмикається, лише поки вікно не згорнуте й не сховане, а раз побудоване — працює далі.
- **Найбільший ризик** — Discord, згорнутий чи закритий у панель біля годинника. Код Chromium і виміри на Mac кажуть, що вже ввімкнене дерево там працює. Один звіт із Windows твердить протилежне про згорнутий Chromium. До того ж вікно з кнопками в цей час переїжджає під інше, сховане вікно, тож шукати його треба інакше, ніж на Mac. Перевірити це можна лише на справжньому Windows, у DM-QA-002.
- **Дозволів не треба**, на відміну від Mac. Виняток — Discord, запущений від адміністратора: тоді Windows не пускає до нього, і Tysha мусить казати «невідомо» й нічого не натискати.

### Версії

| Програма на цьому Mac | Electron | Chromium |
|---|---|---|
| Discord 0.0.429 | 44.13.2 | 152.0.7977.169 |
| Claude 19.39161.4 | 45.7.0 | 156.0.8078.129 |

Код Chromium я читав саме цих версій. Discord для Windows має інші номери версій. Що Electron у нього той самий або близький — **припущення**, перевірить проба.

### Відповіді

| Питання | Відповідь | Джерело | Певність |
|---|---|---|---|
| **Мікрофон.** Як дізнатися, який процес його бере? | Для кожного активного пристрою запису `IAudioSessionManager2` перелічує аудіосеанси, а `IAudioSessionControl2::GetProcessId` дає процес сеансу. Сеанси запису окремі від сеансів відтворення, кожен належить одному пристрою | [Audio Sessions](https://learn.microsoft.com/en-us/windows/win32/coreaudio/audio-sessions), [GetProcessId](https://learn.microsoft.com/en-us/windows/win32/api/audiopolicy/nf-audiopolicy-iaudiosessioncontrol2-getprocessid) | за документацією |
| Подія чи опитування? | Події. Новий сеанс — `RegisterSessionNotification`, але тільки після першого `GetCount`, у потоці MTA. Зміна стану — `IAudioSessionEvents::OnStateChanged`. Новий чи вийнятий мікрофон — `IMMNotificationClient` | [RegisterSessionNotification](https://learn.microsoft.com/en-us/windows/win32/api/audiopolicy/nf-audiopolicy-iaudiosessionmanager2-registersessionnotification), [OnStateChanged](https://learn.microsoft.com/en-us/windows/win32/api/audiopolicy/nf-audiopolicy-iaudiosessionevents-onstatechanged), [IMMNotificationClient](https://learn.microsoft.com/en-us/windows/win32/api/mmdeviceapi/nn-mmdeviceapi-immnotificationclient) | за документацією |
| Чи хтось уже так робить? | Так. OpenWhispr з березня 2026 слухає всі пристрої запису й видає «почав / перестав» для кожного процесу саме цими подіями, без опитування | [windows-mic-listener.c](https://github.com/OpenWhispr/openwhispr/blob/main/resources/windows-mic-listener.c) | за документацією |
| Чи видно кінець диктовки? | Так. Сеанс стає `Inactive`, коли зупиняється останній потік, і `Expired`, коли потоки звільнено. Chromium у `Stop()` зупиняє потік, у `Close()` звільняє | [AudioSessionState](https://learn.microsoft.com/en-us/windows/win32/api/audiosessiontypes/ne-audiosessiontypes-audiosessionstate); Chromium 156 `media/audio/win/audio_low_latency_input_win.cc` | за документацією |
| Який процес Claude бере мікрофон? | Не головний, а дочірній процес «Audio Service» того самого `claude.exe`: на Windows Chromium виносить звук в окремий процес. Він лежить у тій самій теці й тому самому пакеті | Chromium 156 `content/public/common/content_features.cc:161`; у коді Claude є `audio.mojom.AudioService` | за документацією |
| Під якою назвою видно Claude? | Пакет MSIX `Claude_pzs8sxrjxfjjc`, у Microsoft Store `AnthropicPBC.Claude_fnn82j28hfe8t`, бета `ClaudeNestBeta_pzs8sxrjxfjjc`. Шлях `C:\Program Files\WindowsApps\Claude_<версія>_x64__pzs8sxrjxfjjc\app\claude.exe`. Старе встановлення — `%LOCALAPPDATA%\AnthropicClaude\` | код Claude на цьому Mac, [DM-RES-003.log](../proofs/DM-RES-003.log) §3; [Deploy Claude Desktop for Windows](https://support.claude.com/en/articles/12622703-deploy-claude-desktop-for-windows); шлях — [claude-code#59471](https://github.com/anthropics/claude-code/issues/59471) | за документацією |
| Як не сплутати Claude з іншим? | Пакет перевіряти через `GetPackageFamilyName`, шлях — через `QueryFullProcessImageNameW`. Обом досить права `PROCESS_QUERY_LIMITED_INFORMATION`. Лише за назвою файлу не можна: Claude Code теж називається `claude.exe` | [GetPackageFamilyName](https://learn.microsoft.com/en-us/windows/win32/api/appmodel/nf-appmodel-getpackagefamilyname), [QueryFullProcessImageNameW](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-queryfullprocessimagenamew) | за документацією |
| Чи «блиматиме» мікрофон, як на Mac? | Мабуть, так. На вебсторінках Claude є `micPermissionProbe`: він бере мікрофон і одразу відпускає ще до справжньої диктовки. Код сторінок той самий, тож очікування 1,5 с лишається | код Claude, §3 журналу; Mac — [DM-CORE-001](DM-CORE-001.md) | припущення |
| Quick Write | На Windows диктовку «Quick Write» вмикають, тримаючи правий Ctrl. Чи бере він мікрофон тим самим процесом, невідомо. Тому рахувати кожен процес пакета Claude, а не один | [Dictate with Quick Write](https://claude.com/changelog/dictate-with-quick-write); `quickEntryDictation` у коді лише для macOS | припущення |
| Запасний спосіб для мікрофона | Реєстр `HKCU\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone`: у ключі програми `LastUsedTimeStop = 0`, поки вона користується мікрофоном. Microsoft цього не описує. Видно програму, а не процес, і не відомо, як швидко оновлюється | [HASS.Agent](https://github.com/hass-agent/HASS.Agent/blob/main/src/HASS.Agent/HASS.Agent.Shared/HomeAssistant/Sensors/GeneralSensors/SingleValue/MicrophoneProcessSensor.cs), [gist](https://gist.github.com/cobryan05/8e191ae63976224a0129a8c8f376adc6), [windowsir](https://windowsir.blogspot.com/2020/06/plugin-spotlight-consentstore.html); подія на зміну — [RegNotifyChangeKeyValue](https://learn.microsoft.com/en-us/windows/win32/api/winreg/nf-winreg-regnotifychangekeyvalue) | припущення |
| **Discord.** Чи віддає Electron дерево доступності на Windows? | Так. Підтримку UI Automation у Chromium 152 увімкнено за замовчуванням | Chromium 152 `ui/accessibility/platform/ax_platform.h:250` | за документацією |
| Що його вмикає? | Досить, щоб будь-яка програма через UI Automation спитала в сторінки `ClassName`, `ControlType` чи `AriaRole`. Тоді Chromium сам вмикає дерево вебсторінки з класами. Аналога `AXManualAccessibility` не треба: за документацією Electron він лише для macOS | Chromium 152 `ax_platform_node_win.cc`; [Electron: Accessibility](https://www.electronjs.org/docs/latest/tutorial/accessibility) | за документацією |
| Як швидко? | У живих вимірах на Windows 11 з Electron 43–44 дерево з'являлося за 50–450 мс після першого запиту. Корінь при цьому замінюється новим, тому його треба взяти ще раз | [dsh-computer-use-win#50](https://github.com/Yu-tao-Li/dsh-computer-use-win/issues/50), [#52](https://github.com/Yu-tao-Li/dsh-computer-use-win/pull/52), [dsh-computer-use#3](https://github.com/copylee711/dsh-computer-use/pull/3) | за документацією |
| За якими ознаками шукати кнопку, щоб не залежати від мови? | Ті самі, що на Mac. UI Automation `ClassName` — це весь атрибут `class` з HTML, тож `panels_`, `redGlow`, `rtcConnectionStatus` знаходяться. Перемикач — `ControlType` Button, `AriaRole` «switch», шаблон Toggle. Підпис не потрібен | Chromium 152 `ax_platform_node_win.cc:1442, 5404, 5420` | за документацією |
| Як натиснути, не піднімаючи вікна? | `TogglePattern.Toggle()`: у Chromium це звичайна дія за замовчуванням, як `AXPress` на Mac. «Підштовхнути» — `ScrollItemPattern.ScrollIntoView()`, як `AXScrollToVisible`. Фокус, мишу й клавіатуру не чіпати | Chromium 152 `ax_platform_node_win.cc` | за документацією; що вікно не стане активним — припущення, на Mac не ставало |
| Де шукати вікно з кнопками? | Не під головним вікном. Коли вікно Discord сховане або закрите іншим, Chromium переносить вікно сторінки `Chrome_RenderWidgetHostHWND` під своє сховане вікно `Chrome_WidgetWin_0`. Треба перебрати всі вікна процесів Discord і брати `Chrome_RenderWidgetHostHWND` напряму | Chromium 152 `render_widget_host_view_aura.cc:772`; живе підтвердження — [agent-desktop#400](https://github.com/vercel-labs/agent-desktop/pull/400), [tauri#15624](https://github.com/tauri-apps/tauri/issues/15624) | за документацією |
| Чи лишається дерево в схованого вікна? | Так. Увімкнене дерево не вимикається. Але ввімкнути його можна лише тоді, коли вікно не HIDDEN, інакше Chromium відкладає це до показу. Те саме виміряли на Mac | Chromium 152 `browser_accessibility_state_impl.cc:780`; Mac — [DM-RES-002](DM-RES-002.md) | за документацією |
| Чи відповідає вікно сторінки, коли воно сховане? | Так: воно відповідає на `WM_GETOBJECT` від створення до знищення, видиме воно чи ні | Chromium 152 `legacy_render_widget_host_win.cc:359–404` | за документацією; що UI Automation сам дійде до схованого вікна — припущення |
| Стани вікна | Окрема таблиця нижче | | |
| **Права.** Чи потрібен дозвіл? | Ні. Звичайна програма середнього рівня цілісності читає UI Automation інших звичайних програм. Виклики UI Automation — в окремому потоці MTA без вікон | [UI Automation Security](https://learn.microsoft.com/en-us/windows/win32/winauto/uiauto-securityoverview), [Threading](https://learn.microsoft.com/en-us/windows/win32/winauto/uiauto-threading) | за документацією |
| Що, коли Discord запущено від адміністратора? | Tysha до нього не дістанеться. Обхід, `UIAccess`, призначений для програм допомоги людям з інвалідністю, потребує підпису, теки Program Files і запуску від адміністратора: не наш випадок. Tysha пише «невідомо: Windows не пускає», нічого не натискає. Сам Discord від адміністратора не просить | там само; код Discord, §2 журналу | за документацією |
| Чи потрібен дозвіл на мікрофон? | Ні. Ми не записуємо звук, а лише читаємо сеанси, і OpenWhispr дозволу не просить | OpenWhispr | припущення |

### Стани вікна Discord

| Вікно Discord | Що бачить Chromium | Чи можна ввімкнути дерево | Читати й натискати, коли дерево вже є | На Mac, [DM-RES-002](DM-RES-002.md) |
|---|---|---|---|---|
| спереду | VISIBLE | так | так | 12 з 12 |
| позаду, повністю закрите | OCCLUDED | так | так | 12 з 12 |
| на іншому робочому столі | OCCLUDED | так | так | 12 з 12 |
| згорнуте | HIDDEN | ні, лише після показу | за кодом так; один звіт каже «ні» | 12 з 12 |
| закрите на ✕, тобто в панель біля годинника | HIDDEN або OCCLUDED | ні, якщо HIDDEN | за кодом так | 12 з 12 |
| запущене згорнутим (`--start-minimized`) | HIDDEN від початку | ні | невідомо, доки власник раз не відкриє вікно | так само |
| екран заблоковано | OCCLUDED | — | Tysha й так мовчить, як на Mac | так само |

- **Джерела:** Chromium 152 `native_window_occlusion_tracker_win.cc:306, 475–483` (згорнуте — HIDDEN, закрите чи на іншому столі — OCCLUDED); `OnWindowVisibilityChanged` ставить схованому вікну HIDDEN, а Electron у `OnWindowHide` кличе `WasOccluded`, тож що переможе, покаже проба. ✕ ховає вікно, бо налаштування Discord `MINIMIZE_TO_TRAY` за замовчуванням увімкнене.
- **«Один звіт каже ні»:** в [agent-desktop#400](https://github.com/vercel-labs/agent-desktop/pull/400) сказано, що згорнутий Chromium перестає віддавати дерево й приймати дії. Це суперечить і коду, і 12 з 12 на Mac, де логіка Chromium та сама. Перевірити першим.
- **Стан на одну зміну старіший.** На Mac невидиме вікно показувало старий стан, поки його не «підштовхнеш». У Chromium 152 кожна дія спершу оновлює дерево всієї сторінки, тож те саме «підштовхування» має діяти й на Windows. Новіші версії Chromium роблять це інакше, асинхронно. За кодом; перевірити.

### Мікрофон: основний і запасний способи

**Основний — аудіосеанси Windows, подіями**, як в OpenWhispr:

1. Окремий потік MTA без вікон.
2. Для кожного активного пристрою запису: `IAudioSessionManager2`, `RegisterSessionNotification`, потім перелік сеансів через `GetCount`, і на кожен сеанс `RegisterAudioSessionNotification`.
3. Сеанс → `GetProcessId` → чи процес належить пакету Claude чи теці його встановлення. Результат кешувати за парою «процес + час його запуску», бо номери процесів повторюються.
4. `AUDCLNT_S_NO_SINGLE_PROCESS`, коли сеанс спільний для кількох процесів: тоді `GetProcessId` дає творця сеансу, а OpenWhispr такі сеанси вважає невідомими. Для Tysha це `nil` у `ListeningTracker.update(microphoneUse:)`, як на Mac.
5. Новий чи вийнятий мікрофон — `IMMNotificationClient`, перебудувати список пристроїв.
6. Страховка, як на Mac: раз на секунду перечитати стани тих самих сеансів (`pollIntervalSeconds`). Перезапуск Claude дає новий процес і новий сеанс, подія `OnSessionCreated`.

**Запасний — реєстр `ConsentStore`.** Ключ пакета Claude, подія `RegNotifyChangeKeyValue`; вона спрацьовує один раз, тож її треба ставити знову після кожної зміни. Брати, лише якщо проба покаже, що сеанси Claude не видно. Microsoft цього не описує, видно програму, а не процес, і невідомо, чи не лишиться там «0» після падіння Claude.

Діагностика пише обидва джерела поруч, щоб одна проба показала, котре швидше й надійніше.

### Discord: основний і запасний способи

**Основний — UI Automation**, через COM-інтерфейс `IUIAutomation`:

1. Знайти процеси Discord: `Discord.exe` у `%LOCALAPPDATA%\Discord\app-<версія>\` (**припущення**, звичне місце встановлення). Як і на Mac, лише звичайний Discord, без PTB і Canary.
2. Перебрати всі вікна цих процесів, і сховані теж: `EnumWindows`, потім `EnumChildWindows`. Узяти вікна класу `Chrome_RenderWidgetHostHWND`. Якщо їх кілька, потрібне те, де знайдеться панель.
3. `ElementFromHandle` на цьому вікні, прочитати `ClassName` кореня: це вмикає дерево. Поки панелі немає — пробувати знову раз на `lookIntervalSeconds`. Після появи дерева взяти корінь ще раз.
4. Шукати в «сирому» поданні (raw view). `ClassName` — рядок із кількох класів через пробіл: розділити його й шукати за початком класу, як на Mac. У панелі `panels_…` рівно два перемикачі: перший — мікрофон, другий — навушники.
5. Читати `ToggleState` і другу ознаку, клас `redGlow`. Чи ми в голосовому каналі, видно з `rtcConnectionStatus`.
6. Перед читанням і після натискання — `ScrollIntoView` на кнопці мікрофона.
7. Натиснути — `Toggle()`. Підтвердження, як на Mac: `redGlow` або стан після «підштовхування», за `confirmSeconds`.
8. `IUIAutomation2` дає `ConnectionTimeout` і `TransactionTimeout`: Discord, що завис, не повинен завісити Tysha. Перевищення часу — `discordNotAnswering` ([ConnectionTimeout](https://learn.microsoft.com/en-us/windows/win32/api/uiautomationclient/nf-uiautomationclient-iuiautomation2-put_connectiontimeout)).
9. Ніколи не викликати `SetFocus`, `SetForegroundWindow`, `ShowWindow` і не надсилати мишу чи клавіатуру.

У .NET є й старіша обгортка `System.Windows.Automation`. Для першої проби її досить, але `AriaRole` і час очікування вона не дає (**припущення**), тому для програми краще COM.

**Запасного способу натискати немає, як і на Mac** (ADR-005): невідомий стан — нічого не тиснути, сказати чому, спробувати пізніше. Інші способи знайдено, але кожен ламає правило «не натискати, не знаючи стану», тож вони лише на розсуд власника:

- кнопка навушників на мініатюрі Discord у панелі задач: Electron приймає її як `WM_COMMAND` з `THBN_CLICKED` ([taskbar_host.cc](https://github.com/electron/electron/blob/main/shell/browser/ui/win/taskbar_host.cc)), а Discord на Windows ставить такі кнопки;
- пункт «Deafen» у меню значка Discord біля годинника.

Стан звідти не прочитати, а порядок кнопок невідомий.

**Запасний спосіб читати** — MSAA, `AccessibleObjectFromWindow` з `OBJID_CLIENT` на тому самому вікні: Chromium віддає те саме дерево й через нього, але без класів (**припущення**). Знадобиться, лише якщо UI Automation зламається.

### Як розділити код

Mac-версія вже розділена так, що логіка не знає про систему. Windows повторює той самий поділ:

| Частина | Mac сьогодні | Windows | Що спільне |
|---|---|---|---|
| Мікрофон | `MicrophoneListener`, `AudioObject` | «джерело мікрофона» з двома реалізаціями: аудіосеанси й реєстр | обидва видають `[Bool?]` для `ListeningTracker` |
| Елемент вікна | `AccessibilityElement` за протоколом `WindowElement` | елемент UI Automation за тим самим протоколом: класи — `ClassName` через пробіл, перемикач — `AriaRole` «switch» або Button з Toggle | `DiscordPanel` шукає панель і два перемикачі, не знаючи системи |
| Дії з Discord | `DiscordHeadphones`: read, turnOff, turnOn, keepReady | те саме, з `Toggle` і `ScrollIntoView`; пошук вікна — свій | `DiscordReading`, `HeadphonesCommand`, причини «невідомо» |
| Логіка | `TyshaCore`: `DictationLogic`, `Status`, `Trouble`, `Texts`, позначки | та сама поведінка | таблиця поведінки й ті самі випадки в тестах, `Simulation` |

Правило як на Mac: логіка не бачить жодного Windows API, тож її тести йдуть на Mac і на Linux. Спосіб бачити мікрофон чи натискати можна замінити, не чіпаючи логіки й меню.

### Що з Mac-версії переноситься

| Що | На Mac | На Windows | Як |
|---|---|---|---|
| Пауза 1,5 с, межа 10 хвилин, усі числа з `Settings.swift` | є | ті самі | прямо |
| Таблиця поведінки, стани, помилки, тексти обома мовами | `TyshaCore` | та сама поведінка | прямо |
| Позначки `headphones-off` і `paused` | файли в Application Support | файли в `%LOCALAPPDATA%\Tysha\`, вік — за часом зміни | прямо |
| Один екземпляр | `flock` на теці | іменований м'ютекс `Local\Tysha` ([CreateMutexW](https://learn.microsoft.com/en-us/windows/win32/api/synchapi/nf-synchapi-createmutexw)), Windows звільняє його й після падіння | інакше |
| Журнал | вивід, який `launchd` пише у файл; `LogLimit` | `launchd` немає: програма сама пише `%LOCALAPPDATA%\Tysha\Tysha.log` і сама його обрізає | інакше, простіше |
| Автозапуск | завдання `launchd` | ключ `HKCU\…\CurrentVersion\Run`, без прав адміністратора ([Run keys](https://learn.microsoft.com/en-us/windows/win32/setupapi/run-and-runonce-registry-keys)) | інакше |
| Перезапуск після збою за секунди | `KeepAlive`, `SuccessfulExit = false` | Планувальник завдань перезапускає не раніше ніж за хвилину ([Interval](https://learn.microsoft.com/en-us/windows/win32/taskschd/taskschedulerschema-interval-restarttype-element)). Тому маленький сторож: Tysha запускає себе дочірнім процесом і повторює запуск, якщо той закінчився не кодом 0 | інакше |
| Вихід із системи, вимкнення | прохання завершитися, `ExitTimeOut = 10` | `WM_QUERYENDSESSION` і `WM_ENDSESSION`: на кожне по 5 с, потім людина може закрити програму; `ShutdownBlockReasonCreate` пояснює чому ([зміни з Vista](https://learn.microsoft.com/en-us/windows/win32/shutdown/shutdown-changes-for-windows-vista), [WM_ENDSESSION](https://learn.microsoft.com/en-us/windows/win32/shutdown/wm-endsession)) | інакше |
| Заблокований екран | `screenLocked` | `WM_WTSSESSION_CHANGE`, `WTS_SESSION_LOCK` і `UNLOCK` ([документація](https://learn.microsoft.com/en-us/windows/win32/termserv/wm-wtssession-change)) | інакше |
| Значок і меню з кицею | власне вікно, яке не стає активним | значок `Shell_NotifyIcon` і своє вікно зі стилем `WS_EX_NOACTIVATE`, поверх інших ([стилі](https://learn.microsoft.com/en-us/windows/win32/winmsg/extended-window-styles)). Звичний для таких вікон `SetForegroundWindow` не можна: Claude втратив би клавіатуру. Закривати за кліком деінде, як на Mac | інакше |
| Значок видно | місце біля годинника | новий значок Windows ховає під стрілку, і винести його може лише людина ([Notification Area](https://learn.microsoft.com/en-us/windows/win32/shell/notification-area)). Треба пояснення в меню й README | інакше |
| Мова | вибрана раніше, інакше за мовами Mac | так само, `GetUserPreferredUILanguages` ([документація](https://learn.microsoft.com/en-us/windows/win32/api/winnls/nf-winnls-getuserpreferreduilanguages)) | прямо |
| Теми | світла, темна, як у macOS | значення `AppsUseLightTheme` і `SystemUsesLightTheme` у `HKCU\…\Themes\Personalize` (**припущення**: Microsoft їх не описує, але ними користуються всі) | інакше |
| Кицьки й значок | SVG, кольори в [DM-APP-004](DM-APP-004.md) | ті самі SVG і кольори, розміри для панелі задач | прямо |
| Встановлення без термінала | копія сама себе ставить, [DM-APP-007](DM-APP-007.md) | та сама ідея: `%LOCALAPPDATA%\Programs\Tysha\`, ключ Run і запис для «Програми й можливості» в `HKCU`, без прав адміністратора | інакше |
| Дозвіл Accessibility | потрібен, стан «немає дозволу» | не потрібен. Натомість стан «Discord запущено від адміністратора» | інакше |
| Попередження про невідомого видавця | Open Anyway один раз | SmartScreen: «Докладніше» → «Однаково запустити». Smart App Control блокує непідписане зовсім, і обходу для однієї програми немає ([Smart App Control](https://learn.microsoft.com/en-us/windows/apps/develop/smart-app-control/overview), [FAQ](https://support.microsoft.com/en-us/windows/security/threat-malware-protection/smart-app-control-frequently-asked-questions)) | інакше, рішення власника |
| Платний підпис | Developer ID, 99 доларів на рік, не взяли | Artifact Signing: фізичним особам лише в США й Канаді ([quickstart](https://learn.microsoft.com/en-us/azure/artifact-signing/quickstart)); інакше — сертифікат від центру сертифікації | рішення власника, DM-APP-006 |

### Ризики

1. **До DM-QA-002 нічого не перевірено на справжньому Windows.** Якщо там спосіб не спрацює, доведеться переробити частину DM-CORE-005 чи DM-CORE-006. Щоб звузити ризик раніше, нижче є «підставний Discord» на GitHub.
2. **Згорнутий Discord і Discord у панелі.** Дерево вмикається лише при видимому чи закритому іншими вікні. Якщо Discord стартував згорнутим, до першого показу Tysha не може нічого, як на Mac. Чи працює вже ввімкнене дерево в згорнутому вікні, джерела суперечать одне одному.
3. **Вікно сторінки переїжджає.** Пошук від головного вікна, як на Mac, тут нічого не знайде.
4. **Claude може стояти не з MSIX**, а старим встановленням або з бетою. Quick Write може брати мікрофон іншим процесом.
5. **Спільні аудіосеанси** дають творця сеансу або нічого.
6. **Discord для Windows** має свої версії; класи `panels_` та інші можуть відрізнятися від Mac-версії.
7. **Discord від адміністратора** — до нього не дістатися зовсім.
8. **Друг і Smart App Control:** без платного підпису Tysha в нього може не запуститися взагалі, поки він сам не вимкне Smart App Control.

### Перша проба в DM-QA-002

Порожній голосовий канал, власник поруч. Програма в режимі діагностики сама пише все в журнал, а власник лише робить кроки:

1. Discord спереду, у голосовому. Запустити діагностику.
2. Одна диктовка в Claude. Потім ще одна, якомога швидше після першої.
3. Згорнути Discord. Диктовка.
4. Закрити Discord на ✕. Диктовка.
5. Перейти на інший робочий стіл. Диктовка.
6. Перезапустити Claude. Диктовка.
7. Закрити Discord зовсім, запустити знову, вікно не відкривати. Диктовка.
8. Заблокувати екран на 10 с.
9. Лише за згоди власника: перевірка натискання, по одному «вимкнути й повернути» в станах 1, 3, 4 і 5.

Що проба має показати:

- **Мікрофон:** чи видно сеанс Claude; який це процес, шлях, пакет; коли він стає `Active` і `Inactive` відносно початку й кінця диктовки; чи є «блимання» і яка пауза між двома диктовками; чи бувають спільні сеанси; чи встигає за ними реєстр.
- **Discord:** які вікна є в кожному стані, під яким батьком вікно сторінки й чи видиме воно; чи вмикається дерево, за скільки й скільки в ньому елементів; чи знаходиться `panels_`, два перемикачі, `redGlow`, `rtcConnectionStatus`; що каже `ToggleState`; чи працює дерево в згорнутому вікні й у панелі; чи потрібне «підштовхування».
- **Натискання:** скільки до зміни значення, до `redGlow`, до підтвердження; чи те саме вікно лишилося активним, і чи не змінилося положення вікна Discord.
- **Загалом:** версії Windows, Discord з Electron, Claude з пакетом; рівні цілісності всіх трьох програм.

### Вбудована діагностика

Команда `Tysha.exe --diagnose`. Без окремої згоди нічого не натискає. Пише в `%LOCALAPPDATA%\Tysha\diagnose-<час>.log` і коротко в звичайний журнал, кожен рядок із часом до мілісекунди.

| Що | Що пише |
|---|---|
| Один раз на початку | версія й збірка Windows, процесор, мови, тема; рівень цілісності Tysha; процеси Discord і Claude: шлях, пакет, версія, рівень цілісності |
| Мікрофон, кожна подія | пристрій, сеанс, процес, шлях, пакет, час запуску процесу, новий стан, код `GetProcessId`; поруч — кожна зміна `LastUsedTimeStop` для ключів Claude |
| Discord, раз на 2 с і за кожної зміни | усі вікна процесів Discord: клас, батько, видиме, згорнуте, на іншому столі (`DWMWA_CLOAKED`), активне; яке вікно сторінки взято; від першого запиту до появи панелі, кількість елементів; знайдені класи панелі; для кожного перемикача — `AriaRole`, `ControlType`, підпис (лише для довідки), `ToggleState`, класи |
| Натискання, лише з `--diagnose-press` і за згоди власника | натиснуто; коли змінилося значення, `redGlow`, стан після «підштовхування»; активне вікно й положення вікна Discord до й після |
| Події системи | блокування й розблокування, вихід із системи |
| Наприкінці | короткі відповіді «так / ні» на кожен пункт переліку вище, щоб власник просто надіслав файл |

`scripts/log-summary.py` знає рядки за словами, тож нові рядки Windows-версії мусять мати свої слова.

### Де збирати й перевіряти без ноутбука

| Де | Що можна | Ціна | Певність |
|---|---|---|---|
| **Цей Mac** | `.NET SDK 10.0.403` уже стоїть. Він зібрав програму для Windows з WPF, WinForms і UI Automation: для .NET Framework 4.8 — офлайн, 9 КБ; для .NET 10 — 171 КБ, а з усім середовищем 75 МБ. Тести логіки на C# ідуть тут. Запустити програму для Windows не можна | нічого, крім пакетів NuGet для .NET 10, §5 журналу | доведено |
| **Цей Mac, Swift** | тести `TyshaCore` ідуть, як і досі. Програму Swift для Windows звідси не зібрати: офіційно Swift для Windows збирають на самому Windows з Visual Studio Build Tools ([swift.org](https://www.swift.org/install/windows/)) | — | за документацією |
| **GitHub Actions** | збірка й тести на `windows-latest`; у образі .NET 8–11, .NET Framework 4.8, Inno Setup, WiX, Rust, але не Swift ([образ](https://github.com/actions/runner-images/blob/main/images/windows/Windows2025-Readme.md)). Чужий CI на такій машині запускає справжній Electron і читає його UI Automation ([прогін](https://github.com/Yu-tao-Li/dsh-computer-use-win/actions/runs/50663445349)) | приватний репозиторій: у GitHub Free 12 доларів на місяць включено, Windows коштує 0,010 долара за хвилину, тобто близько 1200 хвилин. Без картки після цього все зупиняється, а не списує ([оплата](https://docs.github.com/en/billing/concepts/product-billing/github-actions), [ціни](https://docs.github.com/en/billing/reference/actions-runner-pricing)). Потрібен пуш — лише за згодою власника | за документацією; план акаунта власника не перевіряв |
| **Мікрофон на GitHub** | пристроїв запису там, найімовірніше, немає. Логіку мікрофона — на підставному джерелі | — | припущення |
| **Віртуальна машина** | Windows 11 для ARM у безкоштовному [UTM](https://mac.getutm.app/); програми x64 вона виконує через емуляцію. Годиться подивитися на меню й встановлення. Звук і Discord — з застереженнями | образ близько 5 ГБ, диск 20–64 ГБ ([Windows 11 ARM](https://www.microsoft.com/software-download/windows11arm64), [ISO](https://learn.microsoft.com/en-us/windows/arm/iso)). Велике завантаження — лише за згодою власника | за документацією |
| **Ноутбук власника** | усе справжнє | — | DM-QA-002 |

**Підставний Discord на GitHub.** Найбільший ризик можна звузити до ноутбука: вікно Electron 44 з тими самими класами (`panels_…`, два `role="switch"`, `redGlow`) на `windows-latest`, а Tysha шукає, читає й натискає його спереду, позаду, згорнутим, схованим і на іншому столі. Так роблять ті самі чужі тести. Це для DM-CORE-006, якщо власник погодиться на пуш.

### Порада для DM-DOC-004

**Шлях А — C# на .NET, окремий код для Windows.** Логіку переписати з тими самими випадками в тестах, що й `TyshaCore`. Windows API викликати через власні оголошення COM і P/Invoke, без сторонніх бібліотек, у дусі ADR-003.

- Плюси: Windows API рідні для C#, прикладів багато. Збирається на цьому Mac (доведено), тести логіки йдуть тут же (доведено), решта — на `windows-latest`. Вкладку можна зробити на WPF.
- Мінуси: дві копії логіки, Swift і C#. Щоб вони не розійшлися: одна таблиця поведінки й ті самі випадки тестів. Можна навіть винести випадки в спільний текстовий файл, який читають обидва набори тестів.
- Два варіанти середовища:
  - **А1, .NET Framework 4.8** — вже є в кожній підтримуваній Windows 10 і 11 ([.NET Framework у Windows 11](https://learn.microsoft.com/en-us/dotnet/framework/install/on-windows-11)), файл на сотні кілобайтів, другові нічого не треба ставити. Мінус: стара платформа, нових можливостей у ній не буде.
  - **А2, .NET 10** — сучасна, але або друг ставить .NET Desktop Runtime, або файл важить 75 МБ. Зібрати один маленький рідний файл (Native AOT) з Mac не можна ([документація](https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/cross-compile)).

**Шлях Б — Swift на Windows, той самий `TyshaCore`.**

- Плюси: одна логіка й ті самі тести для обох систем, нічого не розійдеться.
- Мінуси: з Mac не зібрати, тож кожна збірка — на GitHub або у віртуальній машині. COM для UI Automation і Core Audio з Swift — вручну. SwiftUI й AppKit немає, вкладку малювати засобами Win32. Разом із програмою треба нести бібліотеки Swift, а за чужими звітами повністю вбудувати їх у Windows ще не вийшло ([форум Swift](https://forums.swift.org/t/towards-static-stdlib-support-on-windows/77728)). У `TyshaCore` є місця лише для Mac: `LogLimit` (`F_GETPATH`) і `Places` (`launchd`).

**Шлях В, коротко — C++ або Rust.** Найменший файл, найближче до Windows API. Але це третя мова, логіку однаково переписувати, а Rust на цьому Mac не встановлено.

**Що раджу:** шлях **А1**. На ньому другові найлегше: один маленький файл без додаткових установок. Збирати й тестувати можна вже на цьому Mac, а GitHub потрібен лише для того, що вимагає справжнього Windows. Ризик двох копій логіки менший за ризик, що кожна збірка йде лише на GitHub. Якщо власникові важливіша сучасна платформа, ніж розмір файлу, — А2. Вирішує власник.

**Місце коду:** тека `windows/` у цьому ж репозиторії, у гілці `dev-windows`: `windows/TyshaCore` — логіка без Windows API, `windows/Tysha` — програма, `windows/TyshaCore.Tests` — тести. Специфікації, таблиця поведінки, кицьки й README лишаються спільними. Окремий репозиторій гірший: спільне довелося б копіювати.

**Де збирати:** щодня — на цьому Mac (`dotnet build`, `dotnet test`); що потребує Windows — на `windows-latest` після згоди власника на пуш; віртуальна машина — за бажанням, щоб подивитися на вкладку; ноутбук — DM-QA-002.

### Not tested

- Нічого не запускали на Windows: ні аудіосеанси, ні UI Automation, ні зібрані файли.
- Версію Electron у Discord для Windows не бачили.
- Чи бере Claude на Windows мікрофон тим процесом, що й на Mac, і як поводиться Quick Write.
- Swift на Windows не пробували: потрібен Windows.
- Який план GitHub в акаунта власника, не перевіряли.
- Перевірка заняла з інтернету 107 МБ пакетів NuGet для .NET 10, більше, ніж я сказав наперед: `dotnet` сам узяв і середовище виконання. Лежали вони лише в тимчасовій теці, видалені після вимірів. Деталі в §5 журналу.

## Next

DM-DOC-004: власник вибирає шлях, ADR-006 записує рішення.
