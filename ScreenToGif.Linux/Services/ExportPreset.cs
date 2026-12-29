namespace ScreenToGif.Linux.Services;

public sealed record ExportPreset(string Format, int Quality)
{
    public static readonly string[] Formats = ["Gifski", "WebP", "MP4", "WebM", "MKV", "MOV", "AVI"];
    public string Extension => Format == "Gifski" ? "gif" : Format.ToLowerInvariant();
    public bool IsValid => Formats.Contains(Format) && Quality is >= 1 and <= 100;
}
