using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TyshaCore;
using Xunit;

namespace TyshaCore.Tests
{
    /// <summary>The words of the menu. A twin of TextsTests in Tests/TyshaCoreTests/TextsTests.swift; the windows of an
    /// opened copy come with the installation, in DM-APP-006.</summary>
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
            var mac = Pairs(MacMenuTexts(), "say(");
            var windows = Pairs(File.ReadAllText(Path.Combine(Repository.Windows, "TyshaCore", "Texts.cs")), "Say(");
            Assert.True(mac.Count > 40, $"only {mac.Count} pairs found in Texts.swift");
            var expected = mac
                .Select(pair => Replaced.TryGetValue(pair, out var instead) ? instead : pair)
                .Concat(WindowsOnly)
                .Distinct()
                .OrderBy(pair => pair.Item2, StringComparer.Ordinal)
                .ToArray();
            var actual = windows.Distinct().OrderBy(pair => pair.Item2, StringComparer.Ordinal).ToArray();
            // Compared as lists of words, so that a failure shows the pair that differs.
            Assert.Equal(expected.Select(Show), actual.Select(Show));
            foreach (var pair in Replaced.Keys) Assert.True(mac.Contains(pair), $"the Mac no longer says {Show(pair)}");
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
        };

        /// <summary>What only Windows says: how to reach a Discord run as administrator.</summary>
        private static readonly (string, string)[] WindowsOnly =
        {
            ("Windows не пускає звичайні програми до тих, що запущені від адміністратора. Закрий Discord повністю: клацни "
                + "правою кнопкою на його значку біля годинника й вибери вихід. Потім відкрий його як завжди. Якщо він знову "
                + "запускається від адміністратора, зніми позначку «від імені адміністратора» в ярлику Discord: Властивості → "
                + "Сумісність.",
                "Windows keeps ordinary programs away from those run as administrator. Close Discord completely: right-click its "
                + "icon near the clock and choose Quit. Then open it as usual. If it runs as administrator again, untick “as an "
                + "administrator” in the shortcut of Discord: Properties → Compatibility."),
        };

        private static string Show((string, string) pair) => $"«{pair.Item1}» / «{pair.Item2}»";

        /// <summary>Texts.swift up to the windows of an opened copy, which come to Windows in DM-APP-006.</summary>
        private static string MacMenuTexts()
        {
            var text = File.ReadAllText(Path.Combine(Repository.Root, "Sources", "TyshaCore", "Texts.swift"));
            var end = text.IndexOf("// MARK: - The windows of an opened copy", StringComparison.Ordinal);
            Assert.True(end > 0, "Texts.swift has no MARK for the windows of an opened copy");
            return text.Substring(0, end);
        }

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
                if (position >= source.Length || source[position] != '"') continue;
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
                text.Append(Literal(source, ref position));
                var next = SkipSpace(source, position);
                if (next >= source.Length || source[next] != '+') return text.ToString();
                position = SkipSpace(source, next + 1);
            }
        }

        private static string Literal(string source, ref int position)
        {
            Assert.True(source[position] == '"', $"a text expected at {position}");
            var text = new StringBuilder();
            for (position++; source[position] != '"'; position++)
            {
                if (source[position] != '\\')
                {
                    text.Append(source[position]);
                    continue;
                }
                position++;
                text.Append(source[position] switch
                {
                    '"' => '"',
                    '\\' => '\\',
                    'n' => '\n',
                    // Interpolation would need the values: the menu has none.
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
