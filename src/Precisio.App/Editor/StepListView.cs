using Precisio.App.Resources;
using Precisio.App.Ui;
using Precisio.Core.Input;
using Precisio.Core.Macros;
using Precisio.Core.Macros.Editing;
using Precisio.Core.Windowing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Controls;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Precisio.App.Editor;

/// <summary>
/// The editor's step list: a child window that draws only the rows in view, so 10.000 steps stay light.
/// Owns scrolling and the keyboard and mouse that move the selection; the editor owns the commands.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows10.0.17763")]
internal sealed unsafe class StepListView : Window
{
    /// <summary>The help shown when the macro has no steps; it names the record hotkey, which can change.</summary>
    public string EmptyHelp { get; set; } = "";

    public const string ClassName = "Precisio.StepList";

    private const int StepRowHeight = 48;
    private const int EndRowHeight = 28;
    private const int TitleHeight = 22;
    private const int LineHeight = 20;
    private const int RowGap = 6;

    /// <summary>How far a block's steps are indented.</summary>
    private const int Indent = 32;

    /// <summary>
    /// The least width of a card, enough for what nearly every step says. Cards nested too deep for it do not shrink:
    /// they run past the list's right edge, and the list scrolls sideways. That starts at the fourth level.
    /// </summary>
    private const int LeastCard = 248;

    /// <summary>Left of the step numbers, and right of the cards while there is no scrollbar.</summary>
    private const int SidePadding = 16;

    /// <summary>Above the first row and below the last one; it scrolls with them.</summary>
    private const int EndPadding = 12;

    /// <summary>Between the step number and the card; the fold mark sits in its middle.</summary>
    private const int NumberGap = 16;
    private const int CardPadding = 8;
    private const int ChipSize = 32;

    /// <summary>The least room between a card's details and its action.</summary>
    private const int DetailsGap = 8;

    /// <summary>How far one notch of a sideways wheel, or of the wheel with Shift, scrolls.</summary>
    private const int SidewaysNotch = 3 * Indent;

    /// <summary>The colour of Windows's own dark scrollbars, not one of the design's.</summary>
    private static readonly Rgb DarkScrollbar = Rgb.Hex(0x171717);
    private const nint UISF_HIDEFOCUS = 0x1;
    private const uint DLGC_WANTARROWS = 0x0001;
    private const uint DLGC_WANTALLKEYS = 0x0004;
    private const nuint MK_SHIFT = 0x0004;
    private const nuint DragScrollTimer = 1;

    private readonly MacroEditor _editor;
    private readonly Action _selectionChanged;
    private readonly Action<int, int> _openMenu;
    private readonly Action<int> _drop;
    private readonly Action<ClickPoint?> _released;

    private Press _press;
    private ClickPoint _pressPoint;

    /// <summary>The row a drag would start from, while the left button is down on it; -1 otherwise.</summary>
    private int _pressRow = -1;
    private int _pressX;
    private int _pressY;

    /// <summary>A press inside a selection of several steps selects that row on release, unless it became a drag.</summary>
    private bool _selectOnRelease;
    private bool _dragging;

    /// <summary>While dragging: the steps go on the line above this row (<c>Rows.Count</c> for the end), or -1.</summary>
    private int _dropRow = -1;
    private Palette _palette;
    private Fonts _fonts;
    private uint _dpi;

    /// <summary>Top of each row in physical pixels, plus where the row after the last would start.</summary>
    private int[] _tops = [0];

    /// <summary>The height of everything that scrolls.</summary>
    private int _content;
    private int _scroll;

    /// <summary>How far the cards are scrolled sideways; the step numbers stay where they are.</summary>
    private int _scrollX;

    /// <summary>The row of the step playing now (or of the folded block that holds it), or -1.</summary>
    private int _playing = -1;
    private StepPath? _playingPath;

    /// <summary>Where the step numbers end.</summary>
    private int _numberRight;

    /// <summary>The deepest card in the list.</summary>
    private int _deepest;

    /// <summary>Where cards that fit in the list end.</summary>
    private int _fitRight;

    private StepListView(MacroEditor editor, Action selectionChanged, Action<int, int> openMenu, Action<int> drop,
        Action<ClickPoint?> released, Palette palette, Fonts fonts, uint dpi)
    {
        _editor = editor;
        _selectionChanged = selectionChanged;
        _openMenu = openMenu;
        _drop = drop;
        _released = released;
        _palette = palette;
        _fonts = fonts;
        _dpi = dpi;
        MeasureRows();
    }

    /// <summary>What a mouse button is doing in the list.</summary>
    private enum Press
    {
        None,
        Left,
        Right,

        /// <summary>The right button was released and its menu is open.</summary>
        Menu,
    }

    /// <summary>Whether a mouse button is down on a row, or the row menu it opened is still open.</summary>
    public bool IsPressed => _press != Press.None;

    public static void Register() => RegisterClass(ClassName, ArrowCursor);

    /// <param name="openMenu">Opens the row menu with its corner at a screen point (right-click, Shift+F10, Menu key).</param>
    /// <param name="drop">Moves the selection to the line above a row, as <see cref="MacroEditor.MoveTo"/>.</param>
    /// <param name="released">
    /// Called when <see cref="IsPressed"/> ends, with where and when the left button went down if it was a click: the
    /// next click may make it a double click.
    /// </param>
    public static StepListView Create(HWND parent, MacroEditor editor, Action selectionChanged, Action<int, int> openMenu,
        Action<int> drop, Action<ClickPoint?> released, Palette palette, Fonts fonts, uint dpi)
    {
        var view = new StepListView(editor, selectionChanged, openMenu, drop, released, palette, fonts, dpi);
        view.Create(ClassName, Strings.EditorSteps,
            WINDOW_STYLE.WS_CHILD | WINDOW_STYLE.WS_VISIBLE | WINDOW_STYLE.WS_TABSTOP | WINDOW_STYLE.WS_VSCROLL
                | WINDOW_STYLE.WS_HSCROLL,
            default, 0, 0, 0, 0, parent);
        view.ApplyScrollbarTheme();
        view.Refresh();
        return view;
    }

    private int S(int pixels) => Scale.By(pixels, _dpi);

    /// <summary>
    /// Marks the row of the step that is playing, and scrolls to it, but not sideways: steps at different levels follow
    /// each other quickly, and the list would keep swinging. <c>null</c> clears the mark.
    /// </summary>
    public void SetPlaying(StepPath? path)
    {
        _playingPath = path;
        int row = PlayingRow();
        if (row == _playing)
        {
            return;
        }

        _playing = row;
        if (row >= 0)
        {
            ScrollToRow(row);
        }

        PInvoke.InvalidateRect(Handle, (RECT*)null, false);
    }

    /// <summary>The row of <see cref="_playingPath"/>, or of the nearest block around it that has a row.</summary>
    private int PlayingRow()
    {
        return _playingPath is { } path ? _editor.RowOf(path) : -1;
    }

    /// <summary>After any edit or resize: rebuild the offsets, keep the selection in view and repaint.</summary>
    public void Refresh()
    {
        MeasureRows();
        _playing = PlayingRow();
        UpdateScrollbars();
        EnsureVisible(_editor.Selected);
        UpdateAccessibleName();
        PInvoke.InvalidateRect(Handle, (RECT*)null, false);
    }

    /// <summary>The top of every row and the number column width; the window may not exist yet.</summary>
    private void MeasureRows()
    {
        IReadOnlyList<StepRow> rows = _editor.Rows;
        _tops = new int[rows.Count + 1];
        int y = S(EndPadding);
        _deepest = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            _deepest = Math.Max(_deepest, rows[i].Depth);
            _tops[i] = y;
            y += S(rows[i].IsBlockEnd ? EndRowHeight : StepRowHeight) + S(RowGap);
        }

        _tops[rows.Count] = y;
        _content = y - S(RowGap) + S(EndPadding);

        // Digits are tabular, so the step count is the widest number; 2 px keeps DrawText from cutting it.
        _numberRight = S(SidePadding)
            + Math.Max(S(16), MeasureSmall(StepText.Group(MacroSummary.CountSteps(_editor.Steps))) + S(2));
        MeasureCards();
    }

    private void MeasureCards()
    {
        PInvoke.GetClientRect(Handle, out RECT client);
        bool scrolls = _content > client.bottom;
        _fitRight = client.right - S(scrolls ? RowGap : SidePadding); // Clear of the scrollbar.
    }

    /// <summary>The left edge of the cards at a level, where it is on screen now.</summary>
    private int CardLeft(int depth) => FirstCard + (depth * S(Indent)) - _scrollX;

    private int CardRight(int depth) => Math.Max(_fitRight - _scrollX, CardLeft(depth) + S(LeastCard));

    private int FirstCard => _numberRight + S(NumberGap);

    /// <summary>The step numbers' column, which the cards slide under.</summary>
    private int NumbersRight => _numberRight + S(NumberGap / 4);

    /// <summary>
    /// A row's card. A block's closing label stands where the block's steps do, and ends with the block's own card.
    /// </summary>
    private RECT CardOf(StepRow row, int top) => new()
    {
        left = CardLeft(row.IsBlockEnd ? row.Depth + 1 : row.Depth), top = top, right = CardRight(row.Depth),
        bottom = top + S(row.IsBlockEnd ? EndRowHeight : StepRowHeight),
    };

    /// <summary>
    /// The line that ties a block's steps to its card runs down from under the card's left corner. Its middle, placed so
    /// the line fills whole pixels: between two it would blur, and darken where the rows' pieces overlap.
    /// </summary>
    private float RailX(int depth, float line) => CardLeft(depth) + (S(Indent) * 5 / 16) + (line / 2);

    public void SetTheme(Palette palette, Fonts fonts, uint dpi)
    {
        _palette = palette;
        _fonts = fonts;
        _dpi = dpi;
        ApplyScrollbarTheme();
        Refresh();
    }

    protected override LRESULT OnMessage(uint message, WPARAM wParam, LPARAM lParam)
    {
        switch (message)
        {
            case PInvoke.WM_ERASEBKGND:
                return (LRESULT)1;

            case PInvoke.WM_PAINT:
                Paint();
                return default;

            case PInvoke.WM_NCPAINT when _palette.IsDark:
                LRESULT painted = base.OnMessage(message, wParam, lParam);
                PaintScrollbarCorner();
                return painted;

            case PInvoke.WM_GETDLGCODE:
                // While dragging also Esc, which cancels the drag; the dialog manager would keep it.
                return (LRESULT)(nint)(_dragging ? DLGC_WANTALLKEYS : DLGC_WANTARROWS);

            case PInvoke.WM_SETFOCUS:
            case PInvoke.WM_KILLFOCUS:
                PInvoke.InvalidateRect(Handle, (RECT*)null, false);
                return default;

            case PInvoke.WM_UPDATEUISTATE:
                PInvoke.InvalidateRect(Handle, (RECT*)null, false);
                break;

            case PInvoke.WM_SIZE:
                MeasureCards();
                EnsureVisible(_editor.Selected);
                UpdateScrollbars();
                PInvoke.InvalidateRect(Handle, (RECT*)null, false);
                return default;

            case PInvoke.WM_LBUTTONDOWN when _press == Press.None:
                OnLeftDown((short)(lParam.Value & 0xFFFF), (short)((lParam.Value >> 16) & 0xFFFF),
                    (wParam.Value & MK_SHIFT) != 0);
                return default;

            case PInvoke.WM_MOUSEMOVE when _pressRow >= 0:
                OnDragMove((short)(lParam.Value & 0xFFFF), (short)((lParam.Value >> 16) & 0xFFFF));
                return default;

            case PInvoke.WM_LBUTTONUP when _press == Press.Left:
                int pressedRow = _pressRow;
                bool dragged = _dragging;
                bool selectOnRelease = _selectOnRelease && !dragged;
                int drop = dragged ? _dropRow : -1;
                EndPress(); // Releases the capture first: the drop may open nothing, but it must not find it held.
                if (drop >= 0)
                {
                    _drop(drop);
                }
                else if (selectOnRelease)
                {
                    SelectRow(pressedRow);
                }

                _released(dragged ? null : _pressPoint);
                return default;

            case PInvoke.WM_CAPTURECHANGED when _press is Press.Left or Press.Right:
                // Another window took the mouse (Alt+Tab): a drag ends without a drop.
                EndPress();
                _released(null);
                return default;

            case PInvoke.WM_KEYDOWN when _dragging && wParam.Value == 0x1B: // Esc
                EndPress();
                _released(null);
                return default;

            case PInvoke.WM_TIMER when wParam.Value == DragScrollTimer:
                PInvoke.GetCursorPos(out System.Drawing.Point cursor);
                PInvoke.ScreenToClient(Handle, ref cursor);
                int edge = S(StepRowHeight) / 2;
                int height = ClientHeight();
                if (cursor.Y < edge || cursor.Y > height - edge)
                {
                    ScrollTo(_scroll + (cursor.Y < edge ? -S(24) : S(24)));
                    UpdateDrop(cursor.Y);
                }

                return default;

            case PInvoke.WM_RBUTTONDOWN when _press == Press.None:
                // A right-click inside the selection keeps it, so the menu acts on all of it.
                int pressed = RowAt((short)((lParam.Value >> 16) & 0xFFFF) + _scroll);
                PInvoke.SetFocus(Handle);
                _press = Press.Right;
                PInvoke.SetCapture(Handle);
                if (pressed >= 0 && pressed < _editor.Rows.Count
                    && (pressed < _editor.SelectionStart || pressed > _editor.SelectionEnd))
                {
                    SelectRow(pressed);
                }

                return default;

            case PInvoke.WM_RBUTTONUP when _press == Press.Right:
                var corner = new System.Drawing.Point((short)(lParam.Value & 0xFFFF), (short)((lParam.Value >> 16) & 0xFFFF));
                bool inside = corner.X >= 0 && corner.X < ClientWidth() && corner.Y >= 0 && corner.Y < ClientHeight();
                _press = Press.Menu;
                PInvoke.ReleaseCapture();
                if (inside && _editor.Selected >= 0)
                {
                    PInvoke.ClientToScreen(Handle, ref corner);
                    _openMenu(corner.X, corner.Y);
                }

                _press = Press.None;
                _released(null);
                return default;

            case PInvoke.WM_CONTEXTMENU:
                // Only from the keyboard (Shift+F10, the menu key), where the point is (-1, -1): the menu opens under
                // the active row. The right button opens its own when it is released.
                if ((int)lParam.Value == -1 && _editor.Selected >= 0)
                {
                    (int x, int y) = RowAnchor(_editor.Selected);
                    _openMenu(x, y);
                }

                return default;

            case PInvoke.WM_MOUSEWHEEL:
                // Touchpads turn the wheel by small parts of a notch (120), so multiply before dividing.
                int turned = (short)((wParam.Value >> 16) & 0xFFFF);
                if ((wParam.Value & MK_SHIFT) != 0)
                {
                    ScrollSideways(_scrollX - turned * S(SidewaysNotch) / 120);
                }
                else
                {
                    ScrollTo(_scroll - turned * 3 * S(StepRowHeight + RowGap) / 120);
                }

                return default;

            case PInvoke.WM_MOUSEHWHEEL:
                ScrollSideways(_scrollX + (short)((wParam.Value >> 16) & 0xFFFF) * S(SidewaysNotch) / 120);
                return default;

            case PInvoke.WM_VSCROLL:
                ScrollTo(ScrollTarget(SCROLLBAR_CONSTANTS.SB_VERT, (int)(wParam.Value & 0xFFFF), _scroll,
                    S(StepRowHeight + RowGap), ClientHeight()));
                return default;

            case PInvoke.WM_HSCROLL:
                ScrollSideways(ScrollTarget(SCROLLBAR_CONSTANTS.SB_HORZ, (int)(wParam.Value & 0xFFFF), _scrollX,
                    S(Indent), ClientWidth()));
                return default;

            case PInvoke.WM_KEYDOWN when OnKey((ushort)wParam.Value):
                return default;
        }

        return base.OnMessage(message, wParam, lParam);
    }

    private void OnLeftDown(int x, int y, bool shift)
    {
        // The row under the mouse, before SetFocus: taking the focus from a panel field applies it, and that refresh
        // scrolls back to the step it changed.
        int hit = RowAt(y + _scroll);
        var screen = new System.Drawing.Point(x, y);
        PInvoke.ClientToScreen(Handle, ref screen);
        var point = new ClickPoint(screen.X, screen.Y, (uint)PInvoke.GetMessageTime());
        PInvoke.SetFocus(Handle);
        if (hit < 0 || hit >= _editor.Rows.Count)
        {
            return;
        }

        if (OnFoldMark(hit, x))
        {
            ToggleFold(hit);
            return;
        }

        // Before the selection changes: the editor waits with opening the panel until the button is released, so the
        // row under the mouse stays there and can be dragged.
        _press = Press.Left;
        _pressPoint = point;
        PInvoke.SetCapture(Handle);
        if (shift)
        {
            ExtendTo(hit);
            return;
        }

        // Inside a selection of several steps the selection stays, so all of it can be dragged; a plain click selects
        // the row on release.
        _pressRow = hit;
        _pressX = x;
        _pressY = y;
        _selectOnRelease = _editor.IsSeveral && hit >= _editor.SelectionStart && hit <= _editor.SelectionEnd;
        if (!_selectOnRelease)
        {
            SelectRow(hit);
        }
    }

    private bool OnKey(ushort key)
    {
        int count = _editor.Rows.Count;
        if (count == 0)
        {
            return false;
        }

        if (PInvoke.GetKeyState(0x10) < 0 && _editor.Selected >= 0 && key is 0x26 or 0x28)
        {
            // Shift+Up/Down: grow or shrink the selection by one step at its level.
            if (_editor.Extend(key == 0x26 ? -1 : 1))
            {
                SelectionMoved();
            }
            else
            {
                PInvoke.MessageBeep(MESSAGEBOX_STYLE.MB_OK);
            }

            return true;
        }

        if (key is 0x25 or 0x27 && _editor.Selected >= 0 && PInvoke.GetKeyState(0x10) >= 0)
        {
            OnFoldKey(key == 0x27);
            return true;
        }

        ListKey? direction = key switch
        {
            0x26 => ListKey.Up,
            0x28 => ListKey.Down,
            0x24 => ListKey.Home,
            0x23 => ListKey.End,
            0x21 => ListKey.PageUp,
            0x22 => ListKey.PageDown,
            _ => null,
        };

        if (direction is null)
        {
            return false;
        }

        SelectRow(ListNavigation.Target(direction.Value, _editor.Selected, count, ClientHeight() / S(StepRowHeight + RowGap)));
        return true;
    }

    /// <summary>
    /// Left folds the active block, or goes to the block around the step; Right unfolds the active block, or goes to
    /// its first step. Like a tree in Explorer.
    /// </summary>
    private void OnFoldKey(bool right)
    {
        StepRow row = _editor.Rows[_editor.Selected];
        bool foldable = IsFoldable(row);
        if (right)
        {
            if (foldable && row.IsFolded)
            {
                ToggleFold(_editor.Selected);
            }
            else if (foldable && _editor.Selected + 1 < _editor.Rows.Count)
            {
                SelectRow(_editor.Selected + 1);
            }

            return;
        }

        if (foldable && !row.IsFolded)
        {
            ToggleFold(_editor.Selected);
        }
        else if (row.IsBlockEnd)
        {
            SelectRow(_editor.Rows.ToList().FindIndex(r => r.Path == row.Path && !r.IsBlockEnd));
        }
        else if (_editor.SetFolded(true))
        {
            // A step in an open run of moves: fold the run, as Left on a step in a block goes to its block.
            FoldChanged();
        }
        else if (row.Depth > 0)
        {
            StepPath parent = new(row.Path.Indices.RemoveAt(row.Path.Indices.Length - 1));
            SelectRow(_editor.Rows.ToList().FindIndex(r => r.Path == parent && !r.IsBlockEnd));
        }
    }

    /// <summary>
    /// Selects <paramref name="row"/>'s block and folds or unfolds it; the macro does not change. While nothing is
    /// selected it stays that way, so looking into blocks does not open the panel.
    /// </summary>
    public void ToggleFold(int row)
    {
        bool nothing = _editor.Selected < 0;
        if (row != _editor.Selected)
        {
            _editor.Select(row);
        }

        _editor.SetFolded(!_editor.Rows[_editor.Selected].IsFolded);
        if (nothing)
        {
            _editor.ClearSelection();
        }

        FoldChanged();
    }

    private void FoldChanged()
    {
        MeasureRows();
        _playing = PlayingRow();
        UpdateScrollbars();
        SelectionMoved();
    }

    /// <summary>Whether <paramref name="x"/> is on the fold mark of a block header row.</summary>
    private bool OnFoldMark(int row, int x)
    {
        StepRow r = _editor.Rows[row];
        int card = CardLeft(r.Depth);
        return IsFoldable(r) && x >= card - S(18) && x < card && (_scrollX == 0 || x >= NumbersRight);
    }

    /// <summary>A block header, or the first row of a run of moves, folded or not: it has a fold mark.</summary>
    private static bool IsFoldable(StepRow row) => (row.Step is BlockStep && !row.IsBlockEnd) || row.Run is not null;

    private void OnDragMove(int x, int y)
    {
        if (!_dragging)
        {
            int dx = PInvoke.GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXDRAG, _dpi);
            int dy = PInvoke.GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CYDRAG, _dpi);
            if (Math.Abs(x - _pressX) < dx && Math.Abs(y - _pressY) < dy)
            {
                return;
            }

            _dragging = true;
            PInvoke.SetTimer(Handle, DragScrollTimer, 50, null);
        }

        UpdateDrop(y);
    }

    /// <summary>The line nearest to <paramref name="y"/> (client coordinates): above the row, or below it past its middle.</summary>
    private void UpdateDrop(int y)
    {
        int content = Math.Clamp(y + _scroll, _tops[0], _tops[^1]);
        int count = _editor.Rows.Count;
        int found = Array.BinarySearch(_tops, 0, count + 1, content);
        int row = Math.Max(0, found >= 0 ? found : ~found - 1);
        int target = row >= count ? count : content < (_tops[row] + _tops[row + 1]) / 2 ? row : row + 1;
        if (target != _dropRow)
        {
            _dropRow = target;
            PInvoke.InvalidateRect(Handle, (RECT*)null, false);
        }
    }

    /// <summary>The button is up, or the press was cut short. Marked before the capture goes, which sends a message.</summary>
    private void EndPress()
    {
        bool dragging = _dragging;
        _press = Press.None;
        _pressRow = -1;
        _dragging = false;
        _selectOnRelease = false;
        _dropRow = -1;
        PInvoke.KillTimer(Handle, DragScrollTimer);
        if (PInvoke.GetCapture() == Handle)
        {
            PInvoke.ReleaseCapture();
        }

        if (dragging)
        {
            PInvoke.InvalidateRect(Handle, (RECT*)null, false);
        }
    }

    /// <summary>The line where dragged steps would go, indented to the level they would land at.</summary>
    private void PaintDropLine(ref Canvas canvas)
    {
        IReadOnlyList<StepRow> rows = _editor.Rows;
        int depth = _dropRow >= rows.Count ? 0 : rows[_dropRow].IsBlockEnd ? rows[_dropRow].Depth + 1 : rows[_dropRow].Depth;
        int thickness = Math.Max(2, S(2));
        int top = Math.Max(0, _tops[_dropRow] - ((S(RowGap) + thickness) / 2) - _scroll); // Never above the list's edge.
        RECT line = new() { left = CardLeft(depth), top = top, right = CardRight(depth), bottom = top + thickness };
        canvas.FillRounded(line, thickness / 2, _palette.Primary);
    }

    private void ExtendTo(int row)
    {
        _editor.ExtendTo(row);
        SelectionMoved();
    }

    private void SelectionMoved()
    {
        _selectionChanged();
        EnsureVisible(_editor.Selected);
        UpdateAccessibleName();
        PInvoke.InvalidateRect(Handle, (RECT*)null, false);
    }

    /// <summary>Where a menu for <paramref name="row"/> opens: under the row, in screen coordinates.</summary>
    public (int X, int Y) RowAnchor(int row)
    {
        EnsureVisible(row);
        var point = new System.Drawing.Point(CardLeft(_editor.Rows[row].Depth), Math.Max(0, _tops[row + 1] - S(RowGap) - _scroll));
        PInvoke.ClientToScreen(Handle, ref point);
        return (point.X, point.Y);
    }

    private void SelectRow(int row)
    {
        if (row != _editor.Selected || _editor.IsSeveral)
        {
            _editor.Select(row);
            _selectionChanged();
        }

        EnsureVisible(row);
        UpdateAccessibleName();
        PInvoke.InvalidateRect(Handle, (RECT*)null, false);
    }

    /// <summary>Where a scrollbar's message asks to scroll to; the caller keeps it within the content.</summary>
    private int ScrollTarget(SCROLLBAR_CONSTANTS bar, int request, int from, int line, int page)
    {
        var info = new SCROLLINFO { cbSize = (uint)sizeof(SCROLLINFO), fMask = SCROLLINFO_MASK.SIF_TRACKPOS };
        PInvoke.GetScrollInfo(Handle, bar, ref info);
        return request switch
        {
            0 => from - line, // SB_LINEUP, SB_LINELEFT
            1 => from + line, // SB_LINEDOWN, SB_LINERIGHT
            2 => from - page, // SB_PAGEUP, SB_PAGELEFT
            3 => from + page, // SB_PAGEDOWN, SB_PAGERIGHT
            5 => info.nTrackPos, // SB_THUMBTRACK
            6 => 0, // SB_TOP, SB_LEFT
            7 => int.MaxValue, // SB_BOTTOM, SB_RIGHT
            _ => from,
        };
    }

    private void ScrollTo(int y) => Scroll(ref _scroll, y, _content - ClientHeight());

    private void ScrollSideways(int x) => Scroll(ref _scrollX, x, ContentWidth() - ClientWidth());

    private void Scroll(ref int offset, int target, int max)
    {
        int clamped = Math.Clamp(target, 0, Math.Max(0, max));
        if (clamped != offset)
        {
            offset = clamped;
            UpdateScrollbars();
            PInvoke.InvalidateRect(Handle, (RECT*)null, false);
        }
    }

    /// <summary>Scrolls to a row, and sideways to its card.</summary>
    private void EnsureVisible(int row)
    {
        ScrollToRow(row);
        if (row < 0 || row >= _editor.Rows.Count)
        {
            ScrollSideways(_scrollX);
            return;
        }

        int width = ClientWidth();
        if (width > 0)
        {
            // Up to the first card's place, so the card's fold mark and the lines beside it show too.
            RECT card = CardOf(_editor.Rows[row], 0);
            ScrollSideways(ListScroll.Reveal(_scrollX, width - FirstCard, card.left + _scrollX - FirstCard,
                card.right + _scrollX + width - _fitRight - FirstCard));
        }
    }

    private void ScrollToRow(int row)
    {
        int height = ClientHeight();
        if (row < 0 || row >= _editor.Rows.Count)
        {
            ScrollTo(_scroll);
        }
        else if (height > 0) // Otherwise not laid out yet; WM_SIZE brings the selection into view.
        {
            // With the gap around the card, or all the space at an end of the list.
            int start = row == 0 ? 0 : _tops[row] - S(RowGap);
            int end = row == _editor.Rows.Count - 1 ? _content : _tops[row + 1];
            ScrollTo(ListScroll.Reveal(_scroll, height, start, end));
        }
    }

    /// <summary>Windows hides a scrollbar whose content fits, which resizes the list and measures it again.</summary>
    private void UpdateScrollbars()
    {
        UpdateScrollbar(SCROLLBAR_CONSTANTS.SB_VERT, _content, ClientHeight(), _scroll);
        UpdateScrollbar(SCROLLBAR_CONSTANTS.SB_HORZ, ContentWidth(), ClientWidth(), _scrollX);
    }

    private void UpdateScrollbar(SCROLLBAR_CONSTANTS bar, int content, int view, int offset)
    {
        var info = new SCROLLINFO
        {
            cbSize = (uint)sizeof(SCROLLINFO),
            fMask = SCROLLINFO_MASK.SIF_RANGE | SCROLLINFO_MASK.SIF_PAGE | SCROLLINFO_MASK.SIF_POS,
            nMin = 0,
            nMax = Math.Max(0, content - 1),
            nPage = (uint)Math.Max(0, view),
            nPos = offset,
        };
        PInvoke.SetScrollInfo(Handle, bar, in info, true);
    }

    /// <summary>The row whose box contains <paramref name="y"/> (content coordinates), or -1 in a gap or below.</summary>
    private int RowAt(int y)
    {
        int low = 0;
        int high = _editor.Rows.Count - 1;
        while (low <= high)
        {
            int middle = (low + high) / 2;
            if (y < _tops[middle])
            {
                high = middle - 1;
            }
            else if (y >= _tops[middle + 1])
            {
                low = middle + 1;
            }
            else
            {
                return y < _tops[middle + 1] - S(RowGap) ? middle : -1;
            }
        }

        return -1;
    }

    private void ApplyScrollbarTheme()
    {
        if (_palette.IsDark)
        {
            PInvoke.SetWindowTheme(Handle, "DarkMode_Explorer", (string?)null);
        }
        else
        {
            PInvoke.SetWindowTheme(Handle, (string?)null, (string?)null);
        }
    }

    /// <summary>
    /// Windows paints the square between its two dark scrollbars in a lighter grey, which stands out as a box: give it
    /// the colour of the scrollbars.
    /// </summary>
    private void PaintScrollbarCorner()
    {
        PInvoke.GetWindowRect(Handle, out RECT window);
        PInvoke.GetClientRect(Handle, out RECT client);
        RECT corner = new()
        {
            left = client.right, top = client.bottom, right = window.right - window.left, bottom = window.bottom - window.top,
        };
        if (corner.left < corner.right && corner.top < corner.bottom)
        {
            HDC dc = PInvoke.GetWindowDC(Handle);
            var canvas = new Canvas(dc);
            canvas.Fill(corner, DarkScrollbar);
            canvas.Dispose();
            PInvoke.ReleaseDC(Handle, dc);
        }
    }

    /// <summary>A screen reader reads the focused window's name: make it the selected row.</summary>
    private void UpdateAccessibleName()
    {
        string name = Strings.EditorSteps;
        if (_editor.IsSeveral)
        {
            name = string.Format(Strings.EditorSelectedSteps, StepText.Group(_editor.SelectedCount));
        }
        else if (_editor.Selected >= 0)
        {
            StepRow row = _editor.Rows[_editor.Selected];
            name = StepText.Group(row.Number) + ". " + StepText.Title(row);
            if (StepText.Subtitle(row) is { } subtitle)
            {
                name += ", " + subtitle;
            }

            if (StepText.Duration(row) is { } duration)
            {
                name += ", " + duration;
            }

            if (row.IsFolded)
            {
                name += ", " + Strings.RowFolded;
            }
        }

        PInvoke.SetWindowText(Handle, name);
    }

    /// <summary>The list's width, or more when the deepest card does not fit in it.</summary>
    private int ContentWidth()
    {
        int width = ClientWidth();
        return Math.Max(width, FirstCard + (_deepest * S(Indent)) + S(LeastCard) + width - _fitRight);
    }

    private int ClientWidth()
    {
        PInvoke.GetClientRect(Handle, out RECT client);
        return client.right - client.left;
    }

    private int ClientHeight()
    {
        PInvoke.GetClientRect(Handle, out RECT client);
        return client.bottom - client.top;
    }

    private int MeasureSmall(string text)
    {
        HDC dc = PInvoke.CreateCompatibleDC(default);
        var canvas = new Canvas(dc);
        int width = canvas.MeasureWidth(text, _fonts.Small);
        canvas.Dispose();
        PInvoke.DeleteDC(dc);
        return width;
    }

    private void Paint()
    {
        HDC target = PInvoke.BeginPaint(Handle, out PAINTSTRUCT paint);
        PInvoke.GetClientRect(Handle, out RECT client);
        int width = Math.Max(1, client.right);
        int height = Math.Max(1, client.bottom);
        HDC dc = PInvoke.CreateCompatibleDC(target);
        HBITMAP bitmap = PInvoke.CreateCompatibleBitmap(target, width, height);
        HGDIOBJ oldBitmap = PInvoke.SelectObject(dc, bitmap);

        var canvas = new Canvas(dc);
        try
        {
            canvas.Fill(client, _palette.Background);
            IReadOnlyList<StepRow> rows = _editor.Rows;
            bool focused = PInvoke.GetFocus() == Handle;
            if (rows.Count == 0)
            {
                PaintEmpty(ref canvas, width, height);
            }
            else
            {
                bool several = _editor.IsSeveral;
                int first = LastRowStartingAtOrAbove(_scroll);
                for (int i = first; i < rows.Count && _tops[i] - _scroll < paint.rcPaint.bottom; i++)
                {
                    if (_tops[i + 1] - _scroll >= paint.rcPaint.top)
                    {
                        bool selected = i == _editor.Selected
                            || (several && i >= _editor.SelectionStart && i <= _editor.SelectionEnd);
                        PaintRow(ref canvas, rows[i], selected, focused && i == _editor.Selected, i == _playing, _tops[i] - _scroll);
                    }
                }

                if (_dragging && _dropRow >= 0)
                {
                    PaintDropLine(ref canvas);
                }

                PaintNumbers(ref canvas, first, paint.rcPaint.bottom, height);
            }

            if (focused && _editor.Selected < 0 && ShowsFocus())
            {
                // No card to put the focus ring on: it goes round the list.
                canvas.StrokeRounded(client, 0, S(2), _palette.Ring);
            }
        }
        finally
        {
            canvas.Dispose();
        }

        PInvoke.BitBlt(target, 0, 0, width, height, dc, 0, 0, ROP_CODE.SRCCOPY);
        PInvoke.SelectObject(dc, oldBitmap);
        PInvoke.DeleteObject(bitmap);
        PInvoke.DeleteDC(dc);
        PInvoke.EndPaint(Handle, &paint);
    }

    /// <summary>Whether Windows shows where the keyboard focus is: from the first Tab or arrow key on.</summary>
    private bool ShowsFocus() => (PInvoke.SendMessage(Handle, PInvoke.WM_QUERYUISTATE, 0, 0).Value & UISF_HIDEFOCUS) == 0;

    /// <summary>
    /// The step numbers, over the cards: they stay when the list is scrolled sideways, with a line where the cards go
    /// under them.
    /// </summary>
    private void PaintNumbers(ref Canvas canvas, int first, int bottom, int height)
    {
        if (_scrollX > 0)
        {
            RECT column = new() { right = NumbersRight, bottom = height };
            canvas.Fill(column, _palette.Background);
            canvas.Fill(column with { left = column.right - Math.Max(1, S(1)) }, _palette.Border);
        }

        IReadOnlyList<StepRow> rows = _editor.Rows;
        for (int i = first; i < rows.Count && _tops[i] - _scroll < bottom; i++)
        {
            if (!rows[i].IsBlockEnd)
            {
                int top = _tops[i] - _scroll;
                RECT number = new() { top = top, right = _numberRight, bottom = top + S(StepRowHeight) };
                canvas.Label(StepText.Group(rows[i].Number), number, _fonts.Small, _palette.MutedForeground, DRAW_TEXT_FORMAT.DT_RIGHT);
            }
        }
    }

    private int LastRowStartingAtOrAbove(int y)
    {
        int index = Array.BinarySearch(_tops, 0, _editor.Rows.Count, y);
        return index >= 0 ? index : Math.Max(0, ~index - 1);
    }

    /// <summary>A title and how to begin, in the middle of the list.</summary>
    private void PaintEmpty(ref Canvas canvas, int width, int height)
    {
        Palette p = _palette;
        int side = S(48);
        int helpHeight = canvas.MeasureHeight(EmptyHelp, _fonts.Small, width - (2 * side));
        int top = Math.Max(0, (height - S(20) - S(4) - helpHeight) / 2);
        RECT title = new() { left = side, top = top, right = width - side, bottom = top + S(20) };
        canvas.Label(Strings.EditorEmptyTitle, title, _fonts.BodyStrong, p.Foreground, DRAW_TEXT_FORMAT.DT_CENTER);
        RECT help = title with { top = title.bottom + S(4), bottom = title.bottom + S(4) + helpHeight };
        canvas.Text(EmptyHelp, help, _fonts.Small, p.MutedForeground, DRAW_TEXT_FORMAT.DT_CENTER | DRAW_TEXT_FORMAT.DT_WORDBREAK);
    }

    /// <summary>A small chevron: pointing right for a folded block, down for an open one.</summary>
    private void PaintFoldMark(ref Canvas canvas, float x, float y, bool folded, Rgb color)
    {
        float half = S(4);
        float line = Math.Max(1.25f, S(1) * 1.5f);
        if (folded)
        {
            canvas.Line(x - half / 2, y - half, x + half / 2, y, line, color);
            canvas.Line(x + half / 2, y, x - half / 2, y + half, line, color);
        }
        else
        {
            canvas.Line(x - half, y - half / 2, x, y + half / 2, line, color);
            canvas.Line(x, y + half / 2, x + half, y - half / 2, line, color);
        }
    }

    /// <summary>A block's closing label: "akhir ulangi", or the keys or mouse button it held and "lepas".</summary>
    private void PaintBlockEnd(ref Canvas canvas, StepRow row, RECT rect, bool selected)
    {
        Rgb fill = selected ? _palette.Background : _palette.Muted;
        string action = StepText.CardText(row).Action;
        switch (StepText.Uses(row))
        {
            case HeldKeys held:
                Keycaps.PaintTitle(ref canvas, held.Keys.Keys, action, rect, S(20), _fonts.Tiny, _fonts.Small, fill,
                    _palette.MutedForeground, _palette, _dpi);
                break;

            case HeldMouseButton mouse:
                RECT cap = CapAt(rect.left, (rect.top + rect.bottom) / 2, S(20));
                PaintMouseCap(ref canvas, mouse.Button, cap, _fonts.Tiny, S(11), fill);
                canvas.Label(action, rect with { left = cap.right + S(8) }, _fonts.Small, _palette.MutedForeground);
                break;

            default:
                canvas.Label(action, rect, _fonts.Small, _palette.MutedForeground);
                break;
        }
    }

    private static RECT CapAt(int left, int middle, int side) => new()
    {
        left = left, top = middle - (side / 2), right = left + side, bottom = middle - (side / 2) + side,
    };

    /// <summary>A mouse button on a keycap: the mouse with the button filled in, or a side button's name.</summary>
    private void PaintMouseCap(ref Canvas canvas, MouseButton button, RECT cap, HFONT font, int iconSize, Rgb fill)
    {
        if (button is MouseButton.X1 or MouseButton.X2)
        {
            Keycaps.PaintCap(ref canvas, StepText.Button(button), cap, font, fill, _palette, _dpi);
            return;
        }

        RECT face = Keycaps.PaintBlank(ref canvas, cap, fill, _palette, _dpi);
        StepIcon.PaintMouse(ref canvas, button, (face.left + face.right) / 2f, (face.top + face.bottom) / 2f, iconSize,
            IconStroke, _palette.Foreground);
    }

    private float IconStroke => Math.Max(1.25f, S(1) * 1.5f);

    /// <summary>The lines of the blocks around the step, and the step's card.</summary>
    private void PaintRow(ref Canvas canvas, StepRow row, bool selected, bool focused, bool playing, int top)
    {
        Palette p = _palette;
        RECT card = CardOf(row, top);
        int height = card.bottom - card.top;
        float line = Math.Max(1, S(1));

        // One rail per enclosing block; the rail runs through the gaps so it reads as one line.
        for (int d = 0; d < row.Depth; d++)
        {
            float x = RailX(d, line);
            canvas.Line(x, top - S(RowGap), x, top + height + S(RowGap), line, p.Border);
        }

        if (selected)
        {
            canvas.FillRounded(card, S(8), p.Muted);
        }

        if (selected || !row.IsBlockEnd)
        {
            canvas.StrokeRounded(card, S(8), line, selected ? p.ControlBorder : p.Border);
        }

        if (row.IsBlockEnd)
        {
            // "└": the block's rail turns into its closing label.
            float rail = RailX(row.Depth, line);
            float turn = top + (height / 2) + (line / 2);
            canvas.Line(rail, top - S(RowGap), rail, turn + (line / 2), line, p.Border);
            canvas.Line(rail, turn, card.left - S(4), turn, line, p.Border);
            PaintBlockEnd(ref canvas, row, card with { left = card.left + S(CardPadding), right = card.right - S(CardPadding) },
                selected);
        }
        else
        {
            if (IsFoldable(row))
            {
                PaintFoldMark(ref canvas, card.left - S(NumberGap) / 2f, top + height / 2f, row.IsFolded, p.MutedForeground);
            }

            PaintStep(ref canvas, row, card, selected);
        }

        if (focused)
        {
            canvas.StrokeRounded(card, S(8), S(2), p.Ring);
        }

        if (playing)
        {
            // A bar at the card's left edge: the step running now, readable over a selected card too.
            RECT bar = new() { left = card.left + S(3), top = top + S(10), right = card.left + S(6), bottom = top + height - S(10) };
            canvas.FillRounded(bar, S(3) / 2f, p.Primary);
        }
    }

    /// <summary>
    /// What a card says, laid out the same for every step: what it uses on the left (its keys, its mouse button, or an
    /// icon), the details small beside it, and what it does at the right edge.
    /// </summary>
    private void PaintStep(ref Canvas canvas, StepRow row, RECT card, bool selected)
    {
        Palette p = _palette;
        // On a selected card the background is the usual fill of chips and keycaps, so they take the list's there.
        Rgb fill = selected ? p.Background : p.Muted;
        int middle = (card.top + card.bottom) / 2;
        RECT line = card with { left = card.left + S(CardPadding), right = card.right - S(10) };
        (string action, string? details) = StepText.CardText(row);
        HoldTarget? uses = StepText.Uses(row);

        if (uses is HeldKeys held)
        {
            int keysWidth = Keycaps.Measure(ref canvas, held.Keys.Keys, S(ChipSize), _fonts.BodyStrong, _dpi);
            int textWidth = canvas.MeasureWidth(action, _fonts.Body)
                + (details is null ? 0 : canvas.MeasureWidth(details, _fonts.Small) + S(DetailsGap)) + S(4);
            if (line.left + keysWidth + S(12) + textWidth <= line.right)
            {
                Keycaps.Paint(ref canvas, held.Keys.Keys, line.left, middle, line.right, S(ChipSize), _fonts.BodyStrong, fill, p, _dpi);
                line.left += keysWidth + S(12);
            }
            else
            {
                // A long combination takes the first line, in smaller keycaps, and the texts go below it.
                int top = middle - S(TitleHeight + LineHeight) / 2;
                Keycaps.Paint(ref canvas, held.Keys.Keys, line.left, top + S(TitleHeight) / 2, line.right, S(TitleHeight),
                    _fonts.SmallStrong, fill, p, _dpi);
                line.top = top + S(TitleHeight);
                line.bottom = line.top + S(LineHeight);
            }
        }
        else
        {
            RECT cap = CapAt(line.left, middle, S(ChipSize));
            line.left = cap.right + S(12);
            if (uses is HeldMouseButton mouse)
            {
                PaintMouseCap(ref canvas, mouse.Button, cap, _fonts.BodyStrong, S(16), fill);
            }
            else
            {
                RECT face = Keycaps.PaintBlank(ref canvas, cap, fill, p, _dpi);
                StepIcon.Paint(ref canvas, row.Step, (face.left + face.right) / 2f, (face.top + face.bottom) / 2f, S(16),
                    IconStroke, p.Foreground);
            }
        }

        canvas.Label(action, line, _fonts.Body, p.Foreground, DRAW_TEXT_FORMAT.DT_RIGHT);
        if (details is not null)
        {
            line.right -= canvas.MeasureWidth(action, _fonts.Body) + S(DetailsGap);
            canvas.Label(details, line, _fonts.Small, p.MutedForeground);
        }
    }
}
