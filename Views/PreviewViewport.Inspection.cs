using System;
using System.ComponentModel;
using System.Linq;
using System.Numerics;
using Avalonia;
using JediEdit.Rendering;
using JediEdit.Services.Preview;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public sealed partial class PreviewViewport
{
    public static readonly StyledProperty<ModelPreviewViewModel?> InspectorProperty =
        AvaloniaProperty.Register<PreviewViewport, ModelPreviewViewModel?>(nameof(Inspector));
    public ModelPreviewViewModel? Inspector { get => GetValue(InspectorProperty); set => SetValue(InspectorProperty, value); }
    public static readonly StyledProperty<int> HeatBoneProperty =
        AvaloniaProperty.Register<PreviewViewport, int>(nameof(HeatBone), -1);
    public int HeatBone { get => GetValue(HeatBoneProperty); set => SetValue(HeatBoneProperty, value); }
    internal Md3Timeline Secondary { get; } = new();
    internal Matrix4x4[]? Bones => Model?.CanPlay == true && _pose.Length > 0 && _glmPlayer != null ? _glmPlayer.Bones : Model?.InitialBones;
    internal ReadOnlyMemory<PreviewVertex> Posed => _session.Geometry;
    internal event Action<TriangleHit?>? Picked;

    private void ConnectInspector()
    {
        if (Inspector == null || VisualRoot == null) return;
        Inspector.PropertyChanged -= InspectorChanged;
        Inspector.PropertyChanged += InspectorChanged;
        ConfigureDrawing();
        UpdateBatches();
    }

    private void UpdateBatches()
    {
        if (Model == null) return;
        bool damage = ShowDamage && Model.IsVehicle;
        var batches = damage || Inspector?.Bypass == true ? default : Model.ColourBatches(Inspector?.Colours);
        if (Inspector?.TwoSided == true)
            batches = batches.ToArray().Select(b => b with { Material = b.Material with { Faces = VisibleFaces.Both } }).ToArray();
        _session.SetModelMaterials(Model, batches, damage ? -1 : Inspector?.HeatBone ?? HeatBone,
            damage || batches.IsEmpty ? null : Inspector?.Checker);
        _requestFrame();
    }

    private void ConfigureDrawing()
    {
        if (Inspector == null) return;
        _session.Drawing = Inspector.Drawing;
        _session.Camera.View = (ModelView)Inspector.Projection;
        _session.Background = Inspector.Background;
        if (_session.Camera.FieldOfViewDegrees != Inspector.Fov)
            _session.Camera.FieldOfViewDegrees = (float)Inspector.Fov;
    }

    private void InspectorChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (Inspector != null && Model?.CanPlay == true)
        {
            if (args.PropertyName == nameof(ModelPreviewViewModel.PrimaryTrack))
            {
                var track = Inspector.PrimaryTrack;
                if (track.Active) Timeline.SetQueue(track.Queue, track.Repeat);
                else Timeline.Reset(Model.FrameCount, Timeline.Clip);
                RefreshTimeline();
            }
            if (args.PropertyName is nameof(ModelPreviewViewModel.SecondaryTrack) or nameof(ModelPreviewViewModel.Split))
            {
                Secondary.Reset(0);
                RefreshTimeline();
            }
        }
        ConfigureDrawing();
        if (Inspector != null && args.PropertyName == nameof(ModelPreviewViewModel.GripAnchor))
            Inspector.GripReport = _children.Grips(Inspector.GripAnchor);
        if (args.PropertyName is nameof(ModelPreviewViewModel.TwoSided) or nameof(ModelPreviewViewModel.Bypass)
            or nameof(ModelPreviewViewModel.Colours) or nameof(ModelPreviewViewModel.HeatBone) or nameof(ModelPreviewViewModel.Checker))
            UpdateBatches();
        _requestFrame();
    }

    internal void Pick(Point point)
    {
        if (Bounds.Width <= 0 || Bounds.Height <= 0) return;
        var hit = _session.Pick(new((float)(point.X * 2 / Bounds.Width - 1), (float)(1 - point.Y * 2 / Bounds.Height)),
            (float)(Bounds.Width / Bounds.Height));
        if (Model != null && Inspector != null)
        {
            foreach (var surface in Model.Surfaces)
                if (hit is { } h && h.First >= surface.First && h.First < surface.First + surface.Count)
                {
                    if (surface.Index >= 0) Inspector.PickSurface(surface.Index);
                    else Inspector.PickItem(surface);
                    Inspector.Atlas = Model.Atlas(h.First, Playback.Position);
                    return;
                }
            Inspector.SelectedNode = null;
        }
        Picked?.Invoke(hit);
    }
}
