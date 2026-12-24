//! What Narrator, and the check on GitHub, see of the menu: its words and buttons, through UI Automation. Windows asks on
//! threads of its own, so the thread of the menu leaves here a picture of what it has drawn last. Nothing here can take the
//! keyboard: UI Automation is told so, and SetFocus does nothing.

// The names of Windows in the patterns below.
#![allow(non_upper_case_globals)]

use super::mailbox::{Mailbox, Note};
use std::sync::{Arc, Mutex, MutexGuard, PoisonError};
use tysha_core::menu_layout::Action;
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
    ProviderOptions_ServerSideProvider, UIA_ButtonControlTypeId, UIA_ControlTypePropertyId, UIA_E_ELEMENTNOTAVAILABLE,
    UIA_HasKeyboardFocusPropertyId, UIA_HelpTextPropertyId, UIA_InvokePatternId, UIA_IsContentElementPropertyId,
    UIA_IsControlElementPropertyId, UIA_IsEnabledPropertyId, UIA_IsKeyboardFocusablePropertyId, UIA_ItemStatusPropertyId,
    UIA_NamePropertyId, UIA_PATTERN_ID, UIA_PROPERTY_ID, UIA_PaneControlTypeId, UIA_TextControlTypeId, UiaAppendRuntimeId,
    UiaHostProviderFromHwnd, UiaRect,
};
use windows::core::{Error, IUnknown, IUnknownImpl, Result, implement_decl};

/// A word or a button of the menu.
#[derive(Clone, Debug)]
pub struct Element {
    /// The same for the same button as long as the menu is open.
    pub id: i32,
    pub name: String,
    pub help: String,
    pub is_chosen: bool,
    /// In pixels of the screen.
    pub area: Area,
    /// None for words.
    pub action: Option<Action>,
}

#[derive(Default)]
struct Drawn {
    area: Option<Area>,
    elements: Vec<Element>,
}

/// The menu as it was drawn last.
pub struct Seen {
    window: isize,
    drawn: Mutex<Drawn>,
    mailbox: Arc<Mailbox>,
}

impl Seen {
    pub fn new(window: HWND, mailbox: Arc<Mailbox>) -> Arc<Self> {
        Arc::new(Self { window: window.0 as isize, drawn: Mutex::default(), mailbox })
    }

    fn drawn(&self) -> MutexGuard<'_, Drawn> {
        self.drawn.lock().unwrap_or_else(PoisonError::into_inner)
    }

    pub fn update(&self, area: Area, elements: Vec<Element>) {
        *self.drawn() = Drawn { area: Some(area), elements };
    }

    /// The menu has closed: whoever still holds an element of it is told that it is gone.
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

/// The window of the menu.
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
            UIA_ControlTypePropertyId => UIA_PaneControlTypeId.0.into(),
            UIA_NamePropertyId => "Tysha".into(),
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
        nothing()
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
        if pattern == UIA_InvokePatternId && self.seen.element(self.id)?.action.is_some() {
            return Ok(self.to_interface::<IInvokeProvider>().into());
        }
        nothing()
    }

    fn GetPropertyValue(&self, property: UIA_PROPERTY_ID) -> Result<VARIANT> {
        let element = self.seen.element(self.id)?;
        Ok(match property {
            UIA_ControlTypePropertyId if element.action.is_some() => UIA_ButtonControlTypeId.0.into(),
            UIA_ControlTypePropertyId => UIA_TextControlTypeId.0.into(),
            UIA_NamePropertyId => element.name.as_str().into(),
            UIA_HelpTextPropertyId if !element.help.is_empty() => element.help.as_str().into(),
            UIA_ItemStatusPropertyId if element.is_chosen => "chosen".into(),
            UIA_IsEnabledPropertyId | UIA_IsControlElementPropertyId | UIA_IsContentElementPropertyId => true.into(),
            UIA_IsKeyboardFocusablePropertyId | UIA_HasKeyboardFocusPropertyId => false.into(),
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
        Ok(())
    }

    fn FragmentRoot(&self) -> Result<IRawElementProviderFragmentRoot> {
        Ok(self.seen.root().into())
    }
}

impl IInvokeProvider_Impl for Child_Impl {
    fn Invoke(&self) -> Result<()> {
        // Answers at once, as UI Automation wants, and the thread of the menu does the work.
        let action = self.seen.element(self.id)?.action.ok_or_else(not_available)?;
        self.seen.mailbox.leave(Note::Invoked(action));
        Ok(())
    }
}
