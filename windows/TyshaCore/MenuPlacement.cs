using System;

namespace TyshaCore
{
    /// <summary>A rectangle on the screen, in pixels.</summary>
    public readonly struct Box : IEquatable<Box>
    {
        public Box(double left, double top, double right, double bottom)
        {
            Left = left;
            Top = top;
            Right = right;
            Bottom = bottom;
        }

        public double Left { get; }
        public double Top { get; }
        public double Right { get; }
        public double Bottom { get; }
        public double Width => Right - Left;
        public double Height => Bottom - Top;
        public double CenterX => (Left + Right) / 2;
        public double CenterY => (Top + Bottom) / 2;

        public bool Contains(double x, double y) => x >= Left && x < Right && y >= Top && y < Bottom;

        public Box Inflate(double by) => new Box(Left - by, Top - by, Right + by, Bottom + by);

        public bool Equals(Box other) =>
            Left == other.Left && Top == other.Top && Right == other.Right && Bottom == other.Bottom;

        public override bool Equals(object? other) => other is Box box && Equals(box);

        public override int GetHashCode() => (Left, Top, Right, Bottom).GetHashCode();

        public override string ToString() => $"{Left},{Top} {Width}x{Height}";
    }

    /// <summary>Which side of the screen the taskbar is on.</summary>
    public enum TaskbarEdge
    {
        Bottom,
        Top,
        Left,
        Right,
    }

    /// <summary>
    /// Where the menu opens: next to its icon, on the side away from the taskbar, like the small windows of Windows itself.
    /// On the Mac it hangs 5 points under the menu bar, centred under the icon and not closer than 8 points to the edge of the
    /// screen; here the same numbers, from the taskbar instead of the menu bar. It grows away from the taskbar, so that what
    /// opens inside it pushes the top up and the buttons stay where they were.
    /// </summary>
    public static class MenuPlacement
    {
        public const double GapFromTaskbar = 5;
        public const double GapAtScreenEdge = 8;

        /// <param name="screen">The whole screen of the icon.</param>
        /// <param name="workArea">The same screen without the taskbar. It is the whole screen when the taskbar hides
        /// itself.</param>
        public static TaskbarEdge Edge(Box icon, Box screen, Box workArea)
        {
            if (workArea.Bottom < screen.Bottom) return TaskbarEdge.Bottom;
            if (workArea.Top > screen.Top) return TaskbarEdge.Top;
            if (workArea.Left > screen.Left) return TaskbarEdge.Left;
            if (workArea.Right < screen.Right) return TaskbarEdge.Right;
            // The taskbar hides itself: the nearest edge to the icon.
            var toBottom = screen.Bottom - icon.CenterY;
            var toTop = icon.CenterY - screen.Top;
            var toLeft = icon.CenterX - screen.Left;
            var toRight = screen.Right - icon.CenterX;
            var nearest = Math.Min(Math.Min(toBottom, toTop), Math.Min(toLeft, toRight));
            return nearest == toBottom ? TaskbarEdge.Bottom : nearest == toTop ? TaskbarEdge.Top : nearest == toLeft ? TaskbarEdge.Left : TaskbarEdge.Right;
        }

        /// <summary>The menu, all in pixels of the screen.</summary>
        /// <param name="icon">The icon next to the clock, or the point where it was clicked when Windows does not tell
        /// where the icon is.</param>
        /// <param name="scale">Pixels for one point: 1.5 at 150 %.</param>
        /// <param name="shadow">Points of shadow around the menu, in the same window. Windows keeps the whole window on the
        /// screen, so the menu stays at least this far from its edge.</param>
        public static Box Place(Box icon, Box screen, Box workArea, double width, double height, double scale, double shadow = 0)
        {
            var gap = GapFromTaskbar * scale;
            var edge = Math.Max(GapAtScreenEdge, shadow) * scale;
            double Across(double center, double size, double from, double to) =>
                Math.Max(from + edge, Math.Min(center - size / 2, to - edge - size));
            double left, top;
            switch (Edge(icon, screen, workArea))
            {
                case TaskbarEdge.Bottom:
                    left = Across(icon.CenterX, width, screen.Left, screen.Right);
                    top = Math.Min(workArea.Bottom, icon.Top) - gap - height;
                    break;
                case TaskbarEdge.Top:
                    left = Across(icon.CenterX, width, screen.Left, screen.Right);
                    top = Math.Max(workArea.Top, icon.Bottom) + gap;
                    break;
                case TaskbarEdge.Left:
                    left = Math.Max(workArea.Left, icon.Right) + gap;
                    top = Across(icon.CenterY, height, screen.Top, screen.Bottom);
                    break;
                default:
                    left = Math.Min(workArea.Right, icon.Left) - gap - width;
                    top = Across(icon.CenterY, height, screen.Top, screen.Bottom);
                    break;
            }
            // The shadow stays on the screen too, as WPF would move the window otherwise. A menu taller than the screen still
            // starts on it.
            var room = shadow * scale;
            top = Math.Max(screen.Top + room, Math.Min(top, screen.Bottom - room - height));
            left = Math.Max(screen.Left + room, Math.Min(left, screen.Right - room - width));
            return new Box(left, top, left + width, top + height);
        }

        /// <summary>Whether a click closes the menu: one anywhere but in the menu, as on the Mac. A click on the icon is left
        /// to the icon, which closes the menu itself.</summary>
        public static bool ClosesOnClick(double x, double y, Box menu, Box? icon) =>
            !menu.Contains(x, y) && !(icon is Box box && box.Contains(x, y));
    }
}
