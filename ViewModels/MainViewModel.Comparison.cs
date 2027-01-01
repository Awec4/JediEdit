using System;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Models.Game;
using JediEdit.Services;

namespace JediEdit.ViewModels;

public sealed partial class MainViewModel
{
    public FileComparison CompareChanges(GameFile file, CancellationToken token = default) =>
        FileComparison.CompareOriginal(file, token).WithTemplate(file, _templateService, token, _activeProfile?.Kind);

    public FileComparison CompareEntries(GameEntry left, GameEntry right, CancellationToken token = default)
    {
        var result = FileComparison.Create(left, right, token);
        var leftTemplate = _templateService.FindForFile(left.File.EntryPath, _activeProfile?.Kind);
        var rightTemplate = _templateService.FindForFile(right.File.EntryPath, _activeProfile?.Kind);
        return leftTemplate != null && leftTemplate == rightTemplate
            ? result.WithTemplate(left.File, _templateService, token, _activeProfile?.Kind) : result;
    }

    public async Task ApplyComparisonRevertAsync(FileComparison comparison, string? restoredText = null)
    {
        var file = comparison.Target;
        if (file is { IsUnavailable: true })
            throw new InvalidOperationException($"Text was not loaded: {file.UnavailableReason}. Nothing was reverted.");
        if (file is { IsUnloadedBinary: true })
            throw new InvalidOperationException(
                "Compiled map (.bsp) bytes are not loaded. Nothing was reverted; export the original from Assets instead.");
        if (file == null || _activeProfile?.Files.Contains(file) != true || file.CurrentText != comparison.Current)
            throw new InvalidOperationException("The file has changed. Reopen the comparison before reverting.");

        var before = file.Document;
        string afterText = restoredText ?? comparison.Original;
        file.LabelNextEdit(
            restoredText == null || restoredText == comparison.Original
                ? $"Revert changes in {file.FileName}"
                : $"Revert part of {file.FileName}", null);
        if (restoredText == null || restoredText == comparison.Original)
            file.RevertToOriginal();
        else
            file.ReplaceDocument(file.ParseText(afterText));

        // Structural edits can change row identity, including shader priority.
        if (_templateService.FindForFile(file.EntryPath, _activeProfile?.Kind)?.IsBlockEntries == true &&
            IsStructuralChange(before, file.Document, comparison.Current, afterText, file.Extension))
        {
            await ReplaceRowsAsync(_allRows, assetsChanged: false);
            return;
        }

        RefreshFileRows(file);
        if (SelectedRow is { } row && row.Entry.File == file)
        {
            _formGeneration++;
            IsFormLoading = false;
            Editor.Text = file.RawDisplayText;
            RefreshAnimationRanges();
            Editor.IsEnabled = IsRawEditableFor(row);
            Form = BuildFormCore(row.Entry, _activeProfile);
            SelectionPreview.RefreshEditor();
            RefreshDiagnostics();
        }
        if (ChangedOnlyFilter && !file.HasPendingEdits) ApplyFilter();
        else RefreshFilteredMembership();
        UpdateStatus();
    }
}
