using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Numerics;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Rendering;
using JediEdit.Services;
using JediEdit.Services.Preview;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed partial class ModelPreviewViewModel
{
    private sealed record Reference(string Label, string Path, string Skin = "", Slot? Team = null);

    private ImmutableArray<SaberBlade> _blades = [];
    private Reference[] _choices = [];
    private Reference? _reference;
    internal Func<(EditorViewModel Editor, EntryFormViewModel? Form)>? CurrentEditors { get; init; }

    public string[] Variants => _choices.Select(c => c.Label).ToArray();
    public bool HasVariants => _choices.Length > 1;
    public string? Variant
    {
        get => _reference?.Label;
        set
        {
            if (value == null || value == Variant) return;
            if (_choices.FirstOrDefault(c => c.Label == value) is not { } choice) return;
            Follow(choice);
            Loading = LoadAsync();
        }
    }

    private void Follow(Reference? choice)
    {
        if (Path != (choice?.Path ?? "")) ResetModelTools();
        else if (choice != _reference) HeadSkin = TorsoSkin = LowerSkin = _parts = "";
        _reference = choice;
        UpdateTeam(choice);
        this.RaisePropertyChanged(nameof(Variant));
        this.RaiseAndSetIfChanged(ref _path, choice?.Path ?? "", nameof(Path));
        ResetSkin();
    }

    internal void RefreshEditor()
    {
        if (!Active || _profile == null) return;
        if (UpdateReferences(true)) Loading = LoadAsync();
        else if (_entry?.File.IsMaterialFile == true || _entry?.Extension == ".efx")
        {
            RefreshEffects();
        }
    }

    private bool UpdateReferences(bool readEditors)
    {
        ImmutableArray<SaberBlade> blades = [];
        var choices = _entry == null ? [] : ReadReferences(_entry, readEditors, out blades);
        bool bladesChanged = !_blades.SequenceEqual(blades);
        _blades = blades;
        if (_choices.SequenceEqual(choices)) return bladesChanged && Path == _reference?.Path;
        _choices = choices;
        var next = choices.FirstOrDefault(c => c.Label == Variant) ?? choices.FirstOrDefault();
        this.RaisePropertyChanged(nameof(Variants));
        this.RaisePropertyChanged(nameof(HasVariants));
        Follow(next);
        return true;
    }

    private Reference[] ReadReferences(GameEntry entry, bool readEditors, out ImmutableArray<SaberBlade> blades)
    {
        blades = [];
        var file = entry.File;
        var document = file.Document;
        var (editor, form) = readEditors ? CurrentEditors?.Invoke() ?? default : default;
        if (editor is { IsEnabled: true, Text: { } text } && text != file.CurrentText)
        {
            document = file.ParseText(text);
            form = null;
        }

        bool whole = entry.BlockPath == null && entry.BlockIndex < 0;
        if (entry.Extension == ".mbtc" && _profile != null) return TeamReferences(document);
        var tokens = whole ? document.Descendants()
            : entry.ResolveBlock(GameEntry.TopLevelBlocks(document))?.Children ?? [];
        var fields = tokens.OfType<FaKeyValueToken>();
        if (entry.Extension is not (".mbch" or ".sab" or ".wpn" or ".veh"))
            return FirstModel(fields);

        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var direct = entry.Extension == ".mbch"
            ? (document.FindBlock("ClassInfo")?.Children ?? document.Tokens).OfType<FaKeyValueToken>()
            : fields;
        foreach (var token in direct) values[token.Key] = token.Value.Trim();
        if (form != null)
        {
            foreach (var field in form.Sections.SelectMany(section => section.Fields).Where(f => f.IsDirty))
                values[field.Key] = field.Value.Trim();
        }

        string Get(string key) => values.GetValueOrDefault(key, "");
        string model = Get("model");
        switch (entry.Extension)
        {
            case ".mbch":
                var variants = new List<Reference>();
                if (model.Length > 0) variants.Add(new("Primary", PlayerPath(model), Get("skin")));
                for (int i = 1; i <= 20; i++)
                {
                    string alternate = Get($"model_{i}");
                    string skin = Get($"skin_{i}");
                    if (alternate.Length == 0 && (skin.Length == 0 || model.Length == 0)) continue;
                    variants.Add(new($"Variant {i}", PlayerPath(alternate.Length == 0 ? model : alternate), skin));
                }
                if (variants.Count > 0) return variants.ToArray();
                break;
            case ".sab" when values.ContainsKey("saberModel"):
                blades = ReadBlades(Get);
                return [new("Hilt", Get("saberModel"), Get("customSkin"))];
            case ".wpn" when values.ContainsKey("weaponModel"):
                return [new("Weapon", Get("weaponModel"))];
            case ".veh" when model.Length > 0:
                return [new("Vehicle", PlayerPath(model))];
        }

        return FirstModel(fields);
    }

    private static ImmutableArray<SaberBlade> ReadBlades(Func<string, string> get)
    {
        int count = int.TryParse(get("numBlades"), out int n) ? Math.Clamp(n, 1, 8) : 1;
        var blades = ImmutableArray.CreateBuilder<SaberBlade>(count);
        for (int i = 1; i <= count; i++)
        {
            string Value(string key) => i > 1 && get(key + i) is { Length: > 0 } value ? value : get(key);
            float Size(string key, float fallback) =>
                float.TryParse(Value(key), NumberStyles.Float, CultureInfo.InvariantCulture, out float size)
                && float.IsFinite(size) ? Math.Clamp(size, 0, 10000) : fallback;
            string name = Value("saberColorRGB") is { Length: > 0 } rgb ? rgb : Value("saberColor");
            Vector3 color = name.ToLowerInvariant() switch
            {
                "red" or "unstable_red" or "swtor_sith_random" => new(1, .05f, .04f),
                "orange" => new(1, .4f, .02f),
                "yellow" => new(1, .9f, .05f),
                "green" => new(.05f, 1, .15f),
                "purple" => new(.7f, .12f, 1),
                "silver" or "white" => new(.85f, .92f, 1),
                "black" or "darksaber" => new(.08f, .08f, .12f),
                _ => new(.08f, .35f, 1)
            };
            blades.Add(new(Size("saberLength", 32), Size("saberRadius", 3), color));
        }
        return blades.MoveToImmutable();
    }

    private static Reference[] FirstModel(IEnumerable<FaKeyValueToken> fields)
    {
        var path = fields.Select(t => t.Value.Trim()).FirstOrDefault(AssetIndex.IsPreviewModel);
        return path == null ? [] : [new("Model", path)];
    }

    private static string PlayerPath(string model) =>
        AssetIndex.IsPreviewModel(model) ? model : $"models/players/{model}/model.glm";

    private string ReferenceSkin()
    {
        if (_profile == null || _reference is not { Skin.Length: > 0 } choice || choice.Path != Path)
            return SkinResolver.Automatic;
        return ResolveSkin(choice);
    }

    private string ResolveSkin(Reference choice)
    {
        if (_profile == null || choice.Skin.Length == 0) return SkinResolver.Automatic;
        var parts = choice.Skin.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        string model = choice.Path.Replace('\\', '/');
        string directory = model[..(model.LastIndexOf('/') + 1)];
        for (int i = 0; i < parts.Length; i++)
        {
            string name = parts[i].Replace('\\', '/');
            if (name.EndsWith(".skin", StringComparison.OrdinalIgnoreCase))
                parts[i] = name.Contains('/') ? name : directory + name;
            else
                parts[i] = AssetReferences.FindSource(_snapshot ?? _profile, new("skin", name, model))?.EntryName
                    ?? $"{directory}model_{name}.skin";
        }
        return parts.Length == 0 ? SkinResolver.Automatic : string.Join('|', parts);
    }
}
