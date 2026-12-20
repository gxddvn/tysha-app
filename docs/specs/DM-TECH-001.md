# DM-TECH-001 · Каркас репозиторію

Фаза Ф1 · must · S · після DM-DOC-002 і [DM-DOC-003](DM-DOC-003.md) · відкриває DM-CORE-001, DM-CORE-002, DM-APP-001

## Goal

Репозиторій, у якому програма збирається однією командою, а логіка покрита тестами.

## Structure

```
Package.swift              пакет без сторонніх залежностей (ADR-003)
Sources/Tysha/             програма: запуск і все, що торкається macOS та Discord
Sources/TyshaCore/         логіка: без Core Audio і без «Універсального доступу»
Tests/TyshaCoreTests/      тести логіки
spikes/                    тестові програми Ф0, у пакет не входять
docs/specs/, docs/proofs/  спеки задач і сирі дані перевірок
```

Куди лягатимуть наступні задачі:

| Задача | Місце |
|---|---|
| DM-CORE-001, слухач мікрофона (Core Audio) | `Sources/Tysha/` |
| DM-CORE-002, керування Discord («Універсальний доступ») | `Sources/Tysha/` |
| DM-CORE-003, що вимкнути й що повернути | `Sources/TyshaCore/` і тести |
| DM-APP-001, `.app` зі сталим підписом | окремий скрипт навколо готового `swift build -c release` |

Програма залежить від логіки, а логіка про програму не знає. Тому її можна перевіряти без Claude і Discord.

## Commands

| Що | Команда |
|---|---|
| Зібрати | `swift build` |
| Тести | `swift test` |
| Запустити | `swift run Tysha --version` |

## Decisions

1. **Тести — Swift Testing** (`import Testing`), команда звичайна: `swift test`. `XCTest` без Xcode немає, тож `import XCTest` тут не збереться.
2. **Що є в логіці зараз.** Лише розбір аргументів запуску: звичайний запуск, `--version`, невідомий аргумент. Цього досить, щоб програма справді користувалася модулем, а тест щось перевіряв. Логіки диктовки немає.
3. **Найстаріша macOS — 15.** Усі заміри Ф0 зроблено на 15.5, на старіших нічого не перевіряли.
4. **`spikes/` лишаємо на час DM-CORE-001 і DM-CORE-002.** Там лежить єдиний перевірений код для мікрофона й кнопки Discord, і обидві задачі з нього братимуть. Збірці він не заважає: SwiftPM бачить тільки `Sources/` і `Tests/`. Далі кожна задача прибирає свою теку тим самим комітом, яким переносить код: DM-CORE-001 — `mic-listener`, DM-CORE-002 — `discord-deafen`. В історії git вони залишаться.
5. **`build/` не чіпаємо.** Там `Tysha Spike.app`, на яку видано дозвіл «Універсальний доступ». SwiftPM збирає в `.build/`, тож теки не перетинаються.

## Out of scope

- Слухач мікрофона, керування Discord, логіка диктовки.
- `.app`, підпис, автозапуск.
- CI: для особистої програми поки зайвий.

## Done when

- [x] Збірка й тести проходять локально, зокрема з чистого стану
- [x] Навмисно зламаний тест падає
- [x] `CLAUDE.md` і README є
- [x] Рішення щодо `spikes/` записано

## Result

Перевірено 2026-12-19 на Mac власника: macOS 15.5, arm64, Apple Swift 6.1.2, лише Command Line Tools, Swift Testing 124.4.

**Висновок:** `swift build` і `swift test` працюють без Xcode, інший спосіб тестів не потрібен.

### З чистого стану

Файли цього коміту вивантажено в порожню тимчасову теку й запущено з порожнім оточенням (`env -i`), щоб ніщо з робочої теки не допомагало.

| Команда | Результат |
|---|---|
| `swift build` | `Build complete! (23.62s)` |
| `swift test` | `Test run with 3 tests passed`, код 0 |
| `swift package clean`, потім `swift build` | `Build complete! (23.58s)` |
| `swift test --filter LaunchCommandTests` | `Test run with 3 tests passed` |
| `swift build -c release` | `Build complete! (22.98s)`, `Tysha --version` пише `Tysha 0.1.0` |
| `swift package show-dependencies` | `No external dependencies found` |

Невідомий аргумент дає помилку й код 64, звичайний запуск пише, що робити ще нічого, і завершується.

### Тести справді щось ловлять

У тимчасовій копії логіку зламано: `--version` почав означати звичайний запуск. `swift test` завершився з кодом 1:

```
✘ Test versionFlagPrintsTheVersion() recorded an issue at LaunchCommandTests.swift:10:9: Expectation failed: (LaunchCommand(arguments: ["--version"]) → .run) == .printVersion
✘ Test run with 3 tests failed after 0.001 seconds with 1 issue.
```

Після повернення рядка всі тести знову пройшли. Тест з `import XCTest` не збирається: `no such module 'XCTest'`.

### Логіка окремо від системи

У `Sources/TyshaCore/` немає жодного `import`. Автоматичної заборони на Core Audio там немає, лише правило в `CLAUDE.md`.

### Not tested

- Інший Mac, інша версія macOS чи Swift.
- Запуск через `launchd` і в `.app` зі сталим підписом (DM-APP-001, DM-APP-002).
- Чи зручно в цьому каркасі Core Audio й «Універсальному доступу»: пакет збирається в режимі Swift 6 зі строгою перевіркою потоків, а `spikes/` збирали звичайним `swiftc`. Код звідти, можливо, доведеться підправити в DM-CORE-001 і DM-CORE-002.

### Next

- DM-CORE-001, DM-CORE-002 і DM-APP-001 можна починати.
