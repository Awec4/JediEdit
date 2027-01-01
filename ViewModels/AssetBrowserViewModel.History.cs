using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JediEdit.Models.Game;
using JediEdit.Services;
using ReactiveUI;

namespace JediEdit.ViewModels;

internal sealed class AssetHistoryLimitException(string source, Action proceed) : InvalidOperationException(
    $"This change exceeds the 64 MiB history limit. Continuing clears undo and redo for {source}. Other staged changes stay in place.")
{
    internal void Proceed() => proceed();
}

public sealed partial class AssetBrowserViewModel
{
    // Each history item contains the row deltas of a single user action.
    private sealed record Step(AssetRow Row, AssetEdit? Before, AssetEdit? After);
    private sealed class History
    {
        internal readonly List<Step[]> Steps = [];
        internal int Position;
    }

    private readonly Dictionary<string, History> _histories = new(ProfileSettings.PathComparer);
    internal long HistoryLimit { get; init; } = 64L * 1024 * 1024;
    private History? CurrentHistory => Selected == null ? null : _histories.GetValueOrDefault(Selected.Member.Source);
    public bool CanUndoAsset => CurrentHistory is { Position: > 0 };
    public bool CanRedoAsset => CurrentHistory is { } history && history.Position < history.Steps.Count;

    private static long PayloadBytes(IEnumerable<Step> steps) => steps
        .SelectMany(step => new[] { step.Before?.Payload, step.After?.Payload })
        .OfType<AssetReplacement>().DistinctBy(p => p.Sha256).Sum(p => p.Length);

    private void Record(AssetRow row, AssetEdit? after)
    {
        var step = new Step(row, row.Change, after);
        string source = row.Member.Source;
        if (PayloadBytes([step]) > HistoryLimit)
            throw new AssetHistoryLimitException(source, () =>
            {
                ValidateRestore(step, redo: true);
                _histories.Remove(source);
                ApplyStep(row, after);
            });

        RecordGroup(source, [step]);
    }

    private void RecordGroup(string source, Step[] group)
    {
        if (!_histories.TryGetValue(source, out var history)) _histories[source] = history = new();
        history.Steps.RemoveRange(history.Position, history.Steps.Count - history.Position);
        history.Steps.Add(group);
        while (history.Steps.Count > 32 || PayloadBytes(history.Steps.SelectMany(s => s)) > HistoryLimit)
            history.Steps.RemoveAt(0);
        history.Position = history.Steps.Count;
    }

    public void UndoAsset() => Restore(false);
    public void RedoAsset() => Restore(true);

    private void Restore(bool redo)
    {
        if (CurrentHistory is not { } history || !(redo ? CanRedoAsset : CanUndoAsset)) return;
        var group = history.Steps[redo ? history.Position : history.Position - 1];
        // Renames of one group can pass a name on from file to file.
        var rows = group.Select(item => item.Row).ToHashSet();
        foreach (var item in group) ValidateRestore(item, redo, rows);
        history.Position += redo ? 1 : -1;
        ApplyGroup(group.Select(item => (item.Row, redo ? item.After : item.Before)).ToArray());
        var step = group[0];
        Status = $"{(redo ? "Redid" : "Undid")} staged change in {step.Row.Member.Source}." + ReferenceWarning(step.Row);
    }

    private void ValidateRestore(Step step, bool redo, IReadOnlySet<AssetRow>? group = null)
    {
        var row = step.Row;
        var expected = redo ? step.Before : step.After;
        var target = redo ? step.After : step.Before;
        if (!ReferenceEquals(row.Change, expected) || (expected != null && !_staged.Contains(row)))
            throw new InvalidOperationException("Staged asset changed. Reopen the asset browser.");
        row.Member.Stamp.Verify(row.Member.Source);
        if (target?.Payload is FileReplacement file) file.Stamp.Verify(file.Path);
        if (expected?.Payload is FileReplacement current) current.Stamp.Verify(current.Path);
        if (target is not { IsNew: true } && expected is not { IsNew: true }) CheckTextConflict(row);
        if (target == null) ValidateRevert(row, group);
        else if (target.Destination is { } path && row.Member.Archived &&
                 (target.IsNew || path != row.Member.GamePath))
            ValidatePath(row.Member.Source, path, group ?? new HashSet<AssetRow> { row });
        else if (target.Destination != null) ValidateRevert(row, group);
    }

    private void ApplyStep(AssetRow row, AssetEdit? target)
    {
        if (target == null) RevertRow(row, recording: false);
        else Stage(row, target, recording: false);
        KeepSourceSelected(row);
    }

    private void ApplyGroup(IReadOnlyList<(AssetRow Row, AssetEdit? Change)> items)
    {
        // Sorting a large inventory once per row would be slow.
        _deferRefresh = true;
        try { foreach (var (row, change) in items) ApplyStep(row, change); }
        finally { _deferRefresh = false; }
        RefreshInventory();
        KeepSourceSelected(items[0].Row);
    }

    private void KeepSourceSelected(AssetRow row)
    {
        string source = row.Member.Source;
        if (!Rows.Any(r => SameSource(r, source)))
        {
            StagedOnly = false;
            FormatOnly = false;
            Filter = "";
            Category = AssetCategory.Any;
            AssetType = AllTypes;
            ApplyFilter();
        }
        Selected = Rows.Contains(row) ? row : Rows.FirstOrDefault(r => SameSource(r, source)) ?? Selected;
        UpdateActions();
    }
}
