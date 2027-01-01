using System;
using System.Globalization;
using System.Linq;
using System.Numerics;
using JediEdit.Models.Preview;
using JediEdit.Rendering;
using JediEdit.Services.Preview;
using ReactiveUI;

namespace JediEdit.ViewModels;

internal sealed class VertexEditorViewModel : ViewModelBase
{
    private readonly GlmPositionEdit _edit;
    private readonly GlaAnimation? _animation;
    private readonly Action<byte[]> _stage;
    private int[] _surfaces = [];
    private int _surface;
    private int _frame = -1;
    private string _indices = "";
    private string _message = "";

    internal VertexEditorViewModel(GlmPositionEdit edit, GlaAnimation? animation, string? warning, Action<byte[]> stage)
    {
        _edit = edit;
        _animation = animation;
        _stage = stage;
        Warning = warning;
        Levels = Enumerable.Range(0, edit.Mesh.LodCount).Select(i => $"LOD {i}").ToArray();
        LoadSurfaces();
    }

    public string? Warning { get; }
    public string[] Levels { get; }
    public string[] Surfaces { get; private set; } = [];
    public ModelPreviewScene? Preview { get; private set; }
    public bool HasChanges => _edit.Changed;
    public string Normal { get; set; } = "";
    public string Uv { get; set; } = "";
    public string Weights { get; set; } = "";
    public string[] Palette { get; private set; } = [];
    private int _selectedBone;
    public int SelectedBone
    {
        get => _selectedBone;
        set
        {
            this.RaiseAndSetIfChanged(ref _selectedBone, value);
            this.RaisePropertyChanged(nameof(HeatBone));
        }
    }
    public int HeatBone => Surface >= 0 && SelectedBone > 0 && SelectedBone < Palette.Length
        ? _edit.Mesh.Surfaces[_surfaces[Surface]].BoneReferences[SelectedBone - 1] : -1;
    public string Message
    {
        get => _message;
        set => this.RaiseAndSetIfChanged(ref _message, value);
    }

    public int Level
    {
        get => _edit.Mesh.Level;
        set
        {
            if (value < 0 || value == Level || HasChanges) return;
            _edit.SelectLevel(value);
            this.RaisePropertyChanged();
            LoadSurfaces();
        }
    }

    public int Surface
    {
        get => _surface;
        set
        {
            if ((uint)value >= _surfaces.Length || value == _surface) return;
            this.RaiseAndSetIfChanged(ref _surface, value);
            Indices = "0";
            Refresh();
        }
    }

    public decimal LastFrame => (_animation?.FrameCount ?? 0) - 1;
    public decimal? Frame
    {
        get => _frame;
        set
        {
            if (value is not decimal frame || frame < -1 || frame > LastFrame || frame == _frame) return;
            _frame = (int)frame;
            this.RaisePropertyChanged();
            Refresh();
        }
    }

    public string Indices
    {
        get => _indices;
        set => this.RaiseAndSetIfChanged(ref _indices, value);
    }

    private void LoadSurfaces()
    {
        var mesh = _edit.Mesh;
        _surfaces = Enumerable.Range(0, mesh.Surfaces.Length)
            .Where(i => !mesh.Surfaces[i].IsBolt && mesh.Surfaces[i].Vertices.Length > 0).ToArray();
        Surfaces = _surfaces.Select(i => $"#{i} {mesh.Surfaces[i].Name} · 0–{mesh.Surfaces[i].Vertices.Length - 1}").ToArray();
        _surface = _surfaces.Length == 0 ? -1 : 0;
        this.RaisePropertyChanged(nameof(Surfaces));
        this.RaisePropertyChanged(nameof(Surface));
        Indices = _surface < 0 ? "" : "0";
        Refresh();
    }

    internal void Pick(int first)
    {
        if (Preview == null) return;
        foreach (var range in Preview.Surfaces)
        {
            int offset = first - range.First;
            if (offset < 0 || offset > range.Count - 3) continue;
            Surface = Array.IndexOf(_surfaces, range.Index);
            Indices = string.Join(", ", range.Indices.AsSpan(offset, 3).ToArray());
            Refresh();
            return;
        }
    }

    private int[] Selection()
    {
        if (Surface < 0) throw new InvalidOperationException("No editable mesh in this level.");
        var vertices = _edit.Mesh.Surfaces[_surfaces[Surface]].Vertices;
        return Indices.Split(',').Select(part => int.TryParse(part, out int i) && (uint)i < vertices.Length
            ? i : throw new InvalidOperationException($"Enter comma-separated indices from 0 to {vertices.Length - 1}."))
            .Distinct().ToArray();
    }

    internal void Refresh()
    {
        int[] selected = [];
        string? error = null;
        try { selected = Selection(); }
        catch (InvalidOperationException ex) { error = ex.Message; }
        var bones = _frame < 0 ? null : _animation!.SkinMatrices(_frame);
        int index = Surface < 0 ? -1 : _surfaces[Surface];
        Preview = index < 0 ? null : ModelPreviewScene.CreatePositionPreview(_edit.Mesh, bones, index, selected);
        this.RaisePropertyChanged(nameof(Preview));
        this.RaisePropertyChanged(nameof(HasChanges));
        if (error != null) { Message = error; return; }
        var surface = _edit.Mesh.Surfaces[index];
        int first = selected[0];
        var normal = surface.Vertices[first].Normal;
        var uv = surface.TextureCoordinates[first];
        Normal = FormattableString.Invariant($"{normal.X:R} {normal.Y:R} {normal.Z:R}");
        Uv = FormattableString.Invariant($"{uv.X:R} {uv.Y:R}");
        Weights = string.Join(" ", surface.Weights[first].Select(w =>
            FormattableString.Invariant($"{w.BoneIndex}={w.Weight:R}")));
        this.RaisePropertyChanged(nameof(Normal));
        this.RaisePropertyChanged(nameof(Uv));
        this.RaisePropertyChanged(nameof(Weights));
        string[] palette = ["No heat map", .. surface.BoneReferences.Take(32)
            .Select(b => $"Bone {b} {_animation?.Bones[b].Name}".TrimEnd())];
        if (!Palette.SequenceEqual(palette))
        {
            Palette = palette;
            this.RaisePropertyChanged(nameof(Palette));
            SelectedBone = 0;
        }
        var position = bones == null ? surface.Vertices[first].Position : SkeletalPose.Skin(surface, first, bones).Position;
        Message = $"{selected.Length} selected · #{first} at ({position.X:G6}, {position.Y:G6}, {position.Z:G6})" +
            (selected.Length > 64 ? " · First 64 labels shown" : "");
    }

    internal void Move(Vector3 offset)
    {
        var selected = Selection();
        _edit.Move(_surfaces[Surface], selected, offset);
        Refresh();
    }

    internal void Reset()
    {
        _edit.Reset();
        Refresh();
    }

    private static float Number(string text) =>
        float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) && float.IsFinite(value)
            ? value : throw new InvalidOperationException("Use finite numbers with a decimal point.");

    internal void SetNormal()
    {
        var selection = Selection();
        var values = Normal.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (values.Length != 3) throw new InvalidOperationException("Enter three normal components separated by spaces.");
        _edit.SetNormal(_surfaces[Surface], selection, new(Number(values[0]), Number(values[1]), Number(values[2])));
        Refresh();
    }

    internal void SetUv()
    {
        var selection = Selection();
        var values = Uv.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (values.Length != 2) throw new InvalidOperationException("Enter U and V separated by a space.");
        _edit.SetUv(_surfaces[Surface], selection, new(Number(values[0]), Number(values[1])));
        Refresh();
    }

    internal void SetWeights()
    {
        var selection = Selection();
        var weights = Weights.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(pair =>
            pair.Split('=') is [var id, var weight] && int.TryParse(id, out int bone)
                ? new GlmWeight(bone, Number(weight))
                : throw new InvalidOperationException("Use bone=weight pairs separated by spaces.")).ToArray();
        _edit.SetWeights(_surfaces[Surface], selection, weights);
        Refresh();
    }

    internal void Stage()
    {
        if (HasChanges) _stage(_edit.Bytes);
    }
}
