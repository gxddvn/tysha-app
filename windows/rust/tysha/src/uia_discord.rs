//! The way Tysha reaches Discord on Windows: UI Automation, the same buttons and classes as on the Mac (DM-RES-003). It only
//! reads and presses: it never moves, shows or activates a window and sets the focus nowhere. The same as UiaDiscord.cs.
//!
//! Everything here belongs to one thread of the multithreaded apartment, as Microsoft asks of UI Automation clients. Every
//! element is given back to Windows as soon as Tysha lets go of it, at the latest when the look ends: an element Tysha kept
//! would keep its counterpart alive inside Discord.

use crate::discord_system;
use std::cell::Cell;
use std::collections::HashSet;
use std::fmt;
use std::rc::Rc;
use std::thread;
use std::time::{Duration, Instant};
use tysha_core::discord_panel::{DiscordPanel, WindowElement, split_classes};
use tysha_core::discord_reading::{ButtonSigns, DiscordReading, HeadphonesState, UnknownReason};
use tysha_core::discord_windows::{WindowInfo, can_reach, integrity_levels, places_to_look};
use tysha_core::headphones_switch::{DiscordLook, DiscordWay, HeadphonesButton};
use tysha_core::settings::DiscordSettings;
use windows::Win32::System::Com::{CLSCTX_INPROC_SERVER, CoCreateInstance};
use windows::Win32::System::Variant::{VARIANT, VT_BSTR, VT_I4, VariantClear};
use windows::Win32::UI::Accessibility::{
    AutomationElementMode_Full, CUIAutomation8, IUIAutomation2, IUIAutomationCacheRequest, IUIAutomationCondition,
    IUIAutomationElement, IUIAutomationScrollItemPattern, IUIAutomationTogglePattern, TreeScope_Children, TreeScope_Element,
    UIA_AriaRolePropertyId, UIA_ClassNamePropertyId, UIA_ControlTypePropertyId, UIA_E_TIMEOUT, UIA_NamePropertyId,
    UIA_PATTERN_ID, UIA_PROPERTY_ID, UIA_ScrollItemPatternId, UIA_TogglePatternId, UIA_ToggleToggleStatePropertyId,
};
use windows::core::Interface;

/// How a question to Discord failed.
#[derive(Debug)]
pub enum UiaError {
    /// Discord kept Tysha waiting for the whole allowed time.
    Silent(String),
    Failed(String),
}

impl fmt::Display for UiaError {
    fn fmt(&self, to: &mut fmt::Formatter<'_>) -> fmt::Result {
        match self {
            Self::Silent(what) | Self::Failed(what) => to.write_str(what),
        }
    }
}

/// How much one look has asked and how long it has taken.
struct LookScope {
    started: Instant,
    /// False once the look has ended and only its button is used: the press and its confirmation have limits of their own.
    looking: Cell<bool>,
    questions: Cell<u32>,
    elements: Cell<u32>,
}

impl LookScope {
    fn new() -> Rc<Self> {
        Rc::new(Self { started: Instant::now(), looking: Cell::new(true), questions: Cell::new(0), elements: Cell::new(0) })
    }
}

/// The UI Automation of one thread: the object of Windows, its settings and the questions Tysha asks.
pub struct UiaSession {
    settings: DiscordSettings,
    automation: IUIAutomation2,
    pub auto_set_focus_off: bool,
    pub timeouts: String,
    true_condition: IUIAutomationCondition,
    /// The class and the role of each element, asked with the element itself: one question instead of three.
    element_request: IUIAutomationCacheRequest,
    /// The class and the state of a button.
    signs_request: IUIAutomationCacheRequest,
}

impl UiaSession {
    fn new(settings: &DiscordSettings) -> Result<Self, String> {
        // SAFETY: plain calls of COM on a thread that has joined the multithreaded apartment; the places for the answers
        // are those of the windows crate.
        unsafe {
            let automation: IUIAutomation2 =
                CoCreateInstance(&CUIAutomation8, None, CLSCTX_INPROC_SERVER).map_err(|failure| failure.to_string())?;
            // By default a pattern method such as Toggle first moves the focus to the element. Tysha must never do that.
            let auto_set_focus_off =
                automation.SetAutoSetFocus(false).is_ok() && automation.AutoSetFocus().is_ok_and(|on| !on.as_bool());
            if !auto_set_focus_off {
                return Err("UI Automation does not let Tysha switch off the automatic focus".into());
            }
            let milliseconds = (settings.answer_seconds * 1000.0).round() as u32;
            // What has been set is read back and written by the diagnosis; a failure is seen there.
            let _ = automation.SetConnectionTimeout(milliseconds);
            let _ = automation.SetTransactionTimeout(milliseconds);
            let connection = automation.ConnectionTimeout().unwrap_or(0);
            let transaction = automation.TransactionTimeout().unwrap_or(0);

            let true_condition = made(automation.CreateTrueCondition(), "a condition")?;
            let element_request = request(&automation, &true_condition, [UIA_ClassNamePropertyId, UIA_AriaRolePropertyId])?;
            let signs_request =
                request(&automation, &true_condition, [UIA_ClassNamePropertyId, UIA_ToggleToggleStatePropertyId])?;
            Ok(Self {
                settings: settings.clone(),
                automation,
                auto_set_focus_off,
                timeouts: format!("connection {connection} ms, transaction {transaction} ms"),
                true_condition,
                element_request,
                signs_request,
            })
        }
    }

    /// The page in a window of Discord. Asking for its class is what makes Chromium build the elements of the page
    /// (DM-RES-003), so a fresh one is taken each time: the first one may be replaced.
    fn page(self: &Rc<Self>, window: i64, scope: &Rc<LookScope>) -> Result<Option<UiaElement>, UiaError> {
        let element = self.ask(scope, "the page", || {
            // SAFETY: a plain call of COM; a window that is gone is an error.
            unsafe { self.automation.ElementFromHandleBuildCache(discord_system::window_of(window), &self.element_request) }
        })?;
        Ok(element.ok().map(|element| UiaElement::new(self, scope, element)))
    }

    /// Asks Discord one question. A question that failed is an empty answer, like an element that is gone, unless Discord
    /// kept Tysha waiting: that is silence, as on the Mac. So is a look that has taken too long in all. The outer result is
    /// that silence, the inner one the answer.
    fn ask<T>(
        &self,
        scope: &LookScope,
        what: &str,
        question: impl FnOnce() -> windows::core::Result<T>,
    ) -> Result<windows::core::Result<T>, UiaError> {
        if scope.looking.get() && scope.started.elapsed().as_secs_f64() > self.settings.look_seconds {
            return Err(UiaError::Silent(format!(
                "the look took more than {} s, {} elements",
                self.settings.look_seconds,
                scope.elements.get()
            )));
        }
        scope.questions.set(scope.questions.get() + 1);
        let clock = Instant::now();
        let answer = question();
        if let Err(failure) = &answer {
            // S_OK here is an answer without an element, not a failure.
            let code = failure.code().0 as u32;
            let waited = clock.elapsed();
            if code != 0 && (code == UIA_E_TIMEOUT || waited.as_secs_f64() > self.settings.answer_seconds / 2.0) {
                return Err(UiaError::Silent(format!("{what}: no answer in {} ms, HRESULT 0x{code:08X}", waited.as_millis())));
            }
        }
        Ok(answer)
    }

    /// A question whose failure must be told, such as the press.
    fn must(&self, scope: &LookScope, what: &str, question: impl FnOnce() -> windows::core::Result<()>) -> Result<(), UiaError> {
        self.ask(scope, what, question)?
            .map_err(|failure| UiaError::Failed(format!("{what} failed, HRESULT 0x{:08X}", failure.code().0 as u32)))
    }
}

fn made<T>(answer: windows::core::Result<T>, what: &str) -> Result<T, String> {
    answer.map_err(|failure| format!("UI Automation cannot make {what}, HRESULT 0x{:08X}", failure.code().0 as u32))
}

fn request(
    automation: &IUIAutomation2,
    true_condition: &IUIAutomationCondition,
    properties: [UIA_PROPERTY_ID; 2],
) -> Result<IUIAutomationCacheRequest, String> {
    // SAFETY: plain calls of COM.
    unsafe {
        let request = made(automation.CreateCacheRequest(), "a cache request")?;
        for property in properties {
            made(request.AddProperty(property), &format!("property {}", property.0))?;
        }
        made(request.SetTreeScope(TreeScope_Element), "the scope")?;
        // The raw view: every element, as the Mac sees them. A new cache request has the control view.
        made(request.SetTreeFilter(true_condition), "the raw view")?;
        made(request.SetAutomationElementMode(AutomationElementMode_Full), "full elements")?;
        Ok(request)
    }
}

/// The value of one property, given back to Windows when it goes. A property that is not supported comes as a special COM
/// object, which is neither a text nor a number.
struct Property(VARIANT);

impl Property {
    fn text(&self) -> Option<String> {
        // SAFETY: the type says which part of the union holds the value.
        unsafe {
            let value = &self.0.Anonymous.Anonymous;
            (value.vt == VT_BSTR).then(|| String::from_utf16_lossy(&value.Anonymous.bstrVal))
        }
    }

    fn number(&self) -> Option<i32> {
        // SAFETY: as above.
        unsafe {
            let value = &self.0.Anonymous.Anonymous;
            (value.vt == VT_I4).then(|| value.Anonymous.lVal)
        }
    }
}

impl Drop for Property {
    fn drop(&mut self) {
        // SAFETY: the value came from UI Automation and is cleared once.
        let _ = unsafe { VariantClear(&mut self.0) };
    }
}

fn cached(element: &IUIAutomationElement, property: UIA_PROPERTY_ID) -> Option<Property> {
    // SAFETY: a plain call of COM; it asks nothing of Discord, the value came with the element.
    unsafe { element.GetCachedPropertyValue(property) }.ok().map(Property)
}

/// One element of Discord's page through UI Automation: its classes and its role, nothing else. Like
/// AccessibilityElement.swift on the Mac.
#[derive(Clone)]
pub struct UiaElement {
    session: Rc<UiaSession>,
    scope: Rc<LookScope>,
    com: IUIAutomationElement,
    class_attribute: String,
    aria_role: Option<String>,
    class_names: Vec<String>,
}

impl UiaElement {
    fn new(session: &Rc<UiaSession>, scope: &Rc<LookScope>, com: IUIAutomationElement) -> Self {
        scope.elements.set(scope.elements.get() + 1);
        let class_attribute = cached(&com, UIA_ClassNamePropertyId).and_then(|value| value.text()).unwrap_or_default();
        let aria_role = cached(&com, UIA_AriaRolePropertyId).and_then(|value| value.text());
        let class_names = split_classes(Some(&class_attribute));
        Self { session: session.clone(), scope: scope.clone(), com, class_attribute, aria_role, class_names }
    }

    /// For a switch: what it shows now. A button that is gone shows nothing, which no rule takes for a state.
    fn signs(&self) -> Result<ButtonSigns, UiaError> {
        let updated = self.session.ask(&self.scope, "the button", || {
            // SAFETY: a plain call of COM.
            unsafe { self.com.BuildUpdatedCache(&self.session.signs_request) }
        })?;
        let Ok(updated) = updated else { return Ok(ButtonSigns { is_pressed: None, is_red: false }) };
        let classes = split_classes(cached(&updated, UIA_ClassNamePropertyId).and_then(|value| value.text()).as_deref());
        // ToggleState_Off and ToggleState_On; anything else, such as "indeterminate", is not a state.
        let is_pressed = match cached(&updated, UIA_ToggleToggleStatePropertyId).and_then(|value| value.number()) {
            Some(1) => Some(true),
            Some(0) => Some(false),
            _ => None,
        };
        let is_red = classes.iter().any(|name| name.starts_with(self.session.settings.red_class_prefix));
        Ok(ButtonSigns { is_pressed, is_red })
    }

    /// Presses the switch, as a click on it would: the default action of the page, not the mouse.
    fn toggle(&self) -> Result<(), UiaError> {
        let toggle: IUIAutomationTogglePattern = self.pattern(UIA_TogglePatternId, "the toggle")?;
        // SAFETY: a plain call of COM.
        self.session.must(&self.scope, "the press", || unsafe { toggle.Toggle() })
    }

    /// Changes nothing in a panel that is always in its place, but makes Discord send the changes it has kept back.
    /// AXScrollToVisible on the Mac.
    fn scroll_into_view(&self) -> Result<(), UiaError> {
        let scroll: IUIAutomationScrollItemPattern = self.pattern(UIA_ScrollItemPatternId, "the scroll item")?;
        // SAFETY: a plain call of COM.
        self.session.must(&self.scope, "the catch-up", || unsafe { scroll.ScrollIntoView() })
    }

    /// For the diagnosis only: also the label of a switch, which only names it in the language of Discord.
    pub fn describe(&self, with_label: bool) -> String {
        let control_type = self.current(UIA_ControlTypePropertyId).and_then(|value| value.number());
        let mut parts = vec![
            format!("classes \"{}\"", self.class_attribute),
            format!("role {}", self.aria_role.as_deref().unwrap_or("none")),
            format!("control type {}", control_type.map_or_else(|| "unknown".into(), |number| number.to_string())),
        ];
        if with_label {
            let label = self.current(UIA_NamePropertyId).and_then(|value| value.text()).unwrap_or_default();
            parts.push(format!("label \"{label}\""));
        }
        if let Some(state) = self.current(UIA_ToggleToggleStatePropertyId).and_then(|value| value.number()) {
            parts.push(format!("toggle state {state}"));
        }
        parts.join(", ")
    }

    /// None also when Discord does not answer.
    fn current(&self, property: UIA_PROPERTY_ID) -> Option<Property> {
        let answer = self.session.ask(&self.scope, "a property", || {
            // SAFETY: a plain call of COM.
            unsafe { self.com.GetCurrentPropertyValue(property) }.map(Property)
        });
        answer.ok()?.ok()
    }

    fn pattern<T: Interface>(&self, pattern: UIA_PATTERN_ID, what: &str) -> Result<T, UiaError> {
        let found = self.session.ask(&self.scope, what, || {
            // SAFETY: a plain call of COM; the windows crate asks for the interface of T.
            unsafe { self.com.GetCurrentPatternAs::<T>(pattern) }
        })?;
        found.map_err(|_| UiaError::Failed(format!("{what} is not there")))
    }
}

impl WindowElement for UiaElement {
    type Error = UiaError;

    fn class_names(&self) -> &[String] {
        &self.class_names
    }

    fn is_switch(&self) -> bool {
        self.aria_role.as_deref().is_some_and(|role| role.eq_ignore_ascii_case(self.session.settings.switch_role))
    }

    /// Asked anew each time: the panel is read again after Discord has caught up.
    fn children(&self) -> Result<Vec<Self>, UiaError> {
        let found = self.session.ask(&self.scope, "the children", || {
            // SAFETY: a plain call of COM.
            unsafe { self.com.FindAllBuildCache(TreeScope_Children, &self.session.true_condition, &self.session.element_request) }
        })?;
        let Ok(found) = found else { return Ok(Vec::new()) };
        // SAFETY: plain calls of COM; an index that is gone is an error.
        let Ok(length) = (unsafe { found.Length() }) else { return Ok(Vec::new()) };
        Ok((0..length)
            // SAFETY: as above.
            .filter_map(|index| unsafe { found.GetElement(index) }.ok())
            .map(|child| Self::new(&self.session, &self.scope, child))
            .collect())
    }
}

/// The headphones of a panel that one look has found.
pub struct UiaButton {
    microphone: UiaElement,
    headphones: UiaElement,
    on_problem: Rc<dyn Fn(&str)>,
}

impl HeadphonesButton for UiaButton {
    /// A press that failed may still have reached Discord: the command goes on to ask Discord what it did.
    fn press(&mut self) -> Result<(), String> {
        self.headphones.toggle().map_err(|failure| {
            (self.on_problem)(&format!("the press failed: {failure}"));
            failure.to_string()
        })
    }

    fn catch_up(&mut self) -> Result<(), String> {
        self.microphone.scroll_into_view().map_err(|failure| failure.to_string())
    }

    fn read(&mut self) -> Result<ButtonSigns, String> {
        self.headphones.signs().map_err(|failure| failure.to_string())
    }
}

/// What one look did, for the diagnosis.
#[derive(Clone, Default)]
pub struct LookReport {
    pub processes: HashSet<u32>,
    pub windows: Vec<WindowInfo>,
    pub tries: Vec<String>,
    pub lock: Option<String>,
    pub reach: Option<String>,
    pub questions: u32,
    pub elements: u32,
    pub milliseconds: u128,
    pub problem: Option<String>,
}

/// Called with the panel of each look that found one, while its elements are alive.
pub type OnPanel = Box<dyn FnMut(&DiscordPanel<UiaElement>)>;

pub struct UiaDiscord {
    settings: DiscordSettings,
    on_problem: Rc<dyn Fn(&str)>,
    own_integrity: Option<u32>,
    session: Option<Rc<UiaSession>>,
    ready_process: Option<u32>,
    /// The window of the page where the panel was found the last time.
    last_found: Option<i64>,
    last_report: LookReport,
    /// For the diagnosis.
    pub on_panel: Option<OnPanel>,
}

impl UiaDiscord {
    pub fn new(settings: DiscordSettings, on_problem: Rc<dyn Fn(&str)>) -> Self {
        Self {
            settings,
            on_problem,
            own_integrity: discord_system::own_integrity(),
            session: None,
            ready_process: None,
            last_found: None,
            last_report: LookReport::default(),
            on_panel: None,
        }
    }

    /// The Discord process whose page showed the buttons the last time; None while they are not seen.
    pub fn ready_process(&self) -> Option<u32> {
        self.ready_process
    }

    pub fn last_report(&self) -> &LookReport {
        &self.last_report
    }

    /// UI Automation is made at the first look, on the thread that looks.
    pub fn session(&mut self) -> Option<Rc<UiaSession>> {
        if self.session.is_none() {
            match UiaSession::new(&self.settings) {
                Ok(session) => self.session = Some(Rc::new(session)),
                Err(failure) => (self.on_problem)(&format!("cannot start UI Automation: {failure}")),
            }
        }
        self.session.clone()
    }

    fn look_for_panel(&mut self, report: &mut LookReport, scope: &Rc<LookScope>) -> Result<DiscordLook<UiaButton>, UiaError> {
        report.processes = discord_system::processes(&self.settings).map_err(|failure| UiaError::Failed(failure.to_string()))?;
        if report.processes.is_empty() {
            return Ok(self.unknown(UnknownReason::DiscordNotRunning));
        }
        // Before anything else that asks Windows: this costs nothing, and the screen may stay locked all night.
        let (locked, lock_detail) = discord_system::is_screen_locked();
        report.lock = Some(lock_detail);
        if locked {
            return Ok(self.unknown(UnknownReason::ScreenLocked));
        }

        report.windows = discord_system::windows(&report.processes);
        let places = places_to_look(&report.windows, &self.settings, self.last_found);
        let mut owners = Vec::new();
        for window in if places.is_empty() { &report.windows } else { &places } {
            if !owners.contains(&window.process_id) {
                owners.push(window.process_id);
            }
        }
        for owner in owners {
            let (level, denied) = discord_system::integrity(owner);
            let told = if denied { "does not tell its level".into() } else { level_name(level) };
            report.reach = Some(format!("Tysha {}, Discord {owner} {told}", level_name(self.own_integrity)));
            if !can_reach(self.own_integrity, level, denied) {
                return Ok(self.unknown(UnknownReason::DiscordElevated));
            }
        }
        if places.is_empty() {
            return Ok(self.unknown(UnknownReason::ButtonsNotVisible));
        }
        let Some(session) = self.session() else {
            return Ok(DiscordLook::new(DiscordReading::unknown(UnknownReason::DiscordNotAnswering), None));
        };

        for place in places {
            let started = scope.elements.get();
            let window = discord_system::hex(place.handle);
            let Some(page) = session.page(place.handle, scope)? else {
                report.tries.push(format!("{window}: no page"));
                continue;
            };
            let panel = self.fresh_panel(&page)?;
            let elements = scope.elements.get() - started;
            let Some(panel) = panel else {
                report.tries.push(format!("{window}: no panel in {elements} elements"));
                continue;
            };
            report.tries.push(format!("{window}: the panel, {elements} elements"));
            self.last_found = Some(place.handle);
            self.ready_process = Some(place.process_id);
            if let Some(on_panel) = &mut self.on_panel {
                on_panel(&panel);
            }
            let signs = panel.switches.iter().map(UiaElement::signs).collect::<Result<Vec<_>, _>>()?;
            let reading = DiscordReading::from_buttons(&signs, panel.is_in_voice);
            let button = match panel.switches.as_slice() {
                [microphone, headphones] if !matches!(reading.headphones, HeadphonesState::Unknown(_)) => Some(UiaButton {
                    microphone: microphone.clone(),
                    headphones: headphones.clone(),
                    on_problem: self.on_problem.clone(),
                }),
                _ => None,
            };
            return Ok(DiscordLook::new(reading, button));
        }
        Ok(self.unknown(UnknownReason::ButtonsNotVisible))
    }

    /// A window that is not visible shows its state one change late, until something asks it to catch up.
    fn fresh_panel(&self, page: &UiaElement) -> Result<Option<DiscordPanel<UiaElement>>, UiaError> {
        let Some(panel) = self.settings.find_panel(page)? else { return Ok(None) };
        // When it fails, the state may be one change late; the signs of the button tell whether they agree. Silence is not
        // such a failure.
        if let Some(Err(silent @ UiaError::Silent(_))) = panel.switches.first().map(UiaElement::scroll_into_view) {
            return Err(silent);
        }
        thread::sleep(Duration::try_from_secs_f64(self.settings.refresh_seconds).unwrap_or_default());
        let fresh = self.settings.read_panel(&panel.element)?;
        // Otherwise the panel itself was replaced meanwhile.
        if fresh.switches.len() == panel.switches.len() { Ok(Some(fresh)) } else { self.settings.find_panel(page) }
    }

    fn unknown(&mut self, reason: UnknownReason) -> DiscordLook<UiaButton> {
        if reason != UnknownReason::DiscordNotAnswering {
            self.ready_process = None;
        }
        DiscordLook::new(DiscordReading::unknown(reason), None)
    }
}

impl DiscordWay for UiaDiscord {
    type Button = UiaButton;

    fn look(&mut self) -> DiscordLook<UiaButton> {
        let mut report = LookReport::default();
        let clock = Instant::now();
        let scope = LookScope::new();
        let look = match self.look_for_panel(&mut report, &scope) {
            Ok(look) => {
                scope.looking.set(false);
                look
            }
            Err(failure) => {
                match failure {
                    UiaError::Silent(what) => report.problem = Some(what),
                    UiaError::Failed(what) => {
                        let problem = format!("the look failed: {what}");
                        (self.on_problem)(&problem);
                        report.problem = Some(problem);
                        // UI Automation itself may be broken, for example after a restart of Explorer: the next look makes it
                        // anew.
                        self.session = None;
                    }
                }
                self.ready_process = None;
                DiscordLook::new(DiscordReading::unknown(UnknownReason::DiscordNotAnswering), None)
            }
        };
        report.questions = scope.questions.get();
        report.elements = scope.elements.get();
        report.milliseconds = clock.elapsed().as_millis();
        self.last_report = report;
        look
    }
}

fn level_name(level: Option<u32>) -> String {
    level.map_or_else(|| "of an unknown level".into(), integrity_levels::name)
}
