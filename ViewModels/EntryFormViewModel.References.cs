using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using JediEdit.Services;

namespace JediEdit.ViewModels;

public sealed partial class EntryFormViewModel
{
    private readonly Func<AssetReference, Task>? _openReference;

    /// <summary>The assets a field names, using its current text.</summary>
    public IReadOnlyList<AssetReference> ReferencesIn(FieldViewModel field)
    {
        var scope = FieldScopes().FirstOrDefault(fields => fields.Contains(field)) ?? [];
        return AssetReferences.Parse(field.FieldTemplate, field.Key, field.Value, key =>
            scope.FirstOrDefault(f => f.Key.Equals(key, StringComparison.OrdinalIgnoreCase))?.Value, field.GameId);
    }

    public Task GoToReferenceAsync(AssetReference reference) => _openReference?.Invoke(reference) ?? Task.CompletedTask;

    /// <summary>Groups of fields that belong to the same block of the document.</summary>
    private IEnumerable<IReadOnlyCollection<FieldViewModel>> FieldScopes()
    {
        yield return Sections.SelectMany(s => s.Fields).ToList();
        foreach (var block in Blocks) yield return block.Fields;
        foreach (var list in BlockLists.Concat(Blocks.SelectMany(b => b.BlockLists)))
        {
            foreach (var fields in InList(list)) yield return fields;
        }

        static IEnumerable<IReadOnlyCollection<FieldViewModel>> InList(FormBlockListViewModel list) =>
            list.Instances.SelectMany(i => i.BlockLists.SelectMany(InList).Prepend(i.Fields));
    }
}
