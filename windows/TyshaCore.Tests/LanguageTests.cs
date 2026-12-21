using TyshaCore;
using Xunit;

namespace TyshaCore.Tests
{
    /// <summary>Which language the menu speaks. A twin of LanguageTests in Tests/TyshaCoreTests/TextsTests.swift.</summary>
    public class LanguageTests
    {
        [Fact]
        public void TheChoiceOfTheOwnerComesFirst()
        {
            Assert.Equal(Language.English, Languages.Choose("en", new[] { "uk-UA" }));
            Assert.Equal(Language.Ukrainian, Languages.Choose("uk", new[] { "en-US" }));
        }

        /// <summary>The languages in Settings → Time &amp; language, then the language of Windows itself.</summary>
        [Theory]
        [InlineData(Language.Ukrainian, "uk-UA")]
        [InlineData(Language.Ukrainian, "en-US", "uk-ME", "ru-ME")]
        [InlineData(Language.Ukrainian, "uk")]
        [InlineData(Language.English, "en-US", "de-DE")]
        [InlineData(Language.English, "ukx-XX")]
        [InlineData(Language.English)]
        public void TheFirstRunLooksAtTheLanguagesOfWindows(Language language, params string[] preferred)
        {
            Assert.Equal(language, Languages.Choose(null, preferred));
            Assert.Equal(language, Languages.Choose("something else", preferred));
        }
    }
}
