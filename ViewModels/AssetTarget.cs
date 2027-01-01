using System;
using System.IO;
using System.Linq;
using System.Threading;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.Services.Preview;

namespace JediEdit.ViewModels;

public enum AssetEditorKind { Inspector, Text, Model, Blocked }

/// <summary>Where <b>Open in editor</b> leads for one asset, and why. <see cref="AssetEditorKind.Blocked"/>
/// means that the main window could show it, but not in the current state.</summary>
public sealed record AssetTarget(AssetEditorKind Kind, string Reason, GameFile? File = null, string? ModelPath = null)
{
    /// <summary>The literal to select in <see cref="File"/>, or null to open the file as a whole.</summary>
    internal LiteralOccurrence? Occurrence { get; init; }

    /// <summary>Reads models completely, so call it on a worker.</summary>
    /// <param name="file">The loaded text of exactly this member, or null if the editor has none.</param>
    /// <param name="fileHasRow">Whether the main window has a row that can open <paramref name="file"/>.</param>
    /// <param name="hasChanges">Whether anything is staged. Leaving the browser would discard it.</param>
    internal static AssetTarget Choose(AssetRow row, GameFile? file, GameProfile? profile, bool hasChanges,
        bool fileHasRow = true, CancellationToken token = default)
    {
        string path = row.GamePath;
        bool model = AssetIndex.IsPreviewModel(path);
        if (!model && !KnownFormats.IsTextFormat(path) && file is not { IsUnloadedBinary: true })
            return Inspect("There is no other editor for this file type.");
        if (row.Ambiguous) return Inspect("Several members of this PK3 share the path.");
        if (hasChanges) return new(AssetEditorKind.Blocked, "Save or revert staged changes first.");
        if (profile == null || !IsLoaded(row.Member, profile))
            return new(AssetEditorKind.Blocked, "This source is open for this session only. Open it in the profile first.");

        if (!model)
        {
            if (file is { IsUnavailable: true })
                return Inspect($"Text was not loaded: {file.UnavailableReason}. The inspector shows the original bytes read-only.");

            // A browsable binary (.bsp) has a read-only row in the main window.
            if (file is { IsUnloadedBinary: true })
                return fileHasRow
                    ? new(AssetEditorKind.Text, "Opens in the main window.", file)
                    : Inspect("The main window has no row for this file.");

            return file is { IsTextContent: true } && fileHasRow
                ? new(AssetEditorKind.Text, "Opens in the main window.", file)
                : Inspect(file is { IsTextContent: true }
                    ? "The main window has no row for this file."
                    : "The editor did not load this file as text.");
        }

        try
        {
            // The preview takes a path. Files in the game folder can win without being listed here.
            var source = new AssetResolver(profile).Resolve(path);
            if (source == null || !ProfileSettings.PathComparer.Equals(
                    source.ArchivePath ?? Path.GetFullPath(source.LoosePath!), row.Member.Source))
                return Inspect("The 3D preview shows the winning copy, and this one is shadowed.");
            byte[] bytes = SaveService.ReadMember(row.Member, null, AssetResolver.MaxAssetBytes, token);
            if (path.EndsWith(".glm", StringComparison.OrdinalIgnoreCase)) GlmReader.Read(bytes, token);
            else Md3Reader.Read(bytes, token);
            return new(AssetEditorKind.Model, "Opens in the 3D preview.", ModelPath: path);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException
            or UnauthorizedAccessException or NotSupportedException or OverflowException
            or IndexOutOfRangeException)
        {
            return Inspect($"The 3D preview cannot read this model. {ex.Message}");
        }

        static AssetTarget Inspect(string reason) => new(AssetEditorKind.Inspector, reason);
    }

    private static bool IsLoaded(AssetMember member, GameProfile profile) => member.Archived
        ? profile.ArchiveMembers.Any(m => ReferenceEquals(m, member))
        : profile.LooseSources.ContainsKey(member.Source);
}
