//! How shapes become pixels. Rust only: in C# WPF draws them.

mod common;

use tysha_core::menu_placement::Area;
use tysha_core::pictures;
use tysha_core::raster::{Ink, Pixels};
use tysha_core::svg::{LineJoin, Paint, Picture, Segment, Stop};

const HEAD: &str = "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\">";

/// A picture of 10 by 10 units, drawn at some pixels for a unit.
fn drawn(inside: &str, scale: usize) -> Pixels {
    let picture = Picture::parse(&format!("{HEAD}{inside}</svg>")).unwrap();
    let mut pixels = Pixels::new(10 * scale, 10 * scale);
    let size = (10 * scale) as f64;
    pixels.picture(&picture, Area::new(0.0, 0.0, size, size), 0xFF00FF00, None);
    pixels
}

fn at(pixels: &Pixels, x: usize, y: usize) -> u32 {
    pixels.argb[y * pixels.width + x]
}

/// The sum of the opacity, in pixels.
fn area(pixels: &Pixels) -> f64 {
    pixels.argb.iter().map(|argb| f64::from(argb >> 24) / 255.0).sum()
}

#[test]
fn a_rectangle_covers_its_pixels_exactly() {
    let pixels = drawn("<rect x=\"2\" y=\"3\" width=\"4.5\" height=\"2\" fill=\"#102030\"/>", 1);
    assert_eq!(at(&pixels, 2, 3), 0xFF102030);
    assert_eq!(at(&pixels, 5, 4), 0xFF102030);
    // Half of a pixel, with the colour multiplied by the opacity.
    assert_eq!(at(&pixels, 6, 3), 0x80081018);
    assert_eq!([at(&pixels, 1, 3), at(&pixels, 2, 2), at(&pixels, 2, 5), at(&pixels, 7, 3)], [0; 4]);
}

#[test]
fn circles_ellipses_and_arcs_have_their_area() {
    let pi = std::f64::consts::PI;
    for (shape, expected) in [
        ("<circle cx=\"5\" cy=\"5\" r=\"4\"/>", 16.0 * pi),
        ("<ellipse cx=\"5\" cy=\"5\" rx=\"4\" ry=\"2\"/>", 8.0 * pi),
        ("<rect x=\"1\" y=\"1\" width=\"8\" height=\"8\" rx=\"2\"/>", 64.0 - (4.0 - pi) * 4.0),
        // The smaller part of a circle, and the larger one.
        ("<path d=\"M1 5 A4 4 0 0 1 5 1 L5 5 Z\"/>", 4.0 * pi),
        ("<path d=\"M1 5 A4 4 0 1 0 5 1 L5 5 Z\"/>", 12.0 * pi),
        // An ellipse on its side.
        ("<path d=\"M5 1 A4 2 90 0 1 5 9 A4 2 90 0 1 5 1 Z\"/>", 8.0 * pi),
    ] {
        let found = area(&drawn(shape, 10)) / 100.0;
        assert!((found - expected).abs() < expected * 0.01, "{shape}: {found} instead of {expected}");
    }
}

#[test]
fn a_hole_depends_on_the_rule() {
    // Both squares turn the same way round.
    let path = "d=\"M1 1 H9 V9 H1 Z M3 3 H7 V7 H3 Z\"";
    assert_eq!(area(&drawn(&format!("<path {path}/>"), 1)), 64.0);
    assert_eq!(area(&drawn(&format!("<path {path} fill-rule=\"evenodd\"/>"), 1)), 64.0 - 16.0);
    // The inner one turns the other way: a hole by both rules.
    assert_eq!(area(&drawn("<path d=\"M1 1 H9 V9 H1 Z M3 3 V7 H7 V3 Z\"/>", 1)), 64.0 - 16.0);
}

#[test]
fn a_stroke_has_its_width_and_its_ends() {
    let pi = std::f64::consts::PI;
    let line = "<path d=\"M3 5 L7 5\" fill=\"none\" stroke=\"#000\" stroke-width=\"2\"";
    for (cap, expected) in [("butt", 8.0), ("square", 12.0), ("round", 8.0 + pi)] {
        let found = area(&drawn(&format!("{line} stroke-linecap=\"{cap}\"/>"), 10)) / 100.0;
        assert!((found - expected).abs() < 0.05, "{cap}: {found} instead of {expected}");
    }
    // Lines that cross are one shape: nothing is drawn twice or left out where they do.
    let cross = "<path d=\"M1 5 L9 5 M5 1 L5 9\" fill=\"none\" stroke=\"#000\" stroke-width=\"2\"/>";
    assert_eq!(at(&drawn(cross, 1), 5, 5), 0xFF000000);
    assert!((area(&drawn(cross, 10)) / 100.0 - 28.0).abs() < 0.05);
}

/// The outline of a stroke makes every corner round. A picture that asks for another corner would be drawn wrong in silence.
#[test]
fn no_picture_has_a_sharp_corner_in_a_stroke() {
    for name in pictures::names() {
        for shape in pictures::read(name).unwrap().shapes {
            if shape.stroke == Paint::None || shape.line_join == LineJoin::Round {
                continue;
            }
            for figure in shape.figures {
                assert!(!figure.is_closed, "{name}: a closed line needs round corners");
                let mut from = figure.start;
                let mut last: Option<(f64, f64)> = None;
                for segment in figure.segments {
                    let to = segment.to();
                    let (first, end) = match segment {
                        Segment::Cubic { control1, control2, .. } => (toward(from, control1), toward(control2, to)),
                        Segment::Line { .. } => (toward(from, to), toward(from, to)),
                        // The arcs in such lines are half circles that go on from an upright line.
                        Segment::Arc { .. } => ((0.0, -1.0), (0.0, 1.0)),
                    };
                    if let Some(last) = last {
                        assert!(last.0 * first.0 + last.1 * first.1 > 0.98, "{name}: a corner at {from:?}");
                    }
                    (from, last) = (to, Some(end));
                }
            }
        }
    }
}

fn toward(a: (f64, f64), b: (f64, f64)) -> (f64, f64) {
    let length = (b.0 - a.0).hypot(b.1 - a.1);
    ((b.0 - a.0) / length, (b.1 - a.1) / length)
}

#[test]
fn gradients_clips_and_current_colour() {
    let gradient = "<defs><linearGradient id=\"g\" x1=\"0\" y1=\"0\" x2=\"0\" y2=\"1\"><stop offset=\"0\" stop-color=\"#000000\"/>\
                    <stop offset=\"1\" stop-color=\"#FFFFFF\"/></linearGradient>\
                    <clipPath id=\"c\"><rect x=\"0\" y=\"0\" width=\"5\" height=\"10\"/></clipPath></defs>";
    let pixels = drawn(&format!("{gradient}<g clip-path=\"url(#c)\"><rect width=\"10\" height=\"10\" fill=\"url(#g)\"/></g>"), 1);
    assert_eq!(at(&pixels, 0, 0), 0xFF0D0D0D);
    assert_eq!(at(&pixels, 4, 9), 0xFFF2F2F2);
    assert_eq!(at(&pixels, 5, 5), 0);
    // Half see-through over nothing.
    let current = drawn("<rect width=\"10\" height=\"10\" fill=\"currentColor\" fill-opacity=\"0.5\"/>", 1);
    assert_eq!(at(&current, 5, 5), 0x80008000);
}

#[test]
fn a_gradient_stays_the_same_beyond_its_ends() {
    let stops = [Stop { offset: 0.25, argb: 0xFF101010 }, Stop { offset: 0.75, argb: 0xFF202020 }];
    let mut pixels = Pixels::new(8, 1);
    let everything = pixels.rounded(Area::new(0.0, 0.0, 8.0, 1.0), 0.0);
    pixels.fill(&everything, &Ink::Linear { from: (0.0, 0.0), to: (8.0, 0.0), stops: &stops }, 1.0);
    assert_eq!((at(&pixels, 0, 0), at(&pixels, 1, 0), at(&pixels, 7, 0)), (0xFF101010, 0xFF101010, 0xFF202020));
}

/// A picture may stick out of its place, and a place out of the window: nothing is drawn there, and nothing fails.
#[test]
fn what_is_outside_is_left_out() {
    let picture = pictures::read("cat-active").unwrap();
    for place in [
        Area::new(-30.0, -30.0, 10.0, 10.0),
        Area::new(15.0, 15.0, 90.0, 90.0),
        Area::new(50.0, 50.0, 90.0, 90.0),
        Area::new(-90.0, -90.0, -50.0, -50.0),
        Area::new(5.0, 5.0, 5.0, 5.0),
    ] {
        Pixels::new(20, 20).picture(&picture, place, 0, None);
    }
}

#[test]
fn a_shadow_is_soft_and_darkest_inside() {
    let mut pixels = Pixels::new(100, 100);
    pixels.shadow(Area::new(30.0, 30.0, 70.0, 70.0), 8.0, 10.0, 0.3);
    let alpha = |x: usize, y: usize| at(&pixels, x, y) >> 24;
    assert!((76..=77).contains(&alpha(50, 50)), "{} in the middle", alpha(50, 50));
    assert!((36..=43).contains(&alpha(30, 50)), "{} at the edge", alpha(30, 50));
    assert_eq!(alpha(15, 50), 0);
    assert!(alpha(30, 30) < alpha(30, 50), "the corner is lighter than the side");
    for x in 15..50 {
        assert!(alpha(x, 50) <= alpha(x + 1, 50), "at {x}");
    }
}
