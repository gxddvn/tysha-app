using TyshaCore;
using Xunit;

namespace TyshaCore.Tests
{
    /// <summary>Only for the diagnosis of Windows, so there are no twins: see windows/tests-on-one-system.md.</summary>
    public class ChromiumProcessTests
    {
        // Chromium puts the program in quotes. Plain strings, not verbatim ones that begin with a quote:
        // scripts/compare-tests.py would read those as raw strings.
        private const string Program = "\"C:\\Program Files\\WindowsApps\\Claude_1.0.0.0_x64__pzs8sxrjxfjjc\\app\\claude.exe\"";

        [Theory]
        [InlineData(Program, "main")]
        [InlineData(Program + " --type=renderer --user-data-dir=\"C:\\Users\\vlad\\AppData\\Roaming\\Claude\"", "renderer")]
        [InlineData(Program + " --type=utility --utility-sub-type=audio.mojom.AudioService --lang=en-US --service-sandbox-type=audio",
            "utility audio.mojom.AudioService")]
        [InlineData(Program + " --type=gpu-process --field-trial-handle=1234", "gpu-process")]
        [InlineData(Program + " \"--type=crashpad-handler\" \"--database=C:\\Users\\vlad\\AppData\\Roaming\\Claude\\Crashpad\"", "crashpad-handler")]
        // A path that only contains the words is not a flag.
        [InlineData("\"C:\\x--type=renderer\\claude.exe\"", "main")]
        public void TellsTheKindFromTheCommandLine(string commandLine, string kind)
        {
            Assert.Equal(kind, ChromiumProcess.Kind(commandLine));
        }

        [Fact]
        public void AnUnknownCommandLineHasNoKind()
        {
            Assert.Null(ChromiumProcess.Kind(null));
        }
    }
}
