using System.Globalization;
using System.Text.RegularExpressions;

namespace ScreenToGif.Linux.Services;

/// <summary>Finds and opens macOS cameras through FFmpeg's AVFoundation input.</summary>
public static partial class MacCameras
{
    private const string PixelFormat = "nv12";

    public static async Task<CameraDiscoveryResult> DiscoverAsync(IFfmpegTool ffmpeg) => ParseDevices(
        (await ffmpeg.RunFfmpegAsync(["-hide_banner", "-f", "avfoundation", "-list_devices", "true", "-i", ""])).StandardError);

    /// <summary>FFmpeg only prints a camera's modes when it is asked for one the camera does not have.</summary>
    public static IReadOnlyList<string> ListArguments(string index) =>
        ["-hide_banner", "-f", "avfoundation", "-pixel_format", PixelFormat, "-video_size", "1x1", "-i", $"{index}:none"];

    /// <summary>Cameras are opened by index but remembered by name, because the index changes as they come and go.</summary>
    public static CameraDiscoveryResult ParseDevices(string ffmpegOutput)
    {
        var cameras = DeviceLine().Matches(ffmpegOutput.Split("AVFoundation audio devices:")[0])
            .Select(line => (Index: line.Groups["index"].Value, Name: line.Groups["name"].Value.Trim()))
            .Where(camera => !ScreenName().IsMatch(camera.Name))
            .ToArray();
        return new CameraDiscoveryResult(cameras
            .Select(camera => cameras.Count(other => other.Name == camera.Name) > 1
                ? camera with { Name = $"{camera.Name} ({camera.Index})" }
                : camera)
            .Select(camera => new CameraDevice(camera.Index, camera.Name, camera.Name))
            .ToArray(), []);
    }

    /// <summary>Throws with FFmpeg's own words when the camera could not be asked for its modes.</summary>
    public static IReadOnlyList<CameraCaptureFormat> ParseFormats(string ffmpegOutput)
    {
        var formats = ModeLine().Matches(ffmpegOutput)
            .Select(mode => new CameraCaptureFormat(PixelFormat, IsCompressed: false,
                int.Parse(mode.Groups["width"].Value), int.Parse(mode.Groups["height"].Value),
                double.Parse(mode.Groups["rate"].Value, CultureInfo.InvariantCulture)))
            .GroupBy(format => format.SizeArgument)
            .Select(size => size.MaxBy(format => format.FrameRate)!)
            .ToArray();
        return formats.Length > 0 ? formats : throw new InvalidOperationException(ffmpegOutput.Trim());
    }

    /// <summary>
    /// FFmpeg accepts nothing but the exact top rate of a mode, so the camera runs at that and the
    /// frames beyond the requested rate are dropped before they reach the pipe.
    /// </summary>
    public static IReadOnlyList<string> CaptureArguments(string index, CameraCaptureFormat format, int frameRate)
    {
        var cameraRate = format.FrameRate ?? frameRate;
        return
        [
            "-nostdin", "-hide_banner", "-loglevel", "error",
            "-f", "avfoundation",
            "-pixel_format", format.InputFormat,
            "-video_size", format.SizeArgument,
            "-framerate", cameraRate.ToString("0.######", CultureInfo.InvariantCulture),
            "-i", $"{index}:none",
            "-vf", $"fps={Math.Min(frameRate, (int)Math.Round(cameraRate))}",
            "-f", "rawvideo", "-pix_fmt", "bgra", "-"
        ];
    }

    [GeneratedRegex(@"\] \[(?<index>\d+)\] (?<name>.+)$", RegexOptions.Multiline)]
    private static partial Regex DeviceLine();

    [GeneratedRegex(@"^Capture screen \d+$")]
    private static partial Regex ScreenName();

    [GeneratedRegex(@"\s(?<width>\d+)x(?<height>\d+)@\[[\d.]+ (?<rate>[\d.]+)\]fps")]
    private static partial Regex ModeLine();
}
