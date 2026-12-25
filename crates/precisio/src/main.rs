//! Precisio: an auto clicker and a macro recorder in one small window.

#![windows_subsystem = "windows"]

use std::panic;
use std::process::ExitCode;
use std::ptr::null_mut;
use std::thread;

use windows_sys::Win32::System::SystemInformation::{
    OSVERSIONINFOEXW, VER_BUILDNUMBER, VER_MAJORVERSION, VER_MINORVERSION, VerSetConditionMask, VerifyVersionInfoW,
};
use windows_sys::Win32::System::SystemServices::VER_GREATER_EQUAL;
use windows_sys::Win32::UI::HiDpi::{DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2, SetProcessDpiAwarenessContext};
use windows_sys::Win32::UI::WindowsAndMessaging::MB_ICONERROR;

use crate::app::App;
use crate::ui::{GdiPlus, win};

mod action;
mod app;
mod clicker_page;
mod macro_files;
mod macro_page;
mod picker;
mod session;
mod settings_page;
mod step_list;
mod step_panel;
mod storage;
mod strings;
mod title_bar;
mod tray;
mod ui;

fn main() -> ExitCode {
    if !is_windows_10_1809() {
        win::message_box(null_mut(), strings::APP, strings::NEEDS_WINDOWS_10, MB_ICONERROR);
        return ExitCode::FAILURE;
    }

    panic::set_hook(Box::new(|info| {
        session::stop_current();
        let text = info.to_string();
        // On a thread of its own: this one may be in the middle of painting, and a message box paints again.
        let shown = thread::spawn(move || win::message_box(null_mut(), strings::STOPPED, &text, MB_ICONERROR));
        let _ = shown.join();
    }));

    // The manifest asks for it too; this is for programs that start Precisio without looking at the manifest.
    // SAFETY: called before there are windows.
    unsafe { SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2) };
    let _drawing = GdiPlus::start();
    App::open().work();
    ExitCode::SUCCESS
}

/// The first version with everything the window uses: the DPI of each monitor, and exact timers.
fn is_windows_10_1809() -> bool {
    let mut version = OSVERSIONINFOEXW {
        dwOSVersionInfoSize: size_of::<OSVERSIONINFOEXW>() as u32,
        dwMajorVersion: 10,
        dwMinorVersion: 0,
        dwBuildNumber: 17763,
        ..Default::default()
    };
    let parts = [VER_MAJORVERSION, VER_MINORVERSION, VER_BUILDNUMBER];
    // SAFETY: `version` is ours, and has its size in it.
    unsafe {
        let at_least = |mask, &part: &u32| VerSetConditionMask(mask, part, VER_GREATER_EQUAL as u8);
        let mask = parts.iter().fold(0, at_least);
        VerifyVersionInfoW(&mut version, parts[0] | parts[1] | parts[2], mask) != 0
    }
}
