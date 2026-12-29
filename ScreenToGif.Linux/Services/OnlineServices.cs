using System.Text.Json;

namespace ScreenToGif.Linux.Services;

public sealed class OnlineServices(HttpClient client)
{
    public static OnlineServices Default { get; } = new(new HttpClient(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false
    }) { Timeout = TimeSpan.FromMinutes(10) });

    public async Task UploadAsync(string path, Uri destination, CancellationToken token)
    {
        if (!destination.IsAbsoluteUri || destination.Scheme != Uri.UriSchemeHttps ||
            destination.UserInfo.Length != 0 || destination.Fragment.Length != 0)
            throw new InvalidOperationException("Enter a signed HTTPS upload URL.");
        await using var input = File.OpenRead(path);
        using var request = new HttpRequestMessage(HttpMethod.Put, destination) { Content = new StreamContent(input) };
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Upload failed (HTTP {(int)response.StatusCode}). Check the URL and its expiry.");
    }

    public async Task<string> CheckUpdatesAsync(CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get,
            "https://api.github.com/repos/NickeManarin/ScreenToGif/releases/latest");
        request.Headers.UserAgent.ParseAdd("ScreenToGif-Linux");
        using var response = await client.SendAsync(request, token);
        response.EnsureSuccessStatusCode();
        using var data = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
        var release = data.RootElement;
        if (!Version.TryParse(release.GetProperty("tag_name").GetString()?.TrimStart('v', 'V'), out var latest))
            throw new InvalidDataException("Unrecognized release version.");
        var current = typeof(OnlineServices).Assembly.GetName().Version!;
        if (latest <= current) return $"No newer upstream release. Installed version {current}.";
        var linux = release.GetProperty("assets").EnumerateArray().Any(asset =>
        {
            var file = asset.GetProperty("name").GetString() ?? "";
            return file.Contains("linux", StringComparison.OrdinalIgnoreCase) ||
                file.EndsWith(".deb", StringComparison.OrdinalIgnoreCase) ||
                file.EndsWith(".AppImage", StringComparison.OrdinalIgnoreCase);
        });
        return linux ? $"Linux release {latest} is available. Installed version {current}."
            : $"Upstream release {latest} has no recognized Linux package. Installed version {current}.";
    }
}
