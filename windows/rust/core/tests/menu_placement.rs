//! Where the menu opens: next to its icon, away from the taskbar, never off the screen. The twin of MenuPlacementTests.cs.

use tysha_core::menu_placement::{Area, TaskbarEdge, closes_on_click, edge, place};

const SCREEN: Area = Area::new(0.0, 0.0, 1920.0, 1080.0);
const ABOVE_TASKBAR: Area = Area::new(0.0, 0.0, 1920.0, 1032.0);
const MENU: (f64, f64) = (300.0, 400.0);

#[test]
fn above_a_taskbar_at_the_bottom() {
    // Windows 11 at 100 %: a taskbar of 48 pixels, the icon near the clock.
    let icon = Area::new(1700.0, 1044.0, 1724.0, 1068.0);
    assert_eq!(edge(icon, SCREEN, ABOVE_TASKBAR), TaskbarEdge::Bottom);
    assert_eq!(place(icon, SCREEN, ABOVE_TASKBAR, MENU, 1.0, 0.0), Area::new(1562.0, 627.0, 1862.0, 1027.0));
}

#[test]
fn never_closer_than_eight_points_to_the_edge() {
    let menu = place(Area::new(1890.0, 1044.0, 1914.0, 1068.0), SCREEN, ABOVE_TASKBAR, MENU, 1.5, 0.0);
    assert_eq!(menu.right, 1920.0 - 12.0);
    assert_eq!(menu.bottom, 1032.0 - 7.5);
}

/// The window of the menu is larger by its shadow, and all of it stays on the screen.
#[test]
fn the_shadow_stays_on_the_screen() {
    let menu = place(Area::new(1890.0, 1044.0, 1914.0, 1068.0), SCREEN, ABOVE_TASKBAR, MENU, 1.5, 24.0);
    assert_eq!(menu.right, 1920.0 - 36.0);
    assert_eq!(menu.bottom, 1032.0 - 7.5);
    // The taskbar hides itself: the shadow below must not leave the screen either.
    let hidden = place(Area::new(1700.0, 1070.0, 1724.0, 1080.0), SCREEN, SCREEN, MENU, 1.0, 24.0);
    assert_eq!(hidden.bottom, 1080.0 - 24.0);
}

#[test]
fn under_a_taskbar_at_the_top() {
    let work_area = Area::new(0.0, 40.0, 1920.0, 1080.0);
    assert_eq!(place(Area::new(1800.0, 8.0, 1824.0, 32.0), SCREEN, work_area, MENU, 1.0, 0.0).top, 45.0);
}

#[test]
fn beside_a_taskbar_at_the_side() {
    let work_area = Area::new(62.0, 0.0, 1920.0, 1080.0);
    let left = place(Area::new(8.0, 1000.0, 32.0, 1024.0), SCREEN, work_area, MENU, 1.0, 0.0);
    assert_eq!((left.left, left.bottom), (67.0, 1080.0 - 8.0));
    let work_area = Area::new(0.0, 0.0, 1858.0, 1080.0);
    let right = place(Area::new(1888.0, 500.0, 1912.0, 524.0), SCREEN, work_area, MENU, 1.0, 0.0);
    assert_eq!((right.right, right.top), (1853.0, 312.0));
}

/// The icon hidden under the arrow is in a small window above the taskbar: the menu opens above that.
#[test]
fn above_the_hidden_icons() {
    let menu = place(Area::new(1600.0, 960.0, 1624.0, 984.0), SCREEN, ABOVE_TASKBAR, MENU, 1.0, 0.0);
    assert_eq!(menu.bottom, 955.0);
}

#[test]
fn a_taskbar_that_hides_itself_is_at_the_nearest_edge() {
    assert_eq!(edge(Area::new(1700.0, 1060.0, 1724.0, 1080.0), SCREEN, SCREEN), TaskbarEdge::Bottom);
    assert_eq!(edge(Area::new(1700.0, 0.0, 1724.0, 20.0), SCREEN, SCREEN), TaskbarEdge::Top);
}

#[test]
fn on_a_second_screen_on_the_left() {
    let screen = Area::new(-1280.0, 0.0, 0.0, 1024.0);
    let work_area = Area::new(-1280.0, 0.0, 0.0, 980.0);
    let menu = place(Area::new(-1270.0, 990.0, -1250.0, 1010.0), screen, work_area, MENU, 1.0, 0.0);
    assert_eq!((menu.left, menu.bottom), (-1272.0, 975.0));
}

#[test]
fn only_a_click_elsewhere_closes_it() {
    let menu = Area::new(100.0, 100.0, 400.0, 500.0);
    let icon = Some(Area::new(300.0, 600.0, 324.0, 624.0));
    assert!(!closes_on_click(200.0, 200.0, menu, icon));
    assert!(!closes_on_click(310.0, 610.0, menu, icon));
    assert!(closes_on_click(50.0, 50.0, menu, icon));
    assert!(closes_on_click(400.0, 500.0, menu, None));
}
