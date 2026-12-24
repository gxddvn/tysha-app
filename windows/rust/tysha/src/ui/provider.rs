//! What Narrator, and the check on GitHub, see of the menu and of the window of the installation: their words and buttons,
//! through UI Automation. Windows asks on threads of its own, so the thread of the window leaves here a picture of what it has
//! drawn last. Only the buttons of the installation can have the keyboard: UI Automation is told that those of the menu
//! cannot, and SetFocus does nothing there.

// The names of Windows in the patterns below.
#![allow(non_upper_case_globals)]

use std::sync::{Arc, Mutex, MutexGuard, PoisonError};
use tysha_core::drawing;
use tysha_core::menu_placement::Area;
use windows::Win32::Foundation::HWND;
use windows::Win32::System::Com::SAFEARRAY;
use windows::Win32::System::Ole::{SafeArrayCreateVector, SafeArrayPutElement};
use windows::Win32::System::Variant::{VARIANT, VT_I4};
use windows::Win32::UI::Accessibility::{
    IInvokeProvider, IInvokeProvider_Impl, IRawElementProviderFragment, IRawElementProviderFragment_Impl,
    IRawElementProviderFragmentRoot, IRawElementProviderFragmentRoot_Impl, IRawElementProviderSimple,
    IRawElementProviderSimple_Impl, NavigateDirection, NavigateDirection_FirstChild, NavigateDirection_LastChild,
    NavigateDirection_NextSibling, NavigateDirection_Parent, NavigateDirection_PreviousSibling, ProviderOptions,
    ProviderOptions_ServerSideProvider, StructureChangeType_ChildrenInvalidated, UIA_AutomationFocusChangedEventId,
    UIA_ButtonControlTypeId, UIA_CONTROLTYPE_ID, UIA_ControlTypePropertyId, UIA_E_ELEMENTNOTAVAILABLE, UIA_E_ELEMENTNOTENABLED,
    UIA_HasKeyboardFocusPropertyId, UIA_HelpTextPropertyId, UIA_InvokePatternId, UIA_IsContentElementPropertyId,
    UIA_IsControlElementPropertyId, UIA_IsEnabledPropertyId, UIA_IsKeyboardFocusablePropertyId, UIA_ItemStatusPropertyId,
    UIA_NamePropertyId, UIA_PATTERN_ID, UIA_PROPERTY_ID, UIA_TextControlTypeId, UiaAppendRuntimeId, UiaHostProviderFromHwnd,
    UiaRaiseAutomationEvent, UiaRaiseStructureChangedEvent, UiaRect,
};
use windows::core::{Error, IUnknown, IUnknownImpl, Result, implement_decl};

/// Called on a thread of Windows, so it only leaves a note for the thread of the window.
pub type Ask = Arc<dyn Fn() + Send + Sync>;

/// A word or a button of a window.
#[derive(Clone)]
pub struct Element {
    /// The same for the same button as long as it is there.
    pub id: i32,
    pub name: String,
    pub help: String,
    pub is_chosen: bool,
    pub is_enabled: bool,
    /// In pixels of the screen.
    pub area: Area,
    /// Presses the button. None for words.
    pub press: Option<Ask>,
    /// None for what can never have the keyboard.
    pub keyboard: Option<Keyboard>,
}

#[derive(Clone)]
pub struct Keyboard {
    pub is_here: bool,
    /// Brings it to the button.
    pub take: Ask,
}

#[derive(Default)]
struct Drawn {
    name: String,
    area: Option<Area>,
    elements: Vec<Element>,
}

/// A window as it was drawn last.
pub struct Seen {
    window: isize,
    kind: UIA_CONTROLTYPE_ID,
    drawn: Mutex<Drawn>,
}

impl Seen {
    /// `kind` is what the window itself is for UI Automation.
    pub fn new(window: HWND, kind: UIA_CONTROLTYPE_ID) -> Arc<Self> {
        Arc::new(Self { window: window.0 as isize, kind, drawn: Mutex::default() })
    }

    fn drawn(&self) -> MutexGuard<'_, Drawn> {
        self.drawn.lock().unwrap_or_else(PoisonError::into_inner)
    }

    pub fn update(&self, name: &str, area: Area, elements: Vec<Element>) {
        *self.drawn() = Drawn { name: name.to_owned(), area: Some(area), elements };
    }

    /// The window has moved, with everything in it.
    pub fn moved(&self, area: Area) {
        let mut drawn = self.drawn();
        let Some(before) = drawn.area.replace(area) else { return };
        let (x, y) = (area.left - before.left, area.top - before.top);
        for element in &mut drawn.elements {
            element.area = drawing::moved(element.area, x, y);
        }
    }

    /// Tells Narrator that the keyboard has come to this button.
    pub fn tell_focus(self: &Arc<Self>, id: i32) {
        let button: IRawElementProviderSimple = Child { seen: self.clone(), id }.into();
        // SAFETY: the provider counts its own references.
        let _ = unsafe { UiaRaiseAutomationEvent(&button, UIA_AutomationFocusChangedEventId) };
    }

    /// Tells Narrator that the window shows another page. WPF does it by itself.
    pub fn tell_new_page(self: &Arc<Self>) {
        let window: IRawElementProviderSimple = self.root().into();
        // SAFETY: the provider counts its own references. Only a removed child has to be named.
        let _ =
            unsafe { UiaRaiseStructureChangedEvent(&window, StructureChangeType_ChildrenInvalidated, std::ptr::null_mut(), 0) };
    }

    /// The window has closed: whoever still holds an element of it is told that it is gone.
    pub fn clear(&self) {
        *self.drawn() = Drawn::default();
    }

    fn element(&self, id: i32) -> Result<Element> {
        self.drawn().elements.iter().find(|element| element.id == id).cloned().ok_or_else(not_available)
    }

    fn root(self: &Arc<Self>) -> Root {
        Root { seen: self.clone() }
    }

    fn fragment(self: &Arc<Self>, id: i32) -> IRawElementProviderFragment {
        Child { seen: self.clone(), id }.into()
    }
}

fn not_available() -> Error {
    Error::from_hresult(windows::core::HRESULT(UIA_E_ELEMENTNOTAVAILABLE as i32))
}

/// S_OK with nothing: how UI Automation is told that there is no such thing.
fn nothing<T>() -> Result<T> {
    Err(Error::empty())
}

pub fn root(seen: &Arc<Seen>) -> IRawElementProviderSimple {
    seen.root().into()
}

fn rectangle(area: Area) -> UiaRect {
    UiaRect { left: area.left, top: area.top, width: area.width(), height: area.height() }
}

/// The window itself.
struct Root {
    seen: Arc<Seen>,
}

implement_decl! {
    impl Root as Root_Impl: [IRawElementProviderSimple, IRawElementProviderFragment, IRawElementProviderFragmentRoot]
}

impl IRawElementProviderSimple_Impl for Root_Impl {
    fn ProviderOptions(&self) -> Result<ProviderOptions> {
        Ok(ProviderOptions_ServerSideProvider)
    }

    fn GetPatternProvider(&self, _pattern: UIA_PATTERN_ID) -> Result<IUnknown> {
        nothing()
    }

    fn GetPropertyValue(&self, property: UIA_PROPERTY_ID) -> Result<VARIANT> {
        Ok(match property {
            UIA_ControlTypePropertyId => self.seen.kind.0.into(),
            UIA_NamePropertyId => self.seen.drawn().name.as_str().into(),
            UIA_IsKeyboardFocusablePropertyId | UIA_HasKeyboardFocusPropertyId => false.into(),
            _ => VARIANT::default(),
        })
    }

    fn HostRawElementProvider(&self) -> Result<IRawElementProviderSimple> {
        // SAFETY: Windows refuses a window that is gone.
        unsafe { UiaHostProviderFromHwnd(HWND(self.seen.window as *mut _)) }
    }
}

impl IRawElementProviderFragment_Impl for Root_Impl {
    fn Navigate(&self, direction: NavigateDirection) -> Result<IRawElementProviderFragment> {
        let id = {
            let drawn = self.seen.drawn();
            match direction {
                NavigateDirection_FirstChild => drawn.elements.first().map(|element| element.id),
                NavigateDirection_LastChild => drawn.elements.last().map(|element| element.id),
                // Windows itself knows what is around a window.
                _ => None,
            }
        };
        id.map_or_else(nothing, |id| Ok(self.seen.fragment(id)))
    }

    fn GetRuntimeId(&self) -> Result<*mut SAFEARRAY> {
        // That of the window.
        nothing()
    }

    fn BoundingRectangle(&self) -> Result<UiaRect> {
        self.seen.drawn().area.map(rectangle).ok_or_else(not_available)
    }

    fn GetEmbeddedFragmentRoots(&self) -> Result<*mut SAFEARRAY> {
        nothing()
    }

    fn SetFocus(&self) -> Result<()> {
        Ok(())
    }

    fn FragmentRoot(&self) -> Result<IRawElementProviderFragmentRoot> {
        Ok(self.to_interface())
    }
}

impl IRawElementProviderFragmentRoot_Impl for Root_Impl {
    fn ElementProviderFromPoint(&self, x: f64, y: f64) -> Result<IRawElementProviderFragment> {
        // The later ones are above the earlier.
        let id = self.seen.drawn().elements.iter().rev().find(|element| element.area.contains(x, y)).map(|element| element.id);
        id.map_or_else(nothing, |id| Ok(self.seen.fragment(id)))
    }

    fn GetFocus(&self) -> Result<IRawElementProviderFragment> {
        let has_it = |element: &&Element| element.keyboard.as_ref().is_some_and(|keyboard| keyboard.is_here);
        let id = self.seen.drawn().elements.iter().find(has_it).map(|element| element.id);
        id.map_or_else(nothing, |id| Ok(self.seen.fragment(id)))
    }
}

/// One word or button.
struct Child {
    seen: Arc<Seen>,
    id: i32,
}

implement_decl! {
    impl Child as Child_Impl: [IRawElementProviderSimple, IRawElementProviderFragment, IInvokeProvider]
}

impl IRawElementProviderSimple_Impl for Child_Impl {
    fn ProviderOptions(&self) -> Result<ProviderOptions> {
        Ok(ProviderOptions_ServerSideProvider)
    }

    fn GetPatternProvider(&self, pattern: UIA_PATTERN_ID) -> Result<IUnknown> {
        if pattern == UIA_InvokePatternId && self.seen.element(self.id)?.press.is_some() {
            return Ok(self.to_interface::<IInvokeProvider>().into());
        }
        nothing()
    }

    fn GetPropertyValue(&self, property: UIA_PROPERTY_ID) -> Result<VARIANT> {
        let element = self.seen.element(self.id)?;
        Ok(match property {
            UIA_ControlTypePropertyId if element.press.is_some() => UIA_ButtonControlTypeId.0.into(),
            UIA_ControlTypePropertyId => UIA_TextControlTypeId.0.into(),
            UIA_NamePropertyId => element.name.as_str().into(),
            UIA_HelpTextPropertyId if !element.help.is_empty() => element.help.as_str().into(),
            UIA_ItemStatusPropertyId if element.is_chosen => "chosen".into(),
            UIA_IsEnabledPropertyId => element.is_enabled.into(),
            UIA_IsControlElementPropertyId | UIA_IsContentElementPropertyId => true.into(),
            UIA_IsKeyboardFocusablePropertyId => (element.keyboard.is_some() && element.is_enabled).into(),
            UIA_HasKeyboardFocusPropertyId => element.keyboard.is_some_and(|keyboard| keyboard.is_here).into(),
            _ => VARIANT::default(),
        })
    }

    fn HostRawElementProvider(&self) -> Result<IRawElementProviderSimple> {
        nothing()
    }
}

impl IRawElementProviderFragment_Impl for Child_Impl {
    fn Navigate(&self, direction: NavigateDirection) -> Result<IRawElementProviderFragment> {
        if direction == NavigateDirection_Parent {
            return Ok(self.seen.root().into());
        }
        let id = {
            let drawn = self.seen.drawn();
            let at = drawn.elements.iter().position(|element| element.id == self.id).ok_or_else(not_available)?;
            let next = match direction {
                NavigateDirection_NextSibling => at.checked_add(1),
                NavigateDirection_PreviousSibling => at.checked_sub(1),
                _ => None,
            };
            next.and_then(|at| drawn.elements.get(at)).map(|element| element.id)
        };
        id.map_or_else(nothing, |id| Ok(self.seen.fragment(id)))
    }

    fn GetRuntimeId(&self) -> Result<*mut SAFEARRAY> {
        // SAFETY: a new array of two numbers, which UI Automation frees.
        unsafe {
            let array = SafeArrayCreateVector(VT_I4, 0, 2);
            if array.is_null() {
                return Err(Error::from_hresult(windows::Win32::Foundation::E_OUTOFMEMORY));
            }
            for (at, number) in [(0i32, UiaAppendRuntimeId as i32), (1, self.id)] {
                SafeArrayPutElement(array, &at, (&raw const number).cast())?;
            }
            Ok(array)
        }
    }

    fn BoundingRectangle(&self) -> Result<UiaRect> {
        Ok(rectangle(self.seen.element(self.id)?.area))
    }

    fn GetEmbeddedFragmentRoots(&self) -> Result<*mut SAFEARRAY> {
        nothing()
    }

    fn SetFocus(&self) -> Result<()> {
        if let Some(keyboard) = self.seen.element(self.id)?.keyboard {
            (keyboard.take)();
        }
        Ok(())
    }

    fn FragmentRoot(&self) -> Result<IRawElementProviderFragmentRoot> {
        Ok(self.seen.root().into())
    }
}

impl IInvokeProvider_Impl for Child_Impl {
    fn Invoke(&self) -> Result<()> {
        // Answers at once, as UI Automation wants, and the thread of the window does the work.
        let element = self.seen.element(self.id)?;
        if !element.is_enabled {
            return Err(Error::from_hresult(windows::core::HRESULT(UIA_E_ELEMENTNOTENABLED as i32)));
        }
        element.press.ok_or_else(not_available)?();
        Ok(())
    }
}
