using System;
using System.Collections.Generic;
using System.Linq;
using TyshaCore;
using Xunit;

namespace TyshaCore.Tests
{
    /// <summary>The pages of the window that installs, updates and removes Tysha. Windows only: the Mac shows alerts of
    /// macOS (DM-APP-006).</summary>
    public class SetupPageTests
    {
        public static IEnumerable<object[]> Languages() => TyshaCore.Languages.All.Select(language => new object[] { language });

        private static IReadOnlyDictionary<string, SetupPage> Pages(Language language)
        {
            var texts = new Texts(language);
            return new Dictionary<string, SetupPage>
            {
                ["install"] = SetupPage.Install(texts),
                ["installing"] = SetupPage.Installing(texts),
                ["installed"] = SetupPage.Installed(texts),
                ["update"] = SetupPage.Update(texts, "1.0.0", "1.0.1"),
                ["updating"] = SetupPage.Updating(texts),
                ["updated"] = SetupPage.Updated(texts, "1.0.1"),
                ["running"] = SetupPage.Running(texts, "1.0.1"),
                ["remove"] = SetupPage.Remove(texts),
                ["removing"] = SetupPage.Removing(texts),
                ["removed"] = SetupPage.Removed(texts, leavesHeadphonesOff: false),
                ["removed, headphones off"] = SetupPage.Removed(texts, leavesHeadphonesOff: true),
                ["problem"] = SetupPage.Problem(texts, new InstallationProblem(InstallationProblemKind.DoesNotStop)),
            };
        }

        [Theory]
        [MemberData(nameof(Languages))]
        public void EveryPageSaysSomething(Language language)
        {
            foreach (var page in Pages(language))
            {
                Assert.True(page.Value.Title.Length > 0 && page.Value.Main.Length > 0 && page.Value.Window.Length > 0, page.Key);
                // Either points or a text: both would not fit.
                Assert.True((page.Value.Points.Count > 0) != (page.Value.Text != null), page.Key);
                Assert.True(page.Value.Points.Count <= 3, page.Key);
            }
        }

        /// <summary>Enter presses the coloured button, but not before a removal: one pressed by chance must erase
        /// nothing.</summary>
        [Fact]
        public void OnlyTheRemovalIsDestructive()
        {
            var pages = Pages(Language.English);
            Assert.Equal(new[] { "remove" }, pages.Where(page => page.Value.IsDestructive).Select(page => page.Key));
            Assert.NotNull(pages["remove"].Other);
        }

        [Fact]
        public void NothingCanBePressedWhileItWorks()
        {
            var busy = Pages(Language.English).Where(page => page.Value.IsBusy).ToList();
            Assert.Equal(new[] { "installing", "updating", "removing" }, busy.Select(page => page.Key));
            foreach (var page in busy) Assert.True(page.Value.Other == null, page.Key);
        }

        [Fact]
        public void TheUpdateNamesBothVersions()
        {
            foreach (var language in TyshaCore.Languages.All)
            {
                var first = Pages(language)["update"].Points[0];
                Assert.Contains("1.0.0", first);
                Assert.Contains("1.0.1", first);
            }
        }

        [Fact]
        public void TheCatShowsHowItWent()
        {
            var pages = Pages(Language.English);
            Assert.Equal(SetupPage.HappyCat, pages["installed"].Cat);
            Assert.Equal(SetupPage.HappyCat, pages["updated"].Cat);
            Assert.Equal(MoodPictures.Cat(Mood.Paused), pages["removed"].Cat);
            // The person still has to turn the headphones on by hand.
            Assert.Equal(MoodPictures.Cat(Mood.NoAccess), pages["removed, headphones off"].Cat);
            Assert.Equal(MoodPictures.Cat(Mood.Error), pages["problem"].Cat);
        }
    }
}
