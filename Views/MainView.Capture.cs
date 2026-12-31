using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using JediEdit.Services;

namespace JediEdit.Views;

public partial class MainView
{
    private async void SaveModelImage(object? sender, RoutedEventArgs e) => await CaptureModelAsync(false);
    private async void CopyModelImage(object? sender, RoutedEventArgs e) => await CaptureModelAsync(true);

    private async Task CaptureModelAsync(bool copy)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        try
        {
            bool overlays = CaptureOverlays.IsChecked == true;
            CaptureButton.Flyout?.Hide();
            var png = await ModelViewport.CaptureAsync(overlays);
            if (copy)
            {
                await CopyCaptureAsync(owner.Clipboard, png);
                return;
            }

            var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save transparent model image", SuggestedFileName = "model.png",
                DefaultExtension = "png", FileTypeChoices = [new("PNG image") { Patterns = ["*.png"] }],
                ShowOverwritePrompt = false
            });
            if (file == null) return;
            string path = file.TryGetLocalPath() ?? throw new IOException("Choose a local PNG file.");
            await SaveCaptureAsync(path, png, () => new ConfirmDialog
            {
                Title = "Replace image", Message = $"Replace {path}?", Action = "Replace", IsDestructive = true
            }.ShowDialog<bool>(owner));
        }
        catch (Exception ex)
        {
            await new ConfirmDialog { Title = "Model capture failed", Message = ex.Message, IsNotice = true }
                .ShowDialog(owner);
        }
    }

    internal static async Task CopyCaptureAsync(IClipboard? clipboard, byte[] png)
    {
        if (clipboard == null) throw new InvalidOperationException("Clipboard unavailable.");
        // The clipboard may request the pixels lazily after SetBitmapAsync returns.
        using var stream = new MemoryStream(png);
        await clipboard.SetBitmapAsync(new Bitmap(stream));
    }

    internal static async Task SaveCaptureAsync(string path, byte[] png, Func<Task<bool>> confirm)
    {
        if (!path.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose a file with the .png extension.");
        bool replace = File.Exists(path);
        if (replace && !await confirm()) return;
        SaveService.WriteAtomically(path, replace, temp => File.WriteAllBytes(temp, png));
    }
}
