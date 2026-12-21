using System.Reflection;
using ScreenToGif.Domain.Enums;
using ScreenToGif.ViewModel.ExportPresets.AnimatedImage.Avif;
using Xunit;

namespace ScreenToGif.Test.Facts;

public class FfmpegAvifArgumentsTests
{
    [Theory]
    [InlineData(Vsyncs.Passthrough, "passthrough")]
    [InlineData(Vsyncs.Cfr, "cfr")]
    [InlineData(Vsyncs.Vfr, "vfr")]
    public void ModernFfmpegOnlyUsesOutputFpsMode(Vsyncs mode, string value)
    {
        var arguments = BuildArguments(new FfmpegAvifPreset { Vsync = mode }, false);
        Assert.DoesNotContain("-vsync", arguments);
        Assert.StartsWith("{I} ", arguments);
        Assert.EndsWith($"-fps_mode {value} {{O}}", arguments);
    }

    [Fact]
    public void OlderFfmpegUsesExactlyOneLegacyOption()
    {
        var arguments = BuildArguments(new FfmpegAvifPreset { Vsync = Vsyncs.Passthrough }, true);
        Assert.DoesNotContain("-fps_mode", arguments);
        Assert.Equal(2, arguments.Split("-vsync").Length);
        Assert.EndsWith("-vsync passthrough {O}", arguments);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OffDoesNotAddSyncOptions(bool legacy)
    {
        var arguments = BuildArguments(new FfmpegAvifPreset { Vsync = Vsyncs.Off }, legacy);
        Assert.DoesNotContain("-fps_mode", arguments);
        Assert.DoesNotContain("-vsync", arguments);
    }

    [Fact]
    public void CustomAdvancedTemplateRemainsUnchanged()
    {
        var preset = new FfmpegAvifPreset
        {
            SettingsMode = VideoSettingsModes.Advanced,
            Parameters = "{I}\r\n-c:v libaom-av1 -fps_mode vfr\n{O}"
        };
        Assert.Equal("{I} -c:v libaom-av1 -fps_mode vfr {O}", BuildArguments(preset, false));
    }

    private static string BuildArguments(FfmpegAvifPreset preset, bool legacy)
    {
        var manager = typeof(ScreenToGif.App).Assembly.GetType("ScreenToGif.Util.EncodingManager", true);
        return (string)manager.GetMethod("BuildAvifArguments", BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, new object[] { preset, legacy });
    }
}
