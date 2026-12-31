using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using JediEdit.Rendering;
using JediEdit.Services.Preview;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed partial class ModelPreviewViewModel
{
    private string _packageReport = "";
    public string PackageReport { get => _packageReport; private set => this.RaiseAndSetIfChanged(ref _packageReport, value); }

    public async Task InspectPackageAsync()
    {
        if (Preview is not { GlmMesh: { } mesh } scene || _displayProfile is not { } profile) return;
        PackageReport = "Checking player package…";
        try
        {
            string path = Path.Replace('\\', '/');
            string dir = path[..(path.LastIndexOf('/') + 1)];
            var assets = new AssetResolver(profile);
            var target = Target;
            var report = new List<string> { $"{path} · LOD {mesh.Level} · {mesh.BoneCount} bones · {target}" };
            foreach (var bolt in new[] { "*l_hand", "*r_hand" })
            {
                var hand = mesh.Surfaces.FirstOrDefault(s => s.IsBolt && s.Name.Equals(bolt, StringComparison.OrdinalIgnoreCase));
                report.Add(hand != null && VehiclePose.Bolt(hand, scene.InitialBones) != null ? bolt : $"Missing or invalid {bolt}");
            }
            var choices = new[] { SkinResolver.Embedded, SkinResolver.Automatic, EffectiveSkin }
                .Concat(profile.Assets.SkinsIn(dir))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var embedded = mesh.Surfaces.Where(s => s.VisibleByDefault && !s.IsBolt).Select(s => s.SkinName)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var source = assets.Resolve(mesh.GlaPath);
            report.Add($"GLA {mesh.GlaPath} · {source?.ArchivePath ?? source?.LoosePath ?? "missing"}");
            if (scene.Skeleton == null) report.Add(scene.Warnings);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string choice in choices)
            {
                var skin = await Task.Run(() => SkinResolver.Load(assets, path, choice));
                if (!SameModel(scene)) return;
                if (choice == SkinResolver.Automatic && skin.Path == null && skin.Warning == null) continue;
                if (!seen.Add(skin.Path ?? choice)) continue;
                report.Add($"\n{choice} · {skin.Path ?? "embedded"}");
                if (skin.Warning != null) report.Add(skin.Warning);
                var visible = mesh.Surfaces.Where(s => !s.Indices.IsEmpty && skin.IsVisible(s)).ToArray();
                report.Add($"Visible · {string.Join(", ", visible.Select(s => s.Name))}");
                var hidden = embedded.Except(visible.Select(s => s.SkinName), StringComparer.OrdinalIgnoreCase).ToArray();
                if (hidden.Length > 0) report.Add($"Hidden vs embedded · {string.Join(", ", hidden)}");
                foreach (var group in visible.GroupBy(s => s.SkinName.Split('_')[0], StringComparer.OrdinalIgnoreCase))
                    if (group.Count() > 1) report.Add($"Possible overlap by name · {string.Join(", ", group.Select(s => s.Name))}");
                if (skin.Path != null && PlayerReport.MissingPortrait(profile, dir, skin.Path) is { } portrait)
                    report.Add($"Missing portrait {portrait}");
                foreach (var surface in visible)
                {
                    var shader = skin.Resolve(surface.SkinName, surface.Shader, false);
                    foreach (var texture in PlayerReport.MissingTextures(profile, shader, target))
                        report.Add($"{surface.Name} · missing texture {texture}");
                }
            }
            PackageReport = string.Join(Environment.NewLine, report);
        }
        catch (Exception ex) when (IsPreviewError(ex))
        {
            if (SameModel(scene)) PackageReport = $"Cannot check package. {ex.Message}";
        }
    }
}
