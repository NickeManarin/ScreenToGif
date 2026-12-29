using System.IO.Compression;
using System.Text.Json;
using ScreenToGif.Linux.Models;
using ScreenToGif.Linux.Services;
using ScreenToGif.Linux.Services.Capture;
using SkiaSharp;
using Xunit;

namespace ScreenToGif.Linux.Tests;

public sealed class LinuxParityTests : IDisposable
{
    private readonly EditorWorkspace _workspace = ProjectArchive.CreateWorkspace();

    public void Dispose() => _workspace.Dispose();

    [Fact]
    public void Window_geometry_and_cursor_follow_use_physical_coordinates()
    {
        var target = RecorderRegion.ParseWindow("  Absolute upper-left X:  -110\n Absolute upper-left Y:  5\n Width:  500\n Height: 200");
        Assert.Equal(new Avalonia.PixelRect(-110, 5, 500, 200), target);
        Assert.Equal(new Avalonia.PixelPoint(-110, 155), RecorderRegion.Follow(new(-105, 199), new(100, 50), target));
    }

    [Fact]
    public async Task Shortcuts_and_presets_survive_reload_and_duplicate_keys_are_rejected()
    {
        var store = new LinuxApplicationSettingsStore(FileName("settings.json"));
        var settings = store.Load();
        settings.Shortcuts = new("Ctrl+R", "F10", "F11");
        settings.ExportPresets["movie"] = new("MKV", 88);
        await store.SaveAsync(settings.Copy());
        var loaded = store.Load();
        Assert.Equal(settings.Shortcuts, loaded.Shortcuts);
        Assert.Equal(88, loaded.ExportPresets["movie"].Quality);
        Assert.Throws<InvalidOperationException>(() => new RecorderShortcuts("F8", "F8", "F9").Parse());
    }

    [Fact]
    public void Community_translations_load_and_fall_back_to_English()
    {
        Assert.Contains("de", Translations.Languages);
        Assert.Equal("Datei", Translations.Read("de-DE")["S.Editor.File"]);
        Assert.Equal("File", Translations.Read("xx")["S.Editor.File"]);
        Assert.All(Translations.Languages, code => Assert.NotEmpty(Translations.Read(code)));
    }

    [Fact]
    public async Task Upload_uses_only_the_selected_destination_and_reports_rejection()
    {
        var path = FileName("sample.gif");
        await File.WriteAllTextAsync(path, "sample");
        var calls = 0;
        using var client = new HttpClient(new Handler(async request =>
        {
            calls++;
            Assert.Equal(HttpMethod.Put, request.Method);
            Assert.Equal("sample", await request.Content!.ReadAsStringAsync());
            return new HttpResponseMessage(calls == 1 ? System.Net.HttpStatusCode.OK : System.Net.HttpStatusCode.Forbidden);
        }));
        var online = new OnlineServices(client);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            online.UploadAsync(path, new Uri("http://example.test/file"), default));
        var url = new Uri("https://example.test/file?signature=private");
        await online.UploadAsync(path, url, default);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => online.UploadAsync(path, url, default));
        Assert.DoesNotContain("private", error.Message);
        Assert.Equal(2, calls);
    }

    [Theory]
    [InlineData("app.exe", "no recognized Linux package")]
    [InlineData("app.deb", "is available")]
    public async Task Update_check_distinguishes_Linux_packages(string asset, string expected)
    {
        using var client = new HttpClient(new Handler(_ => Task.FromResult(new HttpResponseMessage
        {
            Content = new StringContent(JsonSerializer.Serialize(new { tag_name = "v99.1", assets = new[] { new { name = asset } } }))
        })));
        Assert.Contains(expected, await new OnlineServices(client).CheckUpdatesAsync(default));
    }

    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            send(request);
    }

    private string FileName(string leaf) => Path.Combine(_workspace.RootPath, leaf);

    private EditorFrame Frame(string name, SKColor color, int delay)
    {
        var path = FileName(name);
        using var bitmap = new SKBitmap(64, 48);
        bitmap.Erase(color);
        using var stream = File.Create(path);
        Assert.True(bitmap.Encode(stream, SKEncodedImageFormat.Png, 100));
        return new EditorFrame(path, delay);
    }

    [Fact]
    public async Task Windows_project_resolves_drive_paths_and_round_trips_order_and_delays()
    {
        var input = FileName("windows.stg");
        var source = Frame("test.png", SKColors.Blue, 70);
        using (var zip = ZipFile.Open(input, ZipArchiveMode.Create))
        {
            zip.CreateEntryFromFile(source.FilePath, "0.png");
            zip.CreateEntryFromFile(source.FilePath, "1.png");
            using var writer = new StreamWriter(zip.CreateEntry("Project.json").Open());
            writer.Write("""{"Relative":"ignored","Frames":[{"Path":"C:\\Capture\\1.png","Delay":130},{"Path":"0.png","Delay":70}]}""");
        }
        using var project = await ProjectArchive.LoadAsync(input);
        Assert.Equal(["1.png", "0.png"], project.Frames.Select(f => f.DisplayName));
        var output = FileName("result.stg");
        await ProjectArchive.SaveAsync(output, project.Frames);
        using var archive = ZipFile.OpenRead(output);
        Assert.Equal(["Project.json", "0.png", "1.png"], archive.Entries.Select(e => e.FullName));
        using var manifest = JsonDocument.Parse(archive.GetEntry("Project.json")!.Open());
        var date = manifest.RootElement.GetProperty("CreationDate").GetRawText();
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(date));
        var serializer = new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(DateTime));
        Assert.True(Assert.IsType<DateTime>(serializer.ReadObject(stream)) > DateTime.UnixEpoch);
        Assert.Equal(130, manifest.RootElement.GetProperty("Frames")[0].GetProperty("Delay").GetInt32());
        using var second = await ProjectArchive.LoadAsync(output);
        Assert.Equal([130, 70], second.Frames.Select(f => f.DelayMs));
    }

    [Theory]
    [InlineData("../0.png")]
    [InlineData("frames/0.png")]
    [InlineData("project.json")]
    [InlineData(".owner")]
    public async Task Windows_layout_rejects_unsafe_or_mixed_entries(string name)
    {
        var input = FileName("bad.stg");
        using (var zip = ZipFile.Open(input, ZipArchiveMode.Create))
        {
            zip.CreateEntry("Project.json");
            zip.CreateEntry(name);
        }
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => ProjectArchive.LoadAsync(input));
        Assert.Contains("unsupported archive path", error.Message);
    }

    [Fact]
    public async Task Overlays_preserve_source_pixels_and_freeze_only_outside_the_mask()
    {
        var frame = Frame("red.png", SKColors.Red, 80);
        var still = Frame("blue.png", SKColors.Blue, 160);
        var service = new FrameTransformService(new FfmpegTool());
        foreach (var kind in Enum.GetValues<AnnotationKind>())
        {
            var annotation = new FrameAnnotation(kind, new SKRect(.25f, .25f, .75f, .75f), SKColors.White,
                "A", 6, Strokes: [[new SKPoint(.1f, .1f), new SKPoint(.9f, .9f)]], ImagePath: still.FilePath);
            var result = await service.TransformAsync([frame, still], _workspace,
                new FrameTransformRequest(FrameTransformKind.Annotation, Annotation: annotation));
            using var pixels = SKBitmap.Decode(result[0].FilePath);
            Assert.Contains(pixels.Pixels, p => p != SKColors.Red);
            if (kind == AnnotationKind.Cinemagraph)
            {
                Assert.Equal(SKColors.Blue, pixels.GetPixel(0, 0));
                Assert.Equal(SKColors.Red, pixels.GetPixel(32, 24));
            }
            if (kind == AnnotationKind.Obfuscate)
            {
                Assert.Equal(SKColors.Red, pixels.GetPixel(0, 0));
                Assert.Equal(SKColors.Black, pixels.GetPixel(32, 24));
            }
            if (kind == AnnotationKind.Progress)
            {
                Assert.Equal(SKColors.White, pixels.GetPixel(8, 47));
                Assert.Equal(SKColors.Red, pixels.GetPixel(60, 47));
            }
        }
        Assert.Equal(80, frame.DelayMs);
        using var original = SKBitmap.Decode(frame.FilePath);
        Assert.All(original.Pixels, pixel => Assert.Equal(SKColors.Red, pixel));
    }

    // Homebrew's standard FFmpeg has no WebP encoder.
    [LinuxFact]
    public Task WebP_export_preserves_frames_and_timing() => Export_preserves_frames_and_timing("webp");

    [Theory]
    [InlineData("mkv")]
    [InlineData("avi")]
    [InlineData("mov")]
    [InlineData("zip")]
    [InlineData("gif")]
    public async Task Export_preserves_frames_and_timing(string extension)
    {
        if (extension == "gif" && Environment.GetEnvironmentVariable("SCREENTOGIF_TEST_GIFSKI") != "1")
            return;
        var tool = new FfmpegTool();
        var frames = new[] { Frame("one.png", SKColors.Blue, 80), Frame("two.png", SKColors.Red, 160) };
        var output = FileName("out." + extension);
        await new FfmpegExporter(tool).ExportAsync(frames, output,
            preset: extension == "gif" ? new ExportPreset("Gifski", 90) : null);
        if (extension == "zip")
        {
            using var zip = ZipFile.OpenRead(output);
            Assert.Equal(["000000.png", "000001.png"], zip.Entries.Select(e => e.FullName));
        }
        else if (extension == "webp")
        {
            using var codec = SKCodec.Create(output);
            Assert.Equal([80, 160], codec.FrameInfo.Select(f => f.Duration));
        }
        else
        {
            var probe = await tool.RunFfprobeCheckedAsync(["-v", "error", "-show_packets", "-of", "json", output]);
            using var packets = JsonDocument.Parse(probe.StandardOutput);
            var data = packets.RootElement.GetProperty("packets");
            if (extension == "gif")
                Assert.Equal([8, 16], data.EnumerateArray().Select(p => p.GetProperty("duration").GetInt32()));
            else
                Assert.True(data.GetArrayLength() >= 2);
        }
    }
}
