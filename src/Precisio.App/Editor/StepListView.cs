using Precisio.App.Resources;
using Precisio.App.Ui;
using Precisio.Core.Macros;
using Precisio.Core.Macros.Editing;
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
    private const int RowGap = 2;
    private const int RailSlot = 36;
    private const int ChipSize = 32;
    private const uint DLGC_WANTARROWS = 0x0001;
    private const nuint MK_SHIFT = 0x0004;
    private const nuint DragScrollTimer = 1;

    private readonly MacroEditor _editor;
    private readonly Action _selectionChanged;
    private readonly Action<int, int> _openMenu;
    private readonly Action<int> _drop;

    /// <summary>The row the left button went down on, while it is down; -1 otherwise.</summary>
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

    /// <summary>Top of each row in physical pixels, plus the total height at the end.</summary>
    private int[] _tops = [0];
    private int _scroll;

    /// <summary>The row of the step playing now (or of the folded block that holds it), or -1.</summary>
    private int _playing = -1;
    private StepPath? _playingPath;
    private int _numberWidth;

    private StepListView(MacroEditor editor, Action selectionChanged, Action<int, int> openMenu, Action<int> drop,
        Palette palette, Fonts fonts, uint dpi)
    {
        _editor = editor;
        _selectionChanged = selectionChanged;
        _openMenu = openMenu;
        _drop = drop;
        _palette = palette;
        _fonts = fonts;
        _dpi = dpi;
        MeasureRows();
    }

    public static void Register() => RegisterClass(ClassName, ArrowCursor);

    /// <param name="openMenu">Opens the row menu with its corner at a screen point (right-click, Shift+F10, Menu key).</param>
    /// <param name="drop">Moves the selection to the line above a row, as <see cref="MacroEditor.MoveTo"/>.</param>
    public static StepListView Create(HWND parent, MacroEditor editor, Action selectionChanged, Action<int, int> openMenu,
        Action<int> drop, Palette palette, Fonts fonts, uint dpi)
    {
        var view = new StepListView(editor, selectionChanged, openMenu, drop, palette, fonts, dpi);
        view.Create(ClassName, Strings.EditorSteps,
            WINDOW_STYLE.WS_CHILD | WINDOW_STYLE.WS_VISIBLE | WINDOW_STYLE.WS_TABSTOP | WINDOW_STYLE.WS_VSCROLL,
            default, 0, 0, 0, 0, parent);
        view.ApplyScrollbarTheme();
        view.Refresh();
        return view;
    }

    private int S(int pixels) => Scale.By(pixels, _dpi);

    /// <summary>Marks the row of the step that is playing, and keeps it in view; <c>null</c> clears the mark.</summary>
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
            EnsureVisible(row);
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
        UpdateScrollbar();
        EnsureVisible(_editor.Selected);
        UpdateAccessibleName();
        PInvoke.InvalidateRect(Handle, (RECT*)null, false);
    }

    /// <summary>The top of every row and the number column width; the window may not exist yet.</summary>
    private void MeasureRows()
    {
        IReadOnlyList<StepRow> rows = _editor.Rows;
        _tops = new int[rows.Count + 1];
        int y = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            _tops[i] = y;
            y += S(rows[i].IsBlockEnd ? EndRowHeight : StepRowHeight) + S(RowGap);
        }

        _tops[rows.Count] = y;
        // Digits are tabular, so the step count is the widest number; 2 px keeps DrawText from cutting it.
        _numberWidth = Math.Max(S(16), MeasureSmall(StepText.Group(MacroSummary.CountSteps(_editor.Steps))) + S(2));
    }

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

            case PInvoke.WM_GETDLGCODE:
                return (LRESULT)(nint)DLGC_WANTARROWS;

            case PInvoke.WM_SETFOCUS:
            case PInvoke.WM_KILLFOCUS:
                PInvoke.InvalidateRect(Handle, (RECT*)null, false);
                return default;

            case PInvoke.WM_SIZE:
                EnsureVisible(_editor.Selected);
                UpdateScrollbar();
                PInvoke.InvalidateRect(Handle, (RECT*)null, false);
                return default;

            case PInvoke.WM_LBUTTONDOWN:
                // The row under the mouse, before SetFocus: taking the focus from a panel field applies it, and
                // that refresh scrolls back to the step it changed.
                int hit = RowAt((short)((lParam.Value >> 16) & 0xFFFF) + _scroll);
                PInvoke.SetFocus(Handle);
                if (hit >= 0 && hit < _editor.Rows.Count)
                {
                    if (OnFoldMark(hit, (short)(lParam.Value & 0xFFFF)))
                    {
                        ToggleFold(hit);
                    }
                    else if ((wParam.Value & MK_SHIFT) != 0)
                    {
                        ExtendTo(hit);
                    }
                    else
                    {
                        // Pressing a row may start a drag. Inside a selection of several steps the selection stays,
                        // so all of it can be dragged; a plain click selects the row on release.
                        _selectOnRelease = _editor.IsSeveral && hit >= _editor.SelectionStart && hit <= _editor.SelectionEnd;
                        if (!_selectOnRelease)
                        {
                            SelectRow(hit);
                        }

                        _pressRow = hit;
                        _pressX = (short)(lParam.Value & 0xFFFF);
                        _pressY = (short)((lParam.Value >> 16) & 0xFFFF);
                        PInvoke.SetCapture(Handle);
                    }
                }

                return default;

            case PInvoke.WM_MOUSEMOVE when _pressRow >= 0:
                OnDragMove((short)(lParam.Value & 0xFFFF), (short)((lParam.Value >> 16) & 0xFFFF));
                return default;

            case PInvoke.WM_LBUTTONUP when _pressRow >= 0:
                int pressedRow = _pressRow;
                bool selectOnRelease = _selectOnRelease && !_dragging;
                int drop = _dragging ? _dropRow : -1;
                EndDrag(); // Releases the capture first: the drop may open nothing, but it must not find it held.
                if (drop >= 0)
                {
                    _drop(drop);
                }
                else if (selectOnRelease)
                {
                    SelectRow(pressedRow);
                }

                return default;

            case PInvoke.WM_CAPTURECHANGED when _pressRow >= 0:
                // Another window took the mouse (a menu, Alt+Tab): the drag ends without a drop.
                EndDrag();
                return default;

            case PInvoke.WM_KEYDOWN when _dragging && wParam.Value == 0x1B: // Esc
                EndDrag();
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

            case PInvoke.WM_RBUTTONDOWN:
                // A right-click inside the selection keeps it, so the menu acts on all of it.
                int pressed = RowAt((short)((lParam.Value >> 16) & 0xFFFF) + _scroll);
                PInvoke.SetFocus(Handle);
                if (pressed >= 0 && pressed < _editor.Rows.Count
                    && (pressed < _editor.SelectionStart || pressed > _editor.SelectionEnd))
                {
                    SelectRow(pressed);
                }

                return default;

            case PInvoke.WM_CONTEXTMENU when _editor.Selected >= 0:
                // From the keyboard the point is (-1, -1): open the menu under the active row instead.
                if (lParam.Value == -1 || (uint)lParam.Value == 0xFFFFFFFF)
                {
                    (int x, int y) = RowAnchor(_editor.Selected);
                    _openMenu(x, y);
                }
                else
                {
                    _openMenu((short)(lParam.Value & 0xFFFF), (short)((lParam.Value >> 16) & 0xFFFF));
                }

                return default;

            case PInvoke.WM_MOUSEWHEEL:
                ScrollTo(_scroll - (short)((wParam.Value >> 16) & 0xFFFF) / 120 * S(150));
                return default;

            case PInvoke.WM_VSCROLL:
                OnScroll((int)(wParam.Value & 0xFFFF));
                return default;

            case PInvoke.WM_KEYDOWN when OnKey((ushort)wParam.Value):
                return default;
        }

        return base.OnMessage(message, wParam, lParam);
    }

    private bool OnKey(ushort key)
    {
        int count = _editor.Rows.Count;
        if (count == 0)
        {
            return false;
        }

        if (PInvoke.GetKeyState(0x10) < 0 && key is 0x26 or 0x28)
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

        int current = Math.Max(_editor.Selected, 0);
        int page = Math.Max(1, ClientHeight() / S(StepRowHeight + RowGap));
        int target = key switch
        {
            0x26 => current - 1, // Up
            0x28 => current + 1, // Down
            0x24 => 0, // Home
            0x23 => count - 1, // End
            0x21 => current - page, // PageUp
            0x22 => current + page, // PageDown
            _ => int.MinValue,
        };

        if (target == int.MinValue)
        {
            return false;
        }

        SelectRow(Math.Clamp(target, 0, count - 1));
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

    /// <summary>Selects <paramref name="row"/>'s block and folds or unfolds it; the macro does not change.</summary>
    public void ToggleFold(int row)
    {
        if (row != _editor.Selected)
        {
            _editor.Select(row);
        }

        _editor.SetFolded(!_editor.Rows[_editor.Selected].IsFolded);
        FoldChanged();
    }

    private void FoldChanged()
    {
        MeasureRows();
        _playing = PlayingRow();
        UpdateScrollbar();
        SelectionMoved();
    }

    /// <summary>Whether <paramref name="x"/> is on the fold mark of a block header row.</summary>
    private bool OnFoldMark(int row, int x)
    {
        StepRow r = _editor.Rows[row];
        int content = FoldMarkRight(r);
        return IsFoldable(r) && x >= content - S(18) && x < content;
    }

    /// <summary>A block header, or the first row of a run of moves, folded or not: it has a fold mark.</summary>
    private static bool IsFoldable(StepRow row) => (row.Step is BlockStep && !row.IsBlockEnd) || row.Run is not null;

    /// <summary>The left edge of a row's chip: the fold mark sits just before it.</summary>
    private int FoldMarkRight(StepRow row) => S(8) + _numberWidth + S(12) + row.Depth * S(RailSlot);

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
        int content = Math.Clamp(y + _scroll, 0, _tops[^1]);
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

    private void EndDrag()
    {
        bool dragging = _dragging;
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
    private void PaintDropLine(ref Canvas canvas, int width)
    {
        IReadOnlyList<StepRow> rows = _editor.Rows;
        int depth = _dropRow >= rows.Count ? 0 : rows[_dropRow].IsBlockEnd ? rows[_dropRow].Depth + 1 : rows[_dropRow].Depth;
        int y = _tops[_dropRow] - (S(RowGap) / 2) - _scroll;
        int left = S(8) + _numberWidth + S(12) + (depth * S(RailSlot));
        int thickness = Math.Max(2, S(2));
        RECT line = new() { left = left, top = y - (thickness / 2), right = width - S(8), bottom = y - (thickness / 2) + thickness };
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
        var point = new System.Drawing.Point(S(8) + _numberWidth + S(12), Math.Max(0, _tops[row + 1] - S(RowGap) - _scroll));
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

    private void OnScroll(int request)
    {
        var info = new SCROLLINFO { cbSize = (uint)sizeof(SCROLLINFO), fMask = SCROLLINFO_MASK.SIF_TRACKPOS };
        PInvoke.GetScrollInfo(Handle, SCROLLBAR_CONSTANTS.SB_VERT, ref info);
        int target = request switch
        {
            0 => _scroll - S(StepRowHeight + RowGap), // SB_LINEUP
            1 => _scroll + S(StepRowHeight + RowGap), // SB_LINEDOWN
            2 => _scroll - ClientHeight(), // SB_PAGEUP
            3 => _scroll + ClientHeight(), // SB_PAGEDOWN
            5 => info.nTrackPos, // SB_THUMBTRACK
            6 => 0, // SB_TOP
            7 => int.MaxValue, // SB_BOTTOM
            _ => _scroll,
        };
        ScrollTo(target);
    }

    private void ScrollTo(int y)
    {
        int max = Math.Max(0, _tops[^1] - ClientHeight());
        int clamped = Math.Clamp(y, 0, max);
        if (clamped != _scroll)
        {
            _scroll = clamped;
            UpdateScrollbar();
            PInvoke.InvalidateRect(Handle, (RECT*)null, false);
        }
    }

    private void EnsureVisible(int row)
    {
        if (row < 0 || row >= _editor.Rows.Count)
        {
            ScrollTo(_scroll);
            return;
        }

        int top = _tops[row];
        int bottom = _tops[row + 1] - S(RowGap);
        int height = ClientHeight();
        if (height <= 0)
        {
            return; // Not laid out yet; WM_SIZE brings the selection into view.
        }

        if (top < _scroll)
        {
            ScrollTo(top);
        }
        else if (bottom > _scroll + height)
        {
            ScrollTo(bottom - height);
        }
        else
        {
            ScrollTo(_scroll);
        }
    }

    private void UpdateScrollbar()
    {
        var info = new SCROLLINFO
        {
            cbSize = (uint)sizeof(SCROLLINFO),
            fMask = SCROLLINFO_MASK.SIF_RANGE | SCROLLINFO_MASK.SIF_PAGE | SCROLLINFO_MASK.SIF_POS,
            nMin = 0,
            nMax = Math.Max(0, _tops[^1] - 1),
            nPage = (uint)Math.Max(0, ClientHeight()),
            nPos = _scroll,
        };
        PInvoke.SetScrollInfo(Handle, SCROLLBAR_CONSTANTS.SB_VERT, in info, true);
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

            if (row.IsFolded)
            {
                name += ", " + Strings.RowFolded;
            }
        }

        PInvoke.SetWindowText(Handle, name);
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
            if (rows.Count == 0)
            {
                PaintEmpty(ref canvas, width);
            }
            else
            {
                bool focused = PInvoke.GetFocus() == Handle;
                bool several = _editor.IsSeveral;
                int first = LastRowStartingAtOrAbove(_scroll);
                for (int i = first; i < rows.Count && _tops[i] - _scroll < paint.rcPaint.bottom; i++)
                {
                    if (_tops[i + 1] - _scroll >= paint.rcPaint.top)
                    {
                        bool selected = i == _editor.Selected
                            || (several && i >= _editor.SelectionStart && i <= _editor.SelectionEnd);
                        PaintRow(ref canvas, rows[i], selected, focused && i == _editor.Selected, i == _playing, _tops[i] - _scroll, width);
                    }
                }

                if (_dragging && _dropRow >= 0)
                {
                    PaintDropLine(ref canvas, width);
                }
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

    private int LastRowStartingAtOrAbove(int y)
    {
        int index = Array.BinarySearch(_tops, 0, _editor.Rows.Count, y);
        return index >= 0 ? index : Math.Max(0, ~index - 1);
    }

    private void PaintEmpty(ref Canvas canvas, int width)
    {
        Palette p = _palette;
        RECT title = new() { left = S(8), top = S(52), right = width - S(8), bottom = S(52) + S(20) };
        canvas.Label(Strings.EditorEmptyTitle, title, _fonts.BodyStrong, p.Foreground, DRAW_TEXT_FORMAT.DT_CENTER);
        RECT help = new() { left = S(24), top = title.bottom + S(4), right = width - S(24), bottom = title.bottom + S(60) };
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

    /// <summary>The row's title on one line, with the keys of a keyboard step drawn as keycaps.</summary>
    /// <param name="capHeight">How tall a keycap is; it fits the title's line.</param>
    private void PaintTitle(ref Canvas canvas, StepRow row, RECT rect, HFONT font, Rgb ink, bool selected, int capHeight)
    {
        if (StepText.TitleKeys(row) is not { } parts)
        {
            canvas.Label(StepText.Title(row), rect, font, ink);
            return;
        }

        Palette p = _palette;
        int x = rect.left;
        if (parts.Before.Length > 0)
        {
            int width = Math.Min(canvas.MeasureWidth(parts.Before, font) + S(2), rect.right - x);
            canvas.Label(parts.Before, rect with { right = x + width }, font, ink);
            x += width + S(4);
        }

        // On a selected row the background is the keycaps' usual fill, so they turn light there.
        Rgb fill = selected ? p.Background : p.Muted;
        int centerY = (rect.top + rect.bottom) / 2;
        x = Keycaps.Paint(ref canvas, parts.Keys, x, centerY, rect.right, capHeight, _fonts.Tiny, fill, p.Border,
            p.Foreground, _dpi);
        if (parts.After.Length > 0 && x + S(6) < rect.right)
        {
            canvas.Label(parts.After, rect with { left = x + S(6) }, font, ink);
        }
    }

    private void PaintRow(ref Canvas canvas, StepRow row, bool selected, bool focused, bool playing, int top, int width)
    {
        Palette p = _palette;
        int height = S(row.IsBlockEnd ? EndRowHeight : StepRowHeight);
        RECT box = new() { left = 0, top = top, right = width, bottom = top + height };
        if (selected)
        {
            canvas.FillRounded(box, S(8), p.Muted);
        }

        float stroke = Math.Max(1.25f, S(1) * 1.5f);
        float line = Math.Max(1, S(1));
        int x = S(8);
        if (!row.IsBlockEnd)
        {
            RECT number = new() { left = x, top = top, right = x + _numberWidth, bottom = top + height };
            canvas.Label(StepText.Group(row.Number), number, _fonts.Small, p.MutedForeground, DRAW_TEXT_FORMAT.DT_RIGHT);
        }

        x += _numberWidth + S(12);

        // One rail per enclosing block; the rail runs through the gaps so it reads as one line.
        for (int d = 0; d < row.Depth; d++)
        {
            float rail = x + d * S(RailSlot) + S(ChipSize) / 2f;
            canvas.Line(rail, top - S(RowGap), rail, top + height + S(RowGap), line, p.Border);
        }

        int content = x + row.Depth * S(RailSlot);
        if (row.IsBlockEnd)
        {
            // "└": the block's rail turns into its closing label.
            float rail = content + S(ChipSize) / 2f;
            float middle = top + height / 2f;
            canvas.Line(rail, top - S(RowGap), rail, middle, line, p.Border);
            canvas.Line(rail, middle, rail + S(12), middle, line, p.Border);
            RECT label = new() { left = content + S(RailSlot), top = top, right = width - S(8), bottom = top + height };
            PaintTitle(ref canvas, row, label, _fonts.Small, p.MutedForeground, selected, S(18));
        }
        else
        {
            if (IsFoldable(row))
            {
                PaintFoldMark(ref canvas, content - S(7), top + height / 2f, row.IsFolded, p.MutedForeground);
            }

            RECT chip = new() { left = content, top = top + (height - S(ChipSize)) / 2, right = content + S(ChipSize) };
            chip.bottom = chip.top + S(ChipSize);
            canvas.FillRounded(chip, S(6), selected ? p.Background : p.Muted);
            StepIcon.Paint(ref canvas, StepDefaults.KindOf(row.Step), (chip.left + chip.right) / 2f, (chip.top + chip.bottom) / 2f,
                S(16), stroke, p.Foreground);

            int right = width - S(8);
            if (StepText.Duration(row) is { } duration)
            {
                int durationWidth = canvas.MeasureWidth(duration, _fonts.Small) + S(2);
                RECT durationRect = new() { left = right - durationWidth, top = top, right = right, bottom = top + height };
                canvas.Label(duration, durationRect, _fonts.Small, p.MutedForeground, DRAW_TEXT_FORMAT.DT_RIGHT);
                right -= durationWidth + S(12);
            }

            int textLeft = chip.right + S(12);
            string? subtitle = StepText.Subtitle(row);
            if (subtitle is null)
            {
                RECT title = new() { left = textLeft, top = top, right = right, bottom = top + height };
                PaintTitle(ref canvas, row, title, _fonts.Body, p.Foreground, selected, S(20));
            }
            else
            {
                int titleHeight = S(20);
                int subtitleHeight = S(16);
                int textTop = top + (height - titleHeight - subtitleHeight) / 2;
                RECT title = new() { left = textLeft, top = textTop, right = right, bottom = textTop + titleHeight };
                RECT second = new() { left = textLeft, top = title.bottom, right = right, bottom = title.bottom + subtitleHeight };
                PaintTitle(ref canvas, row, title, _fonts.Body, p.Foreground, selected, S(20));
                canvas.Label(subtitle, second, _fonts.Small, p.MutedForeground);
            }
        }

        if (focused)
        {
            canvas.StrokeRounded(box, S(8), S(2), p.Ring);
        }

        if (playing)
        {
            // A bar at the left edge: the step running now, readable over a selected row too.
            RECT bar = new() { left = 0, top = top + S(6), right = S(4), bottom = top + height - S(6) };
            canvas.FillRounded(bar, S(2), p.Primary);
        }
    }
}
