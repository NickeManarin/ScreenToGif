using ScreenToGif.Linux.Services;
using Xunit;

namespace ScreenToGif.Linux.Tests;

/// <summary>Covers the text FFmpeg 8.1 prints for macOS cameras, so none of it needs a camera.</summary>
public sealed class MacCamerasTests
{
    [Fact]
    public void Cameras_are_listed_without_screens_or_microphones()
    {
        var devices = MacCameras.ParseDevices("""
            [AVFoundation indev @ 0x924c1c140] AVFoundation video devices:
            [AVFoundation indev @ 0x924c1c140] [0] MacBook Air Camera
            [AVFoundation indev @ 0x924c1c140] [1] USB Camera
            [AVFoundation indev @ 0x924c1c140] [2] USB Camera
            [AVFoundation indev @ 0x924c1c140] [3] Capture screen 0
            [AVFoundation indev @ 0x924c1c140] AVFoundation audio devices:
            [AVFoundation indev @ 0x924c1c140] [0] MacBook Air Microphone
            """).Devices;

        Assert.Equal(["0", "1", "2"], devices.Select(device => device.DevicePath));
        Assert.Equal(["MacBook Air Camera", "USB Camera (1)", "USB Camera (2)"], devices.Select(device => device.Name));
        Assert.Equal(devices.Select(device => device.Name), devices.Select(device => device.PreferenceKey));
    }

    [Fact]
    public void Each_size_is_offered_once_at_its_highest_rate()
    {
        var formats = MacCameras.ParseFormats("""
            [in#0 @ 0xa7b01c000] Selected video size (1x1) is not supported by the device.
            [in#0 @ 0xa7b01c000] Supported modes:
            [in#0 @ 0xa7b01c000]   640x480@[15.000000 30.000000]fps
            [in#0 @ 0xa7b01c000]   1280x720@[15.000000 30.000030]fps
            [in#0 @ 0xa7b01c000]   1280x720@[15.000000 60.000240]fps
            [in#0 @ 0xa7b014000] Error opening input: Input/output error
            """);

        Assert.Equal(
            [
                new CameraCaptureFormat("nv12", IsCompressed: false, 640, 480, 30),
                new CameraCaptureFormat("nv12", IsCompressed: false, 1280, 720, 60.00024)
            ],
            formats);
    }

    [Fact]
    public void A_refused_camera_points_to_the_macos_privacy_settings()
    {
        var refusal = Assert.Throws<InvalidOperationException>(() => MacCameras.ParseFormats(
            "[in#0 @ 0xa7b01c000] Failed to create AV capture input device: Cannot use MacBook Air Camera\n"));

        Assert.Contains("System Settings", WebcamStatus.FromOpenFailure("MacBook Air Camera", refusal.Message).Message);
    }

    [Theory]
    [InlineData(15, "fps=15")]
    [InlineData(60, "fps=30")]
    public void The_camera_runs_at_its_own_rate_and_frames_are_thinned_afterwards(int requested, string filter)
    {
        var arguments = MacCameras.CaptureArguments("0",
            new CameraCaptureFormat("nv12", IsCompressed: false, 1280, 720, 30), requested).ToList();
        string After(string flag) => arguments[arguments.IndexOf(flag) + 1];

        Assert.Equal("avfoundation", After("-f"));
        Assert.Equal("30", After("-framerate"));
        Assert.Equal("1280x720", After("-video_size"));
        Assert.Equal("0:none", After("-i"));
        Assert.Equal(filter, After("-vf"));
        Assert.Equal("bgra", After("-pix_fmt"));
        Assert.Equal("-", arguments[^1]);
    }
}
