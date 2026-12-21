using System;
using System.Linq;
using TyshaCore;
using Xunit;

namespace TyshaCore.Tests
{
    /// <summary>Where the installed Tysha is. A twin of PlacesTests.swift.</summary>
    public class PlacesTests
    {
        private const string LocalAppData = @"C:\Users\somebody\AppData\Local";
        private const string StartMenu = @"C:\Users\somebody\AppData\Roaming\Microsoft\Windows\Start Menu\Programs";
        private readonly Places places = new Places(LocalAppData, StartMenu, new Settings());

        /// <summary>The folder of the marks and the log is where DM-CORE-007 put it, so that an installation finds what a run
        /// by hand has left.</summary>
        [Fact]
        public void EverythingIsWhereItHasAlwaysBeen()
        {
            Assert.Equal(@"C:\Users\somebody\AppData\Local\Programs\Tysha\Tysha.exe", places.Program);
            Assert.Equal(@"C:\Users\somebody\AppData\Local\Programs\Tysha", places.ProgramFolder);
            Assert.Equal(@"C:\Users\somebody\AppData\Local\Tysha", places.Folder);
            Assert.Equal(@"C:\Users\somebody\AppData\Local\Tysha\Tysha.log", places.Log);
            Assert.Equal(@"C:\Users\somebody\AppData\Local\Tysha\Tysha.old.log", places.OldLog);
            Assert.Equal(@"C:\Users\somebody\AppData\Local\Tysha\preferences.ini", places.Preferences);
            Assert.Equal(StartMenu + @"\Tysha.lnk", places.Shortcut);
            Assert.Equal(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\Tysha", places.UninstallKey);
            Assert.Equal("Tysha", places.ValueName);
        }

        /// <summary>Removing Tysha deletes exactly these, so nothing that belongs to others may get in here.</summary>
        [Fact]
        public void OnlyOwnThingsAreRemoved()
        {
            Assert.Equal(4, places.Files.Count);
            foreach (var place in places.Files)
            {
                var name = place.Substring(place.LastIndexOf('\\') + 1);
                Assert.True(name.StartsWith("Tysha", StringComparison.Ordinal), place);
            }
            Assert.EndsWith(@"\Tysha", places.UninstallKey);
            Assert.Equal("Tysha", places.ValueName);
        }

        // Only on Windows, see windows/tests-on-one-system.md.

        /// <summary>The watchdog, not Tysha itself: it starts Tysha again after a crash, as launchd does on the Mac.</summary>
        [Fact]
        public void WindowsStartsTheWatchdogAtLogin()
        {
            Assert.Equal("\"" + places.Program + "\" --watchdog", places.RunCommand);
            Assert.Equal(LaunchKind.Watchdog, LaunchCommand.Parse(new[] { "--watchdog" }).Kind);
        }

        [Fact]
        public void SettingsShowTysha()
        {
            var values = places.UninstallValues("0.1.0", 1500000, new DateTime(2026, 12, 21)).ToDictionary(value => value.Name, value => value.Value);
            Assert.Equal("Tysha", values["DisplayName"]);
            Assert.Equal("0.1.0", values["DisplayVersion"]);
            Assert.Equal("\"" + places.Program + "\",0", values["DisplayIcon"]);
            Assert.Equal(places.ProgramFolder, values["InstallLocation"]);
            Assert.Equal("20261221", values["InstallDate"]);
            // The windows for a person, nothing for a script: both are the program in its place, never the downloaded copy.
            Assert.Equal("\"" + places.Program + "\" --remove", values["UninstallString"]);
            Assert.Equal("\"" + places.Program + "\" --uninstall", values["QuietUninstallString"]);
            Assert.Equal(LaunchKind.Remove, LaunchCommand.Parse(new[] { "--remove" }).Kind);
            Assert.Equal(LaunchKind.Uninstall, LaunchCommand.Parse(new[] { "--uninstall" }).Kind);
            Assert.Equal("https://github.com/gxddvn/tysha-app", values["URLInfoAbout"]);
            Assert.Equal(1465, values["EstimatedSize"]);
            Assert.Equal(1, values["NoModify"]);
            Assert.Equal(1, values["NoRepair"]);
            Assert.Equal(11, values.Count);
        }

        /// <summary>What Windows remembers of the icon next to the clock goes with Tysha, and only that.</summary>
        [Theory]
        [InlineData(@"C:\Users\somebody\AppData\Local\Programs\Tysha\Tysha.exe", true)]
        [InlineData(@"c:\users\SOMEBODY\appdata\local\programs\tysha\tysha.exe", true)]
        [InlineData(@"{F1B32785-6FBA-4FCF-9D55-7B8E7F157091}\Programs\Tysha\Tysha.exe", true)]
        [InlineData(@"C:\Users\somebody\Downloads\Tysha.exe", false)]
        [InlineData(@"D:\a\tysha-app\tysha-app\windows\Tysha\bin\Release\net48\Tysha.exe", false)]
        [InlineData(@"{F1B32785-6FBA-4FCF-9D55-7B8E7F157091}\Discord\app-1.0.9200\Discord.exe", false)]
        [InlineData(null, false)]
        public void TheIconOfTyshaIsKnownByItsProgram(string? path, bool isTysha)
        {
            Assert.Equal(isTysha, places.IsTheProgram(path));
        }
    }
}
