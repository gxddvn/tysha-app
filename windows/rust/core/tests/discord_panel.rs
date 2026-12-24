//! Twins of windows/TyshaCore.Tests/DiscordPanelTests.cs.

use std::cell::Cell;
use std::rc::Rc;
use tysha_core::discord_panel::{DiscordPanel, WindowElement, split_classes};
use tysha_core::settings::DiscordSettings;

#[derive(Debug)]
struct NoAnswer;

struct Content {
    class_names: Vec<String>,
    is_switch: bool,
    answers: bool,
    children: Vec<FakeElement>,
    looked_inside: Cell<bool>,
}

/// A made-up window. Remembers what was looked at.
#[derive(Clone)]
struct FakeElement(Rc<Content>);

impl FakeElement {
    fn build(class_names: &[&str], is_switch: bool, answers: bool, children: &[&FakeElement]) -> Self {
        Self(Rc::new(Content {
            class_names: class_names.iter().map(|name| name.to_string()).collect(),
            is_switch,
            answers,
            children: children.iter().map(|&child| child.clone()).collect(),
            looked_inside: Cell::new(false),
        }))
    }

    fn new(class_names: &[&str]) -> Self {
        Self::build(class_names, false, true, &[])
    }

    fn switch(class_name: &str) -> Self {
        Self::build(&[class_name], true, true, &[])
    }

    fn with(class_name: &str, children: &[&FakeElement]) -> Self {
        let names: &[&str] = if class_name.is_empty() { &[] } else { &[class_name] };
        Self::build(names, false, true, children)
    }

    fn is(&self, other: &FakeElement) -> bool {
        Rc::ptr_eq(&self.0, &other.0)
    }
}

impl WindowElement for FakeElement {
    type Error = NoAnswer;

    fn class_names(&self) -> &[String] {
        &self.0.class_names
    }

    fn is_switch(&self) -> bool {
        self.0.is_switch
    }

    fn children(&self) -> Result<Vec<Self>, NoAnswer> {
        self.0.looked_inside.set(true);
        if self.0.answers { Ok(self.0.children.clone()) } else { Err(NoAnswer) }
    }
}

struct Fixture {
    settings: DiscordSettings,
    microphone: FakeElement,
    headphones: FakeElement,
    chat: FakeElement,
}

impl Fixture {
    fn new() -> Self {
        Self {
            settings: DiscordSettings::default(),
            microphone: FakeElement::switch("button_Y-8oZW"),
            headphones: FakeElement::switch("button_Y-8oZW"),
            chat: FakeElement::with("chat_f75fb0", &[&FakeElement::new(&["panels_fake"])]),
        }
    }

    /// The structure recorded in docs/proofs/DM-RES-002.log.
    fn panel(&self, in_voice: bool) -> FakeElement {
        let voice = FakeElement::new(&["rtcConnectionStatusConnected_4LJE6I", "rtcConnectionStatusLabel_4LJE6I"]);
        let status = if in_voice { FakeElement::with("", &[&voice]) } else { FakeElement::with("", &[]) };
        FakeElement::with(
            "panels_pog62O",
            &[
                &FakeElement::with("wrapper_9U6LUN", &[&status]),
                &FakeElement::with(
                    "container_g6VwXp",
                    &[
                        &FakeElement::new(&["accountPopoutButtonWrapper_g6VwXp"]),
                        &self.microphone,
                        &FakeElement::new(&["buttonChevron_gKpIZP"]),
                        &self.headphones,
                        &FakeElement::new(&["buttonChevron_gKpIZP"]),
                    ],
                ),
            ],
        )
    }

    fn find(&self, window: &FakeElement) -> Option<DiscordPanel<FakeElement>> {
        self.settings.find_panel(window).unwrap()
    }
}

fn window(parts: &[&FakeElement]) -> FakeElement {
    FakeElement::with("RootView", &[&FakeElement::with("appMount_gEkNtR", parts)])
}

#[test]
fn finds_the_switches_in_their_order_and_the_voice_connection() {
    for in_voice in [true, false] {
        let fixture = Fixture::new();
        let guilds = FakeElement::new(&["guilds_pog62O"]);
        let found = fixture.find(&window(&[&guilds, &fixture.panel(in_voice), &fixture.chat])).unwrap();
        assert_eq!(2, found.switches.len());
        assert!(found.switches[0].is(&fixture.microphone));
        assert!(found.switches[1].is(&fixture.headphones));
        assert!(found.headphones().unwrap().is(&fixture.headphones));
        assert_eq!(in_voice, found.is_in_voice);
    }
}

#[test]
fn switches_outside_the_panel_do_not_count() {
    let fixture = Fixture::new();
    let other = FakeElement::with("settings_abc", &[&FakeElement::build(&[], true, true, &[])]);
    let found = fixture.find(&window(&[&other, &fixture.panel(true)])).unwrap();
    assert_eq!(2, found.switches.len());
}

#[test]
fn never_looks_inside_the_chat() {
    let fixture = Fixture::new();
    assert!(fixture.find(&window(&[&fixture.chat])).is_none());
    assert!(!fixture.chat.0.looked_inside.get());
    fixture.find(&window(&[&fixture.chat, &fixture.panel(true)]));
    assert!(!fixture.chat.0.looked_inside.get());
}

#[test]
fn a_window_without_the_panel_gives_nothing() {
    let fixture = Fixture::new();
    assert!(fixture.find(&window(&[&FakeElement::new(&["guilds_pog62O"])])).is_none());
}

#[test]
fn stops_when_the_window_has_too_many_elements() {
    let fixture = Fixture::new();
    let few = DiscordSettings { maximum_elements: 3, ..DiscordSettings::default() };
    let far = window(&[&FakeElement::new(&["a"]), &FakeElement::new(&["b"]), &fixture.panel(true)]);
    assert!(few.find_panel(&far).unwrap().is_none());
}

/// Otherwise "Discord does not answer" would look like "there are no buttons".
#[test]
fn a_silent_discord_is_an_error_and_not_an_empty_window() {
    let fixture = Fixture::new();
    let silent = FakeElement::build(&["guilds_pog62O"], false, false, &[]);
    assert!(fixture.settings.find_panel(&window(&[&silent])).is_err());
}

// Only on Windows, see windows/tests-on-one-system.md.

/// UI Automation gives the class attribute of the page as it is, the Mac gives a list.
#[test]
fn the_class_attribute_gives_the_class_names() {
    let cases: [(Option<&str>, &[&str]); 4] = [
        (Some("button_Y-8oZW enabled_x redGlow_2b3"), &["button_Y-8oZW", "enabled_x", "redGlow_2b3"]),
        (Some("  panels_pog62O\t\n"), &["panels_pog62O"]),
        (Some(""), &[]),
        (None, &[]),
    ];
    for (attribute, names) in cases {
        assert_eq!(names, split_classes(attribute), "{attribute:?}");
    }
}

/// A class that only contains "panels_" in the middle is something else, as on the Mac.
#[test]
fn only_the_beginning_of_a_class_counts() {
    let fixture = Fixture::new();
    let side = FakeElement::with("sidePanels_abc", &[&fixture.microphone, &fixture.headphones]);
    assert!(fixture.find(&window(&[&side])).is_none());
    let names = split_classes(Some("container_x panels_abc"));
    let names: Vec<&str> = names.iter().map(String::as_str).collect();
    let second = FakeElement::build(&names, false, true, &[&fixture.microphone, &fixture.headphones]);
    assert_eq!(Some(2), fixture.find(&window(&[&second])).map(|panel| panel.switches.len()));
}
