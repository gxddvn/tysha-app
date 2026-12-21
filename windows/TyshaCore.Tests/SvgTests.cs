using System;
using System.Linq;
using TyshaCore;
using Xunit;

namespace TyshaCore.Tests
{
    /// <summary>The small SVG reader of Windows: only what the pictures of Tysha use, and a clear failure for anything else,
    /// so that a new picture cannot be drawn wrong in silence. Windows only: the Mac reads SVG with macOS itself.</summary>
    public class SvgTests
    {
        private const string Head = "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 24 16\" width=\"24\" height=\"16\">";

        /// <summary>Without a fill a shape is black, as SVG has it.</summary>
        [Fact]
        public void APathWithoutAFillIsBlack()
        {
            var shape = SvgPicture.Parse(Head + "<path d=\"M0 0 L24 16 L0 16 Z\"/></svg>").Shapes[0];
            Assert.Equal(SvgPaintKind.Color, shape.Fill.Kind);
            Assert.Equal(0xFF000000u, shape.Fill.Argb);
            Assert.Equal(SvgPaintKind.None, shape.Stroke.Kind);
        }

        [Fact]
        public void TheViewBoxIsThePicture()
        {
            var picture = SvgPicture.Parse(Head + "<path d=\"M0 0 L24 16\" fill=\"none\" stroke=\"#000\"/></svg>");
            Assert.Equal((0.0, 0.0, 24.0, 16.0), (picture.X, picture.Y, picture.Width, picture.Height));
            Assert.Single(picture.Shapes);
            Assert.Equal(SvgPaintKind.None, picture.Shapes[0].Fill.Kind);
            Assert.Equal(0xFF000000u, picture.Shapes[0].Stroke.Argb);
        }

        [Fact]
        public void APathHasItsLinesCurvesAndArcs()
        {
            var figures = SvgPath.Parse("M1 2 L3 4 5 6 H7 V8 C1 2 3 4 5 6 A2 3 0 1 0 9 10 Z M0 0 L1 1");
            Assert.Equal(2, figures.Count);
            var first = figures[0];
            Assert.Equal((1.0, 2.0), (first.StartX, first.StartY));
            Assert.True(first.IsClosed);
            Assert.False(figures[1].IsClosed);
            Assert.Equal(
                new[] { SvgSegmentKind.Line, SvgSegmentKind.Line, SvgSegmentKind.Line, SvgSegmentKind.Line, SvgSegmentKind.Cubic, SvgSegmentKind.Arc },
                first.Segments.Select(segment => segment.Kind).ToArray());
            // H and V keep the other coordinate.
            Assert.Equal((7.0, 6.0), (first.Segments[2].X, first.Segments[2].Y));
            Assert.Equal((7.0, 8.0), (first.Segments[3].X, first.Segments[3].Y));
            var arc = first.Segments[5];
            Assert.True(arc.IsLargeArc);
            Assert.False(arc.IsClockwise);
            Assert.Equal((9.0, 10.0), (arc.X, arc.Y));
        }

        [Fact]
        public void NumbersMayBeWrittenTogether()
        {
            var figures = SvgPath.Parse("M1.5-2.5L.5.25,3e1 4");
            Assert.Equal((1.5, -2.5), (figures[0].StartX, figures[0].StartY));
            Assert.Equal((0.5, 0.25), (figures[0].Segments[0].X, figures[0].Segments[0].Y));
            Assert.Equal((30.0, 4.0), (figures[0].Segments[1].X, figures[0].Segments[1].Y));
        }

        [Fact]
        public void ColoursGradientsAndClipsAreRead()
        {
            var picture = SvgPicture.Parse(Head
                + "<defs><linearGradient id=\"g\" x1=\"0\" y1=\"0\" x2=\"0\" y2=\"1\">"
                + "<stop offset=\"0\" stop-color=\"#FFF\"/><stop offset=\"1\" stop-color=\"#102030\" stop-opacity=\"0.5\"/></linearGradient>"
                + "<clipPath id=\"c\"><rect x=\"0\" y=\"0\" width=\"10\" height=\"10\" rx=\"2\"/></clipPath></defs>"
                + "<g clip-path=\"url(#c)\"><rect width=\"24\" height=\"16\" fill=\"url(#g)\"/>"
                + "<circle cx=\"5\" cy=\"5\" r=\"2\" fill=\"currentColor\" fill-opacity=\"0.5\" fill-rule=\"evenodd\"/></g></svg>");
            Assert.Equal(2, picture.Shapes.Count);
            var gradient = picture.Shapes[0].Fill;
            Assert.Equal(SvgPaintKind.Linear, gradient.Kind);
            Assert.Equal(new[] { 0xFFFFFFFFu, 0x80102030u }, gradient.Stops.Select(stop => stop.Argb).ToArray());
            Assert.Single(picture.Shapes[0].Clips);
            var dot = picture.Shapes[1];
            Assert.Equal(SvgPaintKind.Current, dot.Fill.Kind);
            Assert.Equal(0.5, dot.FillOpacity);
            Assert.True(dot.IsEvenOdd);
        }

        [Theory]
        [InlineData("<text>Hi</text>")]
        [InlineData("<path d=\"M0 0 l1 1\" fill=\"#000\"/>")]
        [InlineData("<path d=\"M0 0 Q1 1 2 2\" fill=\"#000\"/>")]
        [InlineData("<path d=\"M0 0 L1 1\" fill=\"red\"/>")]
        [InlineData("<path d=\"M0 0 L1 1\" fill=\"#000\" filter=\"url(#f)\"/>")]
        [InlineData("<path d=\"M0 0 L1 1\" fill=\"#000\" transform=\"scale(2)\"/>")]
        [InlineData("<rect width=\"1\" height=\"1\" fill=\"url(#missing)\"/>")]
        [InlineData("<defs><linearGradient id=\"g\" gradientUnits=\"userSpaceOnUse\"/></defs>")]
        public void AnythingElseFailsClearly(string shape)
        {
            Assert.Throws<FormatException>(() => SvgPicture.Parse(Head + shape + "</svg>"));
        }

        [Fact]
        public void ADocumentTypeIsRefused()
        {
            Assert.ThrowsAny<Exception>(() => SvgPicture.Parse("<!DOCTYPE svg [<!ENTITY x \"y\">]>" + Head + "</svg>"));
        }
    }
}
