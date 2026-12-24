//! The small SVG reader: only what the pictures of Tysha use, and a clear failure for anything else, so that a new picture
//! cannot be drawn wrong in silence. The twin of SvgTests.cs.

use tysha_core::svg::{Paint, Picture, Segment, parse_path};

const HEAD: &str = "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 24 16\" width=\"24\" height=\"16\">";

fn picture(inside: &str) -> Picture {
    Picture::parse(&format!("{HEAD}{inside}</svg>")).unwrap()
}

/// Without a fill a shape is black, as SVG has it.
#[test]
fn a_path_without_a_fill_is_black() {
    let shape = &picture("<path d=\"M0 0 L24 16 L0 16 Z\"/>").shapes[0];
    assert_eq!(shape.fill, Paint::Color(0xFF000000));
    assert_eq!(shape.stroke, Paint::None);
}

#[test]
fn the_view_box_is_the_picture() {
    let picture = picture("<path d=\"M0 0 L24 16\" fill=\"none\" stroke=\"#000\"/>");
    assert_eq!((picture.x, picture.y, picture.width, picture.height), (0.0, 0.0, 24.0, 16.0));
    assert_eq!(picture.shapes.len(), 1);
    assert_eq!(picture.shapes[0].fill, Paint::None);
    assert_eq!(picture.shapes[0].stroke, Paint::Color(0xFF000000));
}

#[test]
fn a_path_has_its_lines_curves_and_arcs() {
    let figures = parse_path("M1 2 L3 4 5 6 H7 V8 C1 2 3 4 5 6 A2 3 0 1 0 9 10 Z M0 0 L1 1").unwrap();
    assert_eq!(figures.len(), 2);
    let first = &figures[0];
    assert_eq!(first.start, (1.0, 2.0));
    assert!(first.is_closed);
    assert!(!figures[1].is_closed);
    assert_eq!(
        first.segments,
        [
            Segment::Line { to: (3.0, 4.0) },
            Segment::Line { to: (5.0, 6.0) },
            // H and V keep the other coordinate.
            Segment::Line { to: (7.0, 6.0) },
            Segment::Line { to: (7.0, 8.0) },
            Segment::Cubic { control1: (1.0, 2.0), control2: (3.0, 4.0), to: (5.0, 6.0) },
            Segment::Arc { radii: (2.0, 3.0), rotation: 0.0, is_large: true, is_clockwise: false, to: (9.0, 10.0) },
        ]
    );
}

#[test]
fn numbers_may_be_written_together() {
    let figures = parse_path("M1.5-2.5L.5.25,3e1 4").unwrap();
    assert_eq!(figures[0].start, (1.5, -2.5));
    assert_eq!(figures[0].segments, [Segment::Line { to: (0.5, 0.25) }, Segment::Line { to: (30.0, 4.0) }]);
}

#[test]
fn colours_gradients_and_clips_are_read() {
    let picture = picture(
        "<defs><linearGradient id=\"g\" x1=\"0\" y1=\"0\" x2=\"0\" y2=\"1\">\
         <stop offset=\"0\" stop-color=\"#FFF\"/><stop offset=\"1\" stop-color=\"#102030\" stop-opacity=\"0.5\"/></linearGradient>\
         <clipPath id=\"c\"><rect x=\"0\" y=\"0\" width=\"10\" height=\"10\" rx=\"2\"/></clipPath></defs>\
         <g clip-path=\"url(#c)\"><rect width=\"24\" height=\"16\" fill=\"url(#g)\"/>\
         <circle cx=\"5\" cy=\"5\" r=\"2\" fill=\"currentColor\" fill-opacity=\"0.5\" fill-rule=\"evenodd\"/></g>",
    );
    assert_eq!(picture.shapes.len(), 2);
    let Paint::Linear { stops, .. } = &picture.shapes[0].fill else { panic!("{:?}", picture.shapes[0].fill) };
    assert_eq!(stops.iter().map(|stop| stop.argb).collect::<Vec<_>>(), [0xFFFFFFFF, 0x80102030]);
    assert_eq!(picture.shapes[0].clips.len(), 1);
    let dot = &picture.shapes[1];
    assert_eq!(dot.fill, Paint::Current);
    assert_eq!(dot.fill_opacity, 0.5);
    assert!(dot.is_even_odd);
}

#[test]
fn anything_else_fails_clearly() {
    for shape in [
        "<text>Hi</text>",
        "<path d=\"M0 0 l1 1\" fill=\"#000\"/>",
        "<path d=\"M0 0 Q1 1 2 2\" fill=\"#000\"/>",
        "<path d=\"M0 0 L1 1\" fill=\"red\"/>",
        "<path d=\"M0 0 L1 1\" fill=\"#000\" filter=\"url(#f)\"/>",
        "<path d=\"M0 0 L1 1\" fill=\"#000\" transform=\"scale(2)\"/>",
        "<rect width=\"1\" height=\"1\" fill=\"url(#missing)\"/>",
        "<defs><linearGradient id=\"g\" gradientUnits=\"userSpaceOnUse\"/></defs>",
    ] {
        assert!(Picture::parse(&format!("{HEAD}{shape}</svg>")).is_err(), "{shape}");
    }
}

#[test]
fn a_document_type_is_refused() {
    assert!(Picture::parse(&format!("<!DOCTYPE svg [<!ENTITY x \"y\">]>{HEAD}</svg>")).is_err());
}

/// Rust only: here the reader of XML is our own too.
#[test]
fn a_damaged_file_fails_and_never_panics() {
    let whole = format!("<?xml version=\"1.0\"?><!-- a note -->\n{HEAD}<g><path d='M0 0 L1 1'/></g>\n</svg>\n");
    assert_eq!(Picture::parse(&whole).unwrap().shapes.len(), 1);
    let end = whole.trim_end().len();
    for (cut, _) in whole.char_indices().filter(|(cut, _)| *cut < end) {
        assert!(Picture::parse(&whole[..cut]).is_err(), "cut at {cut}");
    }
    for text in ["<svg a=\"1\" a=\"2\"/>", "<svg></g>", "<svg/><svg/>", "<svg a=1/>", "<svg a=\"&lt;\"/>", "plain text"] {
        assert!(Picture::parse(text).is_err(), "{text}");
    }
}
