using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using JediEdit.Services;
using ReactiveUI;

namespace JediEdit.ViewModels;

/// <summary>
/// Numeric bitmask editor: each enum value is a bit (1, 2, 4, ...) rendered as
/// a checkbox; the field value is the sum of the checked bits. Unknown bits set
/// in the authored value are preserved when known bits are toggled.
/// </summary>
public sealed class BitmaskFieldViewModel : FieldViewModel
{
    private readonly int _unknownBits;

    public BitmaskFieldViewModel(FieldTemplate template, string value, EnumDataService enums, bool isTopLevel, Action changed)
        : base(template, value, isTopLevel, changed)
    {
        Bits = [];
        int raw = 0;
        if (int.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
        {
            raw = parsed;
        }

        var data = enums.GetEnum(template.EnumRef);
        int knownMask = 0;
        foreach (var enumValue in data?.Values ?? [])
        {
            if (!int.TryParse(enumValue.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int bit) ||
                bit == 0 || (bit & (bit - 1)) != 0)
            {
                continue;
            }

            knownMask |= bit;
            Bits.Add(new BitmaskBitViewModel(bit, enumValue.DisplayLabel, enumValue.Description, (raw & bit) != 0));
        }

        _unknownBits = raw & ~knownMask;
        EndInit();
        foreach (var bit in Bits)
        {
            bit.PropertyChanged += (_, _) => OnBitsChanged();
        }
    }

    public ObservableCollection<BitmaskBitViewModel> Bits { get; }

    public string Description => FieldTemplate.Description ?? string.Empty;

    public override string EditorKind => "bitmask";

    protected override string? GlossaryValue => Bits.FirstOrDefault(b => b.IsChecked)?.Value;

    private void OnBitsChanged()
    {
        int mask = _unknownBits;
        foreach (var bit in Bits)
        {
            if (bit.IsChecked)
            {
                mask |= bit.BitValue;
            }
        }

        Value = mask.ToString(CultureInfo.InvariantCulture);
    }
}

public sealed class BitmaskBitViewModel : ViewModelBase
{
    public BitmaskBitViewModel(int bitValue, string label, string? description, bool isChecked)
    {
        BitValue = bitValue;
        Value = bitValue.ToString(CultureInfo.InvariantCulture);
        Label = label;
        Description = description;
        _isChecked = isChecked;
    }

    public int BitValue { get; }
    public string Value { get; }
    public string Label { get; }
    public string? Description { get; }

    private bool _isChecked;
    public bool IsChecked
    {
        get => _isChecked;
        set => this.RaiseAndSetIfChanged(ref _isChecked, value);
    }
}
