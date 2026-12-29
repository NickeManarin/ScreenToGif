using Avalonia;
using System.Buffers;
using System.Runtime.InteropServices;
using static ScreenToGif.Linux.Services.MacInterop;

namespace ScreenToGif.Linux.Services.Capture;

/// <summary>
/// Grabs desktop rectangles through ScreenCaptureKit (macOS 14 or later), leaving out this app's own windows.
/// Avalonia reports macOS window positions in points but sizes in pixels, so regions arrive with a
/// point origin and a pixel size.
/// </summary>
public sealed unsafe class MacScreenSource : IScreenSource
{
    private static readonly TimeSpan ReplyTimeout = TimeSpan.FromSeconds(5);

    private readonly nint _configuration;
    private nint _filter;
    private uint _display;
    private bool _disposed;

    public MacScreenSource()
    {
        if (!CGPreflightScreenCaptureAccess())
        {
            CGRequestScreenCaptureAccess();
            throw new ScreenCaptureException(
                "macOS has not allowed screen recording yet. Allow it in System Settings, Privacy & Security, then reopen ScreenToGif.");
        }

        NativeLibrary.Load("/System/Library/Frameworks/ScreenCaptureKit.framework/ScreenCaptureKit");
        _configuration = Send(Send(Class("SCStreamConfiguration"), "alloc"), "init");
        var sRgb = CFStringCreateWithCString(0, "kCGColorSpaceSRGB", Utf8);
        Send(_configuration, "setColorSpaceName:", sRgb);
        CFRelease(sRgb);
    }

    public CapturedFrame Capture(PixelRect region, bool includeCursor)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var pool = objc_autoreleasePoolPush();
        try
        {
            SelectDisplayAt(region.Position);
            var bounds = CGDisplayBounds(_display);
            var source = ToDisplayRect(region, new Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height), Scale(_display));

            Send(_configuration, "setSourceRect:", new CGRect(source.X, source.Y, source.Width, source.Height));
            Send(_configuration, "setWidth:", region.Width);
            Send(_configuration, "setHeight:", region.Height);
            Send(_configuration, "setShowsCursor:", includeCursor ? 1 : 0);

            var image = WaitFor(reply => Send(Class("SCScreenshotManager"),
                "captureImageWithFilter:configuration:completionHandler:", _filter, _configuration, reply));
            try
            {
                return CopyToFrame(image, region.Size);
            }
            finally
            {
                CFRelease(image);
            }
        }
        finally
        {
            objc_autoreleasePoolPop(pool);
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        CFRelease(_configuration);
        if (_filter != 0)
            CFRelease(_filter);
    }

    /// <summary>The region in points from its display's top-left corner, which is what macOS captures by.</summary>
    internal static Rect ToDisplayRect(PixelRect region, Rect display, double scale)
    {
        var rect = new Rect(region.X - display.X, region.Y - display.Y, region.Width / scale, region.Height / scale);
        return new Rect(display.Size).Contains(rect)
            ? rect
            : throw new ScreenCaptureException("The recorder frame must sit entirely on one display. Move it and try again.");
    }

    internal static CapturedFrame CopyToFrame(nint image, PixelSize size)
    {
        const uint opaqueBgra = 2 | 2 << 12; // premultiplied alpha first, 32-bit little endian
        var stride = size.Width * 4;
        var frame = new CapturedFrame(size, stride, ArrayPool<byte>.Shared.Rent(stride * size.Height));
        var name = CFStringCreateWithCString(0, "kCGColorSpaceSRGB", Utf8);
        var colorSpace = CGColorSpaceCreateWithName(name);
        fixed (byte* pixels = frame.Buffer)
        {
            var context = CGBitmapContextCreate(pixels, size.Width, size.Height, 8, stride, colorSpace, opaqueBgra);
            CGContextDrawImage(context, new CGRect(0, 0, size.Width, size.Height), image);
            CFRelease(context);
        }

        CFRelease(colorSpace);
        CFRelease(name);
        return frame;
    }

    private void SelectDisplayAt(PixelPoint origin)
    {
        if (CGGetDisplaysWithPoint(new CGPoint(origin.X, origin.Y), 1, out var display, out var found) != 0 || found == 0)
            throw new ScreenCaptureException("The recorder frame is outside every display. Move it and try again.");
        if (_filter != 0 && display == _display)
            return;

        var content = WaitFor(reply => Send(Class("SCShareableContent"),
            "getShareableContentExcludingDesktopWindows:onScreenWindowsOnly:completionHandler:", 0, 1, reply));
        try
        {
            var target = Find(Send(content, "displays"), item => (uint)Send(item, "displayID") == display);
            if (target == 0)
                throw new ScreenCaptureException("macOS does not offer this display for recording.");

            var self = Find(Send(content, "applications"), item => (int)Send(item, "processID") == Environment.ProcessId);
            var excluded = self == 0 ? Send(Class("NSArray"), "array") : Send(Class("NSArray"), "arrayWithObject:", self);
            var filter = Send(Send(Class("SCContentFilter"), "alloc"),
                "initWithDisplay:excludingApplications:exceptingWindows:", target, excluded, Send(Class("NSArray"), "array"));

            if (_filter != 0)
                CFRelease(_filter);
            _filter = filter;
            _display = display;
        }
        finally
        {
            CFRelease(content);
        }
    }

    private static nint Find(nint array, Predicate<nint> match)
    {
        for (nint i = 0, count = Send(array, "count"); i < count; i++)
        {
            var item = Send(array, "objectAtIndex:", i);
            if (match(item))
                return item;
        }

        return 0;
    }

    private static double Scale(uint display)
    {
        var mode = CGDisplayCopyDisplayMode(display);
        var scale = (double)CGDisplayModeGetPixelWidth(mode) / CGDisplayModeGetWidth(mode);
        CFRelease(mode);
        return scale;
    }

    // ---- Completion handlers ----------------------------------------------------------------

    /// <summary>An Objective-C block taking (result, error); macOS copies it, so it may live on the stack.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Block
    {
        public nint Isa;
        public int Flags;
        public int Reserved;
        public delegate* unmanaged<Block*, nint, nint, void> Invoke;
        public nuint* Descriptor;
        public nint Reply;
    }

    /// <summary>Shared by every block, and resolved only once a capture needs it.</summary>
    private static class BlockRuntime
    {
        internal static readonly nint StackBlock =
            NativeLibrary.GetExport(NativeLibrary.Load("/usr/lib/libSystem.B.dylib"), "_NSConcreteStackBlock");
        internal static readonly nuint* Descriptor = CreateDescriptor();

        private static nuint* CreateDescriptor()
        {
            var descriptor = (nuint*)NativeMemory.AllocZeroed(2, (nuint)sizeof(nuint));
            descriptor[1] = (nuint)sizeof(Block);
            return descriptor;
        }
    }

    /// <summary>Starts an asynchronous macOS call and waits for its result, which the caller must release.</summary>
    private static nint WaitFor(Action<nint> start)
    {
        var reply = new TaskCompletionSource<nint>(TaskCreationOptions.RunContinuationsAsynchronously);
        var block = new Block
        {
            Isa = BlockRuntime.StackBlock,
            Invoke = &Complete,
            Descriptor = BlockRuntime.Descriptor,
            Reply = GCHandle.ToIntPtr(GCHandle.Alloc(reply))
        };
        start((nint)(&block));

        if (!((IAsyncResult)reply.Task).AsyncWaitHandle.WaitOne(ReplyTimeout))
            throw new ScreenCaptureException("macOS did not return a picture of the screen in time.");
        return reply.Task.GetAwaiter().GetResult();
    }

    [UnmanagedCallersOnly]
    private static void Complete(Block* block, nint result, nint error)
    {
        var handle = GCHandle.FromIntPtr(block->Reply);
        var reply = (TaskCompletionSource<nint>)handle.Target!;
        handle.Free();

        if (result != 0)
            reply.TrySetResult(CFRetain(result));
        else
            reply.TrySetException(new ScreenCaptureException("macOS could not capture the screen. " +
                Marshal.PtrToStringUTF8(Send(Send(error, "localizedDescription"), "UTF8String"))));
    }

    // ---- Native calls -----------------------------------------------------------------------

    private const uint Utf8 = 0x08000100;
    private const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    [DllImport(CoreGraphics)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool CGPreflightScreenCaptureAccess();
    [DllImport(CoreGraphics)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool CGRequestScreenCaptureAccess();
    [DllImport(CoreGraphics)]
    private static extern int CGGetDisplaysWithPoint(CGPoint point, uint maximum, out uint display, out uint count);
    [DllImport(CoreGraphics)]
    private static extern CGRect CGDisplayBounds(uint display);
    [DllImport(CoreGraphics)]
    private static extern nint CGDisplayCopyDisplayMode(uint display);
    [DllImport(CoreGraphics)]
    private static extern nint CGDisplayModeGetPixelWidth(nint mode);
    [DllImport(CoreGraphics)]
    private static extern nint CGDisplayModeGetWidth(nint mode);
    [DllImport(CoreGraphics)]
    private static extern nint CGColorSpaceCreateWithName(nint name);
    [DllImport(CoreGraphics)]
    private static extern nint CGBitmapContextCreate(byte* data, nint width, nint height, nint bitsPerComponent,
        nint bytesPerRow, nint colorSpace, uint bitmapInfo);
    [DllImport(CoreGraphics)]
    private static extern void CGContextDrawImage(nint context, CGRect rect, nint image);
    [DllImport(CoreFoundation)]
    private static extern nint CFStringCreateWithCString(nint allocator, string value, uint encoding);
    [DllImport(CoreFoundation)]
    private static extern nint CFRetain(nint value);
    [DllImport(CoreFoundation)]
    private static extern void CFRelease(nint value);
}
