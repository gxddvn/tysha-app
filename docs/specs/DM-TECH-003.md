# DM-TECH-003 · Каркас Windows-версії

Фаза Ф3 · must · S · після [DM-DOC-004](DM-DOC-004.md) · відкриває DM-CORE-005, DM-CORE-006

## Goal

Порожня програма для Windows збирається, а її логіка проходить тести однією командою: на цьому Mac і на справжньому Windows у GitHub Actions. Mac-версія збирається й тестується, як і раніше.

## Approach

### Structure

```
windows/
  global.json                   .NET SDK 10, щоб на Mac і на GitHub збирав той самий
  Tysha.slnx                    три проєкти разом: одна команда збирає все й проганяє тести
  Directory.Build.props         спільне: C# 14, nullable, попередження як помилки
  TyshaCore/                    логіка, netstandard2.0, без жодного Windows API
  Tysha/                        програма, .NET Framework 4.8, Tysha.exe
  TyshaCore.Tests/              тести логіки, xUnit, net10.0
  tests-on-one-system.md        тести, що є лише на одній системі, і чому
scripts/compare-tests.py        порівнює назви тестів Mac і Windows, лише читає
.github/workflows/windows.yml   збірка й тести на windows-latest
```

Куди лягатимуть наступні задачі:

| Задача | Місце |
|---|---|
| DM-CORE-005, слухач мікрофона | `windows/Tysha/` |
| DM-CORE-006, керування Discord | `windows/Tysha/`, підставне вікно — на GitHub |
| DM-CORE-007, логіка й двійники тестів Mac | `windows/TyshaCore/`, `windows/TyshaCore.Tests/` |
| DM-APP-005, значок і меню | `windows/Tysha/` |

### Commands

З теки `windows/`, бо `global.json` там і `dotnet` шукає його від поточної теки:

| Що | Команда |
|---|---|
| Зібрати все й прогнати тести | `dotnet test` |
| Лише зібрати | `dotnet build` |
| Порівняти тести Mac і Windows | `scripts/compare-tests.py` з кореня репозиторію |

### Decisions

1. **Три проєкти, як радило DM-DOC-004.** Логіка — `netstandard2.0`: Windows API там немає, тож що збирається, те не торкається системи. Тести — `net10.0`, бо .NET 10 є на цьому Mac.
2. **Відступ від поради: `Tysha.exe` компілює файли логіки сам**, а не бере `TyshaCore.dll`. DM-DOC-004 радило одну збірку для програми й тестів, тоді другові дісталися б два файли. ADR-006 обіцяє один. Тож вихідний код логіки один, а компілюється двічі: у `TyshaCore.dll` для тестів і в `Tysha.exe`. `TyshaCore.csproj` лишається: на ньому тести і межа `netstandard2.0`. Ризик — та сама логіка поводиться інакше, бо її зібрано під іншу платформу. Він малий: у `netstandard2.0` лише частина того, що є в .NET Framework 4.8. Справжній `Tysha.exe` запускає GitHub.
3. **Межу логіки стереже тест.** На Mac заборона Core Audio в `TyshaCore` — лише правило в `CLAUDE.md`. На Windows тест перевіряє, що `TyshaCore.dll` посилається лише на `netstandard` і не оголошує жодної функції Windows (`DllImport`). Двійника на Mac немає, тож він стоїть у списку «лише на одній системі».
4. **`global.json` закріплює .NET SDK 10** з будь-яким новішим випуском 10.0. В образі `windows-latest` стоять SDK 8–11, і без закріплення GitHub узяв би 11 з іншими попередженнями, ніж на Mac. C# теж закріплено: 14.
5. **Пакети** — точні версії з кешу NuGet на цьому Mac, жодного нового: `Microsoft.NETFramework.ReferenceAssemblies` 1.0.3, `Microsoft.NET.Test.Sdk` 17.11.1, `xunit` 2.9.2, `xunit.runner.visualstudio` 2.8.2. Їхні залежності теж уже були в кеші. `NETStandard.Library` 2.0.3 SDK додає сам для `netstandard2.0`. Він теж від Microsoft, теж був у кеші й дає лише довідкові збірки. У `Tysha.exe` не потрапляє жоден.
6. **64-бітний процес** (`Prefer32Bit` вимкнено). Інакше на 64-бітному Windows Tysha працювала б 32-бітною: реєстр і файли їй підмінюються, а модулі 64-бітного Claude з неї не прочитати. Обидва місця знадобляться в DM-CORE-005.
7. **Поки консольна програма.** Так `--version` і помилка видно в будь-якому терміналі, а GitHub може це перевірити. Але консольна програма відкриває чорне вікно, коли стартує сама. DM-APP-005 зробить її віконною (`WinExe`) і вирішить, як тоді відповідати на `--version`.
8. **Версія 0.1.0**, у `windows/TyshaCore/Version.cs`, як у Mac на старті. Windows-версія ще не готова, тож не 1.0.0. Номер першого випуску вирішить DM-APP-006.
9. **Однакова поведінка з Mac на старті DM-TECH-001.** Без аргументів пише, що робити ще нічого. `--version` пише `Tysha 0.1.0`. На невідомий аргумент — помилка й код 64, як на Mac.
10. **Скрипт порівняння.** Він читає назви тестів у `Tests/TyshaCoreTests` і `windows/TyshaCore.Tests` разом із назвою набору: `LaunchCommandTests.noArgumentsStartTheNormalRun` на Mac є двійником `LaunchCommandTests.NoArgumentsStartTheNormalRun` на Windows. Що є лише на одній системі, записано в `windows/tests-on-one-system.md` з причиною. Там же записано двійників, у назві яких стоїть сама система, наприклад `MacOS`. Без `--check` скрипт лише показує розбіжності й завершується кодом 0. З `--check` він завершується кодом 1, якщо щось не пояснено: стане в пригоді, коли DM-CORE-007 перенесе тести. Скрипт на Python 3.9, бо такий є на цьому Mac.
11. **GitHub Actions** запускається лише на пуш у `dev-windows`, і лише коли змінилося щось у `windows/` або сам workflow. Новий пуш скасовує попередній запуск, а один запуск триває не довше 15 хвилин. Задача виходила з того, що репозиторій приватний і хвилини обмежені. Після пушу з'ясувалося, що він публічний, тож хвилини безкоштовні, див. Result. Обмеження лишилися: зміні Mac-версії Windows не потрібен. Кроки: .NET SDK, тести в Release, потім справжній `Tysha.exe`: `--version`, запуск без аргументів і невідомий аргумент.

## Out of scope

- Мікрофон, Discord, значок і меню, автозапуск, журнал.
- Логіка з `Sources/TyshaCore` і двійники тестів Mac: DM-CORE-007.
- Тести на самій .NET Framework 4.8: їм потрібна інша версія пакета, якої в кеші немає. На GitHub натомість запускають справжній `Tysha.exe`.
- Один файл без `Tysha.exe.config`, підпис, інсталятор: DM-APP-006.
- Картки й ноти у вольті.

## Done when

- [x] Програма для Windows і тести збираються з чистої копії на цьому Mac
- [x] Тести проходять, навмисно зламаний тест падає
- [x] Скрипт порівняння показує, чого бракує, і списки «лише на одній системі»
- [x] Mac-версія збирається, усі 162 тести проходять
- [x] Workflow для `windows-latest` є; результат на GitHub або чесне «не запускали»
- [x] `CLAUDE.md`, `docs/development.md`, README оновлено

## Result

Перевірено 2026-12-21 на Mac власника: macOS 15.5, arm64, .NET SDK 10.0.403, Apple Swift 6.1.2. Сирі дані — у [журналі](../proofs/DM-TECH-003.log).

**Висновок:** на цьому Mac Windows-версію збирає й тестує одна команда, `dotnet test` у теці `windows/`. Інтернет для цього не потрібен, нових пакетів теж. На справжньому Windows (`windows-latest`) збірка й тести теж пройшли, і там запустився `Tysha.exe`. Mac-версія збирається й тестується, як і раніше.

### From a clean copy

Файли цього коміту скопійовано у дві порожні теки, без `.build/`, `bin/` і `obj/`. Команди запускали з порожнім оточенням (`env -i`), лише з `HOME` і `PATH`.

| Команда | Результат |
|---|---|
| `dotnet restore --source ~/.nuget/packages` | лише з кешу, без мережі: три проєкти, близько 50 мс кожен |
| `dotnet test` | `Tysha.exe` зібрано, `Passed! - Failed: 0, Passed: 12`, код 0, усе за 3 с |
| `dotnet build -c Release` | `0 Warning(s)`, `0 Error(s)` |
| `swift build` | `Build complete! (36.14s)` |
| `swift test` | `Test run with 162 tests passed` |
| `swift run Tysha --version` | `Tysha 1.0.0` |

У кеші NuGet і до, і після ті самі 37 версій пакетів, тож нічого не завантажено. Тестів на Windows п'ять, xUnit налічує 12, бо рахує окремо кожен із восьми наборів аргументів.

### What is in the program

`Tysha.exe` важить 7 КБ. Він посилається лише на `mscorlib`, функцій Windows не оголошує (`P/Invoke 0`) і на 64-бітному Windows працює 64-бітним процесом. Поруч лежать `Tysha.exe.config` (169 байтів: просить .NET Framework 4.8) і `Tysha.pdb`. `TyshaCore.dll` поруч немає, бо логіка вкомпільована в програму. Жоден пакет у програму не потрапив. Запустити `Tysha.exe` цей Mac не може.

### The tests catch something

У копії `--version` почав означати звичайний запуск. `dotnet test` завершився з кодом 1:

```
Failed TyshaCore.Tests.LaunchCommandTests.VersionFlagPrintsTheVersion [< 1 ms]
  Assert.Equal() Failure: Values differ
  Expected: PrintVersion
  Actual:   Run
Failed!  - Failed:     1, Passed:    11, Skipped:     0, Total:    12
```

У копії до логіки додано `[DllImport("user32.dll")]`. Знову код 1:

```
Failed TyshaCore.Tests.LogicBoundaryTests.TheLogicDeclaresNoWindowsFunction [2 ms]
  Assert.Empty() Failure: Collection was not empty
  Collection: ["TyshaCore.Sneaky.GetForegroundWindow"]
```

Коли все повернули, знову пройшли 12 із 12.

### Comparing the tests

`scripts/compare-tests.py`, скорочено. Повний перелік того, чого бракує, — у журналі:

```
Mac:     162 tests in Tests/TyshaCoreTests
Windows: 5 tests in windows/TyshaCore.Tests

Twins: 3
Missing on Windows: 150
Missing on the Mac: 0

Only on the Mac, as windows/tests-on-one-system.md explains: 9
  PermissionTrackerTests.* (7)  — Windows needs no permission to press a button in another app (ADR-006)
  LaunchCommandTests.aNewProcessCanBeAskedAboutThePermission  — Windows needs no such permission, so there is nothing to ask about
  PlacesTests.launchdStartsItAtLoginAndAfterACrashOnly  — launchd is only on macOS; Windows starts Tysha in its own way (DM-RES-003), with tests of their own

Only on Windows, as windows/tests-on-one-system.md explains: 2
  LogicBoundaryTests.* (2)  — on the Mac the rule that the logic does not touch the system lives only in `CLAUDE.md`

Problems in the names or the table: 0
```

162 = 3 + 150 + 9. Скрипт завершився з кодом 0, а з `--check` — з кодом 1, бо тестів бракує. Троє з тих, що бракує, мають двійника з іншою назвою, бо в назві стоїть `MacOS`. Скрипт підказує, як має називатися двійник. Ще одна перевірка: копія таблиці з чотирма поганими рядками й перейменованим тестом C#. Скрипт знайшов п'ять проблем у таблиці й один тест у «Missing on the Mac».

### GitHub Actions

Власник дозволив пуш, і `dev-windows` з'явилася на GitHub: чотири коміти, від DM-TECH-002 до цього. Пуш сам запустив [збірку №1](https://github.com/gxddvn/tysha-app/actions/runs/50708000544) на `windows-latest`. Вона пройшла за 56 с, кожен крок зелений:

| Крок | Тривалість | Що доводить |
|---|---|---|
| `actions/checkout@v7` | 10 с | |
| .NET SDK chosen by windows/global.json | 8 с | на образі є SDK 10, і `global.json` його знаходить |
| Build everything and run the tests | 31 с | на Windows збирається все, зокрема `Tysha.exe` для .NET Framework 4.8 із пакетами з nuget.org, і всі тести проходять: `dotnet test` завершився б помилкою на першому ж невдалому |
| The program starts on .NET Framework 4.8 | 1 с | справжній `Tysha.exe` запускається: `--version` відповідає `Tysha x.y.z` з кодом 0, запуск без аргументів дає 0, невідомий аргумент — 64. Будь-що інше обірвало б крок |

Рядки журналу GitHub показує лише тим, хто ввійшов. Вбудований браузер не ввійшов, а API без входу відповідає 403. Тому власник сам відкрив [збірку №2](https://github.com/gxddvn/tysha-app/actions/runs/50708516430) і надіслав знімок кроку з програмою. Цю збірку запустив другий коміт, бо він змінив коментар у workflow. Вона пройшла за 37 с: checkout 6 с, SDK 3 с, збірка й тести 22 с, програма 1 с. Вивід справжнього `Tysha.exe` на Windows:

```
Name             Length
Tysha.exe          7168
Tysha.exe.config    174
Tysha.pdb          2528

--version: Tysha 0.1.0, exit 0
no arguments: Tysha 0.1.0: nothing to do yet, the microphone listener comes with DM-CORE-005, exit 0
an unknown argument: Tysha: unknown arguments: --no-such-argument, exit 64
```

`Tysha.exe` важить стільки ж, скільки зібраний на Mac. `Tysha.exe.config` на 5 байтів більший: у ньому п'ять переносів рядка, а Windows пише кожен двома символами. Інших файлів поруч немає.

**Репозиторій публічний, а не приватний**, як вважали ADR-006, DM-RES-003 і ця задача. Для публічного репозиторію GitHub не рахує хвилин стандартних машин: `timing` цієї збірки дає `"WINDOWS": {"total_ms": 0}`, хоча вона тривала 60 000 мс. Обмеження запуску лишилося, змінено лише пояснення: зміні Mac-версії Windows не потрібен. У `CLAUDE.md`, `docs/development.md` і в коментарі workflow причину виправлено. Вольт не правили.

### Not tested

- Список тестів на Windows не читали: журнал кроку з тестами є лише після входу, а знімок власника показує тільки крок із програмою. Що всі пройшли, видно з того, що крок зелений.
- Тести на самій .NET Framework 4.8 не запускали ніде, див. Out of scope. На ній лише запустився `Tysha.exe`.
- Котру саме SDK 10 узяв образ, не бачили: це теж у журналі.
- Чи `paths` справді не запускає збірку на зміни поза `windows/`, не перевіряли: для цього потрібен ще один пуш.
- Скрипт порівняння читає Swift і C# власним простим розбором, без компілятора. На прикладі з вкладеними наборами, коментарями й рядками, де трапляються лапки й дужки, він не схибив. Але на незвичному синтаксисі може.

### Next

- DM-CORE-005 і DM-CORE-006 можна починати.
- У вольті варто виправити «репозиторій приватний» в ADR-006 і, можливо, в нотах DM-RES-003 та DM-CORE-006: на GitHub хвилини безкоштовні.
