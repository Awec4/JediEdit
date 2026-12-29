using System.Collections.Generic;
using System.Linq;
using JediEdit.Models.Game;

namespace JediEdit.ViewModels;

/// <summary>A line of the review list. Screen readers get the whole <see cref="Description"/>.</summary>
public abstract record AssetReviewItem
{
    public abstract string Description { get; }
}

/// <summary>Heads the changes of one source.</summary>
public sealed record AssetReviewGroup(string Heading, string Location, IReadOnlyList<AssetReviewRow> Rows) : AssetReviewItem
{
    public override string Description => $"{Heading}, {Location}";
}

/// <param name="Text">The document behind an unsaved text edit, for comparing it with the original.</param>
public sealed record AssetReviewRow(string Operation, string? OldPath, string? NewPath, string Size,
    string? Sha256 = null, string Winners = "", string? Conflict = null, GameFile? Text = null) : AssetReviewItem
{
    public string Paths => NewPath == null || NewPath == OldPath ? OldPath! :
        OldPath == null ? NewPath : $"{OldPath} → {NewPath}";
    public string Details => string.Join("\n", new[]
    {
        Size, Sha256 == null ? "" : $"SHA-256: {Sha256}", Winners
    }.Where(line => line.Length > 0));
    public string ConflictText => Conflict == null ? "" : $"Conflict: {Conflict}";
    public override string Description => string.Join("\n", new[] { $"{Operation} {Paths}", ConflictText, Details }
        .Where(line => line.Length > 0));
}

/// <summary>Everything a save of one source to <see cref="Output"/> would do.</summary>
public sealed record AssetReview(string Source, string Output, AssetReviewGroup Saved,
    IReadOnlyList<AssetReviewGroup> StillStaged, IReadOnlyList<string> Problems, string Notes)
{
    public IReadOnlyList<AssetReviewRow> Rows => Saved.Rows;
    public IReadOnlyList<AssetReviewItem> Items { get; } =
        [.. new[] { Saved }.Concat(StillStaged).SelectMany(group => group.Rows.Prepend<AssetReviewItem>(group))];
    public bool CanSave => Problems.Count == 0 && Rows.All(row => row.Conflict == null);
    public string ProblemText => string.Join("\n", Problems.Concat(
        Rows.Any(row => row.Conflict != null) ? ["Resolve the conflicts in the list before saving."] : []));
}
