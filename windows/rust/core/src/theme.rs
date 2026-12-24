//! Whether the menu is light or dark. The same as Theme.cs.

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Theme {
    Light,
    Dark,
}

impl Theme {
    pub fn other(self) -> Self {
        match self {
            Self::Light => Self::Dark,
            Self::Dark => Self::Light,
        }
    }

    /// How the choice is saved, the same as the raw value on the Mac.
    pub fn code(self) -> &'static str {
        match self {
            Self::Light => "light",
            Self::Dark => "dark",
        }
    }

    pub fn from_code(code: &str) -> Option<Self> {
        [Self::Light, Self::Dark].into_iter().find(|theme| theme.code() == code)
    }
}

/// What the owner has chosen with the small button in the menu. Until then the menu looks like Windows.
#[derive(Clone, Copy, Debug)]
pub struct ThemeChoice {
    chosen: Option<Theme>,
}

impl ThemeChoice {
    /// `saved` is what an earlier run has saved, None when the owner has not chosen.
    pub fn new(saved: Option<&str>) -> Self {
        Self { chosen: saved.and_then(Theme::from_code) }
    }

    /// None: as Windows, also when that changes in the evening.
    pub fn chosen(&self) -> Option<Theme> {
        self.chosen
    }

    pub fn resolve(&self, system: Theme) -> Theme {
        self.chosen.unwrap_or(system)
    }

    /// Changes what the owner sees. Back at the theme of Windows the menu follows Windows again: the button has only two
    /// pictures, and otherwise there would be no way back.
    pub fn toggle(&mut self, system: Theme) {
        let next = self.resolve(system).other();
        self.chosen = (next != system).then_some(next);
    }
}
