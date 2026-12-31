using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using JediEdit.Services;

namespace JediEdit.Views;

internal static class EditorExchange
{
    internal static async Task<string?> ReadPreset(Window owner)
    {
        var path = (await owner.StorageProvider.OpenFilePickerAsync(new()
        {
            Title = "Import generation preset",
            FileTypeFilter = [new FilePickerFileType("JSON preset") { Patterns = ["*.json"] }]
        }))
            .FirstOrDefault()?.TryGetLocalPath();
        return path == null ? null : await ReadPresetFile(path);
    }

    internal static async Task<string> ReadPresetFile(string path)
    {
        if (!Path.GetExtension(path).Equals(".json", System.StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose a .json generation preset.");
        await using var stream = File.OpenRead(path);
        if (stream.Length > FileSizeLimits.MiB) throw new IOException("Choose a preset of 1 MiB or less.");
        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync();
    }

    internal static async Task<bool> Save(Window owner, string name, string extension, string text)
    {
        var path = (await owner.StorageProvider.SaveFilePickerAsync(new()
        {
            Title = "Export " + name, DefaultExtension = extension, SuggestedFileName = name + "." + extension,
            ShowOverwritePrompt = false
        }))?.TryGetLocalPath();
        if (path == null) return false;
        if (!Path.GetExtension(path).Equals("." + extension, System.StringComparison.OrdinalIgnoreCase))
            throw new IOException($"Choose a .{extension} destination.");
        bool overwrite = File.Exists(path);
        if (overwrite && !await new ConfirmDialog
        {
            Title = "Replace export", Message = $"Replace {path}?", Action = "Replace", IsDestructive = true
        }.ShowDialog<bool>(owner)) return false;
        await Task.Run(() => SaveService.WriteAtomically(path, overwrite, temp => File.WriteAllText(temp, text, new UTF8Encoding(false))));
        return true;
    }
}
