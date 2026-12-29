using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ScreenToGif.Linux.Models;

namespace ScreenToGif.Linux;

public partial class MainWindow
{
    private bool _deferSelectionPreview;

    private void FrameSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        UpdateFrameInfo();

        if (_deferSelectionPreview)
            return;

        // In multiple-selection mode Avalonia's SelectedItem is the first item
        // in the range. Shift+Arrow moves focus to the active end of the range,
        // so wait until focus has moved before choosing the preview frame.
        Dispatcher.UIThread.Post(UpdateCurrentFramePreview);
    }

    private void UpdateCurrentFramePreview()
    {
        if (_deferSelectionPreview)
            return;

        var frame = GetFocusedTimelineFrame() ?? FrameListBox.SelectedItem as EditorFrame;
        SetCurrentFrameIndex(frame is null ? -1 : _frames.IndexOf(frame));

        if (frame is null)
        {
            SetPreview(null);
            UpdateFrameInfo();
            return;
        }

        DelayTextBox.Text = frame.DelayMs.ToString();
        SetPreview(frame);
        UpdateFrameInfo();
    }

    private EditorFrame? GetFocusedTimelineFrame()
    {
        var focused = TopLevel.GetTopLevel(FrameListBox)?.FocusManager?.GetFocusedElement();

        for (var visual = focused as Visual; visual is not null; visual = visual.GetVisualParent())
        {
            if (visual is ListBoxItem { DataContext: EditorFrame frame } &&
                FrameListBox.SelectedItems?.Contains(frame) == true)
                return frame;
        }

        return null;
    }
}
