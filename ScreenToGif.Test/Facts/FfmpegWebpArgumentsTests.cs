using System.Reflection;
using ScreenToGif.Domain.Enums;
using ScreenToGif.ViewModel.ExportPresets.AnimatedImage.Webp;
using Xunit;

namespace ScreenToGif.Test.Facts;

public class FfmpegWebpArgumentsTests
{
    [Theory]
    [InlineData(Vsyncs.Passthrough, "passthrough")]
    [InlineData(Vsyncs.Cfr, "cfr")]
    [InlineData(Vsyncs.Vfr, "vfr")]
    public void ModernFfmpegOnlyUsesOutputFpsMode(Vsyncs mode, string value)
    {
        var arguments = BuildArguments(new FfmpegWebpPreset { Vsync = mode }, false);
        Assert.DoesNotContain("-vsync", arguments);
        Assert.Contains("{I} ", arguments);
        Assert.EndsWith($"-fps_mode {value} {{O}}", arguments);
    }

    [Fact]
    public void OlderFfmpegUsesExactlyOneLegacyOption()
    {
        var arguments = BuildArguments(new FfmpegWebpPreset { Vsync = Vsyncs.Passthrough }, true);
        Assert.DoesNotContain("-fps_mode", arguments);
        Assert.Equal(2, arguments.Split("-vsync").Length);
        Assert.EndsWith("-vsync passthrough {O}", arguments);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OffDoesNotAddSyncOptions(bool legacy)
    {
        var arguments = BuildArguments(new FfmpegWebpPreset { Vsync = Vsyncs.Off }, legacy);
        Assert.DoesNotContain("-fps_mode", arguments);
        Assert.DoesNotContain("-vsync", arguments);
    }

    [Fact]
    public void CustomAdvancedTemplateRemainsUnchanged()
    {
        var preset = new FfmpegWebpPreset
        {
            SettingsMode = VideoSettingsModes.Advanced,
            Parameters = "{I}\r\n-c:v libwebp_anim -fps_mode vfr\n{O}"
        };
        Assert.Equal("{I} -c:v libwebp_anim -fps_mode vfr {O}", BuildArguments(preset, false));
    }

    private static string BuildArguments(FfmpegWebpPreset preset, bool legacy)
    {
        var manager = typeof(ScreenToGif.App).Assembly.GetType("ScreenToGif.Util.EncodingManager", true);
        return (string)manager.GetMethod("BuildWebpArguments", BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, new object[] { preset, legacy });
    }
}
