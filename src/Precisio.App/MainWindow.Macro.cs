using System.Globalization;
using Precisio.App.Editor;
using Precisio.App.Resources;
using Precisio.App.Ui;
using Precisio.Core.Hotkeys;
using Precisio.Core.Input;
using Precisio.Core.Macros;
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

    /// <summary>Whether the recording goes into the open editor (Rekam di sini) rather than a new macro.</summary>
    private bool _recordIntoEditor;

    /// <summary>How <see cref="_macroSession"/>, or the last one, was asked to repeat.</summary>
    private PlaybackRepeat? _runRepeat;

    private double _speed = 1;
    private PlaybackRepeatMode _playbackMode = PlaybackRepeatMode.Count;

    /// <summary>The first problem <see cref="MacroAnalyzer"/> found, or <c>null</c>.</summary>
    private string? _macroWarning;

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

        _record = AddButton(ButtonKind.Outline, () => Strings.Record);
        _record.Hint = _bindings.Record?.ToString();
        _play = AddButton(ButtonKind.Primary, () => Strings.Play);
        _play.Hint = _bindings.Play?.ToString();
        SyncMacroChoices();
    }

    /// <summary>Shows the controls of <paramref name="page"/> and hides the other tab's, which also drops them from Tab.</summary>
    private void ShowPage(Page page)
    {
        _page = page;
        _tabAutoClicker.Checked = page == Page.AutoClicker;
        _tabMacro.Checked = page == Page.Macro;
        foreach (OwnerButton button in _buttons)
        {
            if (button.Page is { } owner)
            {
                PInvoke.ShowWindow(button.Hwnd, owner == page ? SHOW_WINDOW_CMD.SW_SHOWNA : SHOW_WINDOW_CMD.SW_HIDE);
            }
        }

        foreach (TextField field in _fields)
        {
            if (field.Page is { } owner)
            {
                SHOW_WINDOW_CMD show = owner == page ? SHOW_WINDOW_CMD.SW_SHOWNA : SHOW_WINDOW_CMD.SW_HIDE;
                PInvoke.ShowWindow(field.NameLabel, show);
                PInvoke.ShowWindow(field.Edit, show);
            }
        }
    }

    private void SwitchPage(Page page)
    {
        if (page == _page || IsRunning)
        {
            return;
        }

        // An error describes the other tab's form.
        if (_message is { Tone: Tone.Error })
        {
            _message = null;
        }

        ShowPage(page);
        UpdateEnabledState();
        Layout(resizeWindow: true);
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
            SyncMacroChoices();
            UpdateEnabledState();
            UpdateMacroWarning();
            Layout(resizeWindow: true);
            RedrawAll();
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

        if (_session is not null || _document.Macro.Steps.Count == 0)
        {
            return;
        }

        ShowRunPage(Page.Macro);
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
            _message = new Message(() => PlaybackErrorText(first), Tone.Error);
            Layout(resizeWindow: true);
            RedrawAll();
            PInvoke.SetFocus(_fields.First(f => f.Field.Equals(first.Field)).Edit);
            return;
        }

        _message = null;
        _runRepeat = options.Repeat;
        _macroSession = MacroSession.Start(_document.Macro, options,
            () => PInvoke.PostMessage(Handle, MacroFinishedMessage, 0, 0));
        BeginRun(_play);
        EditorWindow.Current?.PlaybackChanged();
    }

    private void OnMacroFinished()
    {
        if (_macroSession is not { } session)
        {
            return;
        }

        _macroSession = null;
        _lastMacroSession = session;
        EndRun(_play, Strings.Play);
        EditorWindow.Current?.PlaybackChanged();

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

        bool intoEditor = EditorWindow.Current is not null;
        if (!intoEditor && !ConfirmDiscard())
        {
            return;
        }

        ShowRunPage(Page.Macro);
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
        _recordIntoEditor = intoEditor;
        _message = null;
        PInvoke.SetTimer(Handle, StatusTimer, StatusRefreshMs, null);
        _record.Danger = true;
        SetButtonText(_record, Strings.Stop);
        UpdateEnabledState();
        Layout(resizeWindow: true);
        RedrawAll();
        EditorWindow.Current?.RecordingChanged();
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
        _record.Danger = false;
        SetButtonText(_record, Strings.Record);
        UpdateEnabledState();
        EditorWindow.Current?.RecordingChanged();

        if (steps.Count == 0)
        {
            _message = new Message(() => Strings.RecordingEmpty, Tone.Warning);
        }
        else
        {
            _message = session.IsFull
                ? new Message(() => string.Format(CultureInfo.CurrentCulture, Strings.RecordingFull, GroupThousands(MacroRecorder.MaxSteps)), Tone.Warning)
                : null;
            if (_recordIntoEditor && EditorWindow.Current is { } editor)
            {
                editor.InsertRecording(steps);
            }
            else if (!_recordIntoEditor || ConfirmDiscard())
            {
                // The editor that asked for it closed meanwhile: the recording replaces the macro instead.
                MacroDocument recorded = MacroDocument.New();
                recorded.Change(new Macro(steps));
                SetDocument(recorded);
            }
        }

        Layout(resizeWindow: true);
        RedrawAll();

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
    private bool SaveMacro() => SaveMacro(Handle);

    /// <param name="owner">The window that owns the save dialog and any error: the main window or the editor.</param>
    private bool SaveMacro(HWND owner)
    {
        string? path = _document.Path
            ?? Modal(() => FileDialogs.ChooseSave(owner, (_document.FileName ?? Strings.MacroUntitled) + ".precisio"));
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
            Modal(() => PInvoke.MessageBox(owner, e.Message, Strings.SaveFailedTitle, MESSAGEBOX_STYLE.MB_OK | MESSAGEBOX_STYLE.MB_ICONWARNING));
            return false;
        }

        _document.SavedAs(path);
        DocumentChanged();
        return true;
    }

    /// <summary>The macro or its dirty flag changed under the tab (an edit or a save): refresh what shows it.</summary>
    private void DocumentChanged()
    {
        UpdateMacroWarning();
        UpdateEnabledState();
        Layout(resizeWindow: true);
        RedrawAll();
        EditorWindow.Current?.DocumentChanged();
    }

    private void OpenEditor()
    {
        EditorWindow.Open(Handle, this);
        UpdateEnabledState(); // Baru and Buka… wait while the editor works on this document.
    }

    MacroDocument IEditorHost.Document => _document;

    HotkeyBindings IEditorHost.Hotkeys => _bindings;

    bool IEditorHost.Save(HWND owner) => SaveMacro(owner);

    void IEditorHost.DocumentChanged() => DocumentChanged();

    T IEditorHost.Modal<T>(Func<T> show) => Modal(show);

    void IEditorHost.TogglePlay()
    {
        // The same guard as F9: one run at a time, and none behind an open dialog or menu.
        if (_session is null && _recording is null && _modalDepth == 0)
        {
            PlayOrStop();
        }
    }

    bool IEditorHost.IsPlaying => _macroSession is not null;

    void IEditorHost.ToggleRecord()
    {
        // The same guard as F8.
        if (_session is null && _macroSession is null && _modalDepth == 0)
        {
            RecordOrStop(byButton: true);
        }
    }

    bool IEditorHost.IsRecording => _recording is not null;

    PlaybackPosition? IEditorHost.PlaybackPosition =>
        _macroSession is { } session && ReferenceEquals(session.Macro, _document.Macro) ? session.Position : null;

    void IEditorHost.EditorClosed()
    {
        UpdateEnabledState();
        PInvoke.PostMessage(Handle, EditorGoneMessage, 0, 0);
    }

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
        _lastMacroSession = null;
        _runRepeat = null;
        UpdateMacroWarning();
        UpdateEnabledState();
        Layout(resizeWindow: true);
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

        _macroWarning = text;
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

    /// <summary>"342 langkah · durasi 00:48", or the empty-state help.</summary>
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
        return MacroAnalyzer.TotalDurationUs(steps) is { } duration
            ? string.Format(CultureInfo.InvariantCulture, Plural.Pick(stepCount, Strings.MacroMetaOne, Strings.MacroMeta),
                count, MacroSummary.FormatClock(duration))
            : string.Format(CultureInfo.InvariantCulture, Plural.Pick(stepCount, Strings.MacroMetaForeverOne, Strings.MacroMetaForever),
                count);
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
