using Avalonia;
using Avalonia.Interactivity;
using Avalonia.Threading;
using ScreenToGif.Linux.Services;
using ScreenToGif.Linux.Services.Capture;
using System.Diagnostics;

namespace ScreenToGif.Linux;

public partial class RecorderWindow
{
    private readonly DispatcherTimer _pointerTimer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private X11ScreenSource? _pointer;
    private bool _follow;
    private uint _buttons;
    private Process? _picker;

    private void ReadPointer(object? sender, EventArgs e)
    {
        if (_pointer is null || _status.Stage != RecordingStage.Recording) return;
        try
        {
            var (point, buttons) = _pointer.ReadPointer();
            var pressed = (buttons & ~_buttons) != 0;
            _buttons = buttons;
            if (_region.Contains(point))
            {
                if (pressed && SelectedMode == RecorderCaptureMode.Interaction)
                    _loop?.Post(session => session.Interact());
                return;
            }
            // Leave the command bar reachable while following.
            if (!_follow || point.Y >= _region.Bottom && point.Y < _region.Bottom + CommandBarHeight * RenderScaling &&
                point.X >= _region.X && point.X < _region.Right) return;
            if (Screens.ScreenFromPoint(point) is { } screen)
                MoveViewport(RecorderRegion.Follow(point, _region.Size, screen.Bounds));
        }
        catch (ScreenCaptureException error)
        {
            _pointerTimer.Stop();
            _loop?.Post(session => session.Pause());
            ReportFailure(error.Message);
        }
    }

    private void MoveViewport(PixelPoint target)
    {
        var origin = CaptureViewport.PointToScreen(new Point(ViewportBorder, ViewportBorder));
        Position = new PixelPoint(Position.X + target.X - origin.X, Position.Y + target.Y - origin.Y);
    }

    private async void SnapWindowClick(object? sender, RoutedEventArgs e)
    {
        if (_wayland || _picker != null || IsRecordingUnderWay) return;
        try
        {
            var start = new ProcessStartInfo("xwininfo")
            {
                UseShellExecute = false, RedirectStandardOutput = true, Environment = { ["LC_ALL"] = "C" }
            };
            using var picker = Process.Start(start) ?? throw new InvalidOperationException("Cannot run xwininfo.");
            _picker = picker;
            SnapWindowButton.IsEnabled = false;
            SetStatusText("Click the window to record.");
            var output = await picker.StandardOutput.ReadToEndAsync();
            await picker.WaitForExitAsync();
            if (_isClosed || IsRecordingUnderWay || picker.ExitCode != 0) return;
            var target = RecorderRegion.ParseWindow(output);
            var size = RecorderRegion.WindowSizeFor(target.Width, target.Height, ViewportBorder, CommandBarHeight, RenderScaling);
            Width = size.Width;
            Height = size.Height;
            MoveViewport(target.Position);
        }
        catch (Exception error)
        {
            ReportFailure($"Window selection failed. Check that xwininfo is installed. {error.Message}");
        }
        finally
        {
            _picker = null;
            if (!_isClosed) RenderCommands();
        }
    }
}
