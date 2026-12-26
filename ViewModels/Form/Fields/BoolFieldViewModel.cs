using System;
using System.Globalization;
using JediEdit.Services;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed class BoolFieldViewModel : FieldViewModel
{
    public BoolFieldViewModel(FieldTemplate template, string value, bool isTopLevel, Action changed)
        : base(template, value, isTopLevel, changed)
    {
        _checked = IsTruthy(value);
        EndInit();
    }

    private static bool IsTruthy(string value)
    {
        string trimmed = value.Trim();
        if (trimmed.Equals("true", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (trimmed.Equals("false", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) &&
               !double.IsNaN(number) && !double.IsInfinity(number) && number != 0;
    }

    private bool _checked;
    public bool Checked
    {
        get => _checked;
        set
        {
            // Unconditionally mirror into Value: gating on RaiseAndSetIfChanged's
            // return value skips the uncheck direction (false).
            this.RaiseAndSetIfChanged(ref _checked, value);
            Value = value ? "1" : "0";
        }
    }

    public override string EditorKind => "bool";
}
