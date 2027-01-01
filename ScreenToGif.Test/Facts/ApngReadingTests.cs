using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ScreenToGif.ImageUtil;
using ScreenToGif.Util.Codification.Apng;
using ScreenToGif.Util.Extensions;
using Xunit;

namespace ScreenToGif.Test.Facts;

public class ApngReadingTests
{
    //8x8, one red frame and one blue frame, exported by FFmpeg. The order of the chunks is IHDR, pHYs, acTL, fcTL, IDAT, fcTL, fdAT, IEND.
    private const string FfmpegApng =
        "iVBORw0KGgoAAAANSUhEUgAAAAgAAAAICAIAAABLbSncAAAACXBIWXMAAAABAAAAAQBPJcTWAAAACGFjVEwAAAACAAAAAYSKo+YAAAAaZmNUTAAAAAAAAAAIAAAA" +
        "CAAAAAAAAAAAAAEACgAA8k66YgAAABJJREFUeJxj/M+AHbDgEB+kEgDSuQEdMHaoJwAAABpmY1RMAAAAAQAAAAgAAAAIAAAAAAAAAAAAAQAKAABpPVC2AAAAGGZk" +
        "QVQAAAACeJxjZGD4z4ANsGAVHbQSANC7AR3cy6GzAAAAAElFTkSuQmCC";

    //8x8, red, exported by FFmpeg. The order of the chunks is IHDR, pHYs, IDAT, IEND.
    private const string FfmpegPng =
        "iVBORw0KGgoAAAANSUhEUgAAAAgAAAAICAIAAABLbSncAAAACXBIWXMAAAABAAAAAQBPJcTWAAAAEklEQVR4nGP8z4AdsOAQH6QSANK5AR0wdqgnAAAAAElFTkSu" +
        "QmCC";

    [Fact]
    public void AnimationControlAfterOtherChunksIsRead()
    {
        using var stream = new MemoryStream(Convert.FromBase64String(FfmpegApng));
        var apng = new Apng(stream);

        Assert.True(apng.ReadFrames());
        Assert.Equal(2u, apng.Actl.NumFrames);

        for (var index = 0; index < 2; index++)
        {
            var frame = apng.GetFrame(index);
            var image = new FormatConvertedBitmap(frame.ImageData.SourceFrom(), PixelFormats.Bgra32, null, 0);
            var pixel = new byte[4];

            image.CopyPixels(new Int32Rect(4, 4, 1, 1), pixel, 4, 0);

            Assert.Equal(100, frame.Delay);
            Assert.True(index == 0 ? pixel[2] > 200 && pixel[0] < 50 : pixel[0] > 200 && pixel[2] < 50);
        }
    }

    [Fact]
    public void StillPngIsNotAnAnimation()
    {
        using var stream = new MemoryStream(Convert.FromBase64String(FfmpegPng));

        Assert.False(new Apng(stream).ReadFrames());
    }

    [Fact]
    public void ExportReadsFrameSize()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.png");

        try
        {
            File.WriteAllBytes(path, Convert.FromBase64String(FfmpegPng));

            var size = path.SizeOf();

            Assert.Equal(8, size.Width);
            Assert.Equal(8, size.Height);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData(65535, 0)]
    [InlineData(65536, 0)]
    [InlineData(65537, 1)] //This millisecond delay cannot be represented exactly in fcTL.
    [InlineData(66000, 0)] //Three identical 22-second frames can be combined during export.
    [InlineData(120000, 0)]
    public void ExportPreservesLongFrameDelays(int delay, int tolerance)
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.png");

        try
        {
            File.WriteAllBytes(path, Convert.FromBase64String(FfmpegPng));

            using var stream = new MemoryStream();
            using (var encoder = new Apng(stream, 2, 1))
            {
                encoder.AddFrame(path, new Int32Rect(0, 0, 8, 8), delay);
                encoder.AddFrame(path, new Int32Rect(0, 0, 8, 8), 100);
            }

            var decoder = new Apng(stream);
            Assert.True(decoder.ReadFrames());
            Assert.InRange(decoder.GetFrame(0).Delay, delay - tolerance, delay + tolerance);
            Assert.Equal(100, decoder.GetFrame(1).Delay);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void FrameIsNotScaledByTheDpi()
    {
        var bytes = Convert.FromBase64String(FfmpegApng);

        //Data of the pHYs chunk: 2835 pixels per meter (72 DPI).
        new byte[] { 0, 0, 0x0B, 0x13, 0, 0, 0x0B, 0x13, 1 }.CopyTo(bytes, 41);

        using var stream = new MemoryStream(bytes);
        var apng = new Apng(stream);

        Assert.True(apng.ReadFrames());

        var frame = apng.GetFrame(0);
        var image = Apng.MakeFrame(new System.Drawing.Size(8, 8), frame.ImageData.SourceFrom(), frame, null);
        var pixel = new byte[4];

        image.CopyPixels(new Int32Rect(7, 7, 1, 1), pixel, 4, 0);

        Assert.Equal(255, pixel[3]);
    }
}
