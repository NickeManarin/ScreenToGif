using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using ScreenToGif.Linux.Services;
using ScreenToGif.Linux.Services.Capture;

namespace ScreenToGif.Linux;

/// <summary>
/// The recorder frame: a transparent viewport over whatever is being recorded, with a command bar
/// beneath it. The window is a thin adapter — every rule about stages, pacing, and delays lives in
/// <see cref="RecordingSession"/>, which runs on its own thread so grabbing never stalls the UI.
/// </summary>
public partial class RecorderWindow : Window, ICaptureShellWindow
{
    private const double ViewportBorder = 1;
    private const double CommandBarHeight = 31;

    private readonly X11WindowInputRegion _inputRegion = new();
    private MacClickThrough? _macClickThrough;
    private readonly DestructiveActionGuard _destructiveActions = new();

    private RecordingLoop? _loop;
    private EditorWorkspace? _workspace;
    private LoadedProject? _recording;
    private RecordingStatus _status;
    private PixelRect _region = new(0, 0, RecorderRegion.MinimumSide, RecorderRegion.MinimumSide);
    private bool _inputRegionUpdateQueued;
    private bool _suppressFieldSync;
    private bool _suppressRegionSync;
    private bool _regionFieldBeingTyped;
    private bool _isClosed;
    private bool _allowClose;
    private bool _sessionUnavailable;
    private bool _wayland = WaylandScreenSource.IsWaylandSession(Environment.GetEnvironmentVariable("XDG_SESSION_TYPE"), null);
    private CancellationTokenSource? _preparationCancellation;

    public RecorderWindow()
    {
        InitializeComponent();

        ModeSelector.ItemsSource = CaptureModeChoice.All.Where(item => HasX11Pointer || item.Mode != RecorderCaptureMode.Interaction).ToArray();
        SeedFieldsFromSettings();
        _status = RecordingSession.IdleStatus(SelectedMode);

        Opened += RecorderOpened;
        SizeChanged += RecorderSizeChanged;
        PositionChanged += RecorderPositionChanged;
        Activated += RecorderActivated;
        Closing += RecorderClosing;
        Closed += RecorderClosed;
        KeyDown += RecorderKeyDown;
        _pointerTimer.Tick += ReadPointer;

        RestoreRememberedPosition();
        RenderCommands();
    }

    /// <inheritdoc />
    public LoadedProject? TakeRecording() => Interlocked.Exchange(ref _recording, null);

    private RecorderCaptureMode SelectedMode =>
        (ModeSelector.SelectedItem as CaptureModeChoice)?.Mode ?? RecorderCaptureMode.PerSecond;

    private bool IsRecordingUnderWay => _loop is not null;

    /// <summary>Window picking, cursor following and capture on click are only written for X11.</summary>
    private bool HasX11Pointer => !_wayland && !OperatingSystem.IsMacOS();

    // ---- Lifecycle -------------------------------------------------------------------------

    private void RecorderOpened(object? sender, EventArgs e)
    {
        _wayland = WaylandScreenSource.IsWaylandSession(Environment.GetEnvironmentVariable("XDG_SESSION_TYPE"),
            TryGetPlatformHandle()?.HandleDescriptor);
        if (_wayland)
        {
            _suppressFieldSync = true;
            ModeSelector.ItemsSource = CaptureModeChoice.All.Where(item => item.Mode != RecorderCaptureMode.Interaction).ToArray();
            SeedFieldsFromSettings();
            _status = RecordingSession.IdleStatus(SelectedMode);
            Height = MinHeight = 170;
            CanResize = false;
            CaptureWidthInput.Minimum = CaptureHeightInput.Minimum = 1;
            CaptureViewport.Background = Avalonia.Media.Brush.Parse("#25272A");
            WaylandInfo.IsVisible = true;
            CaptureWidthInput.Value = CaptureHeightInput.Value = null;
            UpdateWaylandSourcePrompt();
        }
        else if (OperatingSystem.IsMacOSVersionAtLeast(14))
        {
            _macClickThrough = new MacClickThrough(TryGetPlatformHandle()!.Handle, () =>
            {
                var origin = CaptureViewport.PointToScreen(default);
                return new Rect(new Point(origin.X, origin.Y), CaptureViewport.Bounds.Size);
            });
        }
        else if (!X11ScreenSource.IsSupportedSession(TryGetPlatformHandle()?.HandleDescriptor,
                     Environment.GetEnvironmentVariable("XDG_SESSION_TYPE")))
        {
            _sessionUnavailable = true;
            ToolTip.SetTip(RecordButton, "This desktop provides neither X11 capture nor a Wayland ScreenCast session.");
            SetStatusText("Screen recording is unavailable in this session.");
        }
        RenderCommands();

        RestoreRememberedSize();
        QueueInputRegionUpdate();
        RefreshRegion();
    }

    private void RecorderSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        QueueInputRegionUpdate();
        RefreshRegion();
    }

    private void RecorderPositionChanged(object? sender, PixelPointEventArgs e)
    {
        QueueInputRegionUpdate();
        RefreshRegion();
    }

    private void RecorderActivated(object? sender, EventArgs e) => QueueInputRegionUpdate();

    private async void RecorderClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_allowClose || _status.FrameCount == 0)
        {
            RememberPlacement();
            return;
        }

        // Closing with frames in hand throws them away, so ask first.
        e.Cancel = true;
        var confirmed = await _destructiveActions.ConfirmAsync(true, () => new Controls.ConfirmDialog(
            "Close the recorder",
            $"Closing now discards {FrameCountText(_status.FrameCount)}. Stop instead to open the recording in the editor.",
            "Discard and close").ShowForAsync(this));

        if (!confirmed)
            return;

        _allowClose = true;
        Close();
    }

    private async void RecorderClosed(object? sender, EventArgs e)
    {
        _isClosed = true;
        _preparationCancellation?.Cancel();
        if (_picker is { HasExited: false }) _picker.Kill();
        _inputRegion.Dispose();
        _macClickThrough?.Dispose();
        await TearDownRecordingAsync();
    }

    private void RecorderKeyDown(object? sender, KeyEventArgs e)
    {
        var keys = LinuxSettings.Current.Shortcuts.Parse();
        switch (Array.FindIndex(keys, key => key.Matches(e)))
        {
            case 0:
                RecordClick(sender, new RoutedEventArgs());
                break;
            case 1 when _status.CanStop:
                StopClick(sender, new RoutedEventArgs());
                break;
            case 2 when _status.CanDiscard:
                DiscardClick(sender, new RoutedEventArgs());
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    // ---- Commands --------------------------------------------------------------------------

    private async void RecordClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (_sessionUnavailable || _preparationCancellation is not null || _isClosed)
                return;

            if (_status.CanPause)
            {
                _loop?.Post(session => session.Pause());
                return;
            }

            if (!await EnsureRecordingStartedAsync())
                return;

            if (SelectedMode == RecorderCaptureMode.Manual)
                _loop?.Post(session => session.Snap());
            else
                _loop?.Post(session => session.Record());
        }
        catch (Exception exception)
        {
            ReportFailure($"The recording could not be started: {exception.Message}");
        }
    }

    private async void StopClick(object? sender, RoutedEventArgs e)
    {
        if (_loop is null)
            return;

        try
        {
            var frames = await _loop.StopAsync();
            if (frames.Count == 0)
            {
                await TearDownRecordingAsync();
                SetStatusText("Stopped with nothing recorded.");
                RenderCommands();
                return;
            }

            if (_workspace is null)
                return;

            _recording = new LoadedProject(_workspace, frames);
            _workspace = null;
            _allowClose = true;
            Close();
        }
        catch (ScreenCaptureException exception)
        {
            ReportFailure(exception.Message);
        }
        catch (Exception exception)
        {
            ReportFailure($"The recording could not be finished: {exception.Message}");
        }
    }

    private async void DiscardClick(object? sender, RoutedEventArgs e)
    {
        if (_loop is null)
            return;

        var confirmed = await _destructiveActions.ConfirmAsync(
            LinuxSettings.Current.RecorderAskBeforeDiscarding,
            () => new Controls.ConfirmDialog(
                "Discard recording",
                $"Permanently discard {FrameCountText(_status.FrameCount)}? This cannot be undone.",
                "Discard").ShowForAsync(this));

        if (!confirmed)
            return;

        await TearDownRecordingAsync();
        SetStatusText("Recording discarded.");
        RenderCommands();
    }

    private async void OptionsClick(object? sender, RoutedEventArgs e)
    {
        var options = App.CurrentApp?.ShowOptions(this, OptionsSection.Recorder);
        if (options is null)
            return;

        await options;

        // Options can change the capture mode, and this window's dropdown is what the next
        // recording starts from. A recording under way keeps the mode it started at, so the
        // fields wait until it ends; TearDownRecordingAsync seeds them then.
        if (_isClosed || IsRecordingUnderWay)
            return;

        SeedFieldsFromSettings();
        _status = RecordingSession.IdleStatus(SelectedMode);
        if (_wayland) UpdateWaylandSourcePrompt();
        RenderCommands();
    }

    private void SeedFieldsFromSettings()
    {
        var settings = LinuxSettings.Current;
        _suppressFieldSync = true;
        try
        {
            ModeSelector.SelectedItem = CaptureModeChoice.For(!HasX11Pointer && settings.RecorderCaptureMode == RecorderCaptureMode.Interaction
                ? RecorderCaptureMode.PerSecond : settings.RecorderCaptureMode);
            FrequencyInput.Value = settings.RecorderFramesPerSecond;
        }
        finally
        {
            _suppressFieldSync = false;
        }
    }

    // ---- Recording ownership ---------------------------------------------------------------

    private async Task<bool> EnsureRecordingStartedAsync()
    {
        if (_loop is not null)
            return true;

        if (_preparationCancellation is not null || _isClosed)
            return false;

        using var cancellation = new CancellationTokenSource();
        _preparationCancellation = cancellation;
        RenderCommands();
        EditorWorkspace? workspace = null;
        IScreenSource? source = null;
        PngFrameWriter? writer = null;
        var settings = CurrentRecordingSettings();
        string? preparationStatus = null;
        try
        {
            IRecordingClock clock;
            if (_wayland)
            {
                SetStatusText(CanReuseWaylandSource
                    ? "Restoring the approved source. The desktop may ask you to choose again."
                    : "Choose a source in the desktop sharing dialog.");
                Topmost = false;
                var handle = TryGetPlatformHandle();
                var parent = handle?.HandleDescriptor == "XID" ? $"x11:{handle.Handle:x}" : string.Empty;
                var wayland = await WaylandScreenSource.OpenAsync(parent, settings, cancellation.Token);
                source = wayland;
                clock = wayland;
                _region = new PixelRect(wayland.Size);
                ShowRegionInFields();
                WaylandSourceLabel.Text = $"Recording the entire selected source: {_region.Width} × {_region.Height} pixels. " +
                    "Moving this window does not change the source. " + (CanReuseWaylandSource
                        ? "Stop or discard first; use Options → Forget recording source to choose another."
                        : "Stop or discard before choosing another source.");
            }
            else
            {
                source = OperatingSystem.IsMacOS() ? new MacScreenSource() : new X11ScreenSource();
                clock = new StopwatchRecordingClock();
            }
            cancellation.Token.ThrowIfCancellationRequested();
            workspace = ProjectArchive.CreateWorkspace();
            writer = new PngFrameWriter(workspace.CreateBatch(EditorArtifactKind.Recordings));
            var session = new RecordingSession(source, writer, clock, settings, () => _region);
            _loop = new RecordingLoop(session, OnStatusChanged, OnRecordingFailed);
            _follow = HasX11Pointer && LinuxSettings.Current.FollowCursor;
            if (_follow || settings.Mode == RecorderCaptureMode.Interaction)
            {
                _pointer = new X11ScreenSource();
                _buttons = 0;
                _pointerTimer.Start();
            }
            source = null;
            writer = null;
            _workspace = workspace;
            workspace = null;
            return true;
        }
        catch (OperationCanceledException)
        {
            preparationStatus = "Screen sharing canceled. Press Record or Snap to choose a source again.";
            return false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            await ShowFailureAsync("The recording workspace could not be created",
                $"Recorded frames are kept under {Path.GetTempPath()} until saved. Free some space or fix its permissions, " +
                "or set TMPDIR to a writable folder, then press Record or Snap again." +
                $"{Environment.NewLine}{Environment.NewLine}Details: {exception.Message}");
            return false;
        }
        finally
        {
            if (writer is not null) await writer.DisposeAsync();
            source?.Dispose();
            workspace?.Dispose();
            _preparationCancellation = null;
            if (!_isClosed)
            {
                Topmost = true;
                if (_wayland && _loop is null) ReturnToIdle();
                RenderCommands();
                if (preparationStatus is not null) SetStatusText(preparationStatus);
            }
        }
    }

    /// <summary>
    /// The settings the next recording runs under, read from the store at the moment it starts.
    /// A copy taken when the window opened would not see an edit the Recorder's own Options button
    /// invited the user to make.
    /// </summary>
    private RecordingSettings CurrentRecordingSettings()
    {
        var settings = LinuxSettings.Current;
        return new RecordingSettings
        {
            Mode = SelectedMode,
            FramesPerSecond = (int)(FrequencyInput.Value ?? settings.RecorderFramesPerSecond),
            FixedFrameRate = settings.RecorderFixedFrameRate,
            ShowCursor = settings.RecorderShowCursor,
            PreStartEnabled = settings.RecorderPreStart,
            PreStartSeconds = settings.RecorderPreStartSeconds,
            ManualPlaybackDelayMs = settings.RecorderManualPlaybackDelayMs
        };
    }

    /// <summary>Ends any recording in progress and deletes whatever it had captured.</summary>
    private async Task TearDownRecordingAsync()
    {
        await DisposeLoopAsync();

        _workspace?.Dispose();
        _workspace = null;
        ReturnToIdle();
    }

    /// <summary>
    /// The fields were held still while the recording ran, so anything Options saved meanwhile has
    /// not reached them yet. Every way a recording ends without closing the window comes through
    /// here, so they are seeded again once they describe the next recording.
    /// </summary>
    private void ReturnToIdle()
    {
        if (!_isClosed)
            SeedFieldsFromSettings();

        _status = RecordingSession.IdleStatus(SelectedMode);
        if (_wayland && !_isClosed)
        {
            CaptureWidthInput.Value = CaptureHeightInput.Value = null;
            UpdateWaylandSourcePrompt();
        }
    }

    private static bool CanReuseWaylandSource =>
        WaylandSourceReusePolicy.IsAllowed && new ScreenCastRestoreTokenStore().HasToken;

    private void UpdateWaylandSourcePrompt()
    {
        WaylandSourceLabel.Text = CanReuseWaylandSource
            ? "Press Record or Snap to reuse the approved source. To choose another, use Options → Forget recording source. The entire source is recorded; moving this window does not change it."
            : "Press Record or Snap to choose a monitor or window in the desktop sharing dialog. The entire selected source is recorded; moving this window does not change it.";
        ToolTip.SetTip(SnapWindowButton, CanReuseWaylandSource
            ? "The approved source will be reused. Use Recorder options to forget it and choose another."
            : "Choose a monitor or window in the desktop sharing dialog when you press Record or Snap.");
    }

    private async Task DisposeLoopAsync()
    {
        _pointerTimer.Stop();
        _pointer?.Dispose();
        _pointer = null;
        var loop = _loop;
        _loop = null;
        if (loop is not null)
            await loop.DisposeAsync();
    }

    // ---- Status and rendering ---------------------------------------------------------------

    private void OnStatusChanged(RecordingStatus status) =>
        Dispatcher.UIThread.Post(() =>
        {
            if (_isClosed)
                return;

            _status = status;
            RenderCommands();
        });

    private void OnRecordingFailed(RecordingErrorEventArgs error) =>
        Dispatcher.UIThread.Post(() =>
        {
            if (!_isClosed)
                ReportFailure(error.Message);
        });

    private void RenderCommands()
    {
        var recording = IsRecordingUnderWay;
        var manual = SelectedMode == RecorderCaptureMode.Manual;
        var preparing = _preparationCancellation is not null;

        DiscardButton.IsVisible = recording && _status.CanDiscard;
        StopButton.IsVisible = recording && _status.CanStop;

        RecordButton.IsEnabled = !_sessionUnavailable && !preparing && (!recording || _status.CanRecord || _status.CanPause ||
                                                          _status.CanSnap);
        RecordButtonIcon.Kind = _status.CanPause ? "Pause" : manual ? "Camera" : "Record";
        RecordButtonLabel.Text = _status.CanPause ? "Pause" : manual ? "Snap" : recording ? "Resume" : "Record";
        var keys = LinuxSettings.Current.Shortcuts;
        ToolTip.SetTip(StopButton, $"Stop and open the recording in the editor ({keys.Stop})");
        ToolTip.SetTip(DiscardButton, $"Discard this recording ({keys.Discard})");
        if (!_sessionUnavailable)
            ToolTip.SetTip(RecordButton, _status.CanPause
                ? $"Pause recording ({keys.Record})"
                : manual
                    ? $"Capture one frame ({keys.Record})"
                    : recording ? $"Resume recording ({keys.Record})" : $"Start recording ({keys.Record})");

        // Size is fixed once a recording starts; frequency re-opens while paused, as on Windows.
        var idle = !recording || _status.CanChangeRegion;
        SnapWindowButton.IsEnabled = HasX11Pointer && !_sessionUnavailable && !recording && !preparing && _picker == null;
        ModeSelector.IsEnabled = idle && !preparing;
        OptionsButton.IsEnabled = !preparing;
        CaptureWidthInput.IsEnabled = idle && !_wayland;
        CaptureHeightInput.IsEnabled = idle && !_wayland;
        if (!idle && _regionFieldBeingTyped)
            ApplyRegionFields();
        FrequencyInput.IsEnabled = !preparing && (!recording || _status.CanChangeFrequency);

        // Manual captures only on Snap, so it has no rate to show; the other modes name their unit.
        FrequencyGroup.IsVisible = !manual && SelectedMode != RecorderCaptureMode.Interaction;
        FrequencyUnit.Text = FrequencyUnitText(SelectedMode);
        ToolTip.SetTip(FrequencyInput, SelectedMode switch
        {
            RecorderCaptureMode.PerMinute => "Frames captured per minute.",
            RecorderCaptureMode.PerHour => "Frames captured per hour.",
            _ => "Frames captured per second."
        });

        // Disabling the fields is not enough on its own: the frame can also be resized by dragging
        // its edge, and a recording whose region changes size yields frames the editor cannot use.
        CanResize = idle && !_wayland;
        ReportRegion();

        if (preparing) return;
        SetStatusText(_sessionUnavailable ? StatusLabel.Text ?? string.Empty : _status.StatusText);
    }

    private void SetStatusText(string text)
    {
        StatusLabel.Text = text;
        ToolTip.SetTip(StatusLabel, text);
        if (_wayland) WaylandStatus.Text = text;
    }

    private void ReportFailure(string message)
    {
        SetStatusText(message);
        _ = ShowFailureAsync("Recording problem", message);
    }

    private async Task ShowFailureAsync(string title, string message)
    {
        if (_isClosed)
            return;

        await _destructiveActions.ConfirmAsync(true,
            () => new Controls.ConfirmDialog(title, message, "Close").ShowForAsync(this));
    }

    private static string FrameCountText(int frameCount) =>
        frameCount == 1 ? "1 recorded frame" : $"{frameCount} recorded frames";

    // ---- Region and fields --------------------------------------------------------------------

    private void ModeChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_suppressFieldSync)
            return;

        var mode = SelectedMode;
        PersistField(settings => settings.RecorderCaptureMode = mode);
        _status = RecordingSession.IdleStatus(mode);
        RenderCommands();
    }

    private void FrequencyChanged(object? sender, NumericUpDownValueChangedEventArgs e)
    {
        if (_suppressFieldSync)
            return;

        var framesPerSecond = (int)(FrequencyInput.Value ?? LinuxSettings.Current.RecorderFramesPerSecond);
        PersistField(settings => settings.RecorderFramesPerSecond = framesPerSecond);

        // A recording keeps the frame rate it started at, as it keeps the frame's size. The field
        // re-opens while paused so the rate is ready for the next recording, not for this one.
        if (_loop is not null)
            SetStatusText($"{framesPerSecond} {FrequencyUnitText(SelectedMode)} applies to the next recording.");
    }

    private static string FrequencyUnitText(RecorderCaptureMode mode) => mode switch
    {
        RecorderCaptureMode.PerMinute => "fpm",
        RecorderCaptureMode.PerHour => "fph",
        _ => "fps"
    };

    private void RegionSizeChanged(object? sender, NumericUpDownValueChangedEventArgs e)
    {
        if (_wayland || _suppressFieldSync || _suppressRegionSync)
            return;

        // Typing raises a change per keystroke, and resizing the frame to a half-typed number
        // fights the edit, so a field being typed in applies on Enter or when it loses focus.
        if (sender is NumericUpDown { IsKeyboardFocusWithin: true })
        {
            _regionFieldBeingTyped = true;
            return;
        }

        ApplyRegionFields();
    }

    private void RegionFieldKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
            return;

        e.Handled = true;
        ApplyRegionFields();
    }

    private void RegionFieldLostFocus(object? sender, RoutedEventArgs e)
    {
        if (_regionFieldBeingTyped)
            ApplyRegionFields();
    }

    private void ApplyRegionFields()
    {
        _regionFieldBeingTyped = false;
        if (!CaptureWidthInput.IsEnabled)
        {
            // A recording started while a size was still being typed; it records the frame as it
            // stands, so the field goes back to saying so rather than keeping the unapplied number.
            ShowRegionInFields();
            return;
        }

        var requested = RecorderRegion.WindowSizeFor(
            (int)(CaptureWidthInput.Value ?? _region.Width),
            (int)(CaptureHeightInput.Value ?? _region.Height),
            ViewportBorder, CommandBarHeight, RenderScaling);

        _suppressRegionSync = true;
        try
        {
            Width = Math.Max(MinWidth, requested.Width);
            Height = Math.Max(MinHeight, requested.Height);
        }
        finally
        {
            _suppressRegionSync = false;
        }

        // A size below the window's minimum is clamped, and when the clamp leaves the window as it
        // was no resize follows to correct the field; reading the region back once layout has run
        // makes the field show what will be recorded either way.
        Dispatcher.UIThread.Post(RefreshRegion, DispatcherPriority.Background);
    }

    /// <summary>
    /// Recomputes the recorded rectangle from where the viewport actually sits. The origin comes
    /// from the control rather than from <see cref="Window.Position"/>, which excludes whatever
    /// frame the compositor draws around the window.
    /// </summary>
    private void RefreshRegion()
    {
        if (_wayland)
        {
            ReportRegion();
            return;
        }
        if (_isClosed || CaptureViewport.Bounds.Width <= 0)
            return;

        PixelPoint origin;
        try
        {
            origin = CaptureViewport.PointToScreen(new Point(ViewportBorder, ViewportBorder));
        }
        catch (InvalidOperationException)
        {
            // The window is not on screen yet; the next layout pass reaches here again.
            return;
        }

        _region = RecorderRegion.Calculate(origin, CaptureViewport.Bounds.Size, ViewportBorder, RenderScaling);
        ReportRegion();

        if (_suppressRegionSync || _regionFieldBeingTyped)
            return;

        ShowRegionInFields();
    }

    private void ShowRegionInFields()
    {
        _suppressFieldSync = true;
        try
        {
            CaptureWidthInput.Value = _region.Width;
            CaptureHeightInput.Value = _region.Height;
        }
        finally
        {
            _suppressFieldSync = false;
        }
    }

    /// <summary>
    /// Says which desktop pixels are being recorded, in the viewport's own tooltip. The width and
    /// height fields give the size; this is where the origin is readable, which is what someone
    /// lining the frame up against another window, or checking the capture independently, needs.
    /// </summary>
    private void ReportRegion() => ToolTip.SetTip(CaptureViewport,
        _wayland
            ? "Wayland records the entire monitor or window chosen in the desktop sharing dialog. The pixel size comes from the shared stream."
            : $"Recording {_region.Width}\u00D7{_region.Height} pixels at {_region.X}, {_region.Y} on the desktop. " +
              (IsRecordingUnderWay
                  ? "Drag the window to move this frame; its size is fixed until the recording ends."
                  : "Drag the window to move this frame, or resize it from any edge."));

    private void RestoreRememberedPosition()
    {
        var settings = LinuxSettings.Current;
        if (!settings.RecorderRememberPosition || settings.RecorderLeft is not { } left ||
            settings.RecorderTop is not { } top)
            return;

        WindowStartupLocation = WindowStartupLocation.Manual;
        Position = new PixelPoint(left, top);
    }

    /// <summary>
    /// The remembered size is a capture region, so it is in physical pixels, while a window's Width
    /// and Height are logical units. The factor between them is this window's render scaling, which
    /// does not exist until the window is on a screen, so the size is restored on open rather than
    /// in the constructor. Restoring it as though the scale were 1 gave back a region that grew by
    /// the scale factor every time the Recorder was reopened on a scaled desktop.
    /// </summary>
    private void RestoreRememberedSize()
    {
        var settings = LinuxSettings.Current;
        if (_wayland || !settings.RecorderRememberSize)
            return;

        var size = RecorderRegion.WindowSizeFor(settings.RecorderWidth, settings.RecorderHeight,
            ViewportBorder, CommandBarHeight, RenderScaling);

        // The default is the Windows recorder's width, which would open this bar already collapsed.
        if (settings.RecorderWidth != new LinuxApplicationSettings().RecorderWidth)
            Width = Math.Max(MinWidth, size.Width);
        Height = Math.Max(MinHeight, size.Height);
    }

    /// <summary>
    /// The frame's size and place are the window's own, so they are written when it closes. The
    /// capture mode and the frame rate are not: they are written as they change, by whichever
    /// window changed them, so nothing here has to be written back over what Options saved.
    /// </summary>
    private void RememberPlacement()
    {
        var current = LinuxSettings.Current;
        var rememberSize = !_wayland && current.RecorderRememberSize &&
                           (current.RecorderWidth != _region.Width || current.RecorderHeight != _region.Height);
        var rememberPosition = current.RecorderRememberPosition &&
                               (current.RecorderLeft != Position.X || current.RecorderTop != Position.Y);

        if (!rememberSize && !rememberPosition)
            return;

        var width = _region.Width;
        var height = _region.Height;
        var left = Position.X;
        var top = Position.Y;

        PersistField(settings =>
        {
            if (rememberSize)
            {
                settings.RecorderWidth = width;
                settings.RecorderHeight = height;
            }

            if (rememberPosition)
            {
                settings.RecorderLeft = left;
                settings.RecorderTop = top;
            }
        });
    }

    private static async void PersistField(Action<LinuxApplicationSettings> change)
    {
        try
        {
            await LinuxSettings.UpdateAsync(change);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Remembering the frame is a convenience; failing to do so must not break closing.
        }
    }

    // ---- Click-through frame ---------------------------------------------------------------

    private void QueueInputRegionUpdate()
    {
        ApplyInputRegion();
        if (_inputRegionUpdateQueued)
            return;

        _inputRegionUpdateQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            _inputRegionUpdateQueued = false;
            if (!_isClosed)
                ApplyInputRegion();
        }, DispatcherPriority.Background);
    }

    private void ApplyInputRegion()
    {
        if (_wayland) return;
        var handle = TryGetPlatformHandle();
        _inputRegion.TryApply(handle?.Handle ?? IntPtr.Zero, handle?.HandleDescriptor, ClientSize, RenderScaling,
            CommandBar.Bounds.Height);
    }

    /// <summary>The capture-frequency modes, with the wording the Windows recorder uses.</summary>
    private sealed record CaptureModeChoice(RecorderCaptureMode Mode, string Label)
    {
        public static readonly CaptureModeChoice[] All =
        [
            new(RecorderCaptureMode.PerSecond, "Per second"),
            new(RecorderCaptureMode.PerMinute, "Per minute"),
            new(RecorderCaptureMode.PerHour, "Per hour"),
            new(RecorderCaptureMode.Manual, "Manual"),
            new(RecorderCaptureMode.Interaction, "On click")
        ];

        public static CaptureModeChoice For(RecorderCaptureMode mode) =>
            All.First(choice => choice.Mode == mode);

        public override string ToString() => Label;
    }
}
