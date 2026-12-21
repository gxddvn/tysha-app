using TyshaCore;
using Xunit;

namespace TyshaCore.Tests
{
    /// <summary>
    /// Twins of Tests/TyshaCoreTests/SettingsTests.swift. The Mac knows Claude by its bundle ID; Windows by its package,
    /// or by the folder of its program when the package could not be read.
    /// </summary>
    public class SettingsTests
    {
        private const string LocalAppData = @"C:\Users\vlad\AppData\Local";
        private const string Installed = @"C:\Program Files\WindowsApps\Claude_1.0.3218.0_x64__pzs8sxrjxfjjc\app\claude.exe";

        public static readonly TheoryData<string?, string?, ClaudeMatch> ClaudeProcesses =
            new TheoryData<string?, string?, ClaudeMatch>
            {
                // The main process and its Audio Service child: the same program in the same package.
                { "Claude_pzs8sxrjxfjjc", Installed, ClaudeMatch.ByPackage },
                // Windows writes the package as it likes.
                { "claude_PZS8SXRJXFJJC", null, ClaudeMatch.ByPackage },
                { "AnthropicPBC.Claude_fnn82j28hfe8t", @"C:\Program Files\WindowsApps\AnthropicPBC.Claude_1.0.0.0_x64__fnn82j28hfe8t\app\claude.exe", ClaudeMatch.ByPackage },
                { "ClaudeNestBeta_pzs8sxrjxfjjc", null, ClaudeMatch.ByPackage },
                // The package could not be read, or a child lost it.
                { null, Installed, ClaudeMatch.ByPackageFolder },
                { null, @"D:\WindowsApps\Claude_1.0.3218.0_arm64__pzs8sxrjxfjjc\app\claude.exe", ClaudeMatch.ByPackageFolder },
                { "", @"c:\program files\windowsapps\claude_1.0.3218.0_x64__PZS8SXRJXFJJC\app\resources\helper.exe", ClaudeMatch.ByPackageFolder },
                // The old installation without a package.
                { null, @"C:\Users\vlad\AppData\Local\AnthropicClaude\app-0.14.10\claude.exe", ClaudeMatch.ByFolder },
                { null, @"c:\users\VLAD\appdata\local\anthropicclaude\claude.exe", ClaudeMatch.ByFolder },
            };

        [Theory]
        [MemberData(nameof(ClaudeProcesses))]
        public void EveryClaudeProcessCounts(string? package, string? path, ClaudeMatch expected)
        {
            Assert.Equal(expected, new Settings().IsClaude(package, path, LocalAppData));
        }

        public static readonly TheoryData<string?, string?> OtherProcesses = new TheoryData<string?, string?>
        {
            { null, @"C:\Users\vlad\AppData\Local\Discord\app-1.0.9200\Discord.exe" },
            // Claude Code has the same file name and no package.
            { null, @"C:\Users\vlad\.local\bin\claude.exe" },
            { null, @"C:\Users\vlad\AppData\Roaming\npm\node_modules\@anthropic-ai\claude-code\bin\claude.exe" },
            // Another publisher with the same package name.
            { "Claude_8wekyb3d8bbwe", @"C:\Program Files\WindowsApps\Claude_1.0.0.0_x64__8wekyb3d8bbwe\claude.exe" },
            { "AnthropicPBC.Other_fnn82j28hfe8t", null },
            // The data folder of the package, not its program: Claude Code may lie there.
            { null, @"C:\Users\vlad\AppData\Local\Packages\Claude_pzs8sxrjxfjjc\LocalCache\Roaming\Claude\claude-code\claude.exe" },
            // A folder that only looks like the old installation, or lies elsewhere.
            { null, @"C:\Users\vlad\AppData\Local\AnthropicClaudeOld\claude.exe" },
            { null, @"C:\Users\other\AppData\Local\AnthropicClaude\claude.exe" },
            { null, @"C:\Program Files\Google\Chrome\Application\chrome.exe" },
            // Nothing could be read.
            { null, null },
            { "", "" },
        };

        [Theory]
        [MemberData(nameof(OtherProcesses))]
        public void OtherAppsDoNotCount(string? package, string? path)
        {
            Assert.Equal(ClaudeMatch.No, new Settings().IsClaude(package, path, LocalAppData));
        }

        [Fact]
        public void WithoutTheFolderOfTheUserOnlyThePackageTells()
        {
            var settings = new Settings();
            Assert.Equal(ClaudeMatch.No, settings.IsClaude(null, @"C:\Users\vlad\AppData\Local\AnthropicClaude\claude.exe", null));
            Assert.Equal(ClaudeMatch.ByPackageFolder, settings.IsClaude(null, Installed, null));
        }
    }
}
