using System;
using System.Linq;
using System.Threading.Tasks;
using JediEdit.Models.Fa;
using JediEdit.Services.Preview;

namespace JediEdit.ViewModels;

public sealed partial class MainViewModel
{
    internal event Action<bool>? PreviewNavigationRequested;

    internal async Task<string?> NavigatePreviewAsync(PreviewWarning warning, bool raw)
    {
        const string stale = "The source block changed or is no longer loaded. Refresh the preview.";
        var row = _allRows.FirstOrDefault(r => warning.Matches(r.Entry));
        if (row == null) return stale;
        const string pending = "Finish the pending form or raw edit before navigating.";
        bool HasEdits() => Form?.HasPendingEdits == true || Editor.IsEnabled && Editor.Text != SelectedRow?.Entry.File.CurrentText;
        if (HasEdits()) return pending;
        var profile = _activeProfile;
        int generation = _formGeneration;
        bool IsStale() => generation != _formGeneration || profile != _activeProfile ||
            !_allRows.Contains(row) || !warning.Matches(row.Entry);
        // Resolve the destination before changing filters, selection or either editor.
        var form = row == SelectedRow ? Form : await BuildCurrentFormAsync(row.Entry, profile, IsStale);
        if (IsStale()) return stale;
        if (HasEdits()) return pending;
        int offset = warning.File.Document.OffsetOf((FaToken)warning.Block) - warning.Block.LeadingWhitespace.Length;
        if (offset < 0 || offset > warning.File.RawDisplayText.Length - warning.Block.RawText.Length ||
            row == SelectedRow && Editor.Text != warning.File.CurrentText) return stale;
        var tab = form?.Blocks.FirstOrDefault(b => ReferenceEquals(b.Block, warning.Block));
        if (!raw && tab == null) return "No form tab is available for this block. Choose Raw.";
        if (!await OpenEntryAsync(row, form) || SelectedRow != row || !warning.Matches(row.Entry)) return stale;
        if (tab != null) Form!.SelectedTab = tab;
        SetRawSelection(offset, warning.Block.RawText.Length);
        Editor.NotifySelected();
        PreviewNavigationRequested?.Invoke(raw);
        return null;
    }
}
