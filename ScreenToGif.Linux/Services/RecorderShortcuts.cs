using Avalonia.Input;

namespace ScreenToGif.Linux.Services;

public sealed record RecorderShortcuts(string Record = "F7", string Stop = "F8", string Discard = "F9")
{
    public KeyGesture[] Parse()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(Record) || string.IsNullOrWhiteSpace(Stop) || string.IsNullOrWhiteSpace(Discard))
                throw new FormatException();
            var keys = new[] { KeyGesture.Parse(Record), KeyGesture.Parse(Stop), KeyGesture.Parse(Discard) };
            if (keys.Any(k => k.Key == Key.None || !Enum.IsDefined(k.Key) ||
                k.KeyModifiers == KeyModifiers.None && k.Key is < Key.F1 or > Key.F24) ||
                keys.DistinctBy(k => (k.Key, k.KeyModifiers)).Count() != 3)
                throw new FormatException();
            return keys;
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException or OverflowException)
        {
            throw new InvalidOperationException("Use three distinct function keys or combinations such as Ctrl+F7.", ex);
        }
    }
}
