using System;
using System.Collections.Generic;
using System.Linq;
using TyshaCore;
using Xunit;

namespace TyshaCore.Tests
{
    /// <summary>A made-up window. Remembers what was looked at.</summary>
    internal sealed class FakeElement : IWindowElement<FakeElement>
    {
        public sealed class NoAnswer : Exception
        {
        }

        private readonly IReadOnlyList<FakeElement> content;
        private readonly bool answers;

        public FakeElement(params string[] classNames) : this(classNames, false, true, new FakeElement[0])
        {
        }

        public FakeElement(string[] classNames, bool isSwitch = false, bool answers = true, params FakeElement[] content)
        {
            ClassNames = classNames;
            IsSwitch = isSwitch;
            this.answers = answers;
            this.content = content;
        }

        public static FakeElement Switch(string className) => new FakeElement(new[] { className }, isSwitch: true);

        public static FakeElement With(string className, params FakeElement[] content) =>
            new FakeElement(className.Length == 0 ? new string[0] : new[] { className }, false, true, content);

        public IReadOnlyList<string> ClassNames { get; }
        public bool IsSwitch { get; }
        public bool LookedInside { get; private set; }

        public IReadOnlyList<FakeElement> Children
        {
            get
            {
                LookedInside = true;
                if (!answers) throw new NoAnswer();
                return content;
            }
        }
    }

    /// <summary>Twins of Tests/TyshaCoreTests/DiscordPanelTests.swift.</summary>
    public class DiscordPanelTests
    {
        private readonly DiscordSettings settings = new DiscordSettings();
        private readonly FakeElement microphone = FakeElement.Switch("button_Y-8oZW");
        private readonly FakeElement headphones = FakeElement.Switch("button_Y-8oZW");
        private readonly FakeElement chat = FakeElement.With("chat_f75fb0", new FakeElement("panels_fake"));

        /// <summary>The structure recorded in docs/proofs/DM-RES-002.log.</summary>
        private FakeElement Panel(bool inVoice)
        {
            var voice = new FakeElement("rtcConnectionStatusConnected_4LJE6I", "rtcConnectionStatusLabel_4LJE6I");
            return FakeElement.With("panels_pog62O",
                FakeElement.With("wrapper_9U6LUN", inVoice ? FakeElement.With("", voice) : FakeElement.With("")),
                FakeElement.With("container_g6VwXp",
                    new FakeElement("accountPopoutButtonWrapper_g6VwXp"),
                    microphone, new FakeElement("buttonChevron_gKpIZP"),
                    headphones, new FakeElement("buttonChevron_gKpIZP")));
        }

        private static FakeElement Window(params FakeElement[] parts) =>
            FakeElement.With("RootView", FakeElement.With("appMount_gEkNtR", parts));

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void FindsTheSwitchesInTheirOrderAndTheVoiceConnection(bool inVoice)
        {
            var guilds = new FakeElement("guilds_pog62O");
            var found = settings.FindPanel(Window(guilds, Panel(inVoice), chat));
            Assert.NotNull(found);
            Assert.Equal(new[] { microphone, headphones }, found!.Switches);
            Assert.Same(headphones, found.Headphones);
            Assert.Equal(inVoice, found.IsInVoice);
        }

        [Fact]
        public void SwitchesOutsideThePanelDoNotCount()
        {
            var other = FakeElement.With("settings_abc", new FakeElement(new string[0], isSwitch: true));
            var found = settings.FindPanel(Window(other, Panel(inVoice: true)));
            Assert.NotNull(found);
            Assert.Equal(2, found!.Switches.Count);
        }

        [Fact]
        public void NeverLooksInsideTheChat()
        {
            Assert.Null(settings.FindPanel(Window(chat)));
            Assert.False(chat.LookedInside);
            settings.FindPanel(Window(chat, Panel(inVoice: true)));
            Assert.False(chat.LookedInside);
        }

        [Fact]
        public void AWindowWithoutThePanelGivesNothing()
        {
            Assert.Null(settings.FindPanel(Window(new FakeElement("guilds_pog62O"))));
        }

        [Fact]
        public void StopsWhenTheWindowHasTooManyElements()
        {
            var few = new DiscordSettings { MaximumElements = 3 };
            var far = Window(new FakeElement("a"), new FakeElement("b"), Panel(inVoice: true));
            Assert.Null(few.FindPanel(far));
        }

        /// <summary>Otherwise "Discord does not answer" would look like "there are no buttons".</summary>
        [Fact]
        public void ASilentDiscordIsAnErrorAndNotAnEmptyWindow()
        {
            var silent = new FakeElement(new[] { "guilds_pog62O" }, answers: false);
            Assert.Throws<FakeElement.NoAnswer>(() => settings.FindPanel(Window(silent)));
        }

        // Only on Windows, see windows/tests-on-one-system.md.

        /// <summary>UI Automation gives the class attribute of the page as it is, the Mac gives a list.</summary>
        [Theory]
        [InlineData("button_Y-8oZW enabled_x redGlow_2b3", new[] { "button_Y-8oZW", "enabled_x", "redGlow_2b3" })]
        [InlineData("  panels_pog62O\t\n", new[] { "panels_pog62O" })]
        [InlineData("", new string[0])]
        [InlineData(null, new string[0])]
        public void TheClassAttributeGivesTheClassNames(string? attribute, string[] names)
        {
            Assert.Equal(names, WindowClasses.Split(attribute));
        }

        /// <summary>A class that only contains "panels_" in the middle is something else, as on the Mac.</summary>
        [Fact]
        public void OnlyTheBeginningOfAClassCounts()
        {
            Assert.Null(settings.FindPanel(Window(FakeElement.With("sidePanels_abc", microphone, headphones))));
            var second = new FakeElement(WindowClasses.Split("container_x panels_abc").ToArray(), false, true, microphone, headphones);
            Assert.Equal(2, settings.FindPanel(Window(second))?.Switches.Count);
        }
    }
}
