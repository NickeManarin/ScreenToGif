using Avalonia;
using Avalonia.Threading;
using System.Runtime.InteropServices;
using static ScreenToGif.Linux.Services.MacInterop;

namespace ScreenToGif.Linux.Services;

/// <summary>
/// Lets the mouse reach whatever is being recorded. macOS cannot shape a window's input region, so
/// the whole window ignores the mouse for as long as the pointer is inside the frame.
/// </summary>
internal sealed class MacClickThrough : IDisposable
{
    /// <summary>Kept interactive along the frame's edges, so the window can still be resized there.</summary>
    private const double ResizeMargin = 6;

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private readonly nint _window;
    private readonly Func<Rect> _frame;
    private bool _ignoresMouse;

    public MacClickThrough(nint window, Func<Rect> frame)
    {
        _window = window;
        _frame = frame;
        _timer.Tick += (_, _) => Update();
        _timer.Start();
    }

    public void Dispose() => _timer.Stop();

    private void Update()
    {
        // A press that began on the window's edge is a resize; switching mid-drag would drop it.
        if (CGEventSourceButtonState(0, 0))
            return;

        var pointer = CGEventCreate(0);
        var location = CGEventGetLocation(pointer);
        CFRelease(pointer);

        var inside = _frame().Deflate(ResizeMargin).Contains(new Point(location.X, location.Y));
        if (inside == _ignoresMouse)
            return;

        _ignoresMouse = inside;
        Send(_window, "setIgnoresMouseEvents:", inside ? 1 : 0);
    }

    private const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";

    [DllImport(CoreGraphics)]
    private static extern nint CGEventCreate(nint source);
    [DllImport(CoreGraphics)]
    private static extern CGPoint CGEventGetLocation(nint pointer);
    [DllImport(CoreGraphics)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool CGEventSourceButtonState(int state, uint button);
    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static extern void CFRelease(nint value);
}
