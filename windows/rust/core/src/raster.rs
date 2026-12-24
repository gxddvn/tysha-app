//! Draws shapes into pixels: the pictures of the menu, its buttons and the icon next to the clock. Windows has Direct2D for
//! this, but that brings a whole graphics device into the memory of a program that shows a small menu now and then. Without
//! Windows in it, all of this runs in the tests on any computer too.

use crate::menu_placement::Area;
use crate::svg::{Figure, LineCap, Paint, Picture, Segment, Stop};

/// Rows of samples in one row of pixels. Along the row the edge of a shape is exact.
const SAMPLES: i32 = 8;

type Point = (f64, f64);
type Polygon = Vec<Point>;

/// Pixels as a bitmap of Windows wants them: 0xAARRGGBB with the colour already multiplied by the opacity, row by row from
/// the top.
pub struct Pixels {
    pub width: usize,
    pub height: usize,
    pub argb: Vec<u32>,
}

/// How much of each pixel in a rectangle is covered, 0 to 1.
#[derive(Clone)]
pub struct Mask {
    pub left: i32,
    pub top: i32,
    pub width: usize,
    pub height: usize,
    pub covered: Vec<f32>,
}

impl Mask {
    pub fn empty() -> Self {
        Self { left: 0, top: 0, width: 0, height: 0, covered: Vec::new() }
    }

    pub fn at(&self, x: i32, y: i32) -> f32 {
        let (column, row) = (x - self.left, y - self.top);
        if column < 0 || row < 0 || column >= self.width as i32 || row >= self.height as i32 {
            return 0.0;
        }
        self.covered[row as usize * self.width + column as usize]
    }

    /// Only what is inside the other one too.
    pub fn inside(mut self, other: &Self) -> Self {
        for row in 0..self.height {
            for column in 0..self.width {
                self.covered[row * self.width + column] *= other.at(self.left + column as i32, self.top + row as i32);
            }
        }
        self
    }
}

/// What a shape is filled with.
pub enum Ink<'a> {
    Plain(u32),
    Linear { from: Point, to: Point, stops: &'a [Stop] },
    Radial { center: Point, radii: Point, stops: &'a [Stop] },
}

impl Ink<'_> {
    fn at(&self, x: f64, y: f64) -> u32 {
        match *self {
            Self::Plain(argb) => argb,
            Self::Linear { from, to, stops } => {
                let (dx, dy) = (to.0 - from.0, to.1 - from.1);
                let length = dx * dx + dy * dy;
                let offset = if length > 0.0 { ((x - from.0) * dx + (y - from.1) * dy) / length } else { 1.0 };
                between(stops, offset)
            }
            Self::Radial { center, radii, stops } => between(stops, ((x - center.0) / radii.0).hypot((y - center.1) / radii.1)),
        }
    }
}

/// The colour of a gradient at an offset. Each of alpha, red, green and blue goes on its own from one stop to the next.
fn between(stops: &[Stop], offset: f64) -> u32 {
    let (Some(first), Some(last)) = (stops.first(), stops.last()) else { return 0 };
    if offset <= first.offset {
        return first.argb;
    }
    for pair in stops.windows(2) {
        if offset < pair[1].offset {
            let part = (offset - pair[0].offset) / (pair[1].offset - pair[0].offset);
            return [24, 16, 8, 0].into_iter().fold(0, |argb, shift| {
                let (a, b) = (f64::from(pair[0].argb >> shift & 0xFF), f64::from(pair[1].argb >> shift & 0xFF));
                argb | ((a + (b - a) * part).round() as u32) << shift
            });
        }
    }
    last.argb
}

impl Pixels {
    pub fn new(width: usize, height: usize) -> Self {
        Self { width, height, argb: vec![0; width * height] }
    }

    /// Puts the ink over what is there, where the mask covers it.
    pub fn fill(&mut self, mask: &Mask, ink: &Ink, opacity: f64) {
        for row in 0..mask.height {
            let y = mask.top + row as i32;
            if y < 0 || y >= self.height as i32 {
                continue;
            }
            for column in 0..mask.width {
                let covered = mask.covered[row * mask.width + column];
                let x = mask.left + column as i32;
                if covered <= 0.0 || x < 0 || x >= self.width as i32 {
                    continue;
                }
                let argb = ink.at(f64::from(x) + 0.5, f64::from(y) + 0.5);
                let alpha = (argb >> 24) as f32 / 255.0 * covered.min(1.0) * opacity as f32;
                self.over(y as usize * self.width + x as usize, argb, alpha);
            }
        }
    }

    fn over(&mut self, at: usize, rgb: u32, alpha: f32) {
        let below = self.argb[at];
        let part = |shift: u32, value: f32| {
            let mixed = value * alpha + (below >> shift & 0xFF) as f32 * (1.0 - alpha);
            ((mixed + 0.5) as u32).min(255) << shift
        };
        let colour = |shift: u32| part(shift, (rgb >> shift & 0xFF) as f32);
        self.argb[at] = part(24, 255.0) | colour(16) | colour(8) | colour(0);
    }

    /// The shadow of a rounded rectangle, black: soft over `blur` pixels on both sides of its edge.
    pub fn shadow(&mut self, area: Area, corners: f64, blur: f64, opacity: f64) {
        let (half_width, half_height) = (area.width() / 2.0 - corners, area.height() / 2.0 - corners);
        let reach = |from: f64, to: f64, size: usize| {
            (from - blur).floor().max(0.0) as usize..((to + blur).ceil().max(0.0) as usize).min(size)
        };
        for y in reach(area.top, area.bottom, self.height) {
            for x in reach(area.left, area.right, self.width) {
                // How far the pixel is from the edge: more than nothing outside, less inside.
                let across = (x as f64 + 0.5 - area.center_x()).abs() - half_width;
                let down = (y as f64 + 0.5 - area.center_y()).abs() - half_height;
                let distance = across.max(0.0).hypot(down.max(0.0)) + across.max(down).min(0.0) - corners;
                // From 1 deep inside to 0 far outside, steepest at the edge, close to what a Gaussian blur gives.
                let part = (0.5 - distance / (2.0 * blur)).clamp(0.0, 1.0);
                let part = part * part * part * (part * (part * 6.0 - 15.0) + 10.0);
                self.over(y * self.width + x, 0, (part * opacity) as f32);
            }
        }
    }

    /// A picture in its place. It keeps its proportions and stands in the middle. `current` is the colour of currentColor in
    /// the file; only what is inside `clip` is drawn.
    pub fn picture(&mut self, picture: &Picture, place: Area, current: u32, clip: Option<&Mask>) {
        let scale = (place.width() / picture.width).min(place.height() / picture.height);
        let frame = Frame {
            scale,
            left: place.center_x() - (picture.x + picture.width / 2.0) * scale,
            top: place.center_y() - (picture.y + picture.height / 2.0) * scale,
        };
        let size = (self.width, self.height);
        for shape in &picture.shapes {
            let clips: Vec<Mask> = shape.clips.iter().map(|figures| self.cover(&frame.polygons(figures), false)).collect();
            let mut draw = |mask: Mask, paint: &Paint, opacity: f64| {
                let mask = clips.iter().chain(clip).fold(mask, Mask::inside);
                let bounds = bounds(&frame.polygons(&shape.figures));
                let at = |(x, y): Point| (bounds.left + x * bounds.width(), bounds.top + y * bounds.height());
                let ink = match paint {
                    Paint::None => return,
                    Paint::Color(argb) => Ink::Plain(*argb),
                    Paint::Current => Ink::Plain(current),
                    Paint::Linear { from, to, stops } => Ink::Linear { from: at(*from), to: at(*to), stops },
                    Paint::Radial { center, radius, stops } => {
                        Ink::Radial { center: at(*center), radii: (radius * bounds.width(), radius * bounds.height()), stops }
                    }
                };
                self.fill(&mask, &ink, opacity);
            };
            if shape.fill != Paint::None {
                draw(cover(&frame.polygons(&shape.figures), shape.is_even_odd, size), &shape.fill, shape.fill_opacity);
            }
            if shape.stroke != Paint::None {
                let outline = frame.outline(&shape.figures, shape.stroke_width, shape.line_cap);
                draw(cover(&outline, false, size), &shape.stroke, 1.0);
            }
        }
    }

    fn cover(&self, polygons: &[Polygon], is_even_odd: bool) -> Mask {
        cover(polygons, is_even_odd, (self.width, self.height))
    }

    /// A rectangle with round corners; a circle when the corners are half of it.
    pub fn rounded(&self, area: Area, corners: f64) -> Mask {
        let (rx, ry) = (corners.min(area.width() / 2.0), corners.min(area.height() / 2.0));
        let figure = Figure::rectangle(area.left, area.top, area.width(), area.height(), rx, ry);
        self.cover(&Frame { scale: 1.0, left: 0.0, top: 0.0 }.polygons(&[figure]), false)
    }

    /// The line around a rectangle with round corners, inside of it.
    pub fn edge(&self, area: Area, corners: f64, thickness: f64) -> Mask {
        let mut mask = self.rounded(area, corners);
        let inner = self.rounded(area.inflate(-thickness), corners - thickness);
        for row in 0..mask.height {
            for column in 0..mask.width {
                let covered = &mut mask.covered[row * mask.width + column];
                *covered = (*covered - inner.at(mask.left + column as i32, mask.top + row as i32)).max(0.0);
            }
        }
        mask
    }
}

/// From the units of a picture to pixels.
struct Frame {
    scale: f64,
    left: f64,
    top: f64,
}

/// One line of a path in pixels.
struct Line {
    points: Vec<Point>,
    is_closed: bool,
}

impl Frame {
    fn at(&self, (x, y): Point) -> Point {
        (self.left + x * self.scale, self.top + y * self.scale)
    }

    fn lines(&self, figures: &[Figure]) -> Vec<Line> {
        figures
            .iter()
            .map(|figure| {
                let mut points = vec![self.at(figure.start)];
                let mut from = figure.start;
                for segment in &figure.segments {
                    self.flatten(from, segment, &mut points);
                    from = segment.to();
                }
                Line { points, is_closed: figure.is_closed }
            })
            .collect()
    }

    fn polygons(&self, figures: &[Figure]) -> Vec<Polygon> {
        self.lines(figures).into_iter().map(|line| line.points).collect()
    }

    /// A curve as short straight lines: about two pixels each.
    fn flatten(&self, from: Point, segment: &Segment, points: &mut Vec<Point>) {
        let steps = |length: f64| ((length * self.scale / 2.0).ceil()).clamp(4.0, 64.0) as u32;
        match *segment {
            Segment::Line { to } => points.push(self.at(to)),
            Segment::Cubic { control1, control2, to } => {
                let steps = steps(distance(from, control1) + distance(control1, control2) + distance(control2, to));
                for step in 1..=steps {
                    let t = f64::from(step) / f64::from(steps);
                    let u = 1.0 - t;
                    let mix = |a: f64, b: f64, c: f64, d: f64| {
                        u * u * u * a + 3.0 * u * u * t * b + 3.0 * u * t * t * c + t * t * t * d
                    };
                    points.push(self.at((mix(from.0, control1.0, control2.0, to.0), mix(from.1, control1.1, control2.1, to.1))));
                }
            }
            Segment::Arc { radii, rotation, is_large, is_clockwise, to } => {
                let Some(arc) = Arc::new(from, radii, rotation, is_large, is_clockwise, to) else {
                    points.push(self.at(to));
                    return;
                };
                let steps = steps(arc.radii.0.max(arc.radii.1) * arc.sweep.abs());
                for step in 1..steps {
                    points.push(self.at(arc.at(f64::from(step) / f64::from(steps))));
                }
                points.push(self.at(to));
            }
        }
    }

    /// The outline of a stroke: a rectangle along every short line and a circle where two of them meet. Every one turns the
    /// same way round, so that together they are one shape. Corners are round, whatever the file asks for: the pictures of
    /// Tysha have no other, and tests/raster.rs checks that.
    fn outline(&self, figures: &[Figure], width: f64, cap: LineCap) -> Vec<Polygon> {
        let radius = width * self.scale / 2.0;
        let mut outline = Vec::new();
        for Line { mut points, is_closed } in self.lines(figures) {
            if is_closed {
                points.push(points[0]);
            }
            points.dedup_by(|a, b| distance(*a, *b) < 1e-6);
            let last = points.len() - 1;
            for (index, &point) in points.iter().enumerate() {
                let is_end = !is_closed && (index == 0 || index == last);
                if !is_end || cap == LineCap::Round {
                    outline.push(circle(point, radius));
                }
                let Some(&next) = points.get(index + 1) else { continue };
                let length = distance(point, next);
                let (dx, dy) = ((next.0 - point.0) / length * radius, (next.1 - point.1) / length * radius);
                let longer = |is_end: bool| if is_end && !is_closed && cap == LineCap::Square { 1.0 } else { 0.0 };
                let (back, forth) = (longer(index == 0), longer(index + 1 == last));
                let (a, b) = ((point.0 - dx * back, point.1 - dy * back), (next.0 + dx * forth, next.1 + dy * forth));
                outline.push(vec![(a.0 - dy, a.1 + dx), (b.0 - dy, b.1 + dx), (b.0 + dy, b.1 - dx), (a.0 + dy, a.1 - dx)]);
            }
        }
        outline
    }
}

fn distance(a: Point, b: Point) -> f64 {
    (a.0 - b.0).hypot(a.1 - b.1)
}

/// The same way round as the rectangles of a stroke.
fn circle(center: Point, radius: f64) -> Polygon {
    let steps = (radius * 3.0).ceil().clamp(12.0, 64.0) as u32;
    (0..steps)
        .map(|step| {
            let angle = -std::f64::consts::TAU * f64::from(step) / f64::from(steps);
            (center.0 + radius * angle.cos(), center.1 + radius * angle.sin())
        })
        .collect()
}

/// An arc of an ellipse by its centre, from the way SVG writes it: the end of the last line, the radii and two flags.
struct Arc {
    center: Point,
    radii: Point,
    rotation: f64,
    start: f64,
    sweep: f64,
}

impl Arc {
    /// None when the arc is a straight line. The steps are those of the SVG specification, "Conversion from endpoint to
    /// center parameterization".
    fn new(from: Point, radii: Point, rotation: f64, is_large: bool, is_clockwise: bool, to: Point) -> Option<Self> {
        let (mut rx, mut ry) = (radii.0.abs(), radii.1.abs());
        if rx == 0.0 || ry == 0.0 || from == to {
            return None;
        }
        let rotation = rotation.to_radians();
        let (sin, cos) = rotation.sin_cos();
        let (dx, dy) = ((from.0 - to.0) / 2.0, (from.1 - to.1) / 2.0);
        let (x, y) = (cos * dx + sin * dy, cos * dy - sin * dx);
        // Radii too small to reach grow until they do.
        let reach = (x / rx).powi(2) + (y / ry).powi(2);
        if reach > 1.0 {
            rx *= reach.sqrt();
            ry *= reach.sqrt();
        }
        let below = (rx * y).powi(2) + (ry * x).powi(2);
        let factor = (((rx * ry).powi(2) - below) / below).max(0.0).sqrt() * if is_large == is_clockwise { -1.0 } else { 1.0 };
        let (cx, cy) = (factor * rx * y / ry, -factor * ry * x / rx);
        let center = (cos * cx - sin * cy + (from.0 + to.0) / 2.0, sin * cx + cos * cy + (from.1 + to.1) / 2.0);
        let start = ((y - cy) / ry).atan2((x - cx) / rx);
        let end = ((-y - cy) / ry).atan2((-x - cx) / rx);
        let mut sweep = (end - start).rem_euclid(std::f64::consts::TAU);
        if !is_clockwise {
            sweep -= std::f64::consts::TAU;
        }
        Some(Self { center, radii: (rx, ry), rotation, start, sweep })
    }

    fn at(&self, part: f64) -> Point {
        let (sin, cos) = self.rotation.sin_cos();
        let angle = self.start + self.sweep * part;
        let (x, y) = (self.radii.0 * angle.cos(), self.radii.1 * angle.sin());
        (self.center.0 + cos * x - sin * y, self.center.1 + sin * x + cos * y)
    }
}

fn bounds(polygons: &[Polygon]) -> Area {
    let mut bounds = Area::new(f64::MAX, f64::MAX, f64::MIN, f64::MIN);
    for &(x, y) in polygons.iter().flatten() {
        bounds = Area::new(bounds.left.min(x), bounds.top.min(y), bounds.right.max(x), bounds.bottom.max(y));
    }
    bounds
}

/// Which pixels of a picture of this size the polygons cover. Every polygon is closed, and together they are one shape: what
/// is inside follows from how many lines are around it (even-odd) or from the way these turn (nonzero), as in SVG.
fn cover(polygons: &[Polygon], is_even_odd: bool, size: (usize, usize)) -> Mask {
    let bounds = bounds(polygons);
    let (left, top) = (bounds.left.floor().max(0.0) as i32, bounds.top.floor().max(0.0) as i32);
    let (right, bottom) = (bounds.right.ceil().min(size.0 as f64) as i32, bounds.bottom.ceil().min(size.1 as f64) as i32);
    if polygons.is_empty() || right <= left || bottom <= top {
        return Mask::empty();
    }
    let (width, height) = ((right - left) as usize, (bottom - top) as usize);
    // Where each row of samples crosses an edge: the row, the place along it, and whether the edge goes down or up.
    let mut crossings: Vec<(i32, f32, i32)> = Vec::new();
    let samples = f64::from(SAMPLES);
    for polygon in polygons {
        for (index, &a) in polygon.iter().enumerate() {
            let b = polygon[(index + 1) % polygon.len()];
            let (upper, lower, turn) = if a.1 < b.1 { (a, b, 1) } else { (b, a, -1) };
            // The rows of samples stand in the middle of their share of a pixel.
            let row_after = |y: f64| ((y - f64::from(top)) * samples - 0.5).ceil();
            let first = row_after(upper.1).max(0.0) as i32;
            let end = row_after(lower.1).min((height as i32 * SAMPLES) as f64) as i32;
            for row in first..end {
                let y = f64::from(top) + (f64::from(row) + 0.5) / samples;
                let x = upper.0 + (lower.0 - upper.0) * (y - upper.1) / (lower.1 - upper.1);
                crossings.push((row, (x - f64::from(left)) as f32, turn));
            }
        }
    }
    crossings.sort_unstable_by(|a, b| a.0.cmp(&b.0).then(a.1.total_cmp(&b.1)));

    let mut mask = Mask { left, top, width, height, covered: vec![0.0; width * height] };
    let mut turns = 0;
    for pair in crossings.windows(2) {
        let ((row, from, turn), (next_row, to, _)) = (pair[0], pair[1]);
        turns += turn;
        if row != next_row {
            turns = 0;
            continue;
        }
        let is_inside = if is_even_odd { turns % 2 != 0 } else { turns != 0 };
        if is_inside {
            let start = (row / SAMPLES) as usize * width;
            add(&mut mask.covered[start..start + width], from.max(0.0), to.min(width as f32), 1.0 / SAMPLES as f32);
        }
    }
    mask
}

/// Covers a row of pixels from one place to another; the pixels at its ends only in part.
fn add(row: &mut [f32], from: f32, to: f32, share: f32) {
    if to <= from {
        return;
    }
    let (first, last) = (from as usize, (to as usize).min(row.len() - 1));
    if first >= last {
        row[first.min(last)] += (to - from) * share;
        return;
    }
    row[first] += (first as f32 + 1.0 - from) * share;
    for pixel in &mut row[first + 1..last] {
        *pixel += share;
    }
    row[last] += (to - last as f32) * share;
}
