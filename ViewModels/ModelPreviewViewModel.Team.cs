using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Rendering;
using JediEdit.Services;
using JediEdit.Services.Preview;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed partial class ModelPreviewViewModel
{
    private sealed record Slot(string Source, string Primary, string Secondary, string Icon);
    private ImmutableArray<Attachment> _teamItems = [];
    private string _teamReport = "";
    public string TeamReport => _teamReport;
    public bool HasTeam => _teamReport.Length > 0;

    private Reference[] TeamReferences(FaDocument document)
    {
        var classes = _profile!.Files.Where(f => f.Extension == ".mbch").Select(f => new GameEntry(f)).ToList();
        DuplicateResolver.ResolvePaths(classes);
        var options = new List<Reference>();
        foreach (var block in document.Tokens.OfType<FaBlockToken>())
        {
            string prefix = block.Key.Equals("Classes", StringComparison.OrdinalIgnoreCase) ? "class" :
                block.Key.StartsWith("SubclassesForClass", StringComparison.OrdinalIgnoreCase) ? "subclass" : "";
            if (prefix == "") continue;
            foreach (var line in block.Children.OfType<FaKeyValueToken>())
            {
                if (!line.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || !int.TryParse(line.Key.AsSpan(prefix.Length), out _)) continue;
                string alias = line.Value.Trim();
                string label = $"{block.Key} / {line.Key} · {alias}";
                var file = AssetReferences.FindEntry(classes.Where(c => !c.IsShadowed), new("mbch", alias))?.File;
                if (file == null || file.IsUnavailable)
                {
                    options.Add(new(label, "", "", new("Unresolved class", "", "", "")));
                    continue;
                }
                var fields = file.Document.FindBlock("ClassInfo")?.Children ?? file.Document.Tokens;
                string Get(string key) => FaDocument.FindEffective(fields, key, true)?.Value.Trim() ?? "";
                string player = Get("model");
                string icon = Get("uiglobal");
                options.Add(new(label, player.Length == 0 ? "" : PlayerPath(player), Get("skin"),
                    new(file.EntryPath, Get("saber1"), Get("saber2"), icon.Length > 0 ? icon : Get("uishader"))));
            }
        }
        return [.. options];
    }

    private void UpdateTeam(Reference? choice)
    {
        _teamItems = [];
        _teamReport = "";
        if (choice?.Team is { } slot && (_snapshot ?? _profile) is { } profile)
        {
            var report = new List<string> { $"{choice.Label} · {slot.Source}" };
            if (choice.Path == "") report.Add("No player model resolved.");
            else
            {
                report.Add(AssetReferences.FindSource(profile, new("modelPath", choice.Path)) == null
                    ? $"Missing player {choice.Path}" : choice.Path);
                var skin = ResolveSkin(choice);
                string dir = choice.Path[..(choice.Path.LastIndexOf('/') + 1)];
                report.Add(skin == SkinResolver.Automatic ? "Automatic skin · default, then embedded if absent" :
                    skin.Split('|').Any(p => AssetReferences.FindSource(profile, new("skin", p)) == null)
                        ? $"Missing skin {skin}" : skin);
                string part = skin == SkinResolver.Automatic ? "default" : PlayerImages.SkinName(skin.Split('|')[0]);
                string[] names = slot.Icon == "" ? [dir + "icon_" + part, dir + "mb2_icon_" + part] : [slot.Icon];
                string? icon = names.FirstOrDefault(p => ResolveTexture(profile, p) != null || profile.Shaders.ResolveReference(p, Target) != null);
                report.Add(icon == null ? $"Missing portrait {string.Join(" or ", names)}" :
                    $"Portrait{(slot.Icon.Length == 0 ? " (profile fallback)" : "")} · {icon}");
                Equip(slot.Primary, false);
                Equip(slot.Secondary, true);
            }
            _teamReport = string.Join(Environment.NewLine, report);

            void Equip(string name, bool left)
            {
                if (name.Length == 0 || name.Equals("none", StringComparison.OrdinalIgnoreCase)) return;
                var saber = AssetReferences.FindEntry(_sabers, new("saber", name));
                if (saber == null || ReadReferences(saber, false, out var blades).FirstOrDefault() is not { } hilt)
                {
                    report.Add($"Unresolved saber {name}");
                    return;
                }
                string hand = left ? "Left hand" : "Right hand";
                report.Add($"{hand} · {name} · {hilt.Path}");
                _teamItems = _teamItems.Add(new(left ? -3 : -2, 0, hand, hilt.Path) { Skin = ResolveSkin(hilt), Blades = blades });
            }
        }
        this.RaisePropertyChanged(nameof(TeamReport));
        this.RaisePropertyChanged(nameof(HasTeam));
    }
}
