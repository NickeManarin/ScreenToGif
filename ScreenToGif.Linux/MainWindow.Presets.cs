using Avalonia.Controls;
using Avalonia.Interactivity;
using ScreenToGif.Linux.Services;

namespace ScreenToGif.Linux;

public partial class MainWindow
{
    private async void PresetsClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var presets = LinuxSettings.Current.ExportPresets;
            var names = presets.Keys.Order().ToArray();
            var choices = new List<string>(names);
            choices.AddRange(["New preset…", "Delete preset…"]);
            var index = await new Controls.ChoiceDialog("Export presets", choices).ShowForAsync(this);
            if (index is null) return;

            ExportPreset preset;
            if (index == names.Length + 1)
            {
                if (names.Length == 0) { SetStatus("There are no saved presets."); return; }
                var remove = await new Controls.ChoiceDialog("Delete preset", names).ShowForAsync(this);
                if (remove is not null)
                    await LinuxSettings.UpdateAsync(settings => settings.ExportPresets.Remove(names[remove.Value]));
                return;
            }
            if (index == names.Length)
            {
                var formats = ExportPreset.Formats;
                var choice = await new Controls.ChoiceDialog("Choose an export format", formats).ShowForAsync(this);
                if (choice is null) return;
                var format = formats[choice.Value];
                var fields = await new Controls.ParameterDialog("Save export preset",
                    ("Name", format), ("Quality (1–100)", "90")).ShowForAsync(this);
                if (fields is null) return;
                var name = fields[0].Trim();
                if (name.Length is < 1 or > 80 || presets.ContainsKey(name) ||
                    !int.TryParse(fields[1], out var quality) || quality is < 1 or > 100)
                {
                    SetStatus("Enter a unique preset name and a quality between 1 and 100.");
                    return;
                }
                preset = new ExportPreset(format, quality);
                await LinuxSettings.UpdateAsync(settings => settings.ExportPresets[name] = preset);
            }
            else preset = presets[names[index.Value]];
            await ExportClickAsync(preset.Extension, preset.Format, preset);
        }
        catch (Exception ex)
        {
            SetError(ex);
        }
    }
}
