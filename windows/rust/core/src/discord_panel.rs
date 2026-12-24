//! The bottom-left panel of Discord, the only part of its window that Tysha uses, and the classes of its page. The same as
//! DiscordPanel.cs.

use crate::settings::DiscordSettings;

/// One element of a window, and all that Tysha may ask about it: never a label or a text. A question that gets no answer is an
/// error, so that a silent Discord does not look like an empty window.
pub trait WindowElement: Sized + Clone {
    type Error;

    fn class_names(&self) -> &[String];
    fn is_switch(&self) -> bool;
    fn children(&self) -> Result<Vec<Self>, Self::Error>;
}

/// The panel as one reading of it found it.
#[derive(Clone, Debug)]
pub struct DiscordPanel<E> {
    pub element: E,
    /// The microphone, then the headphones. Found by their place: the labels depend on the language of Discord.
    pub switches: Vec<E>,
    pub is_in_voice: bool,
}

impl<E> DiscordPanel<E> {
    pub fn headphones(&self) -> Option<&E> {
        match self.switches.as_slice() {
            [_, headphones] => Some(headphones),
            _ => None,
        }
    }
}

impl DiscordSettings {
    /// Goes through the window in order and stops at the panel. The chat comes after it and is skipped anyway.
    pub fn find_panel<E: WindowElement>(&self, window: &E) -> Result<Option<DiscordPanel<E>>, E::Error> {
        let mut waiting = vec![window.clone()];
        let mut visited = 0;
        while visited < self.maximum_elements {
            let Some(element) = waiting.pop() else { break };
            visited += 1;
            let names = element.class_names();
            if names.iter().any(|name| name.starts_with(self.panel_class_prefix)) {
                return self.read_panel(&element).map(Some);
            }
            if names.iter().any(|name| self.chat_class_prefixes.iter().any(|chat| name.starts_with(chat))) {
                continue;
            }
            push_in_order(&mut waiting, element.children()?);
        }
        Ok(None)
    }

    /// Reads the panel again without looking for it.
    pub fn read_panel<E: WindowElement>(&self, panel: &E) -> Result<DiscordPanel<E>, E::Error> {
        let mut waiting = vec![panel.clone()];
        let mut visited = 0;
        let mut switches = Vec::new();
        let mut is_in_voice = false;
        while visited < self.maximum_elements {
            let Some(element) = waiting.pop() else { break };
            visited += 1;
            if element.is_switch() {
                switches.push(element.clone());
            }
            if element.class_names().iter().any(|name| name.starts_with(self.voice_class_prefix)) {
                is_in_voice = true;
            }
            push_in_order(&mut waiting, element.children()?);
        }
        Ok(DiscordPanel { element: panel.clone(), switches, is_in_voice })
    }
}

/// The first child comes out first.
fn push_in_order<E>(waiting: &mut Vec<E>, children: Vec<E>) {
    waiting.extend(children.into_iter().rev());
}

/// The classes of an element as UI Automation gives them on Windows: the whole class attribute of the page as one text, where
/// the Mac gives a list. The names are separated by any white space, as HTML has it.
pub fn split_classes(attribute: Option<&str>) -> Vec<String> {
    let names = attribute.unwrap_or_default().split([' ', '\t', '\n', '\r', '\x0c']);
    names.filter(|name| !name.is_empty()).map(str::to_owned).collect()
}
