using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JediEdit.Models.Game;

namespace JediEdit.Services;

internal static class RosterWriter
{
    internal static void ValidateStem(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        string device = name.Split('.')[0].TrimEnd().ToUpperInvariant();
        if (name.Trim() != name || name.EndsWith('.') ||
            name.IndexOfAny("<>:\"/\\|?*".ToCharArray()) >= 0 || name.Any(char.IsControl) ||
            device is "CON" or "PRN" or "AUX" or "NUL" ||
            device.Length == 4 && device[..3] is "COM" or "LPT" && char.IsDigit(device[3]))
            throw new ArgumentException($"Invalid file or folder name '{name}'.");
    }

    internal static string Destination(string parent, string folder)
    {
        ValidateStem(folder);
        if (!Path.IsPathFullyQualified(parent) || !Directory.Exists(parent))
            throw new IOException("Choose an existing parent folder.");
        if (Directory.EnumerateFileSystemEntries(parent).Any(p =>
            folder.Equals(Path.GetFileName(p), StringComparison.OrdinalIgnoreCase)))
            throw new IOException("Choose a new team folder. The destination already exists.");
        return Path.Combine(parent, folder);
    }

    // Stage siblings on the same volume. A single rename publishes every link and its targets.
    internal static void Publish(string parent, string folder, IReadOnlyList<GameFile> files,
        Action<string, byte[]>? write = null)
    {
        string target = Destination(parent, folder);
        var outputs = files.Select(f => (f.FileName, Bytes: f.ToBytes())).ToArray();
        string stage = Path.Combine(parent, $".roster-{Guid.NewGuid():N}");
        Directory.CreateDirectory(stage);
        try
        {
            foreach (var output in outputs)
                (write ?? SaveService.WriteNewCopy)(Path.Combine(stage, output.FileName), output.Bytes);
            Directory.Move(stage, target);
        }
        catch
        {
            try { Directory.Delete(stage, recursive: true); }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
            {
                // Preserve the write or move failure even when the staging folder is locked.
                System.Diagnostics.Trace.TraceWarning($"Could not remove {stage}: {cleanup.Message}");
            }
            throw;
        }
    }
}
