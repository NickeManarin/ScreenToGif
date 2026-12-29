using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ScreenToGif.Linux.Services;

namespace ScreenToGif.Linux;

public partial class MainWindow
{
    private bool _spaceHeld;

    /// <summary>Listens ahead of the focused control, so the keys work wherever the last click landed.</summary>
    private void InitializeShortcuts()
    {
        AddHandler(KeyDownEvent, ShortcutKeyDown, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, ShortcutKeyUp, RoutingStrategies.Tunnel);
        Deactivated += (_, _) => _spaceHeld = false;
    }

    private void ShortcutKeyDown(object? sender, KeyEventArgs e)
    {
        var command = this.GetPlatformSettings()?.HotkeyConfiguration.CommandModifiers ?? KeyModifiers.Control;
        var focused = FocusManager?.GetFocusedElement() as Control;
        if (focused is TextBox || EditorShortcuts.Find(e.Key, e.KeyModifiers, command) is not { } shortcut)
            return;

        if (e.KeyModifiers == KeyModifiers.None && focused is not null)
        {
            // The timeline moves along its own frames, and a control reached with Tab keeps its plain keys.
            var inTimeline = focused == FrameListBox || FrameListBox.IsVisualAncestorOf(focused);
            if (inTimeline ? e.Key is Key.Left or Key.Right : focused.Classes.Contains(":focus-visible"))
                return;
        }

        e.Handled = true;
        if (!_operations.IsRunning)
            RunShortcut(shortcut, e);
    }

    private void ShortcutKeyUp(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Space || !_spaceHeld)
            return;

        // A focused button clicks when Space is released, which would undo what pressing it did.
        _spaceHeld = false;
        e.Handled = true;
    }

    private void RunShortcut(EditorShortcut shortcut, RoutedEventArgs e)
    {
        switch (shortcut)
        {
            case EditorShortcut.Play:
                // Holding the key repeats it, which would start and stop the preview over and over.
                if (!_spaceHeld)
                    PlayClick(this, e);
                _spaceHeld = true;
                break;
            case EditorShortcut.First: FirstClick(this, e); break;
            case EditorShortcut.Previous: PreviousClick(this, e); break;
            case EditorShortcut.Next: NextClick(this, e); break;
            case EditorShortcut.Last: LastClick(this, e); break;
            case EditorShortcut.GoTo: GoToClick(this, e); break;
            case EditorShortcut.SelectAll: SelectAllClick(this, e); break;
            case EditorShortcut.Deselect: DeselectClick(this, e); break;
            case EditorShortcut.InvertSelection: InverseSelectionClick(this, e); break;
            case EditorShortcut.Delete: DeleteFrameClick(this, e); break;
            case EditorShortcut.Undo: UndoClick(this, e); break;
            case EditorShortcut.Redo: RedoClick(this, e); break;
            case EditorShortcut.Copy: CopyClick(this, e); break;
            case EditorShortcut.Cut: CutClick(this, e); break;
            case EditorShortcut.Paste: PasteClick(this, e); break;
            case EditorShortcut.OpenProject: OpenProjectClick(this, e); break;
            case EditorShortcut.ImportMedia: OpenMediaClick(this, e); break;
            case EditorShortcut.SaveProject: SaveProjectClick(this, e); break;
        }
    }
}
