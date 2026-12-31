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
    private async void FreezeReference(object? sender, RoutedEventArgs e)
    {
        CaptureButton.Flyout?.Hide();
        await ModelViewport.FreezeReferenceAsync();
    }

    private void ClearReference(object? sender, RoutedEventArgs e)
    {
        CaptureButton.Flyout?.Hide();
        ModelViewport.ClearReference();
    }

    private async void SaveModelImage(object? sender, RoutedEventArgs e) => await CaptureModelAsync(false);
    private async void CopyModelImage(object? sender, RoutedEventArgs e) => await CaptureModelAsync(true);

    private async Task CaptureModelAsync(bool copy)
    {
        bool overlays = CaptureOverlays.IsChecked == true;
        CaptureButton.Flyout?.Hide();
        await CaptureImageAsync(ModelViewport, "model", copy, () => ModelViewport.CaptureAsync(overlays));
    }

    internal static async Task CaptureImageAsync(PreviewViewport viewport, string name, bool copy, Func<Task<byte[]>> capture)
    {
        if (TopLevel.GetTopLevel(viewport) is not Window owner) return;
        try
        {
            var png = await capture();
            if (copy)
            {
                await CopyCaptureAsync(owner.Clipboard, png);
                return;
            }

            var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = $"Save transparent {name} image", SuggestedFileName = name + ".png",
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
            await new ConfirmDialog { Title = "Preview capture failed", Message = ex.Message, IsNotice = true }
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
