using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Rendering;
using JediEdit.Services.Preview;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed partial class ModelPreviewViewModel
{
    private int _level;
    private string _search = "";
    private ModelNode[] _roots = [];
    private ModelNode? _selectedNode;
    private CancellationTokenSource? _validation;
    public bool CanValidate => Path.EndsWith(".glm", StringComparison.OrdinalIgnoreCase);
    public string[] Levels { get; private set; } = [];
    public bool CanSwitchLevel => Preview?.GlmMesh is { LodCount: > 1 } && Preview.ModelPath == Path;
    public int Level
    {
        get => Levels.Length == 0 ? -1 : _level;
        set
        {
            if (!CanSwitchLevel || value == _level || (uint)value >= Preview!.GlmMesh!.LodCount) return;
            this.RaiseAndSetIfChanged(ref _level, value);
            Loading = LoadAsync(preservePose: true);
        }
    }

    public bool IsTagSelected => SelectedNode?.Kind == ModelPart.Tag;
    public string TagDetails => SelectedNode is { Kind: ModelPart.Tag } node ? Preview?.TagFrames(node.Name) ?? "" : "";

    public ModelNode? SelectedNode
    {
        get => _selectedNode;
        set
        {
            Atlas = null;
            _pickedItem = null;
            this.RaiseAndSetIfChanged(ref _selectedNode, value);
            this.RaisePropertyChanged(nameof(IsTagSelected));
            this.RaisePropertyChanged(nameof(TagDetails));
            this.RaisePropertyChanged(nameof(SurfaceDetails));
            this.RaisePropertyChanged(nameof(Weights));
            this.RaisePropertyChanged(nameof(HeatBone));
        }
    }

    public string Search
    {
        get => _search;
        set
        {
            if (value == _search) return;
            this.RaiseAndSetIfChanged(ref _search, value);
            SelectedNode = null;
            this.RaisePropertyChanged(nameof(Nodes));
        }
    }

    private IEnumerable<ModelNode> AllNodes()
    {
        var pending = new Stack<ModelNode>(_roots.Reverse());
        while (pending.TryPop(out var node))
        {
            yield return node;
            for (int i = node.Children.Count - 1; i >= 0; i--) pending.Push(node.Children[i]);
        }
    }

    public ModelNode[] Nodes => string.IsNullOrWhiteSpace(Search) ? _roots : AllNodes()
        .Where(n => n.Label.Contains(Search.Trim(), StringComparison.OrdinalIgnoreCase) ||
            n.Details.Contains(Search.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();

    private bool SameModel(ModelPreviewScene? scene) => Preview != null && scene != null &&
        scene.ModelPath == Preview.ModelPath && ReferenceEquals(scene.GlmMesh, Preview.GlmMesh) &&
        ReferenceEquals(scene.Md3, Preview.Md3) && ReferenceEquals(scene.Skin, Preview.Skin);

    private void UpdateInspection(ModelPreviewScene? previous)
    {
        var selected = previous?.ModelPath == Preview?.ModelPath ? SelectedNode : null;
        var atlas = Atlas;
        var range = previous?.Surfaces.FirstOrDefault(s => s.Index == selected?.Index);
        _roots = Preview?.Inspect() ?? [];
        if (!SameModel(previous)) PackageReport = SkinReport = Proportions = "";
        UpdateModelTools();
        _level = Preview?.GlmMesh?.Level ?? 0;
        int count = Preview?.GlmMesh?.LodCount ?? 0;
        if (Levels.Length != count)
        {
            Levels = Enumerable.Range(0, count).Select(i => $"LOD {i}").ToArray();
            this.RaisePropertyChanged(nameof(Levels));
        }
        this.RaisePropertyChanged(nameof(Level));
        this.RaisePropertyChanged(nameof(CanSwitchLevel));
        this.RaisePropertyChanged(nameof(Nodes));
        SelectedNode = selected == null ? null : AllNodes().FirstOrDefault(n =>
            n.Kind == selected.Kind && n.Index == selected.Index && n.Label == selected.Label);
        if (atlas != null && SelectedNode is { Kind: ModelPart.Surface } node && range is { Count: > 0 } old &&
            Preview is { } current && current.GlmMesh?.Level == previous?.GlmMesh?.Level)
        {
            var next = current.Surfaces.FirstOrDefault(s => s.Index == node.Index);
            int offset = atlas.First - old.First;
            if (offset >= 0 && offset + 3 <= next.Count) Atlas = current.Atlas(next.First + offset, TimeSpan.Zero);
        }
    }

    public async Task ValidateModelAsync()
    {
        if (!CanValidate || _profile == null) return;
        var profile = _displayProfile ?? _snapshot ?? _profile;
        var path = Path;
        _validation?.Cancel();
        using var request = new CancellationTokenSource();
        _validation = request;
        Status = "Validating model…";
        try
        {
            var result = await Task.Run(() => ModelValidation.Check(new AssetResolver(profile), path, request.Token),
                request.Token);
            if (!request.IsCancellationRequested) Status = result.Summary;
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException
            or UnauthorizedAccessException or NotSupportedException or OverflowException)
        {
            if (!request.IsCancellationRequested) Status = ex.Message;
        }
        finally
        {
            if (_validation == request) _validation = null;
        }
    }
}
