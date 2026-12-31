using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using JediEdit.Services.Preview;

namespace JediEdit.Views;

public sealed class EffectLane : Control
{
    public static readonly StyledProperty<EffectTrack?> LaneProperty =
        AvaloniaProperty.Register<EffectLane, EffectTrack?>(nameof(Lane));

    public EffectTrack? Lane { get => GetValue(LaneProperty); set => SetValue(LaneProperty, value); }

    static EffectLane() => AffectsRender<EffectLane>(LaneProperty);

    public override void Render(DrawingContext context)
    {
        if (Lane is not EffectTrack lane || Bounds.Width <= 0) return;
        double Scale(long time) => Bounds.Width * Math.Clamp((double)time / lane.Duration, 0, 1);
        context.FillRectangle(Brushes.SlateGray, new Rect(0, 7, Bounds.Width, 1));
        foreach (var spawn in lane.Events)
        {
            double start = Math.Min(Scale(spawn.Start), Math.Max(0, Bounds.Width - 2));
            context.FillRectangle(Brushes.SteelBlue, new Rect(start, 4, Math.Max(2, Scale(spawn.End) - start), 7));
            context.FillRectangle(Brushes.Gold, new Rect(start, 1, 2, 13));
        }
    }
}

public sealed class EffectTrack
{
    internal EffectTrack(long duration, IReadOnlyList<SpawnEvent> events) => (Duration, Events) = (duration, events);
    internal long Duration { get; }
    internal IReadOnlyList<SpawnEvent> Events { get; }
}
