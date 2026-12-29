using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using ScreenToGif.Linux.Services;

namespace ScreenToGif.Linux;

public partial class MainWindow
{
    private async void UploadClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Select an exported file to upload"
            });
            var path = files.FirstOrDefault()?.TryGetLocalPath();
            if (path == null) return;
            var input = await new Controls.ParameterDialog("Cloud upload",
                ("Signed HTTPS PUT URL (used once)", "")).ShowForAsync(this);
            if (input == null) return;
            if (!Uri.TryCreate(input[0], UriKind.Absolute, out var destination) || destination.Scheme != "https")
            {
                SetStatus("Enter a valid HTTPS upload URL.");
                return;
            }

            if (!await new Controls.ConfirmDialog("Send file",
                $"Upload {Path.GetFileName(path)} to {destination.IdnHost}? This may replace an existing object.",
                "Upload").ShowForAsync(this)) return;
            await RunOperationAsync("Upload", async token =>
            {
                SetStatus($"Uploading to {destination.IdnHost}… Use Stop to cancel.");
                try
                {
                    await OnlineServices.Default.UploadAsync(path, destination, token);
                    SetStatus($"Uploaded {Path.GetFileName(path)} to {destination.IdnHost}.");
                }
                catch (HttpRequestException)
                {
                    SetStatus("Upload failed. Check the connection and signed URL.");
                }
                catch (OperationCanceledException)
                {
                    SetStatus("Upload interrupted. Check the destination before trying again.");
                }
            });
        }
        catch (Exception error)
        {
            SetError(error);
        }
    }
}
