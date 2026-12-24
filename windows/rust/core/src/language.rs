//! The language of the menu. The log is always in English. The same as Language.cs.

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Language {
    Ukrainian,
    English,
}

impl Language {
    pub const ALL: [Self; 2] = [Self::Ukrainian, Self::English];

    /// How the choice is saved, the same as the raw value on the Mac.
    pub fn code(self) -> &'static str {
        match self {
            Self::Ukrainian => "uk",
            Self::English => "en",
        }
    }

    /// None when the text names no language of Tysha.
    pub fn from_code(code: &str) -> Option<Self> {
        Self::ALL.into_iter().find(|language| language.code() == code)
    }

    /// `saved` is what the owner has chosen in the menu, None when nothing yet. `preferred` are the languages of Windows,
    /// such as uk-UA: the list in Settings → Time & language, and the language of its own words. Ukrainian counts at any
    /// place: many people keep Windows itself in English.
    pub fn choose<S: AsRef<str>>(saved: Option<&str>, preferred: &[S]) -> Self {
        if let Some(chosen) = saved.and_then(Self::from_code) {
            return chosen;
        }
        let is_ukrainian = |each: &S| {
            let each = each.as_ref();
            each == "uk" || each.starts_with("uk-") || each.starts_with("uk_")
        };
        if preferred.iter().any(is_ukrainian) { Self::Ukrainian } else { Self::English }
    }

    /// In the language itself, so that everyone finds theirs.
    pub fn name(self) -> &'static str {
        match self {
            Self::Ukrainian => "Українська",
            Self::English => "English",
        }
    }

    /// The picture of the flag in windows/Tysha/Images: Windows draws flag emoji as two letters.
    pub fn flag(self) -> &'static str {
        match self {
            Self::Ukrainian => "flag-ua",
            Self::English => "flag-gb",
        }
    }
}
