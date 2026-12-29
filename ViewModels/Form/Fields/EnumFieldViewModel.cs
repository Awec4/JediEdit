using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using JediEdit.Models.Game;
using JediEdit.Services;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed class EnumFieldViewModel : FieldViewModel
{
    public EnumFieldViewModel(FieldTemplate template, string value, EnumDataService enums, bool isTopLevel, Action changed,
        AssetIndex? assets = null)
        : base(template, value, isTopLevel, changed)
    {
        var data = enums.GetEnum(template.EnumRef);
        Options = [];
        if (data != null)
        {
            foreach (var enumValue in WeaponNames.Options(template, value, enums, assets))
            {
                Options.Add(new EnumOptionViewModel(enumValue.Value,
                    enumValue.IsIncomplete ? enumValue.DisplayLabel + " (incomplete)" : enumValue.DisplayLabel,
                    enumValue.Description));
            }
        }

        if (template.StoreEnumIndex && data != null &&
            int.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int storedIndex) &&
            storedIndex >= 0 && storedIndex < data.Values.Count)
        {
            Value = data.Values[storedIndex].Value;
        }

        _selected = Options.FirstOrDefault(o => o.Value.Equals(Value.Trim(), StringComparison.OrdinalIgnoreCase));
        // A known number written with leading zeros ("01") shows its named option while
        // the authored token stays untouched until the user picks something else.
        if (_selected == null && template.NumericEnum &&
            long.TryParse(Value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long number))
        {
            _selected = Options.FirstOrDefault(o =>
                long.TryParse(o.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long known) &&
                known == number);
        }

        if (_selected == null && !string.IsNullOrWhiteSpace(Value))
        {
            _selected = new EnumOptionViewModel(Value, Value + " (unlisted)", null);
            Options.Add(_selected);
        }
        EndInit();
    }

    protected override string CommitValue(EnumDataService enums)
    {
        if (!FieldTemplate.StoreEnumIndex)
        {
            return base.CommitValue(enums);
        }

        var values = enums.GetEnum(FieldTemplate.EnumRef)?.Values;
        if (values != null)
        {
            for (int i = 0; i < values.Count; i++)
            {
                if (values[i].Value.Equals(Value.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    return i.ToString(CultureInfo.InvariantCulture);
                }
            }
        }

        return base.CommitValue(enums);
    }

    public ObservableCollection<EnumOptionViewModel> Options { get; }

    private EnumOptionViewModel? _selected;
    public EnumOptionViewModel? Selected
    {
        get => _selected;
        set
        {
            if (ReferenceEquals(_selected, value))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref _selected, value);
            if (value != null)
            {
                Value = value.Value;
            }
        }
    }

    public override string EditorKind => "enum";
}

public sealed record EnumOptionViewModel(string Value, string Label, string? Description)
{
    // Screen readers get a dropdown's value from here.
    public override string ToString() => Label;
}
