using System.Globalization;
using System.Xml.Linq;

namespace ScreenToGif.Linux;

public sealed class TranslateExtension(string key) : Avalonia.Markup.Xaml.MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) => Translations.Get(key);
}

public static class Translations
{
    private const string Prefix = "StringResources.";
    public static string[] Languages { get; } = typeof(Translations).Assembly.GetManifestResourceNames()
        .Where(name => name.StartsWith(Prefix, StringComparison.Ordinal) && name.EndsWith(".xaml"))
        .Select(name => name[Prefix.Length..^5]).Order().ToArray();

    private static readonly Lazy<Dictionary<string, string>> English = new(() => Read("en"));
    private static readonly Lazy<Dictionary<string, string>> Selected = new(() =>
    {
        var choice = Services.LinuxSettings.Current.Language;
        return Read(string.IsNullOrEmpty(choice) ? CultureInfo.CurrentUICulture.Name : choice);
    });

    public static string Get(string key) => Selected.Value.GetValueOrDefault(key) ??
        English.Value.GetValueOrDefault(key) ?? key;

    public static Dictionary<string, string> Read(string culture)
    {
        var language = Languages.FirstOrDefault(lang => string.Equals(lang, culture, StringComparison.OrdinalIgnoreCase))
            ?? Languages.FirstOrDefault(lang => lang == culture.Split('-')[0]) ?? "en";
        using var stream = typeof(Translations).Assembly.GetManifestResourceStream($"{Prefix}{language}.xaml");
        var result = new Dictionary<string, string>();
        if (stream is null) return result;
        foreach (var element in XDocument.Load(stream).Root!.Elements())
        {
            var key = element.Attribute(XName.Get("Key", "http://schemas.microsoft.com/winfx/2006/xaml"))?.Value;
            if (key != null && !string.IsNullOrWhiteSpace(element.Value))
                result[key] = element.Value;
        }
        return result;
    }
}
