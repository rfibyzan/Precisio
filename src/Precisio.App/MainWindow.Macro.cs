using System.Globalization;
using Precisio.App.Editor;
using Precisio.App.Resources;
using Precisio.App.Ui;
using Precisio.Core.Hotkeys;
using Precisio.Core.Input;
using Precisio.Core.Macros;
using Precisio.Core.Macros.Editing;
using Precisio.Core.Macros.Files;
using Precisio.Core.Recording;
using Precisio.Core.Settings;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Precisio.App;

/// <summary>The Macro tab: record, open, save, edit and play a <c>.precisio</c> file.</summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows10.0.17763")]
internal sealed unsafe partial class MainWindow : IEditorHost
{
    private OwnerButton _macroNew = null!;
    private OwnerButton _macroOpen = null!;
    private OwnerButton _macroSave = null!;
    private OwnerButton _macroEdit = null!;
    private OwnerButton[] _speedButtons = [];
    private OwnerButton _playCountMode = null!;
    private TextField _playCount = null!;
    private OwnerButton _playForeverMode = null!;
    private OwnerButton _playForMode = null!;
    private TextField _playMinutes = null!;
    private OwnerButton _record = null!;
    private OwnerButton _play = null!;

    private Page _page = Page.AutoClicker;

    /// <summary>The tab the controls being created belong to; <c>null</c> while creating the tabs themselves.</summary>
    private Page? _creatingPage;

    private MacroDocument _document = MacroDocument.New();
    private MacroSession? _macroSession;
    private MacroSession? _lastMacroSession;

    /// <summary>The recording going on. Read by the keyboard hook's thread, hence volatile.</summary>
    private volatile RecordingSession? _recording;

    /// <summary>How <see cref="_macroSession"/>, or the last one, was asked to repeat.</summary>
    private PlaybackRepeat? _runRepeat;

    private double _speed = 1;
    private PlaybackRepeatMode _playbackMode = PlaybackRepeatMode.Count;

    /// <summary>The first problem <see cref="MacroAnalyzer"/> found, or <c>null</c>.</summary>
    private Message? _macroWarning;

    private void CreateMacroControls()
    {
        _macroNew = AddButton(ButtonKind.Outline, () => Strings.MacroNew);
        _macroOpen = AddButton(ButtonKind.Outline, () => Strings.MacroOpen);
        _macroSave = AddButton(ButtonKind.Outline, () => Strings.MacroSave);
        _macroEdit = AddButton(ButtonKind.Outline, () => Strings.MacroEdit);

        _speedButtons = MacroPlaybackForm.SpeedPresets.Select(speed => AddButton(ButtonKind.Segment, () => SpeedText(speed), () => Strings.Speed)).ToArray();
        _ = new SegmentGroup(_speedButtons);

        _playCountMode = AddButton(ButtonKind.Radio, () => Strings.PlaybackCount, () => Strings.Repeat);
        _playCount = AddField(PlaybackField.RepeatCount, () => Strings.PlaybackCount, _settings.Playback.RepeatCount, () => Strings.SuffixTimes, digitsOnly: true);
        _playForeverMode = AddButton(ButtonKind.Radio, () => Strings.PlaybackForever, () => Strings.Repeat);
        _playForMode = AddButton(ButtonKind.Radio, () => Strings.PlaybackFor, () => Strings.Repeat);
        _playMinutes = AddField(PlaybackField.DurationMinutes, () => Strings.PlaybackFor, _settings.Playback.DurationMinutes, () => Strings.SuffixMinutes, digitsOnly: true);

        _record = AddButton(ButtonKind.Outline, () => _recording is not null ? Strings.Stop
            : _editorPage is not null ? Strings.EditorRecordHere
            : Strings.Record);
        _record.Hint = _bindings.Record?.ToString();
        _play = AddButton(ButtonKind.Primary, () => _macroSession is not null ? Strings.Stop
            : _editorPage is not null ? Strings.EditorTestPlay
            : Strings.Play);
        _play.Hint = _bindings.Play?.ToString();
        SyncMacroChoices();
    }

    private void ShowPage(Page page)
    {
        _page = page;
        _tabAutoClicker.Checked = page == Page.AutoClicker;
        _tabMacro.Checked = page == Page.Macro;
        ShowControls();
    }

    /// <summary>
    /// Shows the controls of the view in front - Pengaturan, the editor, or else the tab - and hides the others, which
    /// also drops them from Tab. The run buttons of the Macro tab are the editor's too.
    /// </summary>
    private void ShowControls(bool settings = false)
    {
        bool tabs = !settings && _editorPage is null;
        foreach (OwnerButton button in _buttons)
        {
            bool runs = !settings && _editorPage is not null && (button == _record || button == _play);
            Show(button.Hwnd, runs || (tabs && (button.Page is null || button.Page == _page)));
        }

        foreach (TextField field in _fields)
        {
            bool show = tabs && field.Page == _page;
            Show(field.NameLabel, show);
            Show(field.Edit, show);
        }

        if (_editorPage is { } editor)
        {
            Show(editor.Handle, !settings);
        }

        static void Show(HWND hwnd, bool show) =>
            PInvoke.ShowWindow(hwnd, show ? SHOW_WINDOW_CMD.SW_SHOWNA : SHOW_WINDOW_CMD.SW_HIDE);
    }

    private void SwitchPage(Page page)
    {
        if (page == _page || IsRunning)
        {
            return;
        }

        ClearMessage();
        ShowPage(page);
        UpdateEnabledState();
        Layout();
        RedrawAll();
        PInvoke.SetFocus((page == Page.Macro ? _tabMacro : _tabAutoClicker).Hwnd);
    }

    private void OnMacroCommand(OwnerButton button)
    {
        if (button == _play)
        {
            PlayOrStop();
        }
        else if (button == _record)
        {
            RecordOrStop(byButton: true);
        }
        else if (button == _macroNew)
        {
            if (ConfirmDiscard())
            {
                SetDocument(MacroDocument.New());
                OpenEditor(); // Baru builds by hand; Rekam makes a new macro from a recording.
            }
        }
        else if (button == _macroOpen)
        {
            OpenMacro();
        }
        else if (button == _macroSave)
        {
            SaveMacro();
        }
        else if (button == _macroEdit)
        {
            OpenEditor();
        }
        else if (Array.IndexOf(_speedButtons, button) is >= 0 and var index)
        {
            _speed = MacroPlaybackForm.SpeedPresets[index];
            SyncMacroChoices();
        }
        else if (button == _playCountMode || button == _playForeverMode || button == _playForMode)
        {
            _playbackMode = button == _playCountMode ? PlaybackRepeatMode.Count
                : button == _playForMode ? PlaybackRepeatMode.ForDuration
                : PlaybackRepeatMode.UntilStopped;
            ClearMessage();
            SyncMacroChoices();
            UpdateEnabledState();
            UpdateMacroWarning();
            if (button == _playCountMode)
            {
                PInvoke.SetFocus(_playCount.Edit);
            }
            else if (button == _playForMode)
            {
                PInvoke.SetFocus(_playMinutes.Edit);
            }
        }
    }

    private void PlayOrStop()
    {
        if (_macroSession is { } running)
        {
            running.Stop();
            return;
        }

        _editorPage?.CommitFocusedField();
        if (_session is not null || _document.Macro.Steps.Count == 0)
        {
            return;
        }

        if (_editorPage is null)
        {
            ShowRunPage(Page.Macro);
        }

        PlaybackFormResult result = ReadPlaybackForm().Parse();
        foreach (TextField field in _fields)
        {
            Func<string>? text = null;
            foreach (PlaybackFieldError error in result.Errors)
            {
                if (field.Field.Equals(error.Field))
                {
                    text = () => PlaybackErrorText(error);
                    break;
                }
            }

            field.SetError(text);
        }

        if (result.Options is not { } options)
        {
            PlaybackFieldError first = result.Errors[0];
            ShowRunPage(Page.Macro); // The field is there, not in the editor.
            RevealFromTray(activate: false); // Started by a hotkey from the tray: the error must be seen.
            _message = new Message(() => PlaybackErrorText(first), Tone.Error);
            RedrawAll();
            PInvoke.SetFocus(_fields.First(f => f.Field.Equals(first.Field)).Edit);
            return;
        }

        _message = null;
        _runRepeat = options.Repeat;
        _macroSession = MacroSession.Start(_document.Macro, options,
            () => PInvoke.PostMessage(Handle, MacroFinishedMessage, 0, 0));
        BeginRun();
        _editorPage?.PlaybackChanged();
    }

    private void OnMacroFinished()
    {
        if (_macroSession is not { } session)
        {
            return;
        }

        _macroSession = null;
        _lastMacroSession = session;
        EndRun();
        _editorPage?.PlaybackChanged();

        if (session.Failure is InputInjectionFailedException)
        {
            Modal(() => PInvoke.MessageBox(Handle, Strings.InjectionFailedBody, Strings.InjectionFailedTitle,
                MESSAGEBOX_STYLE.MB_OK | MESSAGEBOX_STYLE.MB_ICONWARNING));
        }
        else if (session.Failure is { } failure)
        {
            throw new InvalidOperationException("The macro player stopped unexpectedly.", failure);
        }
    }

    /// <summary>
    /// Starts recording, into the open editor after its selection or else as a new macro; or stops the recording.
    /// </summary>
    /// <param name="byButton">Pressed with Precisio's own button, whose press must not end up in the recording.</param>
    private void RecordOrStop(bool byButton)
    {
        if (_recording is not null)
        {
            StopRecording(byButton ? RecordingCut.LastPress : RecordingCut.None);
            return;
        }

        if (_session is not null || _macroSession is not null)
        {
            return;
        }

        if (_editorPage is { } editor)
        {
            editor.CommitFocusedField();
        }
        else if (ConfirmDiscard())
        {
            ShowRunPage(Page.Macro);
        }
        else
        {
            return;
        }

        try
        {
            _recording = new RecordingSession();
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            Modal(() => PInvoke.MessageBox(Handle, e.Message, Strings.RecordingFailedTitle,
                MESSAGEBOX_STYLE.MB_OK | MESSAGEBOX_STYLE.MB_ICONWARNING));
            return;
        }

        // Esc is not armed: recording sends nothing, and Esc is a key worth recording. F8 stops.
        _message = null;
        PInvoke.SetTimer(Handle, StatusTimer, StatusRefreshMs, null);
        UpdateEnabledState();
    }

    private void StopRecording(RecordingCut cut)
    {
        if (_recording is not { } session)
        {
            return;
        }

        _recording = null;
        StepList steps = session.Stop(cut);
        PInvoke.KillTimer(Handle, StatusTimer);
        UpdateEnabledState();

        if (steps.Count > 0)
        {
            if (_editorPage is { } editor)
            {
                editor.InsertRecording(steps);
            }
            else
            {
                MacroDocument recorded = MacroDocument.New();
                recorded.Change(new Macro(steps));
                SetDocument(recorded);
            }
        }

        // Only now: a new macro drops the last message.
        if (steps.Count == 0)
        {
            _message = new Message(() => Strings.RecordingEmpty, Tone.Warning);
        }
        else if (session.IsFull)
        {
            _message = new Message(() => string.Format(CultureInfo.CurrentCulture, Strings.RecordingFull, GroupThousands(MacroRecorder.MaxSteps)), Tone.Warning);
        }

        InvalidateStatus();

        // A long recording leaves its queue and lists behind; return that memory while the window idles.
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
    }

    private void OpenMacro()
    {
        if (!ConfirmDiscard() || Modal(() => FileDialogs.ChooseOpen(Handle)) is not { } path)
        {
            return;
        }

        // A file that fails to open leaves the current macro as it was.
        string? problem;
        try
        {
            SetDocument(MacroDocument.Opened(path, MacroFiles.Load(path)));

            // Reading a large file leaves its text and the parser's objects behind. Return that memory now: the
            // window sits idle for long stretches, and the GC has no reason to run then.
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            return;
        }
        catch (MacroFileTooLargeException)
        {
            problem = Strings.OpenFailedTooLarge;
        }
        catch (MacroFormatException e) when (e.Error == MacroFormatError.UnsupportedVersion)
        {
            problem = Strings.OpenFailedNewer;
        }
        catch (MacroFormatException e)
        {
            problem = string.Format(CultureInfo.CurrentCulture, Strings.OpenFailedInvalid, e.Message);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            problem = e.Message;
        }

        Modal(() => PInvoke.MessageBox(Handle, problem, Strings.OpenFailedTitle, MESSAGEBOX_STYLE.MB_OK | MESSAGEBOX_STYLE.MB_ICONWARNING));
    }

    /// <returns><c>false</c> if the user cancelled or the save failed.</returns>
    private bool SaveMacro()
    {
        string? path = _document.Path
            ?? Modal(() => FileDialogs.ChooseSave(Handle, (_document.FileName ?? Strings.MacroUntitled) + ".precisio"));
        if (path is null)
        {
            return false;
        }

        try
        {
            MacroFiles.Save(path, _document.Macro);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Modal(() => PInvoke.MessageBox(Handle, e.Message, Strings.SaveFailedTitle, MESSAGEBOX_STYLE.MB_OK | MESSAGEBOX_STYLE.MB_ICONWARNING));
            return false;
        }

        _document.SavedAs(path);
        _editing?.Saved();
        DocumentChanged();
        return true;
    }

    /// <summary>The macro or its changed mark is different now (an edit or a save): refresh what shows it.</summary>
    private void DocumentChanged()
    {
        UpdateTitle();
        UpdateMacroWarning();
        UpdateEnabledState();
        Layout();
        RedrawAll();
    }

    /// <summary>Shows the editor in place of the tabs, on this document's session.</summary>
    private void OpenEditor()
    {
        if (_editorPage is not null)
        {
            return;
        }

        ClearMessage();
        _editing ??= new EditorSession(_document);
        _editorPage = EditorPage.Open(this, Handle, EditorBounds(), _palette, _fonts, _dpi);

        // The order of the windows is the Tab order: title bar, page, then the run buttons.
        PInvoke.SetWindowPos(_editorPage.Handle, _tabMacro.Hwnd, 0, 0, 0, 0,
            SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        ShowView();
    }

    /// <summary>
    /// Goes back to the Macro tab. What was edited stays in the macro, and its history in the session; Simpan or the
    /// question before the macro is replaced saves it.
    /// </summary>
    private void CloseEditor()
    {
        if (_editorPage is not { } page)
        {
            return;
        }

        page.CommitFocusedField();
        _editorPage = null;
        ShowView();
        if (PInvoke.GetForegroundWindow() == Handle)
        {
            // Not when a hotkey got here from another application: SetFocus would bring Precisio to the front.
            PInvoke.SetFocus(_macroEdit.Hwnd);
        }

        page.Close();
        PInvoke.PostMessage(Handle, EditorGoneMessage, 0, 0);
    }

    /// <summary>The editor just came or went: show what belongs to the view in front now.</summary>
    private void ShowView()
    {
        ShowControls();
        UpdateTitle();
        UpdateEnabledState();
        Layout();
        RedrawAll();
    }

    /// <summary>
    /// The editor's shortcuts, and the clicks it drops; the message loop asks before anything else. Pengaturan covers
    /// the editor and its shortcuts.
    /// </summary>
    /// <returns><c>true</c> if the message is dealt with.</returns>
    public bool PreTranslate(MSG* message) =>
        _settingsPage is null && _editorPage is { } editor
        && (editor.SwallowsClick(message) || editor.TranslateShortcut(message));

    EditorSession IEditorHost.Session => _editing!;

    HotkeyBindings IEditorHost.Hotkeys => _bindings;

    HWND IEditorHost.Window => Handle;

    void IEditorHost.Save() => SaveMacro();

    void IEditorHost.DocumentChanged()
    {
        ClearMessage();
        DocumentChanged();
    }

    T IEditorHost.Modal<T>(Func<T> show) => Modal(show);

    void IEditorHost.ErrorChanged() => InvalidateStatus();

    void IEditorHost.Back()
    {
        if (!IsRunning)
        {
            CloseEditor();
        }
    }

    bool IEditorHost.IsPlaying => _macroSession is not null;

    PlaybackPosition? IEditorHost.PlaybackPosition =>
        _macroSession is { } session && ReferenceEquals(session.Macro, _document.Macro) ? session.Position : null;

    /// <returns><c>true</c> if the current macro may be replaced: saved, unchanged, or the user let it go.</returns>
    private bool ConfirmDiscard()
    {
        if (!_document.IsDirty)
        {
            return true;
        }

        string body = string.Format(CultureInfo.CurrentCulture, Strings.UnsavedBody, _document.FileName ?? Strings.MacroUntitled);
        return Modal(() => UnsavedDialog.Show(Handle, body)) switch
        {
            MESSAGEBOX_RESULT.IDYES => SaveMacro(),
            MESSAGEBOX_RESULT.IDNO => true,
            _ => false,
        };
    }

    private void SetDocument(MacroDocument document)
    {
        if (IsRunning)
        {
            // The buttons that get here are disabled during a run, and hotkeys cannot start one behind a dialog;
            // never swap the macro under a playback that is still sending it.
            return;
        }

        _document = document;
        _editing = null;
        _lastMacroSession = null;
        _runRepeat = null;
        ClearMessage();
        UpdateMacroWarning();
        UpdateEnabledState();
        Layout();
        RedrawAll();
    }

    private void UpdateMacroWarning()
    {
        // Only whether the repeat ends matters to the analyzer, so the mode is enough; the fields may be mid-edit.
        PlaybackRepeat repeat = _playbackMode switch
        {
            PlaybackRepeatMode.Count => new PlaybackRepeat.Times(1),
            PlaybackRepeatMode.ForDuration => new PlaybackRepeat.For(TimeSpan.FromMinutes(1)),
            _ => PlaybackRepeat.Endless,
        };

        StepList steps = _document.Macro.Steps;
        IReadOnlyList<MacroIssue> issues = MacroAnalyzer.Analyze(_document.Macro, repeat);
        if (issues.Count == 0)
        {
            _macroWarning = null;
            return;
        }

        MacroIssue first = issues[0];
        string Numbered(string format) =>
            string.Format(CultureInfo.CurrentCulture, format, GroupThousands(MacroSummary.DisplayNumber(steps, first.Path)));
        string text = first.Kind switch
        {
            MacroIssueKind.TooDeep => Numbered(Strings.WarningTooDeep),
            MacroIssueKind.EmptyBlock => Numbered(Strings.WarningEmptyBlock),
            MacroIssueKind.InputStillHeld => Numbered(Strings.WarningInputStillHeld),
            MacroIssueKind.UnreachableAfterForever => Numbered(Strings.WarningUnreachable),
            _ => Strings.WarningZeroDurationLoop,
        };

        if (issues.Count > 1)
        {
            text += " " + string.Format(CultureInfo.CurrentCulture, Strings.WarningMore, GroupThousands(issues.Count - 1));
        }

        _macroWarning = new Message(() => text, Tone.Warning);
    }

    private MacroPlaybackForm ReadPlaybackForm() => new()
    {
        Speed = _speed,
        RepeatMode = _playbackMode,
        RepeatCount = _playCount.Text,
        DurationMinutes = _playMinutes.Text,
    };

    private void SyncMacroChoices()
    {
        for (int i = 0; i < _speedButtons.Length; i++)
        {
            _speedButtons[i].Checked = MacroPlaybackForm.SpeedPresets[i] == _speed;
        }

        _playCountMode.Checked = _playbackMode == PlaybackRepeatMode.Count;
        _playForeverMode.Checked = _playbackMode == PlaybackRepeatMode.UntilStopped;
        _playForMode.Checked = _playbackMode == PlaybackRepeatMode.ForDuration;
    }

    /// <summary>"Putaran 2 dari 3" or "Putaran 2"; empty while there is nothing to play.</summary>
    private string MacroProgressText()
    {
        if (_recording is { } recording)
        {
            TimeSpan elapsed = recording.Elapsed;
            return string.Format(CultureInfo.InvariantCulture,
                Plural.Pick(recording.StepCount, Strings.RecordingProgressOne, Strings.RecordingProgress), GroupThousands(recording.StepCount),
                $"{(int)elapsed.TotalHours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}");
        }

        if (_document.Macro.Steps.Count == 0)
        {
            return string.Empty;
        }

        MacroSession? session = _macroSession ?? _lastMacroSession;
        int pass = session?.Pass ?? 0;
        if (_macroSession is not null)
        {
            // The player reports a position only once it reaches a step; until then it is still in the first pass.
            pass = Math.Max(pass, 1);
        }

        PlaybackRepeat? repeat = session is not null ? _runRepeat : ReadPlaybackForm().Parse().Options?.Repeat;
        return repeat is PlaybackRepeat.Times times
            ? string.Format(CultureInfo.InvariantCulture, Strings.PassOf, GroupThousands(pass), GroupThousands(times.Count))
            : string.Format(CultureInfo.InvariantCulture, Strings.Pass, GroupThousands(pass));
    }

    /// <summary>"342 langkah · durasi 00:48 · belum disimpan", or the empty-state help.</summary>
    private string MacroMetaText()
    {
        StepList steps = _document.Macro.Steps;
        if (steps.Count == 0)
        {
            return _bindings.Record is { } record
                ? string.Format(CultureInfo.CurrentCulture, Strings.MacroNoneHelp, record)
                : Strings.MacroNoneHelpNoHotkey;
        }

        long stepCount = MacroSummary.CountSteps(steps);
        string count = GroupThousands(stepCount);
        string meta = MacroAnalyzer.TotalDurationUs(steps) is { } duration
            ? string.Format(CultureInfo.InvariantCulture, Plural.Pick(stepCount, Strings.MacroMetaOne, Strings.MacroMeta),
                count, MacroSummary.FormatClock(duration))
            : string.Format(CultureInfo.InvariantCulture, Plural.Pick(stepCount, Strings.MacroMetaForeverOne, Strings.MacroMetaForever),
                count);
        return _document.IsDirty ? meta + " · " + Strings.EditorUnsaved : meta;
    }

    private string MacroTitleText() =>
        _document.FileName ?? (_document.Macro.Steps.Count == 0 ? Strings.MacroNone : Strings.MacroUntitled);

    private string PlaybackErrorText(PlaybackFieldError error) => error.Error switch
    {
        PlaybackFormError.RepeatCountOutOfRange => Strings.ErrorRepeatCountOutOfRange,
        PlaybackFormError.DurationOutOfRange => Strings.ErrorDurationOutOfRange,
        _ => string.Format(CultureInfo.CurrentCulture, Strings.ErrorNotAWholeNumber,
            _fields.First(f => f.Field.Equals(error.Field)).Name),
    };

    /// <summary>"0,25x" or "0.25x", with the language's decimal separator.</summary>
    private static string SpeedText(double speed) =>
        speed.ToString(CultureInfo.InvariantCulture).Replace(".", Strings.DecimalSeparator) + "x";

    /// <summary>Groups thousands with the language's separator: "1.284" or "1,284".</summary>
    private static string GroupThousands(long value) => StepText.Group(value);
}
