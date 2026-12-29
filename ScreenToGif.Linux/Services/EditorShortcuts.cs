using Avalonia.Input;

namespace ScreenToGif.Linux.Services;

public enum EditorShortcut
{
    Play, First, Previous, Next, Last, GoTo,
    SelectAll, Deselect, InvertSelection, Delete,
    Undo, Redo, Copy, Cut, Paste,
    OpenProject, ImportMedia, SaveProject
}

/// <summary>The editor's keys, which are the Windows editor's with Cmd in place of Ctrl on macOS.</summary>
public static class EditorShortcuts
{
    public static EditorShortcut? Find(Key key, KeyModifiers modifiers, KeyModifiers command) =>
        modifiers == KeyModifiers.None ? FindPlain(key)
        : modifiers == command ? FindCommand(key)
        : modifiers == (command | KeyModifiers.Shift) ? FindShiftCommand(key)
        : null;

    private static EditorShortcut? FindPlain(Key key) => key switch
    {
        Key.Space => EditorShortcut.Play,
        Key.Home => EditorShortcut.First,
        Key.PageUp or Key.Left => EditorShortcut.Previous,
        Key.PageDown or Key.Right => EditorShortcut.Next,
        Key.End => EditorShortcut.Last,
        // The Mac key labelled Delete reports itself as Back.
        Key.Delete or Key.Back => EditorShortcut.Delete,
        _ => null
    };

    private static EditorShortcut? FindCommand(Key key) => key switch
    {
        Key.A => EditorShortcut.SelectAll,
        Key.U => EditorShortcut.Deselect,
        Key.I => EditorShortcut.InvertSelection,
        Key.G => EditorShortcut.GoTo,
        Key.Z => EditorShortcut.Undo,
        Key.Y => EditorShortcut.Redo,
        Key.C => EditorShortcut.Copy,
        Key.X => EditorShortcut.Cut,
        Key.V => EditorShortcut.Paste,
        Key.O => EditorShortcut.OpenProject,
        Key.S => EditorShortcut.SaveProject,
        _ => null
    };

    private static EditorShortcut? FindShiftCommand(Key key) => key switch
    {
        Key.Z => EditorShortcut.Redo,
        Key.O => EditorShortcut.ImportMedia,
        _ => null
    };
}
