using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using JediEdit.Models.Game;
using JediEdit.Rendering;
using JediEdit.Services.Preview;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed partial class ModelPreviewViewModel
{
    private bool _wireframe;
    public bool Wireframe { get => _wireframe; set => this.RaiseAndSetIfChanged(ref _wireframe, value); }
    private bool _normals;
    public bool Normals { get => _normals; set => this.RaiseAndSetIfChanged(ref _normals, value); }
    private bool _indices;
    public bool Indices { get => _indices; set => this.RaiseAndSetIfChanged(ref _indices, value); }
    private bool _tagTriangles;
    public bool TagTriangles { get => _tagTriangles; set => this.RaiseAndSetIfChanged(ref _tagTriangles, value); }
    private bool _measurements;
    public bool Measurements { get => _measurements; set => this.RaiseAndSetIfChanged(ref _measurements, value); }
    private bool _snapFloor;
    public bool SnapFloor { get => _snapFloor; set => this.RaiseAndSetIfChanged(ref _snapFloor, value); }
    public bool ShowAnimationTools => string.IsNullOrWhiteSpace(Path) || CanValidate;
    private ImmutableDictionary<int, bool> _visibility = ImmutableDictionary<int, bool>.Empty;
    private string _animation = "", _validAnimation = "", _glaPath = "";
    private string _head = "", _torso = "", _lower = "", _skinReport = "";
    private string? _recent;
    private readonly List<string> _history = [];
    public string[] Recent => _history.ToArray();
    public string? RecentModel
    {
        get => _recent;
        set
        {
            if (value == null) return;
            this.RaiseAndSetIfChanged(ref _recent, value);
            Path = value;
        }
    }

    public string HeadSkin { get => _head; set => this.RaiseAndSetIfChanged(ref _head, value ?? ""); }
    public string TorsoSkin { get => _torso; set => this.RaiseAndSetIfChanged(ref _torso, value ?? ""); }
    public string LowerSkin { get => _lower; set => this.RaiseAndSetIfChanged(ref _lower, value ?? ""); }
    public string SkinReport { get => _skinReport; private set => this.RaiseAndSetIfChanged(ref _skinReport, value); }
    private string _parts = "";
    private string EffectiveSkin => _parts.Length == 0 ? Skin : _parts;

    public void ApplyParts()
    {
        _parts = string.Join("|", new[] { HeadSkin, TorsoSkin, LowerSkin }.Select(s => s.Trim()).Where(s => s.Length > 0));
        Loading = LoadAsync(true);
    }

    public void ResetAppearance()
    {
        HeadSkin = TorsoSkin = LowerSkin = _parts = SkinReport = "";
        ResetSkin();
        ResetVisibility();
    }

    public string GlaPath { get => _glaPath; set => this.RaiseAndSetIfChanged(ref _glaPath, value ?? ""); }
    public void ApplyAnimation()
    {
        _animation = GlaPath.Trim();
        if (CanValidate) Loading = LoadAsync(true);
    }

    public void RestoreAnimation()
    {
        GlaPath = "";
        ApplyAnimation();
    }

    private void ResetModelTools()
    {
        _visibility = ImmutableDictionary<int, bool>.Empty;
        _overrideIndices = [];
        PackageReport = "";
        ClearTracks();
        HeadSkin = TorsoSkin = LowerSkin = _parts = SkinReport = "";
        if (CanValidate) GlaPath = _validAnimation = _animation = "";
        ClearSplit();
        Socket = MountedPath = "";
        ClearAttachments();
    }

    private void UpdateModelTools()
    {
        if (Preview?.Items.IsEmpty != false) GripReport = "";
        this.RaisePropertyChanged(nameof(TestClips));
        this.RaisePropertyChanged(nameof(ShowAnimationTools));
        PrimaryTrack.Configure(Preview?.Clips ?? []);
        SecondaryTrack.Configure(Preview?.Clips ?? []);
        RefreshDiagnostics();
        if (Preview?.ModelPath is { } path && _history.FirstOrDefault() != path)
        {
            _history.Remove(path);
            _history.Insert(0, path);
            if (_history.Count > 10) _history.RemoveAt(10);
            this.RaisePropertyChanged(nameof(Recent));
            this.RaiseAndSetIfChanged(ref _recent, path, nameof(RecentModel));
        }
        if (Split is { } split && (Preview?.Glm == null || !Preview.Clips.Contains(split.Clip)
            || split.Bone >= Preview.Glm.Skeleton.Bones.Length)) ClearSplit();
        this.RaisePropertyChanged(nameof(ItemClips));
        this.RaisePropertyChanged(nameof(ClipNames));
        this.RaisePropertyChanged(nameof(Mounts));
        this.RaisePropertyChanged(nameof(Mappings));
    }

    public string Mappings => Preview?.Skin is { } skin ? string.Join(Environment.NewLine,
        skin.Mappings.Select(m => $"{m.Key} → {m.Value}")) : "";

    public async Task ValidateSkinAsync() => await CheckSkinsAsync(false);
    public async Task ValidateSkinsAsync() => await CheckSkinsAsync(true);

    private async Task CheckSkinsAsync(bool all)
    {
        if (_displayProfile is not { } profile || Preview is not { } scene) return;
        try { await CheckSkinsAsync(all, profile, scene); }
        catch (Exception ex) when (IsPreviewError(ex))
        {
            if (SameModel(scene)) SkinReport = $"Cannot check skins. {ex.Message}";
        }
    }

    private async Task CheckSkinsAsync(bool all, GameProfile profile, ModelPreviewScene scene)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var node in AllNodes().Where(n => n.Kind == ModelPart.Surface))
        {
            names.Add(node.Name);
            if (scene.GlmMesh is { } mesh) names.Add(mesh.Surfaces[node.Index].SkinName);
            else if (node.Name.Length > 2 && node.Name[^2] == '_' && char.IsAsciiDigit(node.Name[^1]))
                names.Add(node.Name[..^2]);
        }
        var model = Path.Replace('\\', '/');
        var folder = model[..(model.LastIndexOf('/') + 1)];
        var paths = all ? profile.Assets.SkinsIn(folder)
            .Concat(EffectiveSkin.Split('|')).Distinct(StringComparer.OrdinalIgnoreCase) : [EffectiveSkin];
        var assets = new AssetResolver(profile);
        var target = Target;
        var issues = new List<string>();
        int count = 0;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in paths)
        {
            var skin = await Task.Run(() => SkinResolver.Load(assets, model, path));
            if (!SameModel(scene) || _displayProfile != profile) return;
            if (all && path == SkinResolver.Automatic && skin.Path == null && skin.Warning == null) continue;
            if (!seen.Add(skin.Path ?? path)) continue;
            count++;
            if (skin.Warning != null) issues.Add(skin.Warning);
            foreach (var (name, shader) in skin.Mappings)
            {
                if (!names.Contains(name)) issues.Add($"{path} · unknown surface {name}");
                if (!SkinResolver.IsHidden(shader) && ModelMaterialResolver.Find(profile, shader, target) == null
                    && ResolveTexture(profile, shader) == null) issues.Add($"{path} · missing material {shader} on {name}");
            }
        }
        SkinReport = $"{count} skin selections · {issues.Count} issues · {target}" +
            string.Concat(issues.Take(100).Select(s => Environment.NewLine + s));
    }

    public void ResetVisibility()
    {
        _visibility = _visibility.Clear();
        Loading = LoadAsync(true);
    }

    public void ToggleSurface()
    {
        if (SelectedNode is not { Kind: ModelPart.Surface } node || Preview == null) return;
        _visibility = _visibility.SetItem(node.Index, !Preview.Surfaces.Any(s => s.Index == node.Index));
        Loading = LoadAsync(true);
    }

    public void SuppressBranch() => ChangeBranch(false);
    public void IsolateBranch() => ChangeBranch(true);
    private void ChangeBranch(bool isolate)
    {
        if (SelectedNode is not { Kind: ModelPart.Surface } node) return;
        var change = _visibility.ToBuilder();
        if (isolate)
            foreach (var other in AllNodes().Where(n => n.Kind == ModelPart.Surface)) change[other.Index] = false;
        var stack = new Stack<ModelNode>();
        stack.Push(node);
        while (stack.TryPop(out var item))
        {
            if (item.Kind == ModelPart.Surface) change[item.Index] = isolate;
            foreach (var child in item.Children) stack.Push(child);
        }
        _visibility = change.ToImmutable();
        Loading = LoadAsync(true);
    }

    public void ShowDefaultOff() => ChangeOff(true);
    public void HideDefaultOff() => ChangeOff(false);
    public void ResetDefaultOff() => ChangeOff(null);
    private void ChangeOff(bool? show)
    {
        if (Preview?.GlmMesh is not { } mesh) return;
        for (int i = 0; i < mesh.Surfaces.Length; i++)
            if (!mesh.Surfaces[i].IsBolt && !mesh.Surfaces[i].VisibleByDefault)
                _visibility = show.HasValue ? _visibility.SetItem(i, show.Value) : _visibility.Remove(i);
        Loading = LoadAsync(true);
    }

    private static AssetSource? ResolveTexture(GameProfile profile, string path)
    {
        if (path.StartsWith('$')) return null;
        try { return profile.Textures.Resolve(path); }
        catch (Exception ex) when (ex is IOException or ArgumentException or InvalidDataException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private ModelSurface? _pickedItem;
    public string SurfaceDetails
    {
        get
        {
            if (Preview == null) return "";
            ModelSurface surface;
            string info;
            if (SelectedNode is { Kind: ModelPart.Surface } node)
            {
                surface = Preview.Surfaces.FirstOrDefault(s => s.Index == node.Index);
                string name = Preview.GlmMesh?.Surfaces[node.Index].SkinName ?? node.Name;
                string mapping = Preview.Skin?.Resolve(name, "embedded", Preview.Md3 != null) ?? "embedded";
                info = $"{node.Label} · skin {mapping}";
                if (surface.Count == 0) return info + " · hidden or absent";
            }
            else if (_pickedItem is { } item && SelectedAttachment?.Id == item.Owner)
            {
                surface = item;
                info = $"{SelectedAttachment.Path} · {item.Name} · automatic skin";
            }
            else return "";
            foreach (var batch in Preview.Batches.Span)
                if (batch.First == surface.First && batch.Owner == surface.Owner)
                    return $"{info} · {surface.Shader} · {batch.Material.SourceDetails}";
            return $"{info} · {surface.Shader}";
        }
    }

    internal void PickItem(ModelSurface surface)
    {
        SelectedNode = null;
        ItemIndex = surface.Owner == -1 ? Attachments.Length + 1 :
            Array.FindIndex(Attachments.ToArray(), item => item.Id == surface.Owner) + 1;
        _pickedItem = surface;
        this.RaisePropertyChanged(nameof(SurfaceDetails));
    }

    internal void PickSurface(int index)
    {
        Search = "";
        ItemIndex = 0;
        SelectedNode = AllNodes().FirstOrDefault(n => n.Kind == ModelPart.Surface && n.Index == index);
    }

    public sealed record SplitPose(int Bone, AnimationClip Clip);
    private SplitPose? _split;
    private ClipComparison? _referenceClip;
    public string ReferenceSummary => _referenceClip?.ToString() ?? "No pinned clip";
    private string _candidateSummary = "";
    public string CandidateSummary
    {
        get => _candidateSummary;
        private set => this.RaiseAndSetIfChanged(ref _candidateSummary, value);
    }

    public void ClearClipComparison()
    {
        _referenceClip = null;
        this.RaisePropertyChanged(nameof(ReferenceSummary));
        CandidateSummary = ComparisonText = "";
    }

    private string _comparisonText = "";
    public string ComparisonText
    {
        get => _comparisonText;
        private set => this.RaiseAndSetIfChanged(ref _comparisonText, value);
    }

    internal ClipComparison? CurrentComparison() => Preview?.Glm is { } glm &&
        Preview.Clips.FirstOrDefault(c => c.Name == SecondaryClip) is { } clip ? new(glm.Skeleton, clip) : null;

    public void PinClip()
    {
        _referenceClip = CurrentComparison();
        this.RaisePropertyChanged(nameof(ReferenceSummary));
        CandidateSummary = "";
        ComparisonText = _referenceClip == null ? "Select a secondary animation." : "";
    }

    public void CompareClip()
    {
        var second = CurrentComparison();
        CandidateSummary = second?.ToString() ?? "";
        ComparisonText = _referenceClip != null && second != null
            ? _referenceClip.Compare(second) : "Pin a clip and select an animation.";
    }

    private string _secondaryClip = "";
    public SplitPose? Split { get => _split; private set => this.RaiseAndSetIfChanged(ref _split, value); }
    public string[] ClipNames => Preview?.Clips.Select(c => c.Name).ToArray() ?? [];
    public string SecondaryClip { get => _secondaryClip; set => this.RaiseAndSetIfChanged(ref _secondaryClip, value ?? ""); }
    public void SplitHere()
    {
        if (SelectedNode is { Kind: ModelPart.Bone } node && Preview?.Glm != null &&
            Preview.Clips.FirstOrDefault(c => c.Name == SecondaryClip) is { } clip) Split = new(node.Index, clip);
        else Status = "Select a start bone and secondary clip.";
    }

    public void ClearSplit() => Split = null;
}
