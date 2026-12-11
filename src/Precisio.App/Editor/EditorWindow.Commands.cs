using System.Globalization;
using Precisio.App.Resources;
using Precisio.App.Ui;
using Precisio.Core.Input;
using Precisio.Core.Macros;
using Precisio.Core.Macros.Editing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Precisio.App.Editor;

internal sealed unsafe partial class EditorWindow
{
    /// <summary>The Tambah menu, in order; <c>null</c> is a separator.</summary>
    private static readonly StepKind?[] s_addMenu =
    [
        StepKind.Click, StepKind.Scroll, StepKind.Move, StepKind.Key, StepKind.TypeText, null,
        StepKind.Wait, StepKind.HoldFor, null,
        StepKind.Repeat, StepKind.HoldWhile,
    ];

    /// <summary>Fires once, a moment after the last edit of a burst; see <see cref="ReturnMemory"/>.</summary>
    private const nuint CollectTimer = 1;
    private const uint CollectDelayMs = 1000;

    /// <summary>Moves the playing-row mark a few times a second, like the auto clicker's status.</summary>
    private const nuint PlaybackTimer = 2;
    private const uint PlaybackRefreshMs = 100;

    /// <summary>What "Tidak" goes back to: the macro when the editor opened, or when it was last saved.</summary>
    private Macro _original = null!;
    private bool _originalDirty;

    /// <summary>Runs an editor shortcut aimed at this editor; the message loop calls it before anything else.</summary>
    /// <returns><c>true</c> if the key was an editor shortcut and must not be dispatched.</returns>
    public static bool TranslateShortcut(MSG* message)
    {
        if ((message->message != PInvoke.WM_KEYDOWN && message->message != PInvoke.WM_SYSKEYDOWN)
            || Current is not { } editor
            || PInvoke.GetAncestor(message->hwnd, GET_ANCESTOR_FLAGS.GA_ROOT) != editor.Handle)
        {
            return false;
        }

        var modifiers = new ShortcutModifiers(
            Ctrl: PInvoke.GetKeyState(0x11) < 0,
            Shift: PInvoke.GetKeyState(0x10) < 0,
            Alt: message->message == PInvoke.WM_SYSKEYDOWN && (message->lParam.Value & (1 << 29)) != 0);
        ShortcutFocus focus = editor.FocusKind(PInvoke.GetFocus());
        if (EditorShortcuts.Find(new Key((ushort)message->wParam.Value), modifiers, focus) is not { } command)
        {
            return false;
        }

        if (focus == ShortcutFocus.TextField)
        {
            // Save and Duplicate act on what was typed: apply it first. A field that is not valid stays red.
            editor.CommitFocusedField();
        }

        bool repeat = (message->lParam.Value & (1 << 30)) != 0;
        if (!(repeat && command == EditorCommand.Save))
        {
            editor.Run(command);
        }

        return true;
    }

    /// <summary>Closes the editor, asking first if the macro changed since it opened or was last saved.</summary>
    /// <returns><c>false</c> if the user chose to keep it open.</returns>
    public bool Close()
    {
        CommitFocusedField();
        MacroDocument document = _host.Document;
        if (document.Macro.Equals(_original))
        {
            // Everything was undone: the tab goes back to how it was, not "changed".
            document.Restore(_original, _originalDirty);
            _host.DocumentChanged();
        }
        else
        {
            string body = string.Format(CultureInfo.CurrentCulture, Strings.UnsavedBody, document.FileName ?? Strings.MacroUntitled);
            MESSAGEBOX_RESULT answer = _host.Modal(() => PInvoke.MessageBox(Handle, body, Strings.UnsavedTitle,
                MESSAGEBOX_STYLE.MB_YESNOCANCEL | MESSAGEBOX_STYLE.MB_ICONWARNING));
            switch (answer)
            {
                case MESSAGEBOX_RESULT.IDYES when !_host.Save(Handle):
                    return false;
                case MESSAGEBOX_RESULT.IDYES:
                    break;
                case MESSAGEBOX_RESULT.IDNO:
                    document.Restore(_original, _originalDirty);
                    _host.DocumentChanged();
                    break;
                default:
                    return false;
            }
        }

        _closing = true;
        PInvoke.DestroyWindow(Handle);
        return true;
    }

    /// <summary>The host's document changed (an edit here, or a save from either window): refresh the title.</summary>
    public void DocumentChanged()
    {
        MacroDocument document = _host.Document;
        if (!document.IsDirty)
        {
            // Saved: "Tidak" now goes back to what is on disk.
            _original = document.Macro;
            _originalDirty = false;
        }

        UpdateTitle();
        RedrawHeader();
    }

    private void OnCommand(int id, uint notification)
    {
        if (_fields.Find(f => f.Id == id) is { } field)
        {
            OnFieldNotification(field, notification);
            return;
        }

        // Enter and Esc from the dialog manager: the editor has no default button, and Esc is the emergency stop.
        // Enter in a one-line field of the panel applies that field; the text field takes Enter as a new line.
        if (id == IdOk)
        {
            HWND focus = PInvoke.GetFocus();
            if (IsInspectorEdit(focus) && focus != _text.Edit && _form is not null)
            {
                Commit(ReadControls());
            }

            return;
        }

        if (id == IdCancel || notification != Native.BN_CLICKED || OnPanelButton(id))
        {
            return;
        }

        if (id == _testPlay.Id)
        {
            CommitFocusedField();
            _host.TogglePlay();
            return;
        }

        if (id == _record.Id)
        {
            CommitFocusedField();
            _host.ToggleRecord();
            return;
        }

        if (id == _add.Id)
        {
            Run(EditorCommand.AddStep);
        }
        else if (id == _duplicate.Id)
        {
            Run(EditorCommand.Duplicate);
        }
        else if (id == _delete.Id)
        {
            Run(EditorCommand.Delete);
        }
        else if (id == _save.Id)
        {
            Run(EditorCommand.Save);
        }
    }

    private void Run(EditorCommand command)
    {
        switch (command)
        {
            case EditorCommand.AddStep:
                if (ChooseKind() is { } kind)
                {
                    PInvoke.GetCursorPos(out System.Drawing.Point cursor);
                    Applied(_editor.Add(StepDefaults.Create(kind, new ScreenPoint(cursor.X, cursor.Y))));

                    // Keep the keyboard on the new row, wherever the command came from.
                    PInvoke.SetFocus(_list.Handle);
                }

                break;
            case EditorCommand.Delete:
                Applied(_editor.Delete());
                break;
            case EditorCommand.Duplicate:
                Applied(_editor.Duplicate());
                break;
            case EditorCommand.MoveUp:
                Applied(_editor.MoveUp());
                break;
            case EditorCommand.MoveDown:
                Applied(_editor.MoveDown());
                break;
            case EditorCommand.Undo:
                Applied(_editor.Undo());
                break;
            case EditorCommand.Redo:
                Applied(_editor.Redo());
                break;
            case EditorCommand.Save:
                _host.Save(Handle);
                break;
            case EditorCommand.Wrap:
                Wrap();
                break;
            case EditorCommand.Unwrap:
                Applied(_editor.Unwrap());
                break;
        }
    }

    /// <summary>Recording started or stopped, from Rekam di sini, the Macro tab or F8.</summary>
    public void RecordingChanged()
    {
        bool recording = _host.IsRecording;
        _record.Danger = recording;
        _record.Text = recording ? Strings.Stop : Strings.EditorRecordHere;
        PInvoke.SetWindowText(_record.Hwnd, _record.Text);
        PInvoke.EnableWindow(_testPlay.Hwnd, !recording);
        Layout();
    }

    /// <summary>Puts a finished recording after the selection, as one undo step, and selects it.</summary>
    public void InsertRecording(StepList steps)
    {
        CommitFocusedField();
        Applied(_editor.AddRange(steps));
    }

    /// <summary>The macro started or stopped playing, from Uji putar, the Macro tab or F9.</summary>
    public void PlaybackChanged()
    {
        bool playing = _host.IsPlaying;
        PInvoke.EnableWindow(_record.Hwnd, !playing);
        _testPlay.Danger = playing;
        _testPlay.Text = playing ? Strings.Stop : Strings.EditorTestPlay;
        PInvoke.SetWindowText(_testPlay.Hwnd, _testPlay.Text); // Screen readers read the window text.
        if (playing)
        {
            PInvoke.SetTimer(Handle, PlaybackTimer, PlaybackRefreshMs, null);
            _list.SetPlaying(_host.PlaybackPosition?.Path);
        }
        else
        {
            PInvoke.KillTimer(Handle, PlaybackTimer);
            _list.SetPlaying(null);
        }

        Layout();
    }

    /// <summary>Bungkus: asks for Ulangi or Tahan sambil under the active row, then wraps the selection in it.</summary>
    private void Wrap()
    {
        if (_editor.Selected < 0)
        {
            Applied(false);
            return;
        }

        (int x, int y) = _list.RowAnchor(_editor.Selected);
        StepKind[] kinds = [StepKind.Repeat, StepKind.HoldWhile];
        int chosen = PopupChoice.ChooseIndexAt(Handle, x, y, [.. kinds.Select(StepText.KindName)], new bool[kinds.Length], null,
            _host.Modal);
        if (chosen >= 0)
        {
            WrapIn(kinds[chosen]);
        }
    }

    private void WrapIn(StepKind kind)
    {
        var empty = (BlockStep)StepDefaults.Create(kind, default);
        Applied(_editor.Wrap(steps => empty with { Steps = steps }));
        PInvoke.SetFocus(_list.Handle);
    }

    /// <summary>A drag in the list ended on a line. A drop where nothing changes stays silent.</summary>
    private void DropSteps(int row)
    {
        if (_editor.MoveTo(row))
        {
            Applied(true);
        }
    }

    /// <summary>The list's right-click menu: what can be done with the selected steps.</summary>
    private void OpenRowMenu(int x, int y)
    {
        StepRow active = _editor.Rows[_editor.Selected];
        bool block = active.Step is BlockStep;
        bool folded = active.IsFolded;
        string?[] items =
        [
            Format(Strings.MenuWrapIn, StepText.KindName(StepKind.Repeat)) + "\tCtrl+G",
            Format(Strings.MenuWrapIn, StepText.KindName(StepKind.HoldWhile)),
            Strings.MenuUnwrap + "\tCtrl+Shift+G",
            null,
            (folded ? Strings.MenuUnfold : Strings.MenuFold) + (folded ? "\tâ†’" : "\tâ†"),
            null,
            Strings.EditorDuplicate + "\tCtrl+D",
            Strings.EditorDelete + "\tDel",
        ];
        bool[] enabled = [true, true, _editor.CanUnwrap, true, block, true, true, true];
        int chosen = PopupChoice.ChooseIndexAt(Handle, x, y, items, new bool[items.Length], enabled, _host.Modal);
        switch (chosen)
        {
            case 0:
                WrapIn(StepKind.Repeat);
                break;
            case 1:
                WrapIn(StepKind.HoldWhile);
                break;
            case 2:
                Run(EditorCommand.Unwrap);
                break;
            case 4:
                _list.ToggleFold(_editor.Selected);
                break;
            case 6:
                Run(EditorCommand.Duplicate);
                break;
            case 7:
                Run(EditorCommand.Delete);
                break;
        }
    }

    /// <summary>After a command: hand the result to the tab, or beep when the command could not run.</summary>
    private void Applied(bool changed)
    {
        if (!changed)
        {
            PInvoke.MessageBeep(MESSAGEBOX_STYLE.MB_OK);
            return;
        }

        _host.Document.Change(new Macro(_editor.Steps));
        _host.DocumentChanged();
        PInvoke.SetTimer(Handle, CollectTimer, CollectDelayMs, null);
        _list.Refresh();
        LoadInspector();
        RedrawHeader();

        // Deleting the last step hides Duplikat and Hapus; a hidden button must not keep the focus. A change applied
        // while the focus leaves for another application leaves it there: SetFocus would take the editor back.
        HWND focus = PInvoke.GetFocus();
        bool hiddenChild = !focus.IsNull && PInvoke.IsChild(Handle, focus) && !PInvoke.IsWindowVisible(focus);
        if (hiddenChild || (focus.IsNull && PInvoke.GetForegroundWindow() == Handle))
        {
            PInvoke.SetFocus(_list.Handle);
        }
    }

    /// <summary>
    /// Every edit rebuilds the row list, so a burst of edits on a long macro leaves megabytes behind (8 MB for ten
    /// edits on 10.000 steps). The window then sits idle and the GC has no reason to run: return it now.
    /// </summary>
    public static void ReturnMemory() =>
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);

    /// <returns>The kind picked from the Tambah menu, or <c>null</c> if the user dismissed it.</returns>
    private StepKind? ChooseKind()
    {
        HMENU menu = PInvoke.CreatePopupMenu();
        for (int i = 0; i < s_addMenu.Length; i++)
        {
            if (s_addMenu[i] is not { } kind)
            {
                PInvoke.AppendMenu(menu, MENU_ITEM_FLAGS.MF_SEPARATOR, 0, (PCWSTR)null);
                continue;
            }

            fixed (char* text = StepText.KindName(kind))
            {
                PInvoke.AppendMenu(menu, MENU_ITEM_FLAGS.MF_STRING, (nuint)(i + 1), text);
            }
        }

        PInvoke.GetWindowRect(_add.Hwnd, out RECT anchor);
        int chosen = _host.Modal(() => (int)PInvoke.TrackPopupMenuEx(menu, Native.TPM_RETURNCMD,
            anchor.left, anchor.bottom + S(4), Handle, null));
        PInvoke.DestroyMenu(menu);
        return chosen > 0 ? s_addMenu[chosen - 1] : null;
    }
}
