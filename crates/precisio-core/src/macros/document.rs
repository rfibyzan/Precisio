use std::path::{Path, PathBuf};

use super::{MacroEditor, Step};

/// The open macro: its steps with their history, where they came from, and whether they changed since.
#[derive(Debug)]
pub struct MacroDocument {
    pub editor: MacroEditor,
    path: Option<PathBuf>,
    /// The editor's version when the macro was new, opened, or last saved.
    saved: u64,
}

impl MacroDocument {
    pub const EXTENSION: &str = "precisio";

    /// An empty macro without a file.
    pub fn new() -> MacroDocument {
        MacroDocument::from_parts(None, Vec::new())
    }

    pub fn opened(path: PathBuf, steps: Vec<Step>) -> MacroDocument {
        MacroDocument::from_parts(Some(path), steps)
    }

    fn from_parts(path: Option<PathBuf>, steps: Vec<Step>) -> MacroDocument {
        let editor = MacroEditor::new(steps);
        MacroDocument { saved: editor.version(), editor, path }
    }

    pub fn path(&self) -> Option<&Path> {
        self.path.as_deref()
    }

    /// The file name without Precisio's own extension; `None` for a macro that was never saved.
    pub fn name(&self) -> Option<String> {
        let path = self.path()?;
        let own = path.extension().is_some_and(|extension| extension.eq_ignore_ascii_case(Self::EXTENSION));
        let name = if own { path.file_stem() } else { path.file_name() };
        name.map(|name| name.to_string_lossy().into_owned())
    }

    /// Whether there is something to save: the steps are not those of the file. An empty macro without a file is
    /// nothing to save, whatever was done to it.
    pub fn is_dirty(&self) -> bool {
        self.editor.version() != self.saved && !(self.path.is_none() && self.editor.steps().is_empty())
    }

    pub fn saved_as(&mut self, path: PathBuf) {
        self.path = Some(path);
        self.saved = self.editor.version();
    }
}

impl Default for MacroDocument {
    fn default() -> MacroDocument {
        MacroDocument::new()
    }
}

#[cfg(test)]
mod tests {
    use super::super::builders::*;
    use super::*;

    const FILE: &str = r"C:\m\daily-login.precisio";

    fn opened() -> MacroDocument {
        MacroDocument::opened(FILE.into(), vec![wait(1)])
    }

    #[test]
    fn a_new_macro_has_no_file_and_nothing_to_save() {
        let document = MacroDocument::new();
        assert_eq!((document.path(), document.name(), document.is_dirty()), (None, None, false));
    }

    #[test]
    fn an_opened_macro_has_a_name_and_nothing_to_save() {
        let document = opened();
        assert_eq!((document.name().as_deref(), document.is_dirty()), (Some("daily-login"), false));
        assert_eq!(MacroDocument::opened("C:/m/notes.json".into(), vec![]).name().as_deref(), Some("notes.json"));
    }

    #[test]
    fn an_edit_is_something_to_save_until_it_is_undone() {
        let mut document = opened();
        document.editor.add(vec![wait(2)]);
        assert!(document.is_dirty());
        document.editor.undo();
        assert!(!document.is_dirty());
    }

    #[test]
    fn saving_makes_these_steps_the_clean_ones() {
        let mut document = opened();
        document.editor.add(vec![wait(2)]);
        document.saved_as(r"C:\m\other.precisio".into());
        assert_eq!((document.name().as_deref(), document.is_dirty()), (Some("other"), false));

        document.editor.undo();
        assert!(document.is_dirty(), "the file holds the step that was undone");
        document.editor.redo();
        assert!(!document.is_dirty());
    }

    #[test]
    fn an_empty_macro_without_a_file_is_nothing_to_save() {
        let mut document = MacroDocument::new();
        document.editor.add(vec![wait(1)]);
        assert!(document.is_dirty());
        document.editor.delete();
        assert!(!document.is_dirty());
    }

    #[test]
    fn selecting_and_folding_change_nothing() {
        let mut document = MacroDocument::opened(FILE.into(), vec![repeat(2, vec![wait(1)])]);
        document.editor.select(0);
        document.editor.set_folded(true);
        assert!(!document.is_dirty());
    }
}
