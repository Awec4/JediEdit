using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using JediEdit.Services;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed class ThemeColorViewModel : ViewModelBase
{
    private readonly Action _changed;
    private string _hex;
    private Color _color;
    internal ThemeColorViewModel(string key, string inherited, string? initial, Action changed)
    {
        Key = key;
        Inherited = inherited;
        _hex = initial ?? inherited;
        HasOverride = initial != null;
        _color = Color.Parse(_hex);
        _changed = changed;
    }

    // Preserve explicit values from portable imports even when they match today's base.
    internal bool HasOverride { get; private set; }
    internal void Reset(string? initial = null)
    {
        Hex = initial ?? Inherited;
        HasOverride = initial != null;
    }

    public string Key { get; }
    public string Inherited { get; }
    public string Group => Key switch
    {
        "BgWindow" => "Surfaces", "FgPrimary" => "Text", "Accent" => "Actions", "Danger" => "States", _ => ""
    };
    public bool StartsGroup => Group.Length > 0;
    public string Hex
    {
        get => _hex;
        set
        {
            if (_hex == value) return;
            HasOverride = true;
            this.RaiseAndSetIfChanged(ref _hex, value);
            if (value is { Length: 7 } && Color.TryParse(value, out var color))
            {
                _color = color;
                this.RaisePropertyChanged(nameof(Swatch));
                this.RaisePropertyChanged(nameof(Red));
                this.RaisePropertyChanged(nameof(Green));
                this.RaisePropertyChanged(nameof(Blue));
            }
            _changed();
        }
    }
    public IBrush Swatch => new SolidColorBrush(_color);
    public double Red { get => _color.R; set => Set((byte)value, _color.G, _color.B); }
    public double Green { get => _color.G; set => Set(_color.R, (byte)value, _color.B); }
    public double Blue { get => _color.B; set => Set(_color.R, _color.G, (byte)value); }
    private void Set(byte r, byte g, byte b) => Hex = $"#{r:X2}{g:X2}{b:X2}";
}

public sealed class ThemeEditorViewModel : ViewModelBase
{
    private readonly ThemeFile _start;
    private readonly bool _reduced;
    private string _name;
    private string _style;

    internal ThemeEditorViewModel(ThemeFile start, bool reduced)
    {
        _start = start;
        _reduced = reduced;
        _name = start.Name;
        _style = start.Style ?? "inherit";
        Styles = ["inherit", .. start.Styles];
        var parent = ThemeManager.LoadPalette(start.BaseTheme);
        Colors = ThemeFile.Keys.Select(key =>
        {
            string inherited = ThemeFile.Hex(parent, key);
            return new ThemeColorViewModel(key, inherited, start.Colors.GetValueOrDefault(key), Validate);
        }).ToArray();
        Validate();
    }

    public ThemeVariant Variant => _start.Base.Variant;
    public string BaseLabel => $"Theme name · Based on {_start.Base.DisplayName}" + (_reduced ? " · Reduced preview" : "");
    public string Name
    {
        get => _name;
        set { this.RaiseAndSetIfChanged(ref _name, value); Validate(); }
    }
    public string Style
    {
        get => _style;
        set { this.RaiseAndSetIfChanged(ref _style, value); Validate(); }
    }
    public string[] Styles { get; }
    public ThemeColorViewModel[] Colors { get; }
    public string? Error { get; private set; }
    public string? Ratios { get; private set; }
    public bool CanSave => Error == null;
    public ResourceDictionary Preview { get; private set; } = null!;
    internal ThemeFile Draft => _start with
    {
        Name = Name, Style = Style == "inherit" ? null : Style,
        Colors = Colors.Where(c => c.HasOverride).ToDictionary(c => c.Key, c => c.Hex)
    };

    internal void Reset(bool starting)
    {
        Style = starting ? _start.Style ?? "inherit" : "inherit";
        Name = starting ? _start.Name : Name;
        foreach (var color in Colors)
            color.Reset(starting ? _start.Colors.GetValueOrDefault(color.Key) : null);
    }

    private void Validate()
    {
        var ratios = new List<string>();
        try
        {
            Preview = Draft.Build(_reduced, (pair, ratio, min) =>
                ratios.Add($"{(ratio < min ? "Fails · " : "")}{pair}  {ratio:F2}:1  (min {min}:1)"));
            this.RaisePropertyChanged(nameof(Preview));
            Error = null;
        }
        catch (Exception e) { Error = e.Message; }
        Ratios = string.Join(Environment.NewLine, ratios);
        this.RaisePropertyChanged(nameof(Ratios));
        this.RaisePropertyChanged(nameof(Error));
        this.RaisePropertyChanged(nameof(CanSave));
    }
}
