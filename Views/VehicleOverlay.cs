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
        if (viewport.Model is not { IsVehicle: true } scene || Bounds.Width < 1 || Bounds.Height < 1) return;
        var projection = camera.ViewProjection((float)(Bounds.Width / Bounds.Height));
        Point? Project(Vector3 position)
        {
            var p = Vector4.Transform(position, projection);
            if (!(p.W > 0 && p.Z >= 0 && p.Z <= p.W)) return null;
            return new Point((1 + p.X / p.W) * Bounds.Width / 2, (1 - p.Y / p.W) * Bounds.Height / 2);
        }

        var labels = new List<Rect>();
        var area = new Rect(Bounds.Size);
        foreach (var marker in scene.Markers.OrderByDescending(m => m.FiringDirection.HasValue))
        {
            if (Project(marker.Origin) is not { } point || !area.Contains(point)) continue;
            bool firing = viewport.ShowMuzzles && marker.FiringDirection.HasValue;
            if (firing && marker.FiringDirection is { } direction &&
                Project(marker.Origin + direction * .72f) is { } tip)
                Arrow(context, point, tip);

            if (!viewport.ShowTags && !firing) continue;
            context.DrawEllipse(firing ? Ray.Brush : Brushes.White, DotBorder, point, 3.5, 3.5);
            if (!viewport.ShowTags || labels.Count >= 80) continue;
            var text = new FormattedText(marker.Name, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                Typeface.Default, 12, firing ? Ray.Brush : Brushes.White);
            double w = text.Width + 12, h = text.Height + 4;
            if (w > area.Width || h > area.Height) continue;
            bool right = point.X > area.Width / 2;
            for (int i = 0; i < 32; i++)
            {
                double dy = ((i + 1) / 2) * (i % 2 == 0 ? -1 : 1) * (h + 2);
                double x = Math.Clamp(right ? point.X + 18 : point.X - w - 18, 0, area.Width - w);
                var rect = new Rect(x, point.Y + dy - h / 2, w, h);
                if (!area.Contains(rect) || labels.Any(r => r.Intersects(rect))) continue;
                labels.Add(rect);
                context.DrawLine(Leader, point, new Point(right ? rect.Left : rect.Right, rect.Center.Y));
                context.DrawRectangle(LabelBackground, null, rect, 4, 4);
                context.DrawText(text, rect.TopLeft + new Avalonia.Vector(6, 2));
                break;
            }
        }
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

