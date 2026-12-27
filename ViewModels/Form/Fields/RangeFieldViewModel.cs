using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Avalonia.Media;
using JediEdit.Models.Fa;
using JediEdit.Services;
using ReactiveUI;

namespace JediEdit.ViewModels;

/// <summary>One number box of a <see cref="RangeFieldViewModel"/>.</summary>
public sealed class RangePartViewModel(string text, string label, string name, Action changed) : ViewModelBase
{
    private string _text = text;
    public string Text
    {
        get => _text;
        set
        {
            if (string.Equals(_text, value, StringComparison.Ordinal)) return;
            this.RaiseAndSetIfChanged(ref _text, value);
            changed();
        }
    }

    public string Label { get; } = label;
    public string Name { get; } = name;
}

/// <summary>One value or a random range between two values. A value is a number, a vector or a colour.
/// An omitted second value stays omitted, and an edit replaces only the numbers that changed.</summary>
public sealed partial class RangeFieldViewModel : FieldViewModel
{
    private readonly string _authored;
    private readonly string[] _extra;

    public RangeFieldViewModel(FieldTemplate template, string value, bool isTopLevel, Action changed)
        : base(template, value, isTopLevel, changed)
    {
        _authored = value;
        int size = MbchValidator.RangeComponents(template);
        IsColor = template.Type == "colorRange";
        string[] parts = value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        string[] labels = size == 1 ? [""] : template.ComponentLabels is { Count: 3 } own ? [.. own]
            : IsColor ? ["Red", "Green", "Blue"] : ["X", "Y", "Z"];
        First = Create(0, size == 1 ? "Value or minimum" : "", "");
        Second = Create(size, size == 1 ? "Maximum" : "", size == 1 ? "" : " max");
        _extra = parts.Skip(size * 2).ToArray();
        EndInit();

        RangePartViewModel[] Create(int start, string only, string suffix) => labels.Select((label, i) =>
        {
            string shown = only.Length > 0 ? only : label + suffix;
            return new RangePartViewModel(parts.ElementAtOrDefault(start + i) ?? "", shown, $"{AccessibleName} {shown}", Update);
        }).ToArray();
    }

    public IReadOnlyList<RangePartViewModel> First { get; }
    public IReadOnlyList<RangePartViewModel> Second { get; }
    public bool IsColor { get; }
    public IBrush? FirstBrush => Brush(First);
    public IBrush? SecondBrush => Brush(Second);
    public override string EditorKind => "range";

    private IEnumerable<RangePartViewModel> Parts => First.Concat(Second);

    private void Update()
    {
        var parts = Parts.Select(p => p.Text.Trim()).Concat(_extra).Where(p => p.Length > 0).ToList();
        int index = 0;
        Value = parts.Count == Number().Count(_authored)
            ? Number().Replace(_authored, _ => parts[index++])
            : string.Join(' ', parts);
        this.RaisePropertyChanged(nameof(FirstBrush));
        this.RaisePropertyChanged(nameof(SecondBrush));
    }

    public override bool Commit(FaDocument document, string? blockKey, EnumDataService enums, FaBlockToken? targetBlock = null)
    {
        // Without its neighbours, a number would move into another box.
        if (IsDirty && Problem() is { } problem)
        {
            Error = problem;
            return false;
        }

        return base.Commit(document, blockKey, enums, targetBlock);
    }

    private string? Problem()
    {
        if (Parts.Any(p => p.Text.Trim().Any(char.IsWhiteSpace))) return "Enter one number in each box.";
        int first = First.Count(p => !string.IsNullOrWhiteSpace(p.Text));
        int second = Second.Count(p => !string.IsNullOrWhiteSpace(p.Text));
        if (first == 0 && second > 0) return "Enter the first value, or clear the second one.";
        return (first == 0 || first == First.Count) && (second == 0 || second == Second.Count)
            ? null
            : "Fill in all three numbers, or clear them. The file is unchanged until then.";
    }

    private static SolidColorBrush? Brush(IReadOnlyList<RangePartViewModel> parts)
    {
        var channels = new byte[3];
        if (parts.Count != channels.Length) return null;
        for (int i = 0; i < channels.Length; i++)
        {
            if (!float.TryParse(parts[i].Text, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) ||
                !float.IsFinite(value)) return null;
            channels[i] = (byte)Math.Round(Math.Clamp(value, 0, 1) * 255);
        }

        return new SolidColorBrush(Color.FromRgb(channels[0], channels[1], channels[2]));
    }

    [GeneratedRegex(@"\S+")]
    private static partial Regex Number();
}
