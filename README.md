# Precisio

Precisio is a Windows desktop app that combines an auto clicker with a macro recorder and player. It ships as one portable native `.exe` (about 1 MB, no installer, no runtime needed) and is driven mostly by global hotkeys.

## Features

### Auto clicker

- Click interval in hours, minutes, seconds, and milliseconds, typed or set with a slider. The minimum is 1 ms, with a warning below 10 ms.
- Left, right, or middle button; single or double click.
- Repeat a set number of times, or until stopped.
- Click at the cursor, or at fixed coordinates chosen with Pick.
- Optional random jitter for the interval and the position.

### Macro recorder and player

- Records mouse moves, clicks (left, right, middle, X1, X2), vertical and horizontal scrolling, and key presses, along with the time between them.
- Plays back at 0.25x to 100x speed, a set number of times, until stopped, or for a set duration.
- Every event is scheduled from the start of the recording rather than from the previous event, so timing errors do not add up over a long macro. Clicks always replay at their recorded position. [docs/research/tinytask.md](docs/research/tinytask.md) explains why.
- Macros are saved as `.precisio` files (versioned JSON).

### Macro editor

A macro is a list of steps you can arrange like blocks of code, by hand, from a recording, or both. The list, the settings of the selected step, and the playback settings are side by side in the Macro tab. Record adds a recording at the end, or after the selected step.

- Steps: Wait, Click, Scroll, Move cursor, Keyboard key (a single key or a combination such as `Ctrl+S`), Hold for, and Type text (sent as Unicode, independent of keyboard layout).
- Blocks: Repeat (N times or forever) and Hold while, nested up to 8 levels deep.
- Undo and redo, multi-select, drag to reorder, wrap in a block, and fold blocks.
- Before playing, Precisio warns about mistakes such as a key still held at the end or an endless repeat with no Wait inside.

### General

- Default global hotkeys, all changeable in Settings:

  | Key | Action |
  | --- | --- |
  | `F6` | Start or stop the auto clicker |
  | `F8` | Start or stop recording |
  | `F9` | Play the macro |
  | `Esc` | Emergency stop for everything |

  The emergency stop can be rebound but never left empty, and it keeps working while a macro runs.
- Light, dark, or follow Windows theme. Changes apply without a restart.
- Always on top, and minimize to the system tray.
- Settings are stored in `%APPDATA%\Precisio\settings.json`.

## Limitations

- Windows does not let a normal app send input to, or record input from, a window running as administrator (UIPI). To automate such a window, run Precisio as administrator too.
- Mouse positions are recorded as absolute screen coordinates, so games that lock the cursor and read relative movement (for example, a first-person camera) are not supported yet.
- Precisio always stays visible in the taskbar or the tray while it runs. It does not hide itself or try to get around anti-cheat software.

## Requirements

- Windows 10 (version 1809 or later) or Windows 11, x64.

## Building from source

You need [Rust](https://rustup.rs) 1.99 or later, and the Visual Studio Build Tools with the "Desktop development with C++" workload (the linker and the Windows SDK).

```bash
cargo run
cargo test --workspace
cargo build --release
```

The release build is `target/x86_64-pc-windows-msvc/release/Precisio.exe`.

A debug build started with the environment variable `PRECISIO_DRY_RUN` set runs as usual but sends no clicks or keys, which is handy when you work on the interface.

## Project layout

```
crates/
  precisio-core/    Logic with no UI: macro model, file format, click scheduler, playback, recorder, settings
  precisio-win32/   Thin wrappers over Win32: hooks, SendInput, high-resolution timer
  precisio/         The Win32 user interface, drawn with GDI, no UI framework
docs/
  design/           The interface design (FigCraft)
  research/         Notes on how other tools behave
  superpowers/      Design specs and implementation plans
tools/
  logo/             Draws the application icon
```

`precisio-core` contains no unsafe code and talks to the outside world through traits (`InputSimulator`, `Clock`). The tests use a fake clock, so timing behavior is tested without moving the real mouse or sleeping.
