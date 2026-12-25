//! Opening and saving `.precisio` files, and the dialogs around it.

use std::ffi::OsString;
use std::os::windows::ffi::OsStringExt;
use std::path::{Path, PathBuf};
use std::ptr::null_mut;
use std::{fs, io};

use precisio_core::macros::file::{self, FormatErrorKind, MAX_BYTES};
use precisio_core::macros::{MacroDocument, Step};
use windows_sys::Win32::Foundation::HWND;
use windows_sys::Win32::UI::Controls::Dialogs::{
    GetOpenFileNameW, GetSaveFileNameW, OFN_EXPLORER, OFN_FILEMUSTEXIST, OFN_NOCHANGEDIR, OFN_OVERWRITEPROMPT,
    OFN_PATHMUSTEXIST, OPENFILENAMEW,
};
use windows_sys::Win32::UI::Controls::{
    TASKDIALOG_BUTTON, TASKDIALOGCONFIG, TDF_ALLOW_DIALOG_CANCELLATION, TDF_POSITION_RELATIVE_TO_WINDOW,
    TaskDialogIndirect,
};
use windows_sys::Win32::UI::WindowsAndMessaging::{IDCANCEL, IDNO, IDYES};

use crate::strings;
use crate::ui::win;

/// Reads a macro, or says why it cannot be opened.
pub fn read(path: &Path) -> Result<Vec<Step>, String> {
    // Looked at before reading, so that a huge file never fills the memory.
    let size = fs::metadata(path).map_err(|error| strings::reason(&error))?.len();
    if size > MAX_BYTES {
        return Err(strings::OPEN_FAILED_TOO_LARGE.to_string());
    }

    let json = fs::read(path).map_err(|error| strings::reason(&error))?;
    file::read(&json).map_err(|error| match error.kind {
        FormatErrorKind::UnsupportedVersion => strings::OPEN_FAILED_NEWER.to_string(),
        _ => strings::open_failed_invalid(&error.path),
    })
}

/// Writes a new file and moves it over the old one, so a crash or a full disk never leaves half a macro.
pub fn write(path: &Path, steps: &[Step]) -> io::Result<()> {
    let mut new = path.as_os_str().to_owned();
    new.push(".tmp");
    let new = PathBuf::from(new);
    let written = fs::write(&new, file::write(steps)).and_then(|()| fs::rename(&new, path));
    if written.is_err() {
        let _ = fs::remove_file(&new);
    }

    written
}

pub fn ask_open(owner: HWND) -> Option<PathBuf> {
    ask(owner, "", OFN_FILEMUSTEXIST, GetOpenFileNameW)
}

pub fn ask_save(owner: HWND, name: &str) -> Option<PathBuf> {
    ask(owner, &format!("{name}.{}", MacroDocument::EXTENSION), OFN_OVERWRITEPROMPT, GetSaveFileNameW)
}

fn ask(
    owner: HWND,
    name: &str,
    flags: u32,
    dialog: unsafe extern "system" fn(*mut OPENFILENAMEW) -> i32,
) -> Option<PathBuf> {
    // Long enough for every path Windows can have.
    let mut path = vec![0u16; 32_768];
    let name: Vec<u16> = name.encode_utf16().collect();
    path[..name.len()].copy_from_slice(&name);
    let filter = win::wide(&format!("{}\0*.{}\0", strings::MACRO_FILES, MacroDocument::EXTENSION));
    let extension = win::wide(MacroDocument::EXTENSION);
    let mut question = OPENFILENAMEW {
        lStructSize: size_of::<OPENFILENAMEW>() as u32,
        hwndOwner: owner,
        lpstrFilter: filter.as_ptr(),
        lpstrFile: path.as_mut_ptr(),
        nMaxFile: path.len() as u32,
        lpstrDefExt: extension.as_ptr(),
        Flags: OFN_EXPLORER | OFN_PATHMUSTEXIST | OFN_NOCHANGEDIR | flags,
        ..Default::default()
    };
    // SAFETY: the texts live until the dialog is closed, and the filter ends with two zeros.
    if unsafe { dialog(&mut question) } == 0 {
        return None;
    }

    let length = path.iter().position(|&unit| unit == 0).unwrap_or(path.len());
    Some(PathBuf::from(OsString::from_wide(&path[..length])))
}

/// What to do with changes that are not saved.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Unsaved {
    Save,
    Discard,
    Cancel,
}

pub fn ask_unsaved(owner: HWND, name: &str) -> Unsaved {
    let texts = [strings::APP, strings::SAVE_CHANGES, &strings::changes_not_saved(name)].map(win::wide);
    let labels = [strings::SAVE, strings::DONT_SAVE, strings::CANCEL].map(win::wide);
    let button = |id, label: &Vec<u16>| TASKDIALOG_BUTTON { nButtonID: id, pszButtonText: label.as_ptr() };
    let buttons = [button(IDYES, &labels[0]), button(IDNO, &labels[1]), button(IDCANCEL, &labels[2])];
    let config = TASKDIALOGCONFIG {
        cbSize: size_of::<TASKDIALOGCONFIG>() as u32,
        hwndParent: owner,
        dwFlags: TDF_ALLOW_DIALOG_CANCELLATION | TDF_POSITION_RELATIVE_TO_WINDOW,
        pszWindowTitle: texts[0].as_ptr(),
        pszMainInstruction: texts[1].as_ptr(),
        pszContent: texts[2].as_ptr(),
        cButtons: buttons.len() as u32,
        pButtons: buttons.as_ptr(),
        nDefaultButton: IDYES,
        ..Default::default()
    };
    let mut pressed = IDCANCEL;
    // SAFETY: everything the dialog points at lives until it is closed.
    unsafe { TaskDialogIndirect(&config, &mut pressed, null_mut(), null_mut()) };
    match pressed {
        IDYES => Unsaved::Save,
        IDNO => Unsaved::Discard,
        _ => Unsaved::Cancel,
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn a_saved_macro_opens_again() {
        let path = std::env::temp_dir().join(format!("precisio-test-{}.precisio", std::process::id()));
        let steps = vec![Step::Wait { us: 1_500_000 }, Step::repeat(Some(3), vec![Step::Text("hello".into())])];
        write(&path, &[Step::Wait { us: 1 }]).unwrap();
        write(&path, &steps).unwrap();
        assert_eq!(read(&path), Ok(steps));
        assert!(!path.with_extension("precisio.tmp").exists());

        fs::write(&path, b"{\"version\":99,\"steps\":[]}").unwrap();
        assert_eq!(read(&path), Err(strings::OPEN_FAILED_NEWER.to_string()));
        fs::write(&path, b"no macro").unwrap();
        assert_eq!(read(&path), Err("This file isn’t a valid Precisio macro.".to_string()));
        fs::write(&path, br#"{"version":1,"steps":[{"type":"teleport"}]}"#).unwrap();
        assert!(read(&path).unwrap_err().ends_with("The mistake is at steps[0]."));
        fs::remove_file(&path).unwrap();
        assert!(read(&path).is_err());
    }

    #[test]
    fn a_file_that_cannot_be_written_leaves_nothing_behind() {
        let folder = std::env::temp_dir().join(format!("precisio-test-{}-missing", std::process::id()));
        assert!(write(&folder.join("a.precisio"), &[]).is_err());
        assert!(!folder.exists());
    }
}
