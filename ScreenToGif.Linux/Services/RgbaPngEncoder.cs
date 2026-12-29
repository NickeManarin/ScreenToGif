using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using ScreenToGif.Linux.Services.Capture;
using System.IO.Compression;

namespace ScreenToGif.Linux.Services;

/// <summary>Writes opaque PNGs from screen and webcam BGRA buffers.</summary>
public static class RgbaPngEncoder
{
    private static readonly PngBitmapEncoderOptions Options = new() { CompressionLevel = CompressionLevel.Fastest };

    public static unsafe void WriteBgra(Stream output, int width, int height, ReadOnlySpan<byte> bgra, int? stride = null)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        var rowBytes = stride ?? checked(width * 4);
        if (rowBytes < (long)width * 4 || bgra.Length != (long)rowBytes * height)
            throw new ArgumentException("The BGRA buffer must contain one complete row per scanline.", nameof(bgra));

        AvaloniaImaging.EnsureRenderInterface();
        fixed (byte* pixels = bgra)
        {
            using var bitmap = new Bitmap(PixelFormat.Bgra8888, AlphaFormat.Opaque, (IntPtr)pixels,
                new PixelSize(width, height), new Vector(96, 96), rowBytes);
            bitmap.Save(output, Options);
        }
    }
}
