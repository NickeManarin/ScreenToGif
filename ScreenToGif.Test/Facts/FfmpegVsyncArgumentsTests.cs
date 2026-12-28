using System.Reflection;
using ScreenToGif.Domain.Enums;
using Xunit;

namespace ScreenToGif.Test.Facts;

public class FfmpegVsyncArgumentsTests
{
    [Theory]
    [InlineData(Vsyncs.Passthrough, Framerates.Custom)]
    [InlineData(Vsyncs.Passthrough, Framerates.Pal)]
    [InlineData(Vsyncs.Vfr, Framerates.Film)]
    [InlineData(Vsyncs.Cfr, Framerates.Ntsc)]
    public void FixedFramerateUsesConstantSync(Vsyncs vsync, Framerates framerate)
    {
        Assert.Equal("-fps_mode cfr", BuildArguments(vsync, framerate, false));
    }

    [Theory]
    [InlineData(Vsyncs.Passthrough, Framerates.Auto, false, "-fps_mode passthrough")]
    [InlineData(Vsyncs.Vfr, Framerates.Auto, false, "-fps_mode vfr")]
    [InlineData(Vsyncs.Auto, Framerates.Custom, false, "-fps_mode auto")]
    [InlineData(Vsyncs.Passthrough, Framerates.Custom, true, "-vsync passthrough")]
    [InlineData(Vsyncs.Off, Framerates.Custom, false, "")]
    [InlineData(Vsyncs.Off, Framerates.Custom, true, "")]
    public void OtherwiseTheSelectedSyncIsKept(Vsyncs vsync, Framerates framerate, bool legacy, string expected)
    {
        Assert.Equal(expected, BuildArguments(vsync, framerate, legacy));
    }

    private static string BuildArguments(Vsyncs vsync, Framerates framerate, bool legacy)
    {
        var manager = typeof(ScreenToGif.App).Assembly.GetType("ScreenToGif.Util.EncodingManager", true);
        return (string)manager.GetMethod("BuildVsyncArguments", BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, new object[] { vsync, framerate, legacy });
    }
}
