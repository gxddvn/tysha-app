//! A picture read from SVG: the cats of Resources/*.svg, which the Mac draws as they are, and the signs of
//! windows/Tysha/Images. Tysha reads them itself, and the files stay the only source of the pictures. The same as Svg.cs.
//!
//! Only the part of SVG that these files use is read: shapes, fills and strokes, gradients and clip paths. Anything else is
//! an error, not a picture drawn wrong: the tests read every file, so a new SVG that needs more fails on the Mac already.
//! Rectangles, circles and ellipses become paths, so whoever draws needs only paths.

use std::collections::HashMap;
use std::rc::Rc;

/// Why a text is not a picture for Tysha.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct SvgError(pub String);

type Read<T> = Result<T, SvgError>;

fn fail<T>(why: impl Into<String>) -> Read<T> {
    Err(SvgError(why.into()))
}

#[derive(Clone, Debug)]
pub struct Picture {
    /// The viewBox: the part of the plane that is the picture.
    pub x: f64,
    pub y: f64,
    pub width: f64,
    pub height: f64,
    /// In the order of drawing.
    pub shapes: Vec<Shape>,
}

#[derive(Clone, Debug)]
pub struct Shape {
    pub figures: Vec<Figure>,
    pub is_even_odd: bool,
    pub fill: Paint,
    pub fill_opacity: f64,
    pub stroke: Paint,
    pub stroke_width: f64,
    pub line_cap: LineCap,
    pub line_join: LineJoin,
    /// The shape is seen only inside all of these, each a clip path of its own or of a group around it.
    pub clips: Vec<Rc<Vec<Figure>>>,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum LineCap {
    Butt,
    Round,
    Square,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum LineJoin {
    Miter,
    Round,
    Bevel,
}

/// A colour or a gradient. Gradients are in the units of the bounding box of the shape, as SVG has them by default.
#[derive(Clone, Debug, PartialEq)]
pub enum Paint {
    None,
    Color(u32),
    /// The colour that the one who draws gives: black or white like the other icons next to the clock.
    Current,
    Linear {
        from: (f64, f64),
        to: (f64, f64),
        stops: Vec<Stop>,
    },
    Radial {
        center: (f64, f64),
        radius: f64,
        stops: Vec<Stop>,
    },
}

#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Stop {
    pub offset: f64,
    pub argb: u32,
}

/// One closed or open line of a path, from its start through its segments.
#[derive(Clone, Debug, PartialEq)]
pub struct Figure {
    pub start: (f64, f64),
    pub segments: Vec<Segment>,
    pub is_closed: bool,
}

/// A straight line, a cubic Bézier curve or an arc of an ellipse, ending at `to`.
#[derive(Clone, Copy, Debug, PartialEq)]
pub enum Segment {
    Line {
        to: (f64, f64),
    },
    Cubic {
        control1: (f64, f64),
        control2: (f64, f64),
        to: (f64, f64),
    },
    /// `is_clockwise` is the sweep flag of SVG: 1 turns clockwise on the screen, where y grows downwards.
    Arc {
        radii: (f64, f64),
        rotation: f64,
        is_large: bool,
        is_clockwise: bool,
        to: (f64, f64),
    },
}

impl Segment {
    pub fn to(&self) -> (f64, f64) {
        match *self {
            Self::Line { to } | Self::Cubic { to, .. } | Self::Arc { to, .. } => to,
        }
    }
}

impl Figure {
    pub fn rectangle(x: f64, y: f64, width: f64, height: f64, rx: f64, ry: f64) -> Self {
        let line = |x: f64, y: f64| Segment::Line { to: (x, y) };
        let arc =
            |x: f64, y: f64| Segment::Arc { radii: (rx, ry), rotation: 0.0, is_large: false, is_clockwise: true, to: (x, y) };
        let (right, bottom) = (x + width, y + height);
        if rx <= 0.0 || ry <= 0.0 {
            return Self { start: (x, y), segments: vec![line(right, y), line(right, bottom), line(x, bottom)], is_closed: true };
        }
        let segments = vec![
            line(right - rx, y),
            arc(right, y + ry),
            line(right, bottom - ry),
            arc(right - rx, bottom),
            line(x + rx, bottom),
            arc(x, bottom - ry),
            line(x, y + ry),
            arc(x + rx, y),
        ];
        Self { start: (x + rx, y), segments, is_closed: true }
    }

    pub fn ellipse(cx: f64, cy: f64, rx: f64, ry: f64) -> Read<Self> {
        if !(rx > 0.0 && ry > 0.0) {
            return fail("an ellipse needs its radii");
        }
        let arc = |x: f64| Segment::Arc { radii: (rx, ry), rotation: 0.0, is_large: false, is_clockwise: true, to: (x, cy) };
        Ok(Self { start: (cx - rx, cy), segments: vec![arc(cx + rx), arc(cx - rx)], is_closed: true })
    }
}

impl Picture {
    pub fn parse(text: &str) -> Read<Self> {
        Reader::default().read(&Xml::parse(text)?)
    }
}

const PAINT_ATTRIBUTES: [&str; 8] =
    ["fill", "fill-opacity", "fill-rule", "stroke", "stroke-width", "stroke-linecap", "stroke-linejoin", "clip-path"];

#[derive(Default)]
struct Reader {
    paints: HashMap<String, Paint>,
    clips: HashMap<String, Rc<Vec<Figure>>>,
    shapes: Vec<Shape>,
}

impl Reader {
    fn read(mut self, root: &Element) -> Read<Picture> {
        if root.name != "svg" || root.attribute("xmlns") != Some("http://www.w3.org/2000/svg") {
            return fail(format!("the root is <{}>, not <svg> of SVG", root.name));
        }
        root.allow(&[&["xmlns", "viewBox", "width", "height"]])?;
        let numbers = numbers(root.required("viewBox")?)?;
        let [x, y, width, height] = numbers[..] else { return fail("viewBox needs four numbers") };
        if !(width > 0.0 && height > 0.0) {
            return fail("viewBox needs a size");
        }
        // Gradients and clip paths first: a shape may come before the definition it uses.
        for definitions in root.children.iter().filter(|child| child.name == "defs") {
            definitions.allow(&[])?;
            for element in &definitions.children {
                self.define(element)?;
            }
        }
        for element in root.children.iter().filter(|child| child.name != "defs") {
            self.draw(element, &[])?;
        }
        Ok(Picture { x, y, width, height, shapes: self.shapes })
    }

    fn define(&mut self, element: &Element) -> Read<()> {
        let id = element.required("id")?.to_owned();
        match element.name.as_str() {
            "linearGradient" => {
                element.allow(&[&["id", "x1", "y1", "x2", "y2"]])?;
                let from = (element.number("x1", 0.0)?, element.number("y1", 0.0)?);
                let to = (element.number("x2", 1.0)?, element.number("y2", 0.0)?);
                self.paints.insert(id, Paint::Linear { from, to, stops: stops(element)? });
            }
            "radialGradient" => {
                element.allow(&[&["id", "cx", "cy", "r"]])?;
                let center = (element.number("cx", 0.5)?, element.number("cy", 0.5)?);
                self.paints.insert(id, Paint::Radial { center, radius: element.number("r", 0.5)?, stops: stops(element)? });
            }
            "clipPath" => {
                element.allow(&[&["id"]])?;
                let mut figures = Vec::new();
                for child in &element.children {
                    child.allow(&[geometry(&child.name)?])?;
                    figures.extend(shape_figures(child)?);
                }
                self.clips.insert(id, Rc::new(figures));
            }
            other => return fail(format!("<{other}> in <defs> is not read")),
        }
        Ok(())
    }

    fn draw(&mut self, element: &Element, outer: &[Rc<Vec<Figure>>]) -> Read<()> {
        let is_group = element.name == "g";
        if is_group {
            element.allow(&[&["clip-path"]])?;
        } else {
            element.allow(&[geometry(&element.name)?, &PAINT_ATTRIBUTES])?;
        }
        let mut clips = outer.to_vec();
        if let Some(value) = element.attribute("clip-path") {
            match reference(value).and_then(|id| self.clips.get(id)) {
                Some(figures) => clips.push(figures.clone()),
                None => return fail(format!("clip-path {value} names no clipPath")),
            }
        }
        if is_group {
            for child in &element.children {
                self.draw(child, &clips)?;
            }
            return Ok(());
        }
        let is_even_odd = match element.attribute("fill-rule") {
            None | Some("nonzero") => false,
            Some("evenodd") => true,
            Some(other) => return fail(format!("fill-rule {other}")),
        };
        let line_cap = match element.attribute("stroke-linecap") {
            None | Some("butt") => LineCap::Butt,
            Some("round") => LineCap::Round,
            Some("square") => LineCap::Square,
            Some(other) => return fail(format!("stroke-linecap {other}")),
        };
        let line_join = match element.attribute("stroke-linejoin") {
            None | Some("miter") => LineJoin::Miter,
            Some("round") => LineJoin::Round,
            Some("bevel") => LineJoin::Bevel,
            Some(other) => return fail(format!("stroke-linejoin {other}")),
        };
        self.shapes.push(Shape {
            figures: shape_figures(element)?,
            is_even_odd,
            fill: self.paint(element.attribute("fill").unwrap_or("#000000"))?,
            fill_opacity: element.number("fill-opacity", 1.0)?,
            stroke: self.paint(element.attribute("stroke").unwrap_or("none"))?,
            stroke_width: element.number("stroke-width", 1.0)?,
            line_cap,
            line_join,
            clips,
        });
        Ok(())
    }

    fn paint(&self, value: &str) -> Read<Paint> {
        match value {
            "none" => Ok(Paint::None),
            "currentColor" => Ok(Paint::Current),
            _ => match reference(value) {
                Some(id) => self.paints.get(id).cloned().ok_or_else(|| SvgError(format!("{value} names no gradient"))),
                None => Ok(Paint::Color(color(value)?)),
            },
        }
    }
}

fn stops(gradient: &Element) -> Read<Vec<Stop>> {
    let mut stops = Vec::new();
    for stop in &gradient.children {
        if stop.name != "stop" {
            return fail(format!("<{}> in a gradient", stop.name));
        }
        stop.allow(&[&["offset", "stop-color", "stop-opacity"]])?;
        let alpha = (stop.number("stop-opacity", 1.0)?.clamp(0.0, 1.0) * 255.0).round_ties_even() as u32;
        let argb = alpha << 24 | (color(stop.required("stop-color")?)? & 0xFFFFFF);
        stops.push(Stop { offset: stop.number("offset", 0.0)?, argb });
    }
    if stops.len() < 2 { fail("a gradient needs two stops") } else { Ok(stops) }
}

fn reference(value: &str) -> Option<&str> {
    value.strip_prefix("url(#")?.strip_suffix(')')
}

fn geometry(name: &str) -> Read<&'static [&'static str]> {
    match name {
        "path" => Ok(&["d"]),
        "rect" => Ok(&["x", "y", "width", "height", "rx", "ry"]),
        "ellipse" => Ok(&["cx", "cy", "rx", "ry"]),
        "circle" => Ok(&["cx", "cy", "r"]),
        _ => fail(format!("<{name}> is not read")),
    }
}

fn shape_figures(element: &Element) -> Read<Vec<Figure>> {
    let number = |name: &str| element.number(name, 0.0);
    match element.name.as_str() {
        "path" => parse_path(element.required("d")?),
        "rect" => {
            let (width, height) = (number("width")?, number("height")?);
            if !(width > 0.0 && height > 0.0) {
                return fail("a rect needs a width and a height");
            }
            let rx = if element.attribute("rx").is_some() { number("rx")? } else { number("ry")? };
            let ry = if element.attribute("ry").is_some() { number("ry")? } else { rx };
            Ok(vec![Figure::rectangle(number("x")?, number("y")?, width, height, rx.min(width / 2.0), ry.min(height / 2.0))])
        }
        "ellipse" => Ok(vec![Figure::ellipse(number("cx")?, number("cy")?, number("rx")?, number("ry")?)?]),
        "circle" => Ok(vec![Figure::ellipse(number("cx")?, number("cy")?, number("r")?, number("r")?)?]),
        other => fail(format!("<{other}> is not read")),
    }
}

fn numbers(text: &str) -> Read<Vec<f64>> {
    text.split([' ', ',', '\t', '\r', '\n']).filter(|part| !part.is_empty()).map(number).collect()
}

/// Only digits: Rust would also read "inf" and "NaN" as numbers.
fn number(text: &str) -> Read<f64> {
    let is_plain = text.bytes().all(|byte| byte.is_ascii_digit() || b"+-.eE".contains(&byte));
    match text.parse() {
        Ok(number) if is_plain => Ok(number),
        _ => fail(format!("{text:?} is not a number")),
    }
}

/// #RRGGBB or #RGB, as ARGB.
fn color(value: &str) -> Read<u32> {
    let hex = value.strip_prefix('#').unwrap_or("");
    let long = if hex.len() == 3 { hex.chars().flat_map(|digit| [digit, digit]).collect() } else { hex.to_owned() };
    match u32::from_str_radix(&long, 16) {
        Ok(rgb) if long.len() == 6 && !long.starts_with('+') => Ok(0xFF000000 | rgb),
        _ => fail(format!("the colour {value} is not read")),
    }
}

/// The d attribute of a path, with absolute commands only: M, L, H, V, C, A and Z.
pub fn parse_path(data: &str) -> Read<Vec<Figure>> {
    let mut tokens = Tokens { text: data.as_bytes(), at: 0 };
    let mut figures = Vec::new();
    let mut open: Option<Figure> = None;
    let (mut x, mut y) = (0.0, 0.0);
    let Some(mut command) = tokens.next_command() else { return fail("an empty path") };
    loop {
        let segment = match command {
            b'M' => {
                figures.extend(open.take());
                (x, y) = (tokens.number()?, tokens.number()?);
                open = Some(Figure { start: (x, y), segments: Vec::new(), is_closed: false });
                // Further pairs after M are lines.
                command = b'L';
                None
            }
            b'L' => Some(Segment::Line { to: (tokens.number()?, tokens.number()?) }),
            b'H' => Some(Segment::Line { to: (tokens.number()?, y) }),
            b'V' => Some(Segment::Line { to: (x, tokens.number()?) }),
            b'C' => Some(Segment::Cubic {
                control1: (tokens.number()?, tokens.number()?),
                control2: (tokens.number()?, tokens.number()?),
                to: (tokens.number()?, tokens.number()?),
            }),
            b'A' => Some(Segment::Arc {
                radii: (tokens.number()?, tokens.number()?),
                rotation: tokens.number()?,
                is_large: tokens.flag()?,
                is_clockwise: tokens.flag()?,
                to: (tokens.number()?, tokens.number()?),
            }),
            b'Z' => {
                let Some(mut figure) = open.take() else { return fail("a path must start with M") };
                figure.is_closed = true;
                (x, y) = figure.start;
                figures.push(figure);
                None
            }
            other => return fail(format!("the command {} is not read: only absolute M, L, H, V, C, A and Z", other as char)),
        };
        if let Some(segment) = segment {
            let Some(figure) = open.as_mut() else { return fail("a path must start with M") };
            (x, y) = segment.to();
            figure.segments.push(segment);
        }
        if tokens.at_end() {
            figures.extend(open.take());
            return Ok(figures);
        }
        // Without a new letter the last command goes on, as SVG has it; after Z a letter must come.
        match tokens.next_command() {
            Some(next) => command = next,
            None if command == b'Z' => return fail("numbers after Z"),
            None => {}
        }
    }
}

struct Tokens<'a> {
    text: &'a [u8],
    at: usize,
}

impl Tokens<'_> {
    fn peek(&self) -> Option<u8> {
        self.text.get(self.at).copied()
    }

    fn skip(&mut self, skipped: impl Fn(u8) -> bool) {
        while self.peek().is_some_and(&skipped) {
            self.at += 1;
        }
    }

    fn skip_spaces(&mut self) {
        self.skip(|byte| byte.is_ascii_whitespace() || byte == b',');
    }

    fn at_end(&mut self) -> bool {
        self.skip_spaces();
        self.at >= self.text.len()
    }

    /// The letter of a command if one comes next.
    fn next_command(&mut self) -> Option<u8> {
        self.skip_spaces();
        let letter = self.peek().filter(|byte| byte.is_ascii_alphabetic() && !b"eE".contains(byte))?;
        self.at += 1;
        Some(letter)
    }

    fn number(&mut self) -> Read<f64> {
        self.skip_spaces();
        let start = self.at;
        let sign = |byte| byte == b'-' || byte == b'+';
        if self.peek().is_some_and(sign) {
            self.at += 1;
        }
        // A second point starts the next number: 0.5.25 is 0.5 and 0.25.
        self.skip(|byte| byte.is_ascii_digit());
        if self.peek() == Some(b'.') {
            self.at += 1;
            self.skip(|byte| byte.is_ascii_digit());
        }
        if self.peek().is_some_and(|byte| b"eE".contains(&byte)) {
            self.at += 1;
            if self.peek().is_some_and(sign) {
                self.at += 1;
            }
            self.skip(|byte| byte.is_ascii_digit());
        }
        let part = std::str::from_utf8(&self.text[start..self.at]).unwrap_or_default();
        number(part).map_err(|_| SvgError(format!("a number is missing at {start} of the path")))
    }

    fn flag(&mut self) -> Read<bool> {
        match self.number()? {
            0.0 => Ok(false),
            1.0 => Ok(true),
            _ => fail("an arc flag is 0 or 1"),
        }
    }
}

/// The little of XML that the pictures need: elements with attributes, comments and the declaration at the top. Text between
/// elements means nothing in them. A document type is refused, and so is every entity.
struct Element {
    name: String,
    attributes: Vec<(String, String)>,
    children: Vec<Element>,
}

impl Element {
    fn attribute(&self, name: &str) -> Option<&str> {
        self.attributes.iter().find(|(each, _)| each == name).map(|(_, value)| value.as_str())
    }

    fn required(&self, name: &str) -> Read<&str> {
        self.attribute(name).ok_or_else(|| SvgError(format!("<{}> needs {name}", self.name)))
    }

    fn number(&self, name: &str, otherwise: f64) -> Read<f64> {
        match self.attribute(name).map(numbers).transpose()?.as_deref() {
            None => Ok(otherwise),
            Some([number]) => Ok(*number),
            Some(_) => fail(format!("{name} on <{}> is not one number", self.name)),
        }
    }

    fn allow(&self, names: &[&[&str]]) -> Read<()> {
        match self.attributes.iter().find(|(name, _)| !names.iter().any(|some| some.contains(&name.as_str()))) {
            None => Ok(()),
            Some((name, value)) => fail(format!("{name}=\"{value}\" on <{}> is not read", self.name)),
        }
    }
}

struct Xml<'a> {
    rest: &'a str,
}

impl<'a> Xml<'a> {
    fn parse(text: &'a str) -> Read<Element> {
        let mut xml = Self { rest: text.trim_start_matches('\u{feff}') };
        xml.skip_between_elements()?;
        let root = xml.element(0)?;
        xml.skip_between_elements()?;
        if xml.rest.is_empty() { Ok(root) } else { fail("not XML: something after the root") }
    }

    fn take(&mut self, start: &str) -> bool {
        match self.rest.strip_prefix(start) {
            Some(rest) => {
                self.rest = rest;
                true
            }
            None => false,
        }
    }

    fn until(&mut self, end: &str) -> Read<&'a str> {
        match self.rest.split_once(end) {
            Some((before, after)) => {
                self.rest = after;
                Ok(before)
            }
            None => fail(format!("not XML: {end} is missing")),
        }
    }

    /// Up to the next element, or to the end of the one around it.
    fn skip_between_elements(&mut self) -> Read<()> {
        loop {
            self.rest = &self.rest[self.rest.find('<').unwrap_or(self.rest.len())..];
            if self.take("<!--") {
                self.until("-->")?;
            } else if self.take("<?") {
                self.until("?>")?;
            } else if self.rest.starts_with("<!") {
                return fail("a document type is not read");
            } else {
                return Ok(());
            }
        }
    }

    fn name(&mut self) -> Read<String> {
        let end = self
            .rest
            .find(|letter: char| !(letter.is_ascii_alphanumeric() || "-_:.".contains(letter)))
            .unwrap_or(self.rest.len());
        if end == 0 {
            return fail("not XML: a name is missing");
        }
        let (name, rest) = self.rest.split_at(end);
        self.rest = rest;
        Ok(name.to_owned())
    }

    fn element(&mut self, depth: usize) -> Read<Element> {
        if depth > 32 {
            return fail("too many elements inside each other");
        }
        if !self.take("<") {
            return fail("not XML: an element is missing");
        }
        let mut element = Element { name: self.name()?, attributes: Vec::new(), children: Vec::new() };
        loop {
            self.rest = self.rest.trim_start();
            if self.take("/>") {
                return Ok(element);
            }
            if self.take(">") {
                break;
            }
            let name = self.name()?;
            self.rest = self.rest.trim_start();
            if !self.take("=") {
                return fail(format!("not XML: {name} has no value"));
            }
            self.rest = self.rest.trim_start();
            let quote = if self.take("\"") {
                "\""
            } else if self.take("'") {
                "'"
            } else {
                return fail(format!("not XML: the value of {name} has no quotes"));
            };
            let value = self.until(quote)?;
            if value.contains(['&', '<']) || element.attribute(&name).is_some() {
                return fail(format!("not XML: the value of {name}"));
            }
            element.attributes.push((name, value.to_owned()));
        }
        loop {
            self.skip_between_elements()?;
            if self.take("</") {
                let name = self.name()?;
                self.rest = self.rest.trim_start();
                return if name == element.name && self.take(">") {
                    Ok(element)
                } else {
                    fail(format!("not XML: </{name}> ends <{}>", element.name))
                };
            }
            element.children.push(self.element(depth + 1)?);
        }
    }
}
