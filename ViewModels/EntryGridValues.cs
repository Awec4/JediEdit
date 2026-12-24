using System.Collections.Generic;
using System.ComponentModel;

namespace JediEdit.ViewModels;

/// <summary>
/// Template-driven grid values for one row (M7): a bag indexed by template
/// field name with a public indexer so reflection bindings
/// (GridValues[model]) can read it. Raises PropertyChanged("Item") when the
/// values are replaced: Avalonia indexer bindings ignore a null property name.
/// </summary>
public sealed class EntryGridValues : INotifyPropertyChanged
{
    private IReadOnlyDictionary<string, string> _values =
        new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase);

    public string this[string field] =>
        _values.TryGetValue(field, out var value) ? value : string.Empty;

    public void Replace(IReadOnlyDictionary<string, string> values)
    {
        _values = values;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item"));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
