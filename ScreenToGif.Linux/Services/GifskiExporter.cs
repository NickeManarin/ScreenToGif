using System.Runtime.InteropServices;
using ScreenToGif.Linux.Models;

namespace ScreenToGif.Linux.Services;

internal static class GifskiExporter
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Settings
    {
        public uint Width, Height;
        public byte Quality, Fast;
        public short Repeat;
    }

    [DllImport("libgifski.so")]
    private static extern nint gifski_new(in Settings settings);
    [DllImport("libgifski.so")]
    private static extern int gifski_set_file_output(nint handle, string path);
    [DllImport("libgifski.so")]
    private static extern int gifski_add_frame_png_file(nint handle, uint index, string path, double timestamp);
    [DllImport("libgifski.so")]
    private static extern int gifski_finish(nint handle);

    public static void Encode(IReadOnlyList<EditorFrame> frames, string path, int quality, CancellationToken token)
    {
        if (frames.Any(frame => frame.DelayMs is < 20 or > 655350))
            throw new InvalidOperationException("Gifski needs frame delays between 20 and 655350 ms.");
        var size = EditorProjectBudget.ReadPngDimensions(frames[0].FilePath);
        var settings = new Settings { Width = (uint)size.Width, Height = (uint)size.Height, Quality = (byte)quality };
        var handle = gifski_new(in settings);
        if (handle == 0) throw new InvalidOperationException("Gifski rejected these settings.");
        int result;
        try
        {
            Check(gifski_set_file_output(handle, path));
            // Gifski takes the last frame's duration from the first presentation timestamp.
            long time = frames[^1].DelayMs;
            for (var i = 0; i < frames.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                Check(gifski_add_frame_png_file(handle, (uint)i, frames[i].FilePath, time / 1000d));
                time += frames[i].DelayMs;
            }
        }
        finally
        {
            result = gifski_finish(handle);
        }
        Check(result);
    }

    private static void Check(int result)
    {
        if (result != 0) throw new InvalidOperationException($"Gifski failed with code {result}.");
    }
}
