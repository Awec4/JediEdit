using System;
using System.Collections.Concurrent;
using System.IO;
using System.Text.Json;

namespace JediEdit.Services;

/// <summary>Reads and writes the app's own JSON files. A file that cannot be read is copied
/// to <c>.bad</c> before anything replaces it.</summary>
public static class JsonStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    // Unreadable files that could not be copied yet, so they must not be overwritten.
    private static readonly ConcurrentDictionary<string, bool> NotBackedUp = new();

    /// <summary>Returns null when the file is missing or unreadable. <paramref name="problem"/>
    /// explains the second case to the user.</summary>
    public static T? Load<T>(string path, out string? problem, Action<T>? prepare = null) where T : class
    {
        problem = null;
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            var value = JsonSerializer.Deserialize<T>(File.ReadAllText(path))
                ?? throw new InvalidDataException("The file contains no data.");
            prepare?.Invoke(value);
            return value;
        }
        catch (Exception ex)
        {
            problem = $"{path} could not be read, so JediEdit started without it.\n\n{ex.Message}\n\n";
            if (TryBackUp(path))
            {
                problem += $"A copy was kept as {Path.GetFileName(BackupPath(path))}.";
            }
            else
            {
                NotBackedUp[path] = true;
                problem += "It could not be copied either, so changes will not be saved over it.";
            }

            return null;
        }
    }

    /// <summary>Returns false when the file cannot be written.</summary>
    public static bool Save<T>(string path, T value)
    {
        try
        {
            if (NotBackedUp.ContainsKey(path))
            {
                if (File.Exists(path) && !TryBackUp(path)) return false;
                NotBackedUp.TryRemove(path, out _);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            SaveService.WriteBytesAtomically(path, JsonSerializer.SerializeToUtf8Bytes(value, JsonOptions));
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static string BackupPath(string path) => path + ".bad";

    private static bool TryBackUp(string path)
    {
        try
        {
            File.Copy(path, BackupPath(path), overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
