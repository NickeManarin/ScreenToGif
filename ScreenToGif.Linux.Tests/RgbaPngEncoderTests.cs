using ScreenToGif.Linux.Services;
using Xunit;

namespace ScreenToGif.Linux.Tests;

public sealed class RgbaPngEncoderTests
{
    [Theory]
    [InlineData(8)]
    [InlineData(12)]
    public async Task Bgra_rows_decode_as_opaque_pixels_without_padding(int stride)
    {
        using var workspace = EditorWorkspace.Create();
        var png = Path.Combine(workspace.RootPath, "frame.png");
        var raw = Path.Combine(workspace.RootPath, "pixels.rgba");
        var bgra = new byte[stride * 2];
        new byte[] { 1, 2, 3, 0, 4, 5, 6, 77 }.CopyTo(bgra, 0);
        new byte[] { 7, 8, 9, 255, 10, 11, 12, 0 }.CopyTo(bgra, stride);
        using (var stream = File.Create(png))
            RgbaPngEncoder.WriteBgra(stream, 2, 2, bgra, stride);

        await new FfmpegTool().RunFfmpegCheckedAsync(
            ["-v", "error", "-i", png, "-pix_fmt", "rgba", "-f", "rawvideo", raw]);

        Assert.Equal<byte[]>([3, 2, 1, 255, 6, 5, 4, 255, 9, 8, 7, 255, 12, 11, 10, 255],
            await File.ReadAllBytesAsync(raw));
    }

    [Fact]
    public void A_stride_shorter_than_a_pixel_row_is_rejected()
    {
        Assert.Throws<ArgumentException>(() => RgbaPngEncoder.WriteBgra(Stream.Null, 2, 2, new byte[8], 4));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    [InlineData(-4, 2)]
    [InlineData(2, -4)]
    public void NonPositiveDimensionsAreRejected(int width, int height)
    {
        using var stream = new MemoryStream();

        Assert.Throws<ArgumentOutOfRangeException>(() => RgbaPngEncoder.WriteBgra(stream, width, height, []));
    }

    [Theory]
    [InlineData(15)]
    [InlineData(17)]
    [InlineData(0)]
    public void ABufferThatDoesNotCoverEveryPixelIsRejected(int length)
    {
        using var stream = new MemoryStream();
        var bgra = new byte[length];

        Assert.Throws<ArgumentException>(() => RgbaPngEncoder.WriteBgra(stream, 2, 2, bgra));
    }

    [Fact]
    public void AMissingOutputStreamIsRejected()
    {
        var bgra = new byte[4];

        Assert.Throws<ArgumentNullException>(() => RgbaPngEncoder.WriteBgra(null!, 1, 1, bgra));
    }
}
