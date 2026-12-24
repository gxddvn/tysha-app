//! Where the menu opens: next to its icon, on the side away from the taskbar, like the small windows of Windows itself. The
//! same as MenuPlacement.cs.

/// A rectangle on the screen, in pixels.
#[derive(Clone, Copy, Debug, Default, PartialEq)]
pub struct Area {
    pub left: f64,
    pub top: f64,
    pub right: f64,
    pub bottom: f64,
}

impl Area {
    pub const fn new(left: f64, top: f64, right: f64, bottom: f64) -> Self {
        Self { left, top, right, bottom }
    }

    pub fn width(&self) -> f64 {
        self.right - self.left
    }

    pub fn height(&self) -> f64 {
        self.bottom - self.top
    }

    pub fn center_x(&self) -> f64 {
        (self.left + self.right) / 2.0
    }

    pub fn center_y(&self) -> f64 {
        (self.top + self.bottom) / 2.0
    }

    pub fn contains(&self, x: f64, y: f64) -> bool {
        x >= self.left && x < self.right && y >= self.top && y < self.bottom
    }

    pub fn inflate(&self, by: f64) -> Self {
        Self::new(self.left - by, self.top - by, self.right + by, self.bottom + by)
    }
}

/// Which side of the screen the taskbar is on.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum TaskbarEdge {
    Bottom,
    Top,
    Left,
    Right,
}

pub const GAP_FROM_TASKBAR: f64 = 5.0;
pub const GAP_AT_SCREEN_EDGE: f64 = 8.0;

/// `work_area` is the screen of the icon without the taskbar. It is the whole screen when the taskbar hides itself.
pub fn edge(icon: Area, screen: Area, work_area: Area) -> TaskbarEdge {
    if work_area.bottom < screen.bottom {
        return TaskbarEdge::Bottom;
    }
    if work_area.top > screen.top {
        return TaskbarEdge::Top;
    }
    if work_area.left > screen.left {
        return TaskbarEdge::Left;
    }
    if work_area.right < screen.right {
        return TaskbarEdge::Right;
    }
    // The taskbar hides itself: the nearest edge to the icon.
    let mut nearest = (screen.bottom - icon.center_y(), TaskbarEdge::Bottom);
    for other in [
        (icon.center_y() - screen.top, TaskbarEdge::Top),
        (icon.center_x() - screen.left, TaskbarEdge::Left),
        (screen.right - icon.center_x(), TaskbarEdge::Right),
    ] {
        if other.0 < nearest.0 {
            nearest = other;
        }
    }
    nearest.1
}

/// The menu, all in pixels of the screen. `icon` is the icon next to the clock, or the point where it was clicked when
/// Windows does not tell where the icon is; `size` is the width and the height of the menu; `scale` is pixels for one point:
/// 1.5 at 150 %; `shadow` is points of shadow around the menu, in the same window, which stays on the screen too.
pub fn place(icon: Area, screen: Area, work_area: Area, size: (f64, f64), scale: f64, shadow: f64) -> Area {
    let (width, height) = size;
    let gap = GAP_FROM_TASKBAR * scale;
    let at_edge = GAP_AT_SCREEN_EDGE.max(shadow) * scale;
    let across =
        |center: f64, size: f64, from: f64, to: f64| (from + at_edge).max((center - size / 2.0).min(to - at_edge - size));
    let (left, top) = match edge(icon, screen, work_area) {
        TaskbarEdge::Bottom => {
            (across(icon.center_x(), width, screen.left, screen.right), work_area.bottom.min(icon.top) - gap - height)
        }
        TaskbarEdge::Top => (across(icon.center_x(), width, screen.left, screen.right), work_area.top.max(icon.bottom) + gap),
        TaskbarEdge::Left => (work_area.left.max(icon.right) + gap, across(icon.center_y(), height, screen.top, screen.bottom)),
        TaskbarEdge::Right => {
            (work_area.right.min(icon.left) - gap - width, across(icon.center_y(), height, screen.top, screen.bottom))
        }
    };
    // A menu taller than the screen still starts on it.
    let room = shadow * scale;
    let top = (screen.top + room).max(top.min(screen.bottom - room - height));
    let left = (screen.left + room).max(left.min(screen.right - room - width));
    Area::new(left, top, left + width, top + height)
}

/// Whether a click closes the menu: one anywhere but in the menu, as on the Mac. A click on the icon is left to the icon,
/// which closes the menu itself.
pub fn closes_on_click(x: f64, y: f64, menu: Area, icon: Option<Area>) -> bool {
    !menu.contains(x, y) && !icon.is_some_and(|icon| icon.contains(x, y))
}
