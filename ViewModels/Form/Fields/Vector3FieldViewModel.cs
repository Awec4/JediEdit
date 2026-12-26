using System;
using JediEdit.Services;
using ReactiveUI;

namespace JediEdit.ViewModels;

/// <summary>Three-component vector editor (x y z), serialized as a space-separated
/// value such as .veh centerOfGravity. Untouched values keep their authored
/// formatting; editing any component rebuilds the value.</summary>
public sealed class Vector3FieldViewModel : FieldViewModel
{
    private string _x = string.Empty;
    private string _y = string.Empty;
    private string _z = string.Empty;

    public Vector3FieldViewModel(FieldTemplate template, string value, bool isTopLevel, Action changed)
        : base(template, value, isTopLevel, changed)
    {
        string[] parts = value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 3)
        {
            _x = parts[0];
            _y = parts[1];
            _z = parts[2];
        }
        else if (!string.IsNullOrWhiteSpace(value))
        {
            _x = value;
        }

        EndInit();
    }

    public string X
    {
        get => _x;
        set
        {
            if (string.Equals(_x, value, StringComparison.Ordinal))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref _x, value);
            UpdateValue();
        }
    }

    public string Y
    {
        get => _y;
        set
        {
            if (string.Equals(_y, value, StringComparison.Ordinal))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref _y, value);
            UpdateValue();
        }
    }

    public string Z
    {
        get => _z;
        set
        {
            if (string.Equals(_z, value, StringComparison.Ordinal))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref _z, value);
            UpdateValue();
        }
    }

    public string XLabel => ComponentLabel(0, "X");
    public string YLabel => ComponentLabel(1, "Y");
    public string ZLabel => ComponentLabel(2, "Z");
    public string XName => $"{AccessibleName} {XLabel}";
    public string YName => $"{AccessibleName} {YLabel}";
    public string ZName => $"{AccessibleName} {ZLabel}";

    private string ComponentLabel(int index, string fallback) =>
        FieldTemplate.ComponentLabels is { Count: 3 } labels ? labels[index] : fallback;

    public override string EditorKind => "vector3";

    private void UpdateValue()
    {
        Value = X.Trim().Length == 0 && Y.Trim().Length == 0 && Z.Trim().Length == 0
            ? string.Empty
            : $"{X} {Y} {Z}";
    }
}
