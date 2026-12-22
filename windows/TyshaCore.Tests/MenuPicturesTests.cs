using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using TyshaCore;
using Xunit;

namespace TyshaCore.Tests
{
    /// <summary>
    /// The pictures and colours of the menu are those of the Mac. The cats are its own files in Resources, read by the SVG
    /// reader of TyshaCore; the colours are copied, and fail here when the Mac changes them. Windows only: the Mac draws
    /// with SwiftUI and SF Symbols, so it has nothing to compare with.
    /// </summary>
    public class MenuPicturesTests
    {
        private static string Images => Path.Combine(Repository.Windows, "Tysha", "Images");

        private static IEnumerable<Mood> Moods => Enum.GetValues(typeof(Mood)).Cast<Mood>();

        /// <summary>The file of a picture by its name in MoodPictures: the cats come from the Mac.</summary>
        private static string File(string name) => name.StartsWith("cat-", StringComparison.Ordinal)
            ? Path.Combine(Repository.Root, "Resources", name + ".svg")
            : Path.Combine(Images, name + ".svg");

        [Fact]
        public void EveryPictureOfTheMenuExistsAndCanBeRead()
        {
            var names = Moods.SelectMany(mood => new[] { MoodPictures.Cat(mood), MoodPictures.Sign(mood), MoodPictures.Icon(mood) })
                .Concat(Languages.All.Select(language => language.Flag()))
                .Concat(new[] { "theme-light", "theme-dark", "button-pause", "button-play", "button-power", "chevron-down", "chevron-up", "checkmark" })
                // The window of the installation (DM-APP-006).
                .Concat(new[] { SetupPage.HappyCat, "close" })
                .ToList();
            foreach (var name in names)
            {
                Assert.True(System.IO.File.Exists(File(name)), name);
                var picture = SvgPicture.Parse(System.IO.File.ReadAllText(File(name)));
                Assert.True(picture.Shapes.Count > 0 && picture.Width > 0 && picture.Height > 0, name);
            }
            // Every picture of Windows is used, none is forgotten in the folder.
            var drawn = Directory.GetFiles(Images, "*.svg").Select(Path.GetFileNameWithoutExtension).OrderBy(name => name);
            Assert.Equal(drawn, names.Where(name => !name.StartsWith("cat-", StringComparison.Ordinal)).Distinct().OrderBy(name => name));
        }

        [Fact]
        public void TheCatsAreTheFilesOfTheMac()
        {
            var cats = Directory.GetFiles(Path.Combine(Repository.Root, "Resources"), "cat-*.svg").Select(Path.GetFileNameWithoutExtension);
            Assert.Equal(cats.OrderBy(name => name), Moods.Select(MoodPictures.Cat).Append(SetupPage.HappyCat).OrderBy(name => name));
            // One source for both systems: no copy of a cat anywhere under windows/.
            var copies = Directory.GetFiles(Repository.Windows, "cat-*.svg", SearchOption.AllDirectories)
                .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                    && !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"));
            Assert.Empty(copies);
            var project = System.IO.File.ReadAllText(Path.Combine(Repository.Windows, "Tysha", "Tysha.csproj"));
            Assert.Contains("Include=\"../../Resources/cat-*.svg\" LogicalName=\"Tysha.Pictures.%(Filename).svg\"", project);
            Assert.Contains("Include=\"Images/*.svg\" LogicalName=\"Tysha.Pictures.%(Filename).svg\"", project);
        }

        /// <summary>Only the yellow triangle and the red octagon have colours of their own, as on the Mac. The rest takes the
        /// colour of the taskbar's own icons.</summary>
        [Fact]
        public void OnlyTheTroublesHaveColouredIcons()
        {
            foreach (var mood in Moods)
            {
                var picture = SvgPicture.Parse(System.IO.File.ReadAllText(File(MoodPictures.Icon(mood))));
                var coloured = picture.Shapes.Any(shape => shape.Fill.Kind == SvgPaintKind.Color || shape.Stroke.Kind == SvgPaintKind.Color);
                Assert.True(coloured == MoodPictures.IconHasColours(mood), mood.ToString());
            }
        }

        /// <summary>Every colour of MenuLook.swift, with the same values in MenuColors.cs.</summary>
        [Fact]
        public void TheColoursAreThoseOfTheMac()
        {
            var look = System.IO.File.ReadAllText(Path.Combine(Repository.Root, "Sources", "Tysha", "MenuLook.swift"));
            var colours = System.IO.File.ReadAllText(Path.Combine(Repository.Windows, "TyshaCore", "MenuColors.cs"));
            var mac = Regex.Matches(look, @"0x([0-9A-Fa-f]{6})\b").Cast<Match>().Select(match => match.Groups[1].Value.ToUpperInvariant()).Distinct().ToList();
            Assert.True(mac.Count > 20, $"only {mac.Count} colours found in MenuLook.swift");
            foreach (var hex in mac) Assert.True(colours.Contains("0xFF" + hex), $"MenuColors.cs has no 0xFF{hex}");

            // White or black seen through: the same opacity, rounded to what a pixel can have.
            uint Seen(string line, string colour)
            {
                var match = Regex.Match(look, $@"var {line}: Color \{{ isDark \? \.white\.opacity\(([\d.]+)\) : \.black\.opacity\(([\d.]+)\) \}}");
                Assert.True(match.Success, line);
                var opacity = double.Parse(match.Groups[colour == "white" ? 1 : 2].Value, CultureInfo.InvariantCulture);
                return (uint)Math.Round(opacity * 255) << 24 | (colour == "white" ? 0xFFFFFFu : 0u);
            }
            Assert.Equal(Seen("smallButton", "white"), MenuColors.Dark.SmallButton);
            Assert.Equal(Seen("smallButton", "black"), MenuColors.Light.SmallButton);
            Assert.Equal(Seen("edge", "white"), MenuColors.Dark.Edge);
            Assert.Equal(Seen("edge", "black"), MenuColors.Light.Edge);
        }

        [Theory]
        [InlineData(Mood.Active, 0xFF9BF0D8u)]
        [InlineData(Mood.NoAccess, 0xFFFFE39Au)]
        [InlineData(Mood.Error, 0xFFFFBBA8u)]
        public void EveryMoodHasTheSceneOfTheMac(Mood mood, uint top)
        {
            Assert.Equal(top, MenuColors.Scene(mood).Top);
            Assert.Equal(5, Moods.Select(each => MenuColors.Scene(each)).Distinct().Count());
            Assert.Equal(5, Moods.Select(MoodPictures.Cat).Distinct().Count());
        }
    }
}
