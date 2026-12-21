using System.Linq;
using TyshaCore;
using Xunit;

namespace TyshaCore.Tests
{
    /// <summary>
    /// Where Tysha looks for Discord's buttons and whether Windows lets it. Only on Windows: on the Mac, macOS gives the
    /// windows of an app and asks for a permission instead (windows/tests-on-one-system.md).
    /// </summary>
    public class DiscordWindowsTests
    {
        private readonly DiscordSettings settings = new DiscordSettings();

        private static WindowInfo Window(long handle, string className, long parent = 0, bool visible = true) =>
            new WindowInfo(handle, className, 4200, parent, visible, isMinimized: false, isCloaked: false);

        /// <summary>
        /// Visible Discord: the page is a child of the main window. Hidden or minimized: Chromium has moved it under its own
        /// hidden window (DM-RES-003). Either way it is found, and the windows around it are not tried.
        /// </summary>
        [Fact]
        public void ThePageIsFoundWhereverChromiumHasPutIt()
        {
            var visible = new[] { Window(1, "Chrome_WidgetWin_1"), Window(2, "Chrome_RenderWidgetHostHWND", parent: 1) };
            Assert.Equal(new long[] { 2 }, DiscordWindows.PlacesToLook(visible, settings, null).Select(w => w.Handle));

            var hidden = new[]
            {
                Window(1, "Chrome_WidgetWin_1", visible: false),
                Window(3, "Chrome_WidgetWin_0", visible: false),
                Window(2, "Chrome_RenderWidgetHostHWND", parent: 3, visible: false),
            };
            Assert.Equal(new long[] { 2 }, DiscordWindows.PlacesToLook(hidden, settings, null).Select(w => w.Handle));
        }

        /// <summary>The splash, a pop-out or an overlay have pages of their own; the one with the panel last time goes first.</summary>
        [Fact]
        public void ThePageWithThePanelLastTimeComesFirst()
        {
            var windows = new[]
            {
                Window(5, "Chrome_RenderWidgetHostHWND", parent: 4),
                Window(2, "Chrome_RenderWidgetHostHWND", parent: 1),
                Window(7, "Chrome_RenderWidgetHostHWND", parent: 6),
            };
            Assert.Equal(new long[] { 5, 2, 7 }, DiscordWindows.PlacesToLook(windows, settings, null).Select(w => w.Handle));
            Assert.Equal(new long[] { 2, 5, 7 }, DiscordWindows.PlacesToLook(windows, settings, 2).Select(w => w.Handle));
            // A window that is gone changes nothing.
            Assert.Equal(new long[] { 5, 2, 7 }, DiscordWindows.PlacesToLook(windows, settings, 99).Select(w => w.Handle));
        }

        /// <summary>In case a later Chromium gives the page no window of its own: then its top-level windows are tried.</summary>
        [Fact]
        public void WithoutAPageWindowTheTopLevelChromiumWindowsAreTried()
        {
            var windows = new[]
            {
                Window(1, "Chrome_WidgetWin_1"),
                Window(8, "Chrome_WidgetWin_2", parent: 1),
                Window(9, "Electron_NotifyIconHostClass"),
                Window(3, "Chrome_WidgetWin_0", visible: false),
            };
            Assert.Equal(new long[] { 1, 3 }, DiscordWindows.PlacesToLook(windows, settings, null).Select(w => w.Handle));
            Assert.Empty(DiscordWindows.PlacesToLook(new WindowInfo[0], settings, null));
        }

        [Theory]
        [InlineData(@"C:\Users\vlad\AppData\Local\Discord\app-1.0.9200\Discord.exe")]
        [InlineData(@"D:\Apps\Discord\discord.EXE")]
        [InlineData("Discord.exe")]
        public void TheUsualDiscordCounts(string path)
        {
            Assert.True(settings.IsDiscord(path));
        }

        /// <summary>Like on the Mac, only the usual Discord: PTB and Canary are other programs.</summary>
        [Theory]
        [InlineData(@"C:\Users\vlad\AppData\Local\DiscordPTB\app-1.0.1100\DiscordPTB.exe")]
        [InlineData(@"C:\Users\vlad\AppData\Local\DiscordCanary\app-1.0.500\DiscordCanary.exe")]
        [InlineData(@"C:\Users\vlad\AppData\Local\Discord\Update.exe")]
        [InlineData(@"C:\Users\vlad\AppData\Local\Discord\app-1.0.9200\Discord.exe.bak")]
        [InlineData(@"C:\Program Files\Microsoft\Edge\Application\msedge.exe")]
        [InlineData("")]
        [InlineData(null)]
        public void OtherProgramsAreNotDiscord(string? path)
        {
            Assert.False(settings.IsDiscord(path));
        }

        [Theory]
        // The usual case: both at the level of the user.
        [InlineData(IntegrityLevels.Medium, IntegrityLevels.Medium, false, true)]
        // Discord started as administrator, Tysha not.
        [InlineData(IntegrityLevels.Medium, IntegrityLevels.High, false, false)]
        [InlineData(IntegrityLevels.Medium, null, true, false)]
        // Tysha as administrator reaches anything of the user.
        [InlineData(IntegrityLevels.High, IntegrityLevels.High, false, true)]
        [InlineData(IntegrityLevels.High, null, true, true)]
        [InlineData(IntegrityLevels.High, IntegrityLevels.Medium, false, true)]
        // Nothing known: try, the reading tells.
        [InlineData(null, null, false, true)]
        [InlineData(null, IntegrityLevels.High, false, true)]
        [InlineData(null, null, true, false)]
        public void ADiscordThatRunsAsAdministratorIsOutOfReach(int? tysha, int? discord, bool denied, bool canReach)
        {
            Assert.Equal(canReach, DiscordAccess.CanReach(tysha, discord, denied));
        }

        [Theory]
        [InlineData(0, true)]
        [InlineData(1, false)]
        [InlineData(-1, false)]
        public void OnlyALockedSessionCountsAsLocked(int sessionFlags, bool locked)
        {
            Assert.Equal(locked, ScreenLock.IsLocked(sessionFlags));
        }
    }
}
