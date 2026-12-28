using System.Collections.Generic;
using System.Reflection;
using ScreenToGif.Domain.Enums;
using ScreenToGif.ViewModel.ExportPresets.Video;
using ScreenToGif.ViewModel.ExportPresets.Video.Avi;
using ScreenToGif.ViewModel.ExportPresets.Video.Mkv;
using ScreenToGif.ViewModel.ExportPresets.Video.Mov;
using ScreenToGif.ViewModel.ExportPresets.Video.Mp4;
using ScreenToGif.ViewModel.ExportPresets.Video.Webm;
using Xunit;

namespace ScreenToGif.Test.Facts;

public class FfmpegVideoScaleArgumentsTests
{
    [Theory]
    [InlineData(VideoCodecs.X264, VideoPixelFormats.Yuv420p, "bt709")]
    [InlineData(VideoCodecs.H264Nvenc, VideoPixelFormats.Nv12, "bt709")]
    [InlineData(VideoCodecs.HevcQsv, VideoPixelFormats.P010Le, "bt709")]
    [InlineData(VideoCodecs.LibAom, VideoPixelFormats.Yuv444p, "bt709")]
    [InlineData(VideoCodecs.Vp8, VideoPixelFormats.Yuv420p, "smpte170m")]
    public void YuvVideosAreConvertedAndTaggedWithTheSameMatrix(VideoCodecs codec, VideoPixelFormats format, string matrix)
    {
        Assert.Equal($"-vf \"scale=trunc(iw/2)*2:trunc(ih/2)*2:out_color_matrix={matrix}\" -colorspace {matrix} ", BuildArguments(codec, format));
    }

    [Theory]
    [InlineData(VideoCodecs.Vp9, VideoPixelFormats.Gbrp)]
    [InlineData(VideoCodecs.Vp9, VideoPixelFormats.Auto)]
    [InlineData(VideoCodecs.H264Nvenc, VideoPixelFormats.Bgr0)]
    [InlineData(VideoCodecs.X265, VideoPixelFormats.Gray)]
    [InlineData(VideoCodecs.Mpeg4, VideoPixelFormats.Yuv420p)]
    public void OtherVideosAreOnlyScaled(VideoCodecs codec, VideoPixelFormats format)
    {
        Assert.Equal("-vf \"scale=trunc(iw/2)*2:trunc(ih/2)*2\" ", BuildArguments(codec, format));
    }

    [Fact]
    public void DefaultParametersUseTheSameArguments()
    {
        var presets = new List<VideoPreset>();
        presets.Add(FfmpegAviPreset.Default);
        presets.AddRange(FfmpegMkvPreset.Defaults);
        presets.AddRange(FfmpegMovPreset.Defaults);
        presets.AddRange(FfmpegMp4Preset.Defaults);
        presets.AddRange(FfmpegWebmPreset.Defaults);

        Assert.All(presets, preset => Assert.Contains(BuildArguments(preset.VideoCodec, preset.PixelFormat), preset.Parameters.Replace("\n", "")));
    }

    private static string BuildArguments(VideoCodecs codec, VideoPixelFormats format)
    {
        var manager = typeof(ScreenToGif.App).Assembly.GetType("ScreenToGif.Util.EncodingManager", true);
        return (string)manager.GetMethod("BuildVideoScaleArguments", BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, new object[] { codec, format });
    }
}
