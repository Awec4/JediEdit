using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using JediEdit.Rendering;

namespace JediEdit.Views;

internal sealed class VehicleOverlay(PreviewViewport viewport, OrbitCamera camera) : Control
{
    private static readonly IBrush LabelBackground = Brush.Parse("#E6101829");
    private static readonly Pen Leader = new(Brush.Parse("#AABACEE2"), 1);
    private static readonly Pen DotBorder = new(Brushes.Black, 1);
    private static readonly Pen Outline = new(Brushes.Black, 4);
    private static readonly Pen Ray = new(Brush.Parse("#FFDD58"), 2);

    public override void Render(DrawingContext context)
    {
        if (viewport.Model is not { } scene || viewport.Markers.IsEmpty || Bounds.Width < 1 || Bounds.Height < 1) return;
        var projection = camera.ViewProjection((float)(Bounds.Width / Bounds.Height));
        Point? Project(Vector3 position)
        {
            var p = Vector4.Transform(position, projection);
            if (!(p.W > 0 && p.Z >= 0 && p.Z <= p.W)) return null;
            return new Point((1 + p.X / p.W) * Bounds.Width / 2, (1 - p.Y / p.W) * Bounds.Height / 2);
        }

        var area = new Rect(Bounds.Size);
        var labels = new List<(Point Anchor, FormattedText Text, bool Firing)>();
        var rays = new List<(Point Start, Point Tip)>();
        foreach (var marker in viewport.Markers)
        {
            if (Project(marker.Origin) is not { } point || !area.Contains(point)) continue;
            bool selected = scene.Selection == marker.Name;
            if (selected || (scene.Md3 != null && viewport.ShowTags))
            {
                if (selected) context.DrawEllipse(null, new Pen(Brushes.Cyan, 2), point, 8, 8);
                if (marker.FiringDirection == null && marker.TagDirection is { } axis &&
                    Project(marker.Origin + axis * .72f) is { } end)
                    Arrow(context, point, end);
            }
            bool firing = viewport.ShowMuzzles && marker.FiringDirection.HasValue;
            if (firing && marker.FiringDirection is { } direction &&
                Project(marker.Origin + direction * .72f) is { } tip)
                rays.Add((point, tip));
            if (!viewport.ShowTags && !firing) continue;
            context.DrawEllipse(firing ? Ray.Brush : Brushes.White, DotBorder, point, 3.5, 3.5);
            if (viewport.ShowTags)
                labels.Add((point, new FormattedText(marker.Name, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    Typeface.Default, 12, selected ? Brushes.Cyan : firing ? Ray.Brush : Brushes.White), firing));
        }

        // Keep labels outside the model and preserve vertical order to reduce crossings.
        if (labels.Count > 0)
        {
            double spacing = labels[0].Text.Height + 6;
            int capacity = (int)(area.Height / spacing);
            var visible = labels.OrderByDescending(l => l.Firing).Take(2 * capacity)
                .OrderBy(l => l.Anchor.X).ToList();
            int split = Math.Clamp(visible.Count(l => l.Anchor.X < area.Width / 2),
                Math.Max(0, visible.Count - capacity), Math.Min(capacity, visible.Count));
            foreach (bool right in new[] { false, true })
            {
                var column = (right ? visible.Skip(split) : visible.Take(split)).OrderBy(l => l.Anchor.Y).ToList();
                double top = 0;
                int remaining = column.Count;
                foreach (var (anchor, text, _) in column)
                {
                    double width = text.Width + 12;
                    double y = Math.Clamp(anchor.Y - spacing / 2, top, Math.Max(top, area.Height - remaining * spacing));
                    var box = new Rect(right ? area.Width - width - 5 : 5, y + 1, width, spacing - 2);
                    context.DrawLine(Leader, anchor, new Point(right ? box.Left : box.Right, box.Center.Y));
                    context.DrawRectangle(LabelBackground, null, box, 4, 4);
                    context.DrawText(text, box.TopLeft + new Avalonia.Vector(6, 2));
                    top = y + spacing;
                    remaining--;
                }
            }
        }
        foreach (var (start, tip) in rays) Arrow(context, start, tip);
    }

    private static void Arrow(DrawingContext context, Point start, Point tip)
    {
        Avalonia.Vector delta = tip - start;
        if (delta.Length < 2) return;
        var unit = delta / delta.Length;
        var side = new Avalonia.Vector(-unit.Y, unit.X) * 4;
        var head = tip - unit * Math.Min(10, delta.Length * .5);
        foreach (var pen in new[] { Outline, Ray })
        {
            context.DrawLine(pen, start, tip);
            context.DrawLine(pen, tip, head + side);
            context.DrawLine(pen, tip, head - side);
        }
    }
}

