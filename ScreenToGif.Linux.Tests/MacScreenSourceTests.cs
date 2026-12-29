using Avalonia;
using ScreenToGif.Linux.Services.Capture;
using System.Runtime.InteropServices;
using Xunit;

namespace ScreenToGif.Linux.Tests;

public sealed class MacScreenSourceTests
{
    private static readonly Rect Retina = new(0, 0, 1710, 1107);
    private static readonly Rect External = new(-1920, 0, 1920, 1080);

    [Fact]
    public void A_retina_region_keeps_its_origin_and_halves_its_pixel_size() =>
        Assert.Equal(new Rect(202, 180, 682, 102),
            MacScreenSource.ToDisplayRect(new PixelRect(202, 180, 1364, 204), Retina, 2));

    [Fact]
    public void A_region_on_a_display_to_the_left_is_measured_from_that_display() =>
        Assert.Equal(new Rect(920, 50, 300, 200),
            MacScreenSource.ToDisplayRect(new PixelRect(-1000, 50, 300, 200), External, 1));

    [Fact]
    public void A_region_hanging_off_its_display_is_refused() =>
        Assert.Throws<ScreenCaptureException>(() =>
            MacScreenSource.ToDisplayRect(new PixelRect(1600, 180, 1364, 204), Retina, 2));

    [MacFact]
    public void An_image_becomes_top_down_opaque_bgra()
    {
        byte[] rgbx = [255, 0, 0, 0, 0, 255, 0, 0, 0, 0, 255, 0, 10, 20, 30, 0]; // red, green / blue, dark
        var pinned = GCHandle.Alloc(rgbx, GCHandleType.Pinned);
        var space = CGColorSpaceCreateWithName(CFStringCreateWithCString(0, "kCGColorSpaceSRGB", 0x08000100));
        var provider = CGDataProviderCreateWithData(0, pinned.AddrOfPinnedObject(), rgbx.Length, 0);
        const uint noneSkipLast = 5;
        var image = CGImageCreate(2, 2, 8, 32, 8, space, noneSkipLast, provider, 0, false, 0);
        try
        {
            using var frame = MacScreenSource.CopyToFrame(image, new PixelSize(2, 2));

            Assert.Equal(new byte[] { 0, 0, 255, 255, 0, 255, 0, 255, 255, 0, 0, 255, 30, 20, 10, 255 },
                frame.Pixels.ToArray());
        }
        finally
        {
            CFRelease(image);
            CFRelease(provider);
            CFRelease(space);
            pinned.Free();
        }
    }

    private const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    [DllImport(CoreGraphics)]
    private static extern nint CGColorSpaceCreateWithName(nint name);
    [DllImport(CoreGraphics)]
    private static extern nint CGDataProviderCreateWithData(nint info, nint data, nint size, nint release);
    [DllImport(CoreGraphics)]
    private static extern nint CGImageCreate(nint width, nint height, nint bitsPerComponent, nint bitsPerPixel,
        nint bytesPerRow, nint space, uint bitmapInfo, nint provider, nint decode,
        [MarshalAs(UnmanagedType.I1)] bool interpolate, int intent);
    [DllImport(CoreFoundation)]
    private static extern nint CFStringCreateWithCString(nint allocator, string value, uint encoding);
    [DllImport(CoreFoundation)]
    private static extern void CFRelease(nint value);
}
