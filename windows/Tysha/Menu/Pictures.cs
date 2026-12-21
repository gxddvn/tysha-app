using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using TyshaCore;

namespace Tysha
{
    /// <summary>
    /// The pictures of the menu and of the icon, drawn by WPF from the SVG files themselves: the cats of Resources, which the
    /// Mac uses as they are, and the signs of windows/Tysha/Images. Tysha.csproj puts the files into Tysha.exe, so the friend
    /// still gets one file.
    /// </summary>
    internal static class Pictures
    {
        /// <summary>The name under which Tysha.csproj embeds a picture.</summary>
        public static string ResourceName(string name) => $"Tysha.Pictures.{name}.svg";

        private static readonly Dictionary<(string, Color), DrawingImage> Drawn = new Dictionary<(string, Color), DrawingImage>();

        /// <param name="current">The colour of currentColor in the file.</param>
        public static DrawingImage Image(string name, Color current)
        {
            if (Drawn.TryGetValue((name, current), out var image)) return image;
            image = new DrawingImage(Draw(Read(name), current));
            image.Freeze();
            Drawn[(name, current)] = image;
            return image;
        }

        public static SvgPicture Read(string name)
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName(name))
                ?? throw new InvalidOperationException($"no picture {name} in Tysha.exe");
            using var reader = new StreamReader(stream);
            return SvgPicture.Parse(reader.ReadToEnd());
        }

        /// <summary>In the units of the viewBox, which is exactly the picture: also where nothing is drawn.</summary>
        public static Drawing Draw(SvgPicture picture, Color current)
        {
            var box = new System.Windows.Rect(picture.X, picture.Y, picture.Width, picture.Height);
            var group = new DrawingGroup { ClipGeometry = new RectangleGeometry(box) };
            // Without it the bounds would be only what is drawn, and the picture would move inside its place.
            group.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(box)));
            foreach (var shape in picture.Shapes)
            {
                var geometry = Geometry(shape.Figures, shape.IsEvenOdd);
                var fill = Brush(shape.Fill, current, shape.FillOpacity);
                var stroke = Brush(shape.Stroke, current, 1);
                Pen? pen = null;
                if (stroke != null)
                {
                    var cap = Cap(shape.LineCap);
                    pen = new Pen(stroke, shape.StrokeWidth)
                    {
                        StartLineCap = cap,
                        EndLineCap = cap,
                        DashCap = cap,
                        LineJoin = shape.LineJoin == "round" ? PenLineJoin.Round : shape.LineJoin == "bevel" ? PenLineJoin.Bevel : PenLineJoin.Miter,
                        // As SVG: a sharp corner of a thin line is cut only far away.
                        MiterLimit = 4,
                    };
                }
                Drawing drawing = new GeometryDrawing(fill, pen, geometry);
                foreach (var clip in shape.Clips)
                {
                    var clipped = new DrawingGroup { ClipGeometry = Geometry(clip, false) };
                    clipped.Children.Add(drawing);
                    drawing = clipped;
                }
                group.Children.Add(drawing);
            }
            group.Freeze();
            return group;
        }

        private static PenLineCap Cap(string cap) =>
            cap == "round" ? PenLineCap.Round : cap == "square" ? PenLineCap.Square : PenLineCap.Flat;

        private static Geometry Geometry(IReadOnlyList<SvgFigure> figures, bool isEvenOdd)
        {
            var geometry = new PathGeometry { FillRule = isEvenOdd ? FillRule.EvenOdd : FillRule.Nonzero };
            foreach (var figure in figures)
            {
                var path = new PathFigure { StartPoint = new Point(figure.StartX, figure.StartY), IsClosed = figure.IsClosed, IsFilled = true };
                foreach (var segment in figure.Segments)
                {
                    var end = new Point(segment.X, segment.Y);
                    switch (segment.Kind)
                    {
                        case SvgSegmentKind.Line:
                            path.Segments.Add(new LineSegment(end, true));
                            break;
                        case SvgSegmentKind.Cubic:
                            path.Segments.Add(new BezierSegment(
                                new Point(segment.Values[0], segment.Values[1]), new Point(segment.Values[2], segment.Values[3]), end, true));
                            break;
                        default:
                            path.Segments.Add(new ArcSegment(end, new Size(segment.Values[0], segment.Values[1]), segment.Values[2],
                                segment.IsLargeArc, segment.IsClockwise ? SweepDirection.Clockwise : SweepDirection.Counterclockwise, true));
                            break;
                    }
                }
                geometry.Figures.Add(path);
            }
            return geometry;
        }

        private static Brush? Brush(SvgPaint paint, Color current, double opacity)
        {
            Brush brush;
            switch (paint.Kind)
            {
                case SvgPaintKind.None:
                    return null;
                case SvgPaintKind.Color:
                    brush = new SolidColorBrush(Look.Color(paint.Argb));
                    break;
                case SvgPaintKind.Current:
                    brush = new SolidColorBrush(current);
                    break;
                case SvgPaintKind.Linear:
                    brush = new LinearGradientBrush(Stops(paint), new Point(paint.Geometry[0], paint.Geometry[1]),
                        new Point(paint.Geometry[2], paint.Geometry[3]));
                    break;
                default:
                    var center = new Point(paint.Geometry[0], paint.Geometry[1]);
                    brush = new RadialGradientBrush(Stops(paint))
                    {
                        Center = center,
                        GradientOrigin = center,
                        RadiusX = paint.Geometry[2],
                        RadiusY = paint.Geometry[2],
                    };
                    break;
            }
            brush.Opacity = opacity;
            brush.Freeze();
            return brush;
        }

        private static GradientStopCollection Stops(SvgPaint paint)
        {
            var stops = new GradientStopCollection();
            foreach (var stop in paint.Stops) stops.Add(new GradientStop(Look.Color(stop.Argb), stop.Offset));
            return stops;
        }
    }
}
