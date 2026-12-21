using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace TyshaCore
{
    /// <summary>
    /// A picture read from SVG: the cats and the icon of Resources/*.svg, which the Mac draws as they are, and the signs of
    /// windows/Tysha/Images. WPF draws no SVG, so Tysha reads them itself, and the files stay the only source of the pictures.
    ///
    /// Only the part of SVG that these files use is read: shapes, fills and strokes, gradients and clip paths. Anything else
    /// is an error, not a picture drawn wrong: SvgTests reads every file, so a new SVG that needs more fails on the Mac
    /// already. Rectangles, circles and ellipses become paths, so whoever draws needs only paths.
    /// </summary>
    public sealed class SvgPicture
    {
        private SvgPicture(double x, double y, double width, double height, IReadOnlyList<SvgShape> shapes)
        {
            X = x;
            Y = y;
            Width = width;
            Height = height;
            Shapes = shapes;
        }

        /// <summary>The viewBox: the part of the plane that is the picture.</summary>
        public double X { get; }
        public double Y { get; }
        public double Width { get; }
        public double Height { get; }

        /// <summary>In the order of drawing.</summary>
        public IReadOnlyList<SvgShape> Shapes { get; }

        /// <exception cref="FormatException">The text is not SVG, or it uses something that is not read.</exception>
        public static SvgPicture Parse(string text)
        {
            XDocument document;
            try
            {
                var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
                using var reader = XmlReader.Create(new StringReader(text), settings);
                document = XDocument.Load(reader);
            }
            catch (XmlException failure)
            {
                throw new FormatException($"not XML: {failure.Message}", failure);
            }
            return new Reader().Read(document.Root!);
        }

        private sealed class Reader
        {
            private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";
            private static readonly string[] PaintAttributes =
            {
                "fill", "fill-opacity", "fill-rule", "stroke", "stroke-width", "stroke-linecap", "stroke-linejoin", "clip-path",
            };

            private readonly Dictionary<string, SvgPaint> paints = new Dictionary<string, SvgPaint>();
            private readonly Dictionary<string, IReadOnlyList<SvgFigure>> clips = new Dictionary<string, IReadOnlyList<SvgFigure>>();
            private readonly List<SvgShape> shapes = new List<SvgShape>();

            public SvgPicture Read(XElement root)
            {
                if (root.Name != Svg + "svg") throw new FormatException($"the root is <{root.Name.LocalName}>, not <svg>");
                Allow(root, "viewBox", "width", "height");
                var box = Numbers(Required(root, "viewBox"));
                if (box.Count != 4 || box[2] <= 0 || box[3] <= 0) throw new FormatException("viewBox needs four numbers and a size");

                // Gradients and clip paths first: a shape may come before the definition it uses.
                foreach (var definitions in root.Elements(Svg + "defs"))
                {
                    Allow(definitions);
                    foreach (var element in definitions.Elements()) Define(element);
                }
                foreach (var element in root.Elements())
                {
                    if (element.Name != Svg + "defs") Draw(element, new List<IReadOnlyList<SvgFigure>>());
                }
                return new SvgPicture(box[0], box[1], box[2], box[3], shapes);
            }

            private void Define(XElement element)
            {
                var name = element.Name.LocalName;
                if (element.Name.Namespace != Svg) throw new FormatException($"<{name}> is not SVG");
                var id = Required(element, "id");
                switch (name)
                {
                    case "linearGradient":
                        Allow(element, "id", "x1", "y1", "x2", "y2");
                        paints[id] = SvgPaint.Linear(
                            Number(element, "x1", 0), Number(element, "y1", 0), Number(element, "x2", 1), Number(element, "y2", 0),
                            Stops(element));
                        break;
                    case "radialGradient":
                        Allow(element, "id", "cx", "cy", "r");
                        paints[id] = SvgPaint.Radial(Number(element, "cx", 0.5), Number(element, "cy", 0.5), Number(element, "r", 0.5),
                            Stops(element));
                        break;
                    case "clipPath":
                        Allow(element, "id");
                        var figures = new List<SvgFigure>();
                        foreach (var child in element.Elements())
                        {
                            Allow(child, Geometry(child.Name.LocalName));
                            figures.AddRange(Figures(child));
                        }
                        clips[id] = figures;
                        break;
                    default:
                        throw new FormatException($"<{name}> in <defs> is not read");
                }
            }

            private static IReadOnlyList<SvgStop> Stops(XElement gradient)
            {
                var stops = new List<SvgStop>();
                foreach (var stop in gradient.Elements())
                {
                    if (stop.Name != Svg + "stop") throw new FormatException($"<{stop.Name.LocalName}> in a gradient");
                    Allow(stop, "offset", "stop-color", "stop-opacity");
                    var color = Color(Required(stop, "stop-color"));
                    stops.Add(new SvgStop(Number(stop, "offset", 0), WithOpacity(color, Number(stop, "stop-opacity", 1))));
                }
                if (stops.Count < 2) throw new FormatException("a gradient needs two stops");
                return stops;
            }

            private void Draw(XElement element, List<IReadOnlyList<SvgFigure>> outerClips)
            {
                var name = element.Name.LocalName;
                if (element.Name.Namespace != Svg) throw new FormatException($"<{name}> is not SVG");
                if (name == "g")
                {
                    Allow(element, "clip-path");
                    var inner = new List<IReadOnlyList<SvgFigure>>(outerClips);
                    if (Clip(element) is IReadOnlyList<SvgFigure> clip) inner.Add(clip);
                    foreach (var child in element.Elements()) Draw(child, inner);
                    return;
                }
                Allow(element, Geometry(name).Concat(PaintAttributes).ToArray());
                var clipsOfShape = new List<IReadOnlyList<SvgFigure>>(outerClips);
                if (Clip(element) is IReadOnlyList<SvgFigure> own) clipsOfShape.Add(own);
                var rule = (string?)element.Attribute("fill-rule") ?? "nonzero";
                if (rule != "nonzero" && rule != "evenodd") throw new FormatException($"fill-rule {rule}");
                var stroke = Paint((string?)element.Attribute("stroke") ?? "none");
                shapes.Add(new SvgShape(
                    Figures(element),
                    rule == "evenodd",
                    Paint((string?)element.Attribute("fill") ?? "#000000"),
                    Number(element, "fill-opacity", 1),
                    stroke,
                    Number(element, "stroke-width", 1),
                    Choice((string?)element.Attribute("stroke-linecap") ?? "butt", "butt", "round", "square"),
                    Choice((string?)element.Attribute("stroke-linejoin") ?? "miter", "miter", "round", "bevel"),
                    clipsOfShape));
            }

            private IReadOnlyList<SvgFigure>? Clip(XElement element)
            {
                var value = (string?)element.Attribute("clip-path");
                if (value == null) return null;
                if (Reference(value) is string id && clips.TryGetValue(id, out var figures)) return figures;
                throw new FormatException($"clip-path {value} names no clipPath");
            }

            private SvgPaint Paint(string value)
            {
                if (value == "none") return SvgPaint.None;
                if (value == "currentColor") return SvgPaint.Current;
                if (Reference(value) is string id)
                {
                    if (paints.TryGetValue(id, out var paint)) return paint;
                    throw new FormatException($"{value} names no gradient");
                }
                return SvgPaint.Plain(Color(value));
            }

            private static string? Reference(string value) =>
                value.StartsWith("url(#", StringComparison.Ordinal) && value.EndsWith(")", StringComparison.Ordinal)
                    ? value.Substring(5, value.Length - 6)
                    : null;

            private static string[] Geometry(string name) => name switch
            {
                "path" => new[] { "d" },
                "rect" => new[] { "x", "y", "width", "height", "rx", "ry" },
                "ellipse" => new[] { "cx", "cy", "rx", "ry" },
                "circle" => new[] { "cx", "cy", "r" },
                _ => throw new FormatException($"<{name}> is not read"),
            };

            private static IReadOnlyList<SvgFigure> Figures(XElement element)
            {
                switch (element.Name.LocalName)
                {
                    case "path":
                        return SvgPath.Parse(Required(element, "d"));
                    case "rect":
                    {
                        var x = Number(element, "x", 0);
                        var y = Number(element, "y", 0);
                        var width = Number(element, "width", double.NaN);
                        var height = Number(element, "height", double.NaN);
                        if (!(width > 0 && height > 0)) throw new FormatException("a rect needs a width and a height");
                        var rx = element.Attribute("rx") != null ? Number(element, "rx", 0) : Number(element, "ry", 0);
                        var ry = element.Attribute("ry") != null ? Number(element, "ry", 0) : rx;
                        return new[] { SvgFigure.Rectangle(x, y, width, height, Math.Min(rx, width / 2), Math.Min(ry, height / 2)) };
                    }
                    case "ellipse":
                        return new[] { SvgFigure.Ellipse(Number(element, "cx", 0), Number(element, "cy", 0), Number(element, "rx", 0), Number(element, "ry", 0)) };
                    case "circle":
                    {
                        var r = Number(element, "r", 0);
                        return new[] { SvgFigure.Ellipse(Number(element, "cx", 0), Number(element, "cy", 0), r, r) };
                    }
                    default:
                        throw new FormatException($"<{element.Name.LocalName}> is not read");
                }
            }

            private static void Allow(XElement element, params string[] names)
            {
                foreach (var attribute in element.Attributes())
                {
                    if (attribute.IsNamespaceDeclaration) continue;
                    if (attribute.Name.Namespace != XNamespace.None || Array.IndexOf(names, attribute.Name.LocalName) < 0)
                        throw new FormatException($"{attribute.Name.LocalName}=\"{attribute.Value}\" on <{element.Name.LocalName}> is not read");
                }
            }

            private static string Required(XElement element, string name) =>
                (string?)element.Attribute(name) ?? throw new FormatException($"<{element.Name.LocalName}> needs {name}");

            private static string Choice(string value, params string[] allowed) =>
                Array.IndexOf(allowed, value) >= 0 ? value : throw new FormatException($"{value} is not one of {string.Join(", ", allowed)}");

            private static double Number(XElement element, string name, double otherwise)
            {
                var value = (string?)element.Attribute(name);
                if (value == null) return otherwise;
                var numbers = Numbers(value);
                if (numbers.Count != 1) throw new FormatException($"{name}=\"{value}\" is not a number");
                return numbers[0];
            }

            private static IReadOnlyList<double> Numbers(string text)
            {
                var numbers = new List<double>();
                foreach (var part in text.Split(new[] { ' ', ',', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (!double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
                        throw new FormatException($"{part} is not a number");
                    numbers.Add(number);
                }
                return numbers;
            }

            /// <summary>#RRGGBB or #RGB, as ARGB.</summary>
            private static uint Color(string value)
            {
                var hex = value.StartsWith("#", StringComparison.Ordinal) ? value.Substring(1) : "";
                if (hex.Length == 3) hex = string.Concat(hex.Select(digit => $"{digit}{digit}"));
                if (hex.Length != 6 || !uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
                    throw new FormatException($"the colour {value} is not read");
                return 0xFF000000 | rgb;
            }

            private static uint WithOpacity(uint argb, double opacity)
            {
                var alpha = (uint)Math.Round(Math.Max(0, Math.Min(1, opacity)) * 255);
                return (alpha << 24) | (argb & 0xFFFFFF);
            }
        }
    }

    public sealed class SvgShape
    {
        public SvgShape(IReadOnlyList<SvgFigure> figures, bool isEvenOdd, SvgPaint fill, double fillOpacity, SvgPaint stroke,
            double strokeWidth, string lineCap, string lineJoin, IReadOnlyList<IReadOnlyList<SvgFigure>> clips)
        {
            Figures = figures;
            IsEvenOdd = isEvenOdd;
            Fill = fill;
            FillOpacity = fillOpacity;
            Stroke = stroke;
            StrokeWidth = strokeWidth;
            LineCap = lineCap;
            LineJoin = lineJoin;
            Clips = clips;
        }

        public IReadOnlyList<SvgFigure> Figures { get; }
        public bool IsEvenOdd { get; }
        public SvgPaint Fill { get; }
        public double FillOpacity { get; }
        public SvgPaint Stroke { get; }
        public double StrokeWidth { get; }
        /// <summary>butt, round or square.</summary>
        public string LineCap { get; }
        /// <summary>miter, round or bevel.</summary>
        public string LineJoin { get; }
        /// <summary>The shape is seen only inside all of these, each a clip path of its own or of a group around it.</summary>
        public IReadOnlyList<IReadOnlyList<SvgFigure>> Clips { get; }
    }

    public enum SvgPaintKind
    {
        None,
        Color,
        /// <summary>The colour that the one who draws gives: black or white like the other icons next to the clock.</summary>
        Current,
        Linear,
        Radial,
    }

    /// <summary>A colour or a gradient. Gradients are in the units of the bounding box of the shape, as SVG has them by
    /// default and as WPF draws them by default.</summary>
    public sealed class SvgPaint
    {
        public static readonly SvgPaint None = new SvgPaint(SvgPaintKind.None, 0, new SvgStop[0], new double[0]);
        public static readonly SvgPaint Current = new SvgPaint(SvgPaintKind.Current, 0, new SvgStop[0], new double[0]);

        private SvgPaint(SvgPaintKind kind, uint argb, IReadOnlyList<SvgStop> stops, IReadOnlyList<double> geometry)
        {
            Kind = kind;
            Argb = argb;
            Stops = stops;
            Geometry = geometry;
        }

        public static SvgPaint Plain(uint argb) => new SvgPaint(SvgPaintKind.Color, argb, new SvgStop[0], new double[0]);

        public static SvgPaint Linear(double x1, double y1, double x2, double y2, IReadOnlyList<SvgStop> stops) =>
            new SvgPaint(SvgPaintKind.Linear, 0, stops, new[] { x1, y1, x2, y2 });

        public static SvgPaint Radial(double cx, double cy, double r, IReadOnlyList<SvgStop> stops) =>
            new SvgPaint(SvgPaintKind.Radial, 0, stops, new[] { cx, cy, r });

        public SvgPaintKind Kind { get; }

        /// <summary>For <see cref="SvgPaintKind.Color"/>.</summary>
        public uint Argb { get; }

        public IReadOnlyList<SvgStop> Stops { get; }

        /// <summary>x1, y1, x2, y2 of a linear gradient; cx, cy, r of a radial one.</summary>
        public IReadOnlyList<double> Geometry { get; }
    }

    public sealed class SvgStop
    {
        public SvgStop(double offset, uint argb)
        {
            Offset = offset;
            Argb = argb;
        }

        public double Offset { get; }
        public uint Argb { get; }
    }

    /// <summary>One closed or open line of a path, from its start through its segments.</summary>
    public sealed class SvgFigure
    {
        public SvgFigure(double startX, double startY, IReadOnlyList<SvgSegment> segments, bool isClosed)
        {
            StartX = startX;
            StartY = startY;
            Segments = segments;
            IsClosed = isClosed;
        }

        public double StartX { get; }
        public double StartY { get; }
        public IReadOnlyList<SvgSegment> Segments { get; }
        public bool IsClosed { get; }

        public static SvgFigure Rectangle(double x, double y, double width, double height, double rx, double ry)
        {
            if (rx <= 0 || ry <= 0)
            {
                return new SvgFigure(x, y, new SvgSegment[]
                {
                    SvgSegment.Line(x + width, y), SvgSegment.Line(x + width, y + height), SvgSegment.Line(x, y + height),
                }, true);
            }
            return new SvgFigure(x + rx, y, new[]
            {
                SvgSegment.Line(x + width - rx, y),
                SvgSegment.Arc(rx, ry, 0, false, true, x + width, y + ry),
                SvgSegment.Line(x + width, y + height - ry),
                SvgSegment.Arc(rx, ry, 0, false, true, x + width - rx, y + height),
                SvgSegment.Line(x + rx, y + height),
                SvgSegment.Arc(rx, ry, 0, false, true, x, y + height - ry),
                SvgSegment.Line(x, y + ry),
                SvgSegment.Arc(rx, ry, 0, false, true, x + rx, y),
            }, true);
        }

        public static SvgFigure Ellipse(double cx, double cy, double rx, double ry)
        {
            if (!(rx > 0 && ry > 0)) throw new FormatException("an ellipse needs its radii");
            return new SvgFigure(cx - rx, cy, new[]
            {
                SvgSegment.Arc(rx, ry, 0, false, true, cx + rx, cy),
                SvgSegment.Arc(rx, ry, 0, false, true, cx - rx, cy),
            }, true);
        }
    }

    public enum SvgSegmentKind
    {
        Line,
        Cubic,
        Arc,
    }

    /// <summary>A straight line, a cubic Bézier curve or an arc of an ellipse, ending at X, Y.</summary>
    public sealed class SvgSegment
    {
        private SvgSegment(SvgSegmentKind kind, double x, double y, double[] values, bool isLargeArc, bool isClockwise)
        {
            Kind = kind;
            X = x;
            Y = y;
            Values = values;
            IsLargeArc = isLargeArc;
            IsClockwise = isClockwise;
        }

        public static SvgSegment Line(double x, double y) => new SvgSegment(SvgSegmentKind.Line, x, y, new double[0], false, false);

        public static SvgSegment Cubic(double x1, double y1, double x2, double y2, double x, double y) =>
            new SvgSegment(SvgSegmentKind.Cubic, x, y, new[] { x1, y1, x2, y2 }, false, false);

        /// <param name="isClockwise">The sweep flag of SVG: 1 turns clockwise on the screen, where y grows downwards.</param>
        public static SvgSegment Arc(double rx, double ry, double rotation, bool isLargeArc, bool isClockwise, double x, double y) =>
            new SvgSegment(SvgSegmentKind.Arc, x, y, new[] { rx, ry, rotation }, isLargeArc, isClockwise);

        public SvgSegmentKind Kind { get; }
        public double X { get; }
        public double Y { get; }

        /// <summary>x1, y1, x2, y2 of a cubic curve; rx, ry, rotation of an arc.</summary>
        public IReadOnlyList<double> Values { get; }

        public bool IsLargeArc { get; }
        public bool IsClockwise { get; }
    }

    /// <summary>The d attribute of a path, with absolute commands only: M, L, H, V, C, A and Z.</summary>
    public static class SvgPath
    {
        public static IReadOnlyList<SvgFigure> Parse(string data)
        {
            var tokens = new Tokens(data);
            var figures = new List<SvgFigure>();
            List<SvgSegment>? segments = null;
            double startX = 0, startY = 0, x = 0, y = 0;
            void Finish(bool closed)
            {
                if (segments != null) figures.Add(new SvgFigure(startX, startY, segments, closed));
                segments = null;
            }
            List<SvgSegment> Current() => segments ?? throw new FormatException("a path must start with M");

            var command = tokens.NextCommand() ?? throw new FormatException("an empty path");
            while (true)
            {
                switch (command)
                {
                    case 'M':
                        Finish(false);
                        x = startX = tokens.Number();
                        y = startY = tokens.Number();
                        segments = new List<SvgSegment>();
                        // Further pairs after M are lines.
                        command = 'L';
                        break;
                    case 'L':
                        x = tokens.Number();
                        y = tokens.Number();
                        Current().Add(SvgSegment.Line(x, y));
                        break;
                    case 'H':
                        x = tokens.Number();
                        Current().Add(SvgSegment.Line(x, y));
                        break;
                    case 'V':
                        y = tokens.Number();
                        Current().Add(SvgSegment.Line(x, y));
                        break;
                    case 'C':
                    {
                        var x1 = tokens.Number();
                        var y1 = tokens.Number();
                        var x2 = tokens.Number();
                        var y2 = tokens.Number();
                        x = tokens.Number();
                        y = tokens.Number();
                        Current().Add(SvgSegment.Cubic(x1, y1, x2, y2, x, y));
                        break;
                    }
                    case 'A':
                    {
                        var rx = tokens.Number();
                        var ry = tokens.Number();
                        var rotation = tokens.Number();
                        var large = tokens.Flag();
                        var sweep = tokens.Flag();
                        x = tokens.Number();
                        y = tokens.Number();
                        Current().Add(SvgSegment.Arc(rx, ry, rotation, large, sweep, x, y));
                        break;
                    }
                    case 'Z':
                        Current();
                        Finish(true);
                        x = startX;
                        y = startY;
                        break;
                    default:
                        throw new FormatException($"the command {command} is not read: only absolute M, L, H, V, C, A and Z");
                }
                if (tokens.AtEnd)
                {
                    Finish(false);
                    return figures;
                }
                // Without a new letter the last command goes on, as SVG has it; after Z a letter must come.
                if (tokens.NextCommand() is char next) command = next;
                else if (command == 'Z') throw new FormatException("numbers after Z");
            }
        }

        private sealed class Tokens
        {
            private readonly string text;
            private int at;

            public Tokens(string text)
            {
                this.text = text;
            }

            public bool AtEnd
            {
                get
                {
                    SkipSpaces();
                    return at >= text.Length;
                }
            }

            /// <summary>The letter of a command if one comes next.</summary>
            public char? NextCommand()
            {
                SkipSpaces();
                if (at < text.Length && char.IsLetter(text[at]) && text[at] != 'e' && text[at] != 'E') return text[at++];
                return null;
            }

            public double Number()
            {
                SkipSpaces();
                var start = at;
                if (at < text.Length && (text[at] == '-' || text[at] == '+')) at++;
                // A second point starts the next number: 0.5.25 is 0.5 and 0.25.
                var hasPoint = false;
                while (at < text.Length && (char.IsDigit(text[at]) || (text[at] == '.' && !hasPoint)))
                {
                    if (text[at] == '.') hasPoint = true;
                    at++;
                }
                if (at < text.Length && (text[at] == 'e' || text[at] == 'E'))
                {
                    at++;
                    if (at < text.Length && (text[at] == '-' || text[at] == '+')) at++;
                    while (at < text.Length && char.IsDigit(text[at])) at++;
                }
                var part = text.Substring(start, at - start);
                if (!double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
                    throw new FormatException($"a number is missing at {start} of the path");
                return number;
            }

            public bool Flag()
            {
                var value = Number();
                if (value != 0 && value != 1) throw new FormatException("an arc flag is 0 or 1");
                return value == 1;
            }

            private void SkipSpaces()
            {
                while (at < text.Length && (char.IsWhiteSpace(text[at]) || text[at] == ',')) at++;
            }
        }
    }
}
