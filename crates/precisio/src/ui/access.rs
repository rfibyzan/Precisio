//! What screen readers hear. Windows calls every owner-drawn button a push button that is never checked, and says
//! the position of a slider as a bare number. This gives them the role and the value they show.

use std::ffi::c_void;
use std::ptr::null_mut;

use windows_sys::Win32::Foundation::HWND;
use windows_sys::Win32::System::Com::{
    CLSCTX_INPROC_SERVER, COINIT_APARTMENTTHREADED, CoCreateInstance, CoInitializeEx,
};
use windows_sys::Win32::UI::Accessibility::*;
use windows_sys::Win32::UI::WindowsAndMessaging::{
    CHILDID_SELF, EVENT_OBJECT_NAMECHANGE, EVENT_OBJECT_STATECHANGE, EVENT_OBJECT_VALUECHANGE, OBJID_CLIENT,
};
use windows_sys::core::{GUID, HRESULT, PCWSTR};

use super::win::wide;

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Role {
    Radio,
    Checkbox,
}

/// `IAccPropServices`, as far as it is used here.
#[repr(C)]
struct PropertyServices {
    table: *const PropertyServicesTable,
}

#[repr(C)]
struct PropertyServicesTable {
    unknown: [usize; 3],
    set_prop_value: usize,
    set_prop_server: usize,
    clear_props: usize,
    set_hwnd_prop: unsafe extern "system" fn(*mut c_void, HWND, u32, u32, GUID, Number) -> HRESULT,
    set_hwnd_prop_str: unsafe extern "system" fn(*mut c_void, HWND, u32, u32, GUID, PCWSTR) -> HRESULT,
}

/// A `VARIANT` that holds a whole number.
#[repr(C)]
struct Number {
    kind: u16,
    reserved: [u16; 3],
    value: i32,
    rest: [u32; 3],
}

const VT_I4: u16 = 3;
const IID_ACC_PROP_SERVICES: GUID = GUID::from_u128(0x6e26e776_04f0_495d_80e4_3330352e3169);

/// Stays for as long as the program. Where Windows cannot make the service, controls keep their usual role.
#[derive(Clone, Copy)]
pub struct Access(*mut PropertyServices);

impl Access {
    pub fn new() -> Access {
        let mut services = null_mut();
        // SAFETY: the identifiers belong to the interface described above.
        unsafe {
            CoInitializeEx(null_mut(), COINIT_APARTMENTTHREADED as u32);
            CoCreateInstance(
                &CAccPropServices,
                null_mut(),
                CLSCTX_INPROC_SERVER,
                &IID_ACC_PROP_SERVICES,
                &mut services,
            );
        }
        Access(services.cast())
    }

    pub fn set_role(self, hwnd: HWND, role: Role) {
        let value = match role {
            Role::Radio => ROLE_SYSTEM_RADIOBUTTON,
            Role::Checkbox => ROLE_SYSTEM_CHECKBUTTON,
        } as i32;
        if !self.0.is_null() {
            let role = Number { kind: VT_I4, reserved: [0; 3], value, rest: [0; 3] };
            // SAFETY: the object lives as long as the program, and the table is the one of its interface.
            unsafe {
                let table = &*(*self.0).table;
                (table.set_hwnd_prop)(self.0.cast(), hwnd, OBJID_CLIENT as u32, CHILDID_SELF, PROPID_ACC_ROLE, role);
            }
        }
    }

    pub fn set_value(self, hwnd: HWND, value: &str) {
        if !self.0.is_null() {
            let value = wide(value);
            // SAFETY: as above, and the text ends with a zero.
            unsafe {
                let table = &*(*self.0).table;
                let (object, id) = (OBJID_CLIENT as u32, PROPID_ACC_VALUE);
                (table.set_hwnd_prop_str)(self.0.cast(), hwnd, object, CHILDID_SELF, id, value.as_ptr());
            }
        }

        notify(hwnd, EVENT_OBJECT_VALUECHANGE);
    }
}

pub fn state_changed(hwnd: HWND) {
    notify(hwnd, EVENT_OBJECT_STATECHANGE);
}

pub fn name_changed(hwnd: HWND) {
    notify(hwnd, EVENT_OBJECT_NAMECHANGE);
}

fn notify(hwnd: HWND, event: u32) {
    // SAFETY: no pointers.
    unsafe { NotifyWinEvent(event, hwnd, OBJID_CLIENT, CHILDID_SELF as i32) };
}
