using TyshaCore;
using Xunit;

namespace TyshaCore.Tests
{
    /// <summary>Where the menu opens: next to its icon, away from the taskbar, never off the screen. Windows only: on the Mac
    /// the menu bar is always at the top, and MenuPanel.swift places it there.</summary>
    public class MenuPlacementTests
    {
        private static readonly Box Screen = new Box(0, 0, 1920, 1080);

        [Fact]
        public void AboveATaskbarAtTheBottom()
        {
            // Windows 11 at 100 %: a taskbar of 48 pixels, the icon near the clock.
            var workArea = new Box(0, 0, 1920, 1032);
            var icon = new Box(1700, 1044, 1724, 1068);
            var menu = MenuPlacement.Place(icon, Screen, workArea, 300, 400, 1);
            Assert.Equal(TaskbarEdge.Bottom, MenuPlacement.Edge(icon, Screen, workArea));
            Assert.Equal(new Box(1562, 627, 1862, 1027), menu);
        }

        [Fact]
        public void NeverCloserThanEightPointsToTheEdge()
        {
            var workArea = new Box(0, 0, 1920, 1032);
            var icon = new Box(1890, 1044, 1914, 1068);
            var menu = MenuPlacement.Place(icon, Screen, workArea, 300, 400, 1.5);
            Assert.Equal(1920 - 12, menu.Right);
            Assert.Equal(1032 - 7.5, menu.Bottom);
        }

        /// <summary>The window of the menu is larger by its shadow, and WPF keeps it all on the screen: then the menu itself is
        /// where WPF will really show it, and a click on its edge is taken for a click in it.</summary>
        [Fact]
        public void TheShadowStaysOnTheScreen()
        {
            var workArea = new Box(0, 0, 1920, 1032);
            var menu = MenuPlacement.Place(new Box(1890, 1044, 1914, 1068), Screen, workArea, 300, 400, 1.5, 24);
            Assert.Equal(1920 - 36, menu.Right);
            Assert.Equal(1032 - 7.5, menu.Bottom);
            // The taskbar hides itself: the shadow below must not leave the screen either.
            var hidden = MenuPlacement.Place(new Box(1700, 1070, 1724, 1080), Screen, Screen, 300, 400, 1, 24);
            Assert.Equal(1080 - 24, hidden.Bottom);
        }

        [Fact]
        public void UnderATaskbarAtTheTop()
        {
            var workArea = new Box(0, 40, 1920, 1080);
            var menu = MenuPlacement.Place(new Box(1800, 8, 1824, 32), Screen, workArea, 300, 400, 1);
            Assert.Equal(45, menu.Top);
        }

        [Fact]
        public void BesideATaskbarAtTheSide()
        {
            var left = MenuPlacement.Place(new Box(8, 1000, 32, 1024), Screen, new Box(62, 0, 1920, 1080), 300, 400, 1);
            Assert.Equal(67, left.Left);
            Assert.Equal(1080 - 8, left.Bottom);
            var right = MenuPlacement.Place(new Box(1888, 500, 1912, 524), Screen, new Box(0, 0, 1858, 1080), 300, 400, 1);
            Assert.Equal(1853, right.Right);
            Assert.Equal(312, right.Top);
        }

        /// <summary>The icon hidden under the arrow is in a small window above the taskbar: the menu opens above that.</summary>
        [Fact]
        public void AboveTheHiddenIcons()
        {
            var workArea = new Box(0, 0, 1920, 1032);
            var menu = MenuPlacement.Place(new Box(1600, 960, 1624, 984), Screen, workArea, 300, 400, 1);
            Assert.Equal(955, menu.Bottom);
        }

        [Fact]
        public void ATaskbarThatHidesItselfIsAtTheNearestEdge()
        {
            Assert.Equal(TaskbarEdge.Bottom, MenuPlacement.Edge(new Box(1700, 1060, 1724, 1080), Screen, Screen));
            Assert.Equal(TaskbarEdge.Top, MenuPlacement.Edge(new Box(1700, 0, 1724, 20), Screen, Screen));
        }

        [Fact]
        public void OnASecondScreenOnTheLeft()
        {
            var screen = new Box(-1280, 0, 0, 1024);
            var menu = MenuPlacement.Place(new Box(-1270, 990, -1250, 1010), screen, new Box(-1280, 0, 0, 980), 300, 400, 1);
            Assert.Equal(-1272, menu.Left);
            Assert.Equal(975, menu.Bottom);
        }

        [Fact]
        public void OnlyAClickElsewhereClosesIt()
        {
            var menu = new Box(100, 100, 400, 500);
            var icon = new Box(300, 600, 324, 624);
            Assert.False(MenuPlacement.ClosesOnClick(200, 200, menu, icon));
            Assert.False(MenuPlacement.ClosesOnClick(310, 610, menu, icon));
            Assert.True(MenuPlacement.ClosesOnClick(50, 50, menu, icon));
            Assert.True(MenuPlacement.ClosesOnClick(400, 500, menu, null));
        }
    }
}
