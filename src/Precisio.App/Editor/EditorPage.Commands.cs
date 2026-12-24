using Precisio.App.Resources;
using Precisio.App.Ui;
using Precisio.Core.Input;
using Precisio.Core.Macros;
using Precisio.Core.Macros.Editing;
using Precisio.Core.Windowing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Precisio.App.Editor;

internal sealed unsafe partial class EditorPage
{
    /// <summary>The Tambah menu, in order; <c>null</c> is a separator.</summary>
    private static readonly StepKind?[] s_addMenu =
    [
        StepKind.Click, StepKind.Scroll, StepKind.Move, StepKind.Key, StepKind.TypeText, StepKind.Wait, null,
        StepKind.Repeat, StepKind.HoldWhile,
    ];

    /// <summary>Fires once, a moment after the last edit of a burst; see <see cref="ReturnMemory"/>.</summary>
    private const nuint CollectTimer = 1;
    private const uint CollectDelayMs = 1000;

    /// <summary>Moves the playing-row mark a few times a second, like the auto clicker's status.</summary>
    private const nuint PlaybackTimer = 2;
    private const uint PlaybackRefreshMs = 100;

    /// <summary>The click that opened the panel, until the next click; see <see cref="SwallowsClick"/>.</summary>
    private ClickPoint? _openedBy;

    /// <summary>Runs an editor shortcut; the message loop calls it before anything else.</summary>
    /// <returns><c>true</c> if the key was an editor shortcut and must not be dispatched.</returns>
    public bool TranslateShortcut(MSG* message)
    {
        if (message->message is not (PInvoke.WM_KEYDOWN or PInvoke.WM_SYSKEYDOWN)
            || PInvoke.GetAncestor(message->hwnd, GET_ANCESTOR_FLAGS.GA_ROOT) != _host.Window)
        {
            return false;
        }

        var modifiers = new ShortcutModifiers(
            Ctrl: PInvoke.GetKeyState(0x11) < 0,
            Shift: PInvoke.GetKeyState(0x10) < 0,
            Alt: message->message == PInvoke.WM_SYSKEYDOWN && (message->lParam.Value & (1 << 29)) != 0);
        ShortcutFocus focus = FocusKind(PInvoke.GetFocus());
        if (EditorShortcuts.Find(new Key((ushort)message->wParam.Value), modifiers, focus) is not { } command)
        {
            return false;
        }

        // Save and Duplicate act on what was typed: apply it first. A field that is not valid stays red.
        CommitFocusedField();
        bool repeat = (message->lParam.Value & (1 << 30)) != 0;
        if (!(repeat && command is EditorCommand.Save or EditorCommand.Back))
        {
            Run(command);
        }

        return true;
    }

    /// <summary>
    /// Whether to drop a mouse message: the second half of a double click on a card, after the first opened the panel
    /// under the mouse. It would press whatever is there now, Hapus included.
    /// </summary>
    public bool SwallowsClick(MSG* message)
    {
        if (_openedBy is not { } first || message->message is not (PInvoke.WM_LBUTTONDOWN or PInvoke.WM_LBUTTONDBLCLK))
        {
            return false;
        }

        _openedBy = null;
        if (message->hwnd == _list.Handle)
        {
            return false;
        }

        var point = new System.Drawing.Point((short)(message->lParam.Value & 0xFFFF), (short)((message->lParam.Value >> 16) & 0xFFFF));
        PInvoke.ClientToScreen(message->hwnd, ref point);
        return DoubleClick.Completes(first, new ClickPoint(point.X, point.Y, message->time), PInvoke.GetDoubleClickTime(),
            PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXDOUBLECLK), PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CYDOUBLECLK));
    }

    /// <summary>Ends a key field's capture: the main window was clicked outside the page.</summary>
    public void CancelCapture() => _keyCapture.CancelCapture();

    /// <summary>
    /// Enter, which the dialog manager sends to the main window as IDOK: applies a one-line field, or presses the
    /// focused button. The page has no default button, and the text field takes Enter as a new line.
    /// </summary>
    public void PressEnter()
    {
        HWND focus = PInvoke.GetFocus();
        if (_buttons.Exists(b => b.Hwnd == focus))
        {
            PInvoke.SendMessage(focus, Native.BM_CLICK, 0, 0);
        }
        else if (focus != _text.Edit)
        {
            CommitFocusedField();
        }
    }

    /// <summary>
    /// Esc, which the dialog manager sends to the main window as IDCANCEL: ends a key field's capture, or else applies
    /// the field being typed in and closes the panel.
    /// </summary>
    public void PressEscape()
    {
        if (_keyCapture.Capturing)
        {
            _keyCapture.CancelCapture();
            return;
        }

        CommitFocusedField();
        ClosePanel();
    }

    private void OnCommand(int id, uint notification)
    {
        if (_fields.Find(f => f.Id == id) is { } field)
        {
            OnFieldNotification(field, notification);
            return;
        }

        if (notification != Native.BN_CLICKED || OnPanelButton(id))
        {
            return;
        }

        if (id == _add.Id)
        {
            Run(EditorCommand.AddStep);
        }
        else if (id == _save.Id)
        {
            Run(EditorCommand.Save);
        }
        else if (id == _duplicate.Id)
        {
            Run(EditorCommand.Duplicate);
        }
        else if (id == _delete.Id)
        {
            Run(EditorCommand.Delete);
        }
        else if (id == _dismiss.Id)
        {
            ClosePanel();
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
                _host.Save();
                break;
            case EditorCommand.Wrap:
                Wrap();
                break;
            case EditorCommand.Unwrap:
                Applied(_editor.Unwrap());
                break;
            case EditorCommand.Back:
                _host.Back(); // Destroys the page: nothing may follow.
                break;
        }
    }

    /// <summary>Puts a finished recording after the selection, or at the end, as one undo step, and selects it.</summary>
    public void InsertRecording(StepList steps)
    {
        CommitFocusedField();
        Applied(_editor.AddRange(steps));
    }

    /// <summary>The macro started or stopped playing.</summary>
    public void PlaybackChanged()
    {
        if (_host.IsPlaying)
        {
            PInvoke.SetTimer(Handle, PlaybackTimer, PlaybackRefreshMs, null);
            _list.SetPlaying(_host.PlaybackPosition?.Path);
        }
        else
        {
            PInvoke.KillTimer(Handle, PlaybackTimer);
            _list.SetPlaying(null);
        }
    }

    /// <summary>Kelompokkan: asks for Ulangi or Tahan sambil under the active row, then wraps the selection in it.</summary>
    private void Wrap()
    {
        if (_editor.Selected < 0)
        {
            Applied(false);
            return;
        }

        (int x, int y) = _list.RowAnchor(_editor.Selected);
        StepKind[] kinds = [StepKind.Repeat, StepKind.HoldWhile];
        int chosen = PopupChoice.ChooseIndexAt(_host.Window, x, y, [.. kinds.Select(StepText.KindName)], new bool[kinds.Length],
            null, _palette, _fonts, _host.Modal);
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

    /// <summary>A press in the list ended: a panel that waited for it opens now, maybe under the mouse.</summary>
    /// <param name="click">Where the left button went down, when it was a click.</param>
    private void OnListReleased(ClickPoint? click)
    {
        if (_closing || _panelOpen)
        {
            return;
        }

        LoadPanel();
        _openedBy = _panelOpen ? click : null;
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
            (folded ? Strings.MenuUnfold : Strings.MenuFold) + (folded ? "\t\u2192" : "\t\u2190"),
            null,
            Strings.EditorDuplicate + "\tCtrl+D",
            Strings.EditorDelete + "\tDel",
        ];
        bool[] enabled = [true, true, _editor.CanUnwrap, true, block, true, true, true];
        int chosen = PopupChoice.ChooseIndexAt(_host.Window, x, y, items, new bool[items.Length], enabled, _palette, _fonts,
            _host.Modal);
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

    /// <summary>After a command: hand the result to the document, or beep when the command could not run.</summary>
    private void Applied(bool changed)
    {
        if (!changed)
        {
            PInvoke.MessageBeep(MESSAGEBOX_STYLE.MB_OK);
            return;
        }

        _session.Apply();
        _host.DocumentChanged();
        PInvoke.SetTimer(Handle, CollectTimer, CollectDelayMs, null);
        _list.Refresh();
        LoadPanel();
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
        var items = new string?[s_addMenu.Length];
        for (int i = 0; i < s_addMenu.Length; i++)
        {
            items[i] = s_addMenu[i] is { } kind ? StepText.KindName(kind) : null;
        }

        int chosen = PopupChoice.ChooseIndex(_host.Window, _add.Hwnd, items, new bool[items.Length], _palette, _fonts,
            _host.Modal);
        return chosen >= 0 ? s_addMenu[chosen] : null;
    }
}
