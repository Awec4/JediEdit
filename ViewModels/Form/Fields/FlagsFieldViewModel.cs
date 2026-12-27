using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using JediEdit.Models.Game;
using JediEdit.Services;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed class FlagsFieldViewModel : FieldViewModel
{
    // The class parsers skip line breaks before a value, so a blank key would
    // swallow the next line or hit the end of the block. "0" means no flags.
    private readonly string _emptyValue;

    public FlagsFieldViewModel(FieldTemplate template, string value, EnumDataService enums, bool isTopLevel, Action changed,
        AssetIndex? assets = null)
        : base(template, value, isTopLevel, changed)
    {
        FlagItems = [];
        _emptyValue = template.Repeated || template.SpaceSeparated || string.IsNullOrWhiteSpace(value) ? string.Empty : "0";
        var options = WeaponNames.Options(template, value, enums, assets);

        // Authored tokens in file order, deduplicated case-insensitively. The old
        // code enumerated a HashSet, which does not preserve file order and let
        // any toggle silently reorder the pipe list.
        var authored = new List<string>();
        bool zeroSentinel = string.Equals(value.Trim(), "0", StringComparison.Ordinal);
        if (!zeroSentinel)
        {
            foreach (string token in template.SplitFlags(value))
            {
                if (!authored.Contains(token, StringComparer.OrdinalIgnoreCase))
                {
                    authored.Add(token);
                }
            }
        }

        foreach (string token in authored)
        {
            var match = options.FirstOrDefault(v => v.Value.Equals(token, StringComparison.OrdinalIgnoreCase));
            var item = new FlagItemViewModel(template.SpaceSeparated ? token : match?.Value ?? token, match?.DisplayLabel ?? PrettifyToken(token), true, match);
            item.PropertyChanged += (_, _) => OnFlagsChanged();
            FlagItems.Add(item);
        }

        foreach (var enumValue in options)
        {
            if (authored.Any(t => t.Equals(enumValue.Value, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var item = new FlagItemViewModel(enumValue.Value, enumValue.DisplayLabel, false, enumValue);
            item.PropertyChanged += (_, _) => OnFlagsChanged();
            FlagItems.Add(item);
        }

        EndInit();
    }

    private static string PrettifyToken(string token)
    {
        string body = token;
        foreach (string prefix in new[] { "CFL_", "WP_", "HI_", "PW_" })
        {
            if (body.StartsWith(prefix, StringComparison.Ordinal) && body.Length > prefix.Length)
            {
                body = body[prefix.Length..];
                break;
            }
        }

        return body;
    }

    public ObservableCollection<FlagItemViewModel> FlagItems { get; }

    public bool IsCollapsible => FieldTemplate.Collapsible;

    private bool _isExpanded;
    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            this.RaiseAndSetIfChanged(ref _isExpanded, value);
            this.RaisePropertyChanged(nameof(VisibleFlagItems));
        }
    }

    /// <summary>Empty while collapsed, so a tab with many flag fields creates no checkboxes up front.</summary>
    public IReadOnlyList<FlagItemViewModel> VisibleFlagItems =>
        IsCollapsible && !IsExpanded ? [] : FlagItems;

    public string Summary
    {
        get
        {
            string labels = string.Join(", ", FlagItems.Where(f => f.IsChecked).Select(f => f.Label));
            return labels.Length > 0 ? labels : "None";
        }
    }

    public override string EditorKind => "flags";

    protected override string? GlossaryValue => FlagItems.FirstOrDefault(f => f.IsChecked)?.Value;

    private void OnFlagsChanged()
    {
        string joined = string.Join(FieldTemplate.FlagSeparator, FlagItems.Where(f => f.IsChecked).Select(f => f.Value));
        Value = joined.Length > 0 ? joined : _emptyValue;
        this.RaisePropertyChanged(nameof(Summary));
    }
}

public sealed class FlagItemViewModel : ViewModelBase
{
    public FlagItemViewModel(string value, string label, bool isChecked, EnumValue? documentation = null)
    {
        Value = value;
        Label = documentation?.IsIncomplete == true ? $"{label} (incomplete)" : label;
        HelpText = string.IsNullOrWhiteSpace(documentation?.Description)
            ? value
            : value + Environment.NewLine + documentation.Description;
        _isChecked = isChecked;
    }

    public string Value { get; }
    public string Label { get; }
    public string HelpText { get; }

    private bool _isChecked;
    public bool IsChecked
    {
        get => _isChecked;
        set => this.RaiseAndSetIfChanged(ref _isChecked, value);
    }
}
