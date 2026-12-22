using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TyshaCore;
using Xunit;

namespace TyshaCore.Tests
{
    /// <summary>The words of the menu and of the windows of an opened copy. A twin of TextsTests in
    /// Tests/TyshaCoreTests/TextsTests.swift.</summary>
    public class TextsTests
    {
        public static readonly IReadOnlyList<StatusMessage> Messages = new[]
            {
                StatusMessage.Waiting, StatusMessage.LeavesDictationAlone, StatusMessage.KeepsSoundOff, StatusMessage.BringsSoundBack,
                StatusMessage.Sleeps, StatusMessage.SleepsWithoutAccess, StatusMessage.NeedsAccess, StatusMessage.NeedsAccessToBringSoundBack,
            }
            .Concat(Enum.GetValues(typeof(Trouble)).Cast<Trouble>()
                .SelectMany(trouble => new[] { StatusMessage.Failed(trouble), StatusMessage.CannotBringSoundBack(trouble) }))
            .ToList();

        public static IEnumerable<object[]> Languages() => TyshaCore.Languages.All.Select(language => new object[] { language });

        private static IEnumerable<string> All(Language language)
        {
            var texts = new Texts(language);
            return Enum.GetValues(typeof(Mood)).Cast<Mood>().Select(texts.Title)
                .Concat(Messages.Select(texts.Text))
                .Concat(Messages.Select(texts.Details).OfType<string>())
                .Concat(new[]
                {
                    texts.Pause, texts.PauseHint, texts.Resume, texts.ResumeHint, texts.Quit, texts.QuitHint,
                    texts.ThemeHint(Theme.Light, isSystem: true), texts.ThemeHint(Theme.Dark, isSystem: false),
                    texts.ChooseLanguage, texts.HowToFix, texts.ShowDetails, texts.HideDetails,
                })
                .Concat(Windows(texts));
        }

        /// <summary>The windows of an opened copy (DM-APP-006).</summary>
        private static IEnumerable<string> Windows(Texts texts)
        {
            var problems = new[]
            {
                new InstallationProblem(InstallationProblemKind.DoesNotStop), new InstallationProblem(InstallationProblemKind.DoesNotStart),
                new InstallationProblem(InstallationProblemKind.Other, "1"),
            };
            return problems.Select(texts.Text).Concat(new[]
            {
                texts.SetupWindow, texts.InstallTitle, texts.InstallText, texts.Install, texts.UpdateTitle, texts.UpdateText("1", "2"), texts.Update,
                texts.Cancel, texts.InstalledTitle, texts.InstalledText, texts.UpdatedTitle, texts.UpdatedText("2"), texts.Fine,
                texts.RunningTitle("1"), texts.RunningText, texts.Remove, texts.RemoveTitle, texts.RemoveText, texts.RemoveNow,
                texts.RemovedTitle, texts.RemovedText(leavesHeadphonesOff: true), texts.RemovedText(leavesHeadphonesOff: false),
                texts.ProblemTitle,
            });
        }

        private static bool IsCyrillic(string text) => text.Any(letter => letter >= '\u0400' && letter <= '\u04FF');

        [Fact]
        public void EveryTextIsInItsLanguage()
        {
            foreach (var text in All(Language.Ukrainian)) Assert.True(IsCyrillic(text), text);
            foreach (var text in All(Language.English)) Assert.True(!IsCyrillic(text) && text.Length > 0, text);
        }

        /// <summary>On the Mac a missing permission has the button Open Settings instead, also while Tysha sleeps. Windows
        /// has no setting to open, so its yellow button shows how to reach Discord (DM-APP-005).</summary>
        [Theory]
        [MemberData(nameof(Languages))]
        public void OnlyAnErrorOrAMissingAccessHasDetails(Language language)
        {
            foreach (var message in Messages)
            {
                var details = new Texts(language).Details(message);
                var isAboutAccess = message.Kind == MessageKind.SleepsWithoutAccess || message.Kind == MessageKind.NeedsAccess
                    || message.Kind == MessageKind.NeedsAccessToBringSoundBack;
                if (message.Mood == Mood.Error || isAboutAccess) Assert.True(details != null, message.ToString());
                else Assert.True(details == null, message.ToString());
            }
        }

        /// <summary>Five lines next to the cat. A longer one would run into the buttons.</summary>
        [Theory]
        [MemberData(nameof(Languages))]
        public void TheCatHasRoomForItsWords(Language language)
        {
            foreach (var message in Messages) Assert.True(new Texts(language).Text(message).Length <= 75, message.ToString());
        }

        /// <summary>
        /// Texts.cs says what Texts.swift says. Only what is about Windows itself may differ, and each such pair is written
        /// here with its reason: change the Mac, and this fails until Windows says the same.
        /// </summary>
        [Fact]
        public void TheWordsAreTheSameAsOnTheMac()
        {
            var mac = Pairs(File.ReadAllText(Path.Combine(Repository.Root, "Sources", "TyshaCore", "Texts.swift")), "say(");
            var windows = Pairs(File.ReadAllText(Path.Combine(Repository.Windows, "TyshaCore", "Texts.cs")), "Say(");
            Assert.True(mac.Count > 40, $"only {mac.Count} pairs found in Texts.swift");
            var expected = mac
                .Where(pair => !MacOnly.Contains(pair))
                .Select(pair => Replaced.TryGetValue(pair, out var instead) ? instead : pair)
                .Concat(WindowsOnly)
                .Distinct()
                .OrderBy(pair => pair.Item2, StringComparer.Ordinal)
                .ToArray();
            var actual = windows.Distinct().OrderBy(pair => pair.Item2, StringComparer.Ordinal).ToArray();
            // Compared as lists of words, so that a failure shows the pair that differs.
            Assert.Equal(expected.Select(Show), actual.Select(Show));
            foreach (var pair in Replaced.Keys.Concat(MacOnly)) Assert.True(mac.Contains(pair), $"the Mac no longer says {Show(pair)}");
        }

        /// <summary>What the Mac says, and what Windows says in its place.</summary>
        private static readonly Dictionary<(string, string), (string, string)> Replaced = new Dictionary<(string, string), (string, string)>
        {
            // Windows has no permission to give: a Discord run as administrator keeps Tysha away from it (DM-CORE-006).
            [("Немає дозволу", "No permission")] = ("Немає доступу", "No access"),
            [("Сплю. Щоб працювати далі, мені потрібен дозвіл", "Asleep. To work again I’ll need the permission")] =
                ("Сплю. Щоб працювати далі, мені потрібен доступ до Discord", "Asleep. To work again I’ll need to reach Discord"),
            [("macOS не пускає мене до Discord. Увімкни мене в налаштуваннях", "macOS won’t let me near Discord. Turn me on in Settings")] =
                ("Discord запущено від адміністратора, я до нього не дістаюся", "Discord runs as administrator, and I can’t reach it"),
            [("Не можу повернути звук без дозволу. Увімкни мене в налаштуваннях",
                "I can’t bring the sound back without permission. Turn me on in Settings")] =
                ("Не можу повернути звук: Discord запущено від адміністратора", "I can’t bring the sound back: Discord runs as administrator"),
            // Nothing to open in the settings of Windows: the button shows how to fix it, the owner's choice in DM-APP-005.
            [("Відкрити налаштування", "Open Settings")] = ("Як виправити", "How to fix"),
            // The name of the system and of the computer.
            [(", як у macOS", ", like macOS")] = (", як у Windows", ", like Windows"),
            [("macOS не каже, хто користується мікрофоном, тому я не помічу початку диктовки. Вийди й відкрий мене знову. "
                + "Якщо не допоможе, перезавантаж Mac.",
                "macOS doesn’t tell me who is using the microphone, so I won’t notice a dictation. Quit and open me again. "
                + "If that doesn’t help, restart the Mac.")] =
                ("Windows не каже, хто користується мікрофоном, тому я не помічу початку диктовки. Вийди й відкрий мене знову. "
                + "Якщо не допоможе, перезавантаж комп’ютер.",
                "Windows doesn’t tell me who is using the microphone, so I won’t notice a dictation. Quit and open me again. "
                + "If that doesn’t help, restart the computer."),

            // The windows of an opened copy (DM-APP-006). Windows asks for no permission, Tysha lives on the taskbar and starts
            // with Windows, a new icon hides under the arrow ^ (the owner's choice in DM-APP-005), and Tysha is removed in
            // Settings → Apps.
            [("Поки ти диктуєш Claude, я вимикаю навушники в Discord, а потім повертаю їх. Друзі не чують диктовки, а ти "
                + "не чуєш друзів.\n\nЯ житиму у верхньому рядку біля годинника й запускатимуся разом із Mac. Далі macOS "
                + "запитає про дозвіл «Доступність» (Accessibility): без нього я не натисну кнопку в Discord.",
                "While you dictate to Claude, I turn off your headphones in Discord and put them back afterwards. Friends "
                + "don’t hear the dictation, and you don’t hear them.\n\nI’ll live in the menu bar near the clock and start "
                + "with your Mac. Next macOS will ask about the Accessibility permission: without it I can’t press the "
                + "button in Discord.")] =
                ("Поки ти диктуєш Claude, я вимикаю навушники в Discord, а потім повертаю їх. Друзі не чують диктовки, а ти "
                + "не чуєш друзів.\n\nЯ житиму на панелі задач біля годинника й запускатимуся разом із Windows. Жодних "
                + "дозволів мені не треба.",
                "While you dictate to Claude, I turn off your headphones in Discord and put them back afterwards. Friends "
                + "don’t hear the dictation, and you don’t hear them.\n\nI’ll live on the taskbar near the clock and start "
                + "with Windows. I don’t need any permission."),
            [("Зараз стоїть версія {}, а це {}. Дозвіл і налаштування залишаться.",
                "You have version {}, and this is {}. The permission and the settings will stay.")] =
                ("Зараз стоїть версія {}, а це {}. Налаштування залишаться.", "You have version {}, and this is {}. The settings will stay."),
            [("Я у верхньому рядку біля годинника, шукай навушники. Зайди в голосовий канал Discord і почни диктувати "
                + "Claude: звук вимкнеться сам.\n\nЗавантажений файл уже не потрібен. Щоб прибрати мене, відкрий Tysha ще "
                + "раз.",
                "I’m in the menu bar near the clock, look for the headphones. Join a voice channel in Discord and start "
                + "dictating to Claude: the sound will go off by itself.\n\nYou don’t need the downloaded file any more. To "
                + "remove me, open Tysha again.")] =
                ("Я на панелі задач біля годинника, шукай навушники. Якщо мене там нема, натисни стрілку ^ поруч: Windows "
                + "ховає туди нові значки, і звідти мене можна перетягнути до годинника. Зайди в голосовий канал Discord і "
                + "почни диктувати Claude: звук вимкнеться сам.\n\nЗавантажений файл уже не потрібен. Щоб прибрати мене, "
                + "відкрий Параметри → Програми.",
                "I’m on the taskbar near the clock, look for the headphones. If I’m not there, click the ^ arrow next to "
                + "it: Windows hides new icons there, and you can drag me from there to the clock. Join a voice channel in "
                + "Discord and start dictating to Claude: the sound will go off by itself.\n\nYou don’t need the downloaded "
                + "file any more. To remove me, open Settings → Apps."),
            [("Я у верхньому рядку біля годинника. Натисни там на мій значок, щоб відкрити меню.",
                "I’m in the menu bar near the clock. Click my icon there to open the menu.")] =
                ("Я на панелі задач біля годинника. Натисни там на мій значок, щоб відкрити меню. Якщо його не видно, він "
                + "під стрілкою ^.",
                "I’m on the taskbar near the clock. Click my icon there to open the menu. If you can’t see it, it’s under "
                + "the ^ arrow."),
            [("Прибрати Tysha з цього Mac?", "Remove Tysha from this Mac?")] =
                ("Прибрати Tysha з цього комп’ютера?", "Remove Tysha from this computer?"),
            [("Якщо навушники в Discord зараз вимкнула я, то спершу поверну їх. Потім зникнуть програма, запуск разом із "
                + "Mac, дозвіл, налаштування й журнал.",
                "If the headphones in Discord are off because of me, I’ll put them back first. Then the app, the start with "
                + "your Mac, the permission, the settings and the log will be gone.")] =
                ("Якщо навушники в Discord зараз вимкнула я, то спершу поверну їх. Потім зникнуть програма, запуск разом із "
                + "Windows, налаштування й журнал.",
                "If the headphones in Discord are off because of me, I’ll put them back first. Then the app, the start with "
                + "Windows, the settings and the log will be gone."),
            [("Я на місці, але не запускаюся. Глянь у System Settings → General → Login Items & Extensions, чи мені "
                + "дозволено працювати у фоні. Причина може бути й у журналі: ~/Library/Logs/Tysha.log.",
                "I’m in my place, but I don’t start. Check in System Settings → General → Login Items & Extensions that "
                + "I may run in the background. The reason may also be in the log: ~/Library/Logs/Tysha.log.")] =
                ("Я на місці, але не запускаюся. Причина може бути в журналі: %LOCALAPPDATA%\\Tysha\\Tysha.log.",
                "I’m in my place, but I don’t start. The reason may be in the log: %LOCALAPPDATA%\\Tysha\\Tysha.log."),
            [("macOS каже: ", "macOS says: ")] = ("Windows каже: ", "Windows says: "),
        };

        /// <summary>What only the Mac says: Windows asks for no permission, and the program that runs is always the file to
        /// install (DM-APP-006).</summary>
        private static readonly (string, string)[] MacOnly =
        {
            ("Лишився один крок", "One step left"),
            ("Я вже встановлена, але ще не маю дозволу. Відкрий налаштування й увімкни Tysha у списку «Доступність» "
                + "(Accessibility). Щойно дозвіл з’явиться, я скажу.",
                "I’m installed, but I don’t have the permission yet. Open Settings and turn on Tysha in the Accessibility "
                + "list. I’ll tell you as soon as it works."),
            ("Пізніше", "Later"),
            ("Це не програма Tysha.app, тому встановлювати нічого.", "This is not Tysha.app, so there is nothing to install."),
        };

        /// <summary>What only Windows says: how to reach a Discord run as administrator, and the title bar of the installer,
        /// which an alert of the Mac does not have.</summary>
        private static readonly (string, string)[] WindowsOnly =
        {
            ("Встановлення Tysha", "Tysha Setup"),
            ("Windows не пускає звичайні програми до тих, що запущені від адміністратора. Закрий Discord повністю: клацни "
                + "правою кнопкою на його значку біля годинника й вибери вихід. Потім відкрий його як завжди. Якщо він знову "
                + "запускається від адміністратора, зніми позначку «від імені адміністратора» в ярлику Discord: Властивості → "
                + "Сумісність.",
                "Windows keeps ordinary programs away from those run as administrator. Close Discord completely: right-click its "
                + "icon near the clock and choose Quit. Then open it as usual. If it runs as administrator again, untick “as an "
                + "administrator” in the shortcut of Discord: Properties → Compatibility."),
        };

        private static string Show((string, string) pair) => $"«{pair.Item1}» / «{pair.Item2}»";

        /// <summary>Every call of say or Say with two texts. A text may be several literals joined with +.</summary>
        public static List<(string, string)> Pairs(string source, string call)
        {
            var pairs = new List<(string, string)>();
            var at = 0;
            while ((at = source.IndexOf(call, at, StringComparison.Ordinal)) >= 0)
            {
                var start = at;
                at += call.Length;
                // The declaration, or a longer name that ends the same.
                if (start > 0 && (char.IsLetterOrDigit(source[start - 1]) || source[start - 1] == '_')) continue;
                var position = SkipSpace(source, at);
                if (position >= source.Length || (source[position] != '"' && !source.Substring(position).StartsWith("$\"", StringComparison.Ordinal))) continue;
                var first = Text(source, ref position);
                position = SkipSpace(source, position);
                Assert.True(source[position] == ',', $"no comma after «{first}»");
                position = SkipSpace(source, position + 1);
                var second = Text(source, ref position);
                position = SkipSpace(source, position);
                Assert.True(source[position] == ')', $"no closing bracket after «{second}»");
                pairs.Add((first, second));
                at = position;
            }
            return pairs;
        }

        private static string Text(string source, ref int position)
        {
            var text = new StringBuilder();
            while (true)
            {
                if (source[position] == '$') position++;
                text.Append(Literal(source, ref position));
                var next = SkipSpace(source, position);
                if (next >= source.Length || source[next] != '+') return text.ToString();
                position = SkipSpace(source, next + 1);
            }
        }

        /// <summary>A value put into the text, \\(old) in Swift and {old} in C#, counts as {}: the names may differ.</summary>
        private static string Literal(string source, ref int position)
        {
            Assert.True(source[position] == '"', $"a text expected at {position}");
            var isInterpolated = position > 0 && source[position - 1] == '$';
            var text = new StringBuilder();
            for (position++; source[position] != '"'; position++)
            {
                if (isInterpolated && source[position] == '{')
                {
                    position = source.IndexOf('}', position);
                    text.Append("{}");
                    continue;
                }
                if (source[position] != '\\')
                {
                    text.Append(source[position]);
                    continue;
                }
                if (source[position + 1] == '(')
                {
                    position = source.IndexOf(')', position);
                    text.Append("{}");
                    continue;
                }
                position++;
                text.Append(source[position] switch
                {
                    '"' => '"',
                    '\\' => '\\',
                    'n' => '\n',
                    _ => throw new InvalidOperationException($"unknown escape \\{source[position]} at {position}"),
                });
            }
            position++;
            return text.ToString();
        }

        private static int SkipSpace(string source, int position)
        {
            while (position < source.Length && char.IsWhiteSpace(source[position])) position++;
            return position;
        }
    }
}
