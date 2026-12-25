//! `%APPDATA%\Precisio\settings.json`. What is in it is up to [`Settings`].

use std::path::PathBuf;
use std::{env, fs, io};

use precisio_core::settings::{MAX_BYTES, Settings};

pub fn path() -> PathBuf {
    PathBuf::from(env::var_os("APPDATA").unwrap_or_default()).join("Precisio").join("settings.json")
}

/// The saved settings, or the defaults when there are none that can be read.
pub fn load() -> Settings {
    let path = path();
    let small = fs::metadata(&path).is_ok_and(|file| file.len() <= MAX_BYTES);
    if small {
        fs::read(path).map_or_else(|_| Settings::default(), |json| Settings::from_json(&json))
    } else {
        Settings::default()
    }
}

/// Writes a new file and moves it over the old one, so a crash or a full disk never leaves half a file.
pub fn save(settings: &Settings) -> io::Result<()> {
    let path = path();
    fs::create_dir_all(path.parent().unwrap_or(&path))?;
    let new = path.with_extension("json.tmp");
    fs::write(&new, settings.to_json())?;
    fs::rename(new, path)
}
