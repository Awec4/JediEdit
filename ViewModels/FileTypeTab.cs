using JediEdit.Services;

namespace JediEdit.ViewModels;

/// <summary>One filetype tab above the grid (M7): Id "all" or an extension.</summary>
public sealed record FileTypeTab(string Id, string Label, int Count)
{
    // Screen readers get the tab's name from here.
    public override string ToString() => $"{Label}, {Count}";
}
