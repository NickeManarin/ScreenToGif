using Avalonia.Input;
using ScreenToGif.Linux.Services;
using Xunit;

namespace ScreenToGif.Linux.Tests;

public sealed class EditorShortcutsTests
{
    [Theory]
    [InlineData(Key.Space, EditorShortcut.Play)]
    [InlineData(Key.Home, EditorShortcut.First)]
    [InlineData(Key.PageUp, EditorShortcut.Previous)]
    [InlineData(Key.Left, EditorShortcut.Previous)]
    [InlineData(Key.PageDown, EditorShortcut.Next)]
    [InlineData(Key.Right, EditorShortcut.Next)]
    [InlineData(Key.End, EditorShortcut.Last)]
    [InlineData(Key.Delete, EditorShortcut.Delete)]
    [InlineData(Key.Back, EditorShortcut.Delete)]
    public void Plain_keys_play_navigate_and_delete(Key key, EditorShortcut expected) =>
        Assert.Equal(expected, EditorShortcuts.Find(key, KeyModifiers.None, KeyModifiers.Control));

    [Theory]
    [InlineData(Key.A, false, EditorShortcut.SelectAll)]
    [InlineData(Key.U, false, EditorShortcut.Deselect)]
    [InlineData(Key.I, false, EditorShortcut.InvertSelection)]
    [InlineData(Key.G, false, EditorShortcut.GoTo)]
    [InlineData(Key.Z, false, EditorShortcut.Undo)]
    [InlineData(Key.Z, true, EditorShortcut.Redo)]
    [InlineData(Key.Y, false, EditorShortcut.Redo)]
    [InlineData(Key.C, false, EditorShortcut.Copy)]
    [InlineData(Key.X, false, EditorShortcut.Cut)]
    [InlineData(Key.V, false, EditorShortcut.Paste)]
    [InlineData(Key.O, false, EditorShortcut.OpenProject)]
    [InlineData(Key.O, true, EditorShortcut.ImportMedia)]
    [InlineData(Key.S, false, EditorShortcut.SaveProject)]
    public void Command_keys_follow_the_platform(Key key, bool shift, EditorShortcut expected)
    {
        var extra = shift ? KeyModifiers.Shift : KeyModifiers.None;

        Assert.Equal(expected, EditorShortcuts.Find(key, KeyModifiers.Control | extra, KeyModifiers.Control));
        Assert.Equal(expected, EditorShortcuts.Find(key, KeyModifiers.Meta | extra, KeyModifiers.Meta));
        Assert.Null(EditorShortcuts.Find(key, KeyModifiers.Control | extra, KeyModifiers.Meta));
    }

    [Theory]
    [InlineData(Key.A, KeyModifiers.None)]
    [InlineData(Key.Space, KeyModifiers.Shift)]
    [InlineData(Key.Right, KeyModifiers.Shift)]
    [InlineData(Key.S, KeyModifiers.Control | KeyModifiers.Shift)]
    [InlineData(Key.S, KeyModifiers.Control | KeyModifiers.Alt)]
    public void Other_combinations_are_left_alone(Key key, KeyModifiers modifiers) =>
        Assert.Null(EditorShortcuts.Find(key, modifiers, KeyModifiers.Control));
}
