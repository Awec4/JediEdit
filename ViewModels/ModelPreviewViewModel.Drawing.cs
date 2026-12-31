using System;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Models.Game;
using JediEdit.Rendering;
using JediEdit.Services.Preview;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed partial class ModelPreviewViewModel
{
    private bool _whiteTextures;
    public bool WhiteTextures { get => _whiteTextures; set => this.RaiseAndSetIfChanged(ref _whiteTextures, value); }
    private bool _twoSided;
    public bool TwoSided { get => _twoSided; set => this.RaiseAndSetIfChanged(ref _twoSided, value); }
    private bool _showCracks;
    public bool ShowCracks { get => _showCracks; set { this.RaiseAndSetIfChanged(ref _showCracks, value); RefreshDiagnostics(); } }
    private bool _showWeights;
    public bool ShowWeights
    {
        get => _showWeights;
        set
        {
            this.RaiseAndSetIfChanged(ref _showWeights, value);
            this.RaisePropertyChanged(nameof(Weights));
            this.RaisePropertyChanged(nameof(HeatBone));
        }
    }
    private bool _heatMap;
    public bool HeatMap
    {
        get => _heatMap;
        set { this.RaiseAndSetIfChanged(ref _heatMap, value); this.RaisePropertyChanged(nameof(HeatBone)); }
    }
    internal int HeatBone => ShowWeights && HeatMap && SelectedNode is { Kind: ModelPart.Bone } node ? node.Index : -1;
    private bool _compensate;
    public bool Compensate { get => _compensate; set => this.RaiseAndSetIfChanged(ref _compensate, value); }
    private bool _nearest;
    public bool Nearest { get => _nearest; set => this.RaiseAndSetIfChanged(ref _nearest, value); }
    private int _glow, _blend, _picmip, _background;
    private double _threshold = .25, _fov = 45;
    public string[] GlowModes { get; } = ["Soft glow", "Glow off", "Sharp glow", "Raw glow mask"];
    public string[] BlendModes { get; } = ["Authored blend", "Opaque", "Alpha blend", "Additive"];
    public string[] Backgrounds { get; } = ["Midnight", "Black", "Grey", "White", "Green"];
    public string[] MipLevels { get; } = ["Picmip 0", "Picmip 1", "Picmip 2", "Picmip 3"];
    public int GlowMode { get => _glow; set { if (value >= 0) this.RaiseAndSetIfChanged(ref _glow, value); } }
    public int BlendMode { get => _blend; set { if (value >= 0) this.RaiseAndSetIfChanged(ref _blend, value); } }
    public int Picmip { get => _picmip; set { if (value >= 0) this.RaiseAndSetIfChanged(ref _picmip, value); } }
    public int BackgroundIndex { get => _background; set { if (value >= 0) this.RaiseAndSetIfChanged(ref _background, value); } }
    public double Fov { get => _fov; set => this.RaiseAndSetIfChanged(ref _fov, Math.Clamp(value, 10, 90)); }
    public double Threshold { get => _threshold; set => this.RaiseAndSetIfChanged(ref _threshold, Math.Clamp(value, 0, 1)); }
    internal PreviewDrawing Drawing => new((GlowDisplay)GlowMode, Compensate, Nearest, Picmip,
        (Rendering.BlendDisplay)BlendMode, WhiteTextures);
    internal Vector4 Background => BackgroundIndex switch
    {
        1 => new(0, 0, 0, 1), 2 => new(.4f, .4f, .4f, 1), 3 => Vector4.One,
        4 => new(0, .8f, 0, 1), _ => new(.045f, .065f, .105f, 1)
    };

    private TriangleAtlas? _atlas;
    public TriangleAtlas? Atlas
    {
        get => _atlas;
        internal set
        {
            this.RaiseAndSetIfChanged(ref _atlas, value);
            this.RaisePropertyChanged(nameof(Weights));
        }
    }

    public string Weights
    {
        get
        {
            if (!ShowWeights || Preview?.GlmMesh is not { } mesh ||
                SelectedNode is not { Kind: ModelPart.Surface } node) return "";
            var surface = mesh.Surfaces[node.Index];
            var range = Preview.Surfaces.FirstOrDefault(s => s.Index == node.Index);
            var indices = Atlas is { } pick && range.Count > 0
                ? surface.Indices.Skip(pick.First - range.First).Take(3)
                : Enumerable.Range(0, surface.Weights.Length);
            return string.Join(Environment.NewLine, indices.Select(i => $"V{i} · " +
                string.Join(" / ", surface.Weights[i].Select(w => $"bone {w.BoneIndex} {w.Weight:P1}"))));
        }
    }

    internal MeshCheck[] Checks { get; private set; } = [];
    public string EdgeReport => string.Join(Environment.NewLine, Checks.AsEnumerable());
    internal Task EdgeCheck { get; private set; } = Task.CompletedTask;
    private void RefreshDiagnostics() => EdgeCheck = CheckEdgesAsync();

    private async Task CheckEdgesAsync()
    {
        var scene = Preview;
        Checks = [];
        this.RaisePropertyChanged(nameof(EdgeReport));
        this.RaisePropertyChanged(nameof(OverrideSummary));
        if (!ShowCracks || scene == null) return;
        try
        {
            var checks = await Task.Run(scene.CheckEdges);
            if (!ReferenceEquals(Preview, scene) || !ShowCracks) return;
            Checks = checks;
            this.RaisePropertyChanged(nameof(EdgeReport));
        }
        catch (Exception ex)
        {
            if (ReferenceEquals(Preview, scene) && ShowCracks) Status = $"Cannot check edges. {ex.Message}";
        }
    }

    private ImmutableHashSet<int> _overrideIndices = [];
    public bool CanApplyShader => _entry?.File.IsMaterialFile == true;
    public string OverrideSummary => _overrideIndices.Count == 0 ? "" :
        $"Previewing {_entry?.BlockPath} on surfaces {string.Join(", ", _overrideIndices.Order())}";

    public void ApplyShader()
    {
        if (!CanApplyShader || SelectedNode is not { Kind: ModelPart.Surface } node || CurrentScene == null) return;
        _overrideIndices = _overrideIndices.Add(node.Index);
        Loading = LoadMaterialsAsync(CurrentScene);
    }
    public void ClearShader()
    {
        _overrideIndices = [];
        if (CurrentScene is { } scene) Loading = LoadMaterialsAsync(scene);
    }
    public void ReloadTextures()
    {
        if (Preview == null || _displayProfile == null || CurrentScene is not { } scene) return;
        ModelMaterialResolver.Invalidate(Preview, _displayProfile.Textures);
        Loading = LoadMaterialsAsync(scene);
    }

    private Task<ModelPreviewScene> PrepareModelAsync(ModelPreviewScene scene, GameProfile profile,
        CancellationToken token, GameRenderer target)
    {
        var shader = _overrideIndices.Count > 0 && CanApplyShader && _entry?.ResolveBlock() is { } block
            ? MaterialCompiler.Compile(block, true, target) : null;
        if (shader?.Passes.Count == 0)
        {
            scene = scene with { Warnings = $"No drawable stages in {shader.Name}. " + scene.Warnings };
            shader = null;
        }
        return ModelMaterialResolver.PrepareAsync(scene, profile, token, target, _overrideIndices, shader);
    }
}
