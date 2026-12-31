using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using Avalonia;
using Avalonia.Media;
using JediEdit.Rendering;
using JediEdit.Services.Preview;

namespace JediEdit.Views;

internal sealed partial class VehicleOverlay
{
    private static readonly Pen Wire = new(Brushes.Aquamarine, .8);
    private static readonly Pen Normal = new(Brushes.Gold);
    private static readonly Pen[] Axes = [new(Brushes.OrangeRed, 2), new(Brushes.LawnGreen, 2), new(Brushes.DeepSkyBlue, 2)];

    private void DrawInspection(ModelPreviewScene scene, DrawingContext dc, Func<Vector3, Point?> project)
    {
        if (viewport.Inspector is not { } settings) return;
        void Line(Vector3 a, Vector3 b, Pen pen)
        {
            if (project(a) is { } start && project(b) is { } end) dc.DrawLine(pen, start, end);
        }
        void Label(Vector3 pos, string label, IBrush? brush = null)
        {
            if (project(pos) is not { } p) return;
            var text = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                Typeface.Default, 12, brush ?? Brushes.White);
            dc.DrawRectangle(LabelBackground, null, new Rect(p.X - 2, p.Y - 1, text.Width + 4, text.Height + 2));
            dc.DrawText(text, p);
        }
        void Basis(Vector3 origin, Vector3 x, Vector3 y, Vector3 z)
        {
            for (int i = 0; i < 3; i++)
            {
                var end = origin + .46f * scene.Direction(i == 0 ? x : i == 1 ? y : z);
                Line(origin, end, Axes[i]);
                Label(end, "XYZ"[i].ToString(), Axes[i].Brush);
            }
        }

        var vertices = viewport.Posed.Span;
        if (settings.Measurements && scene.Measure(vertices) is { } body)
        {
            var zero = scene.ToDisplay(Vector3.Zero);
            Basis(zero, Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ);
            Label(zero, "0");
            var (min, max, size) = body;
            float y = settings.SnapFloor ? min.Y : zero.Y;
            var center = new Vector3(0, y, 0);
            for (int i = -5; i <= 5; i++)
            {
                Line(center + new Vector3(-2, 0, i * .4f), center + new Vector3(2, 0, i * .4f), Leader);
                Line(center + new Vector3(i * .4f, 0, -2), center + new Vector3(i * .4f, 0, 2), Leader);
            }
            var bottom = new Vector3(max.X + .1f, min.Y, min.Z);
            var top = bottom with { Y = max.Y };
            Line(bottom, top, Ray);
            for (int i = 0; i <= 10; i++)
            {
                var p = Vector3.Lerp(bottom, top, i * .1f);
                Line(p, p + Vector3.UnitX * .06f, Ray);
            }
            Label(top, $"X {size.X:0.##}  Y {size.Y:0.##}  Z {size.Z:0.##}");
        }

        if (scene.GlmMesh is { } mesh && (settings.TagTriangles || viewport.SelectedNode?.Kind == ModelPart.Bolt))
        {
            for (int i = 0; i < mesh.Surfaces.Length; i++)
            {
                var bolt = mesh.Surfaces[i];
                if (!bolt.IsBolt) continue;
                bool selected = viewport.SelectedNode is { Kind: ModelPart.Bolt } node && node.Index == i;
                if (!selected && !settings.TagTriangles) continue;
                Vector3 At(int j) => scene.ToDisplay(VehiclePose.Position(bolt, j, viewport.Bones));
                if (settings.TagTriangles && bolt.Vertices.Length >= 3)
                    for (int j = 0; j < 3; j++) Line(At(j), At((j + 1) % 3), Ray);
                if (!selected) continue;
                if (VehiclePose.Bolt(bolt, viewport.Bones) is { } tag)
                    Basis(scene.ToDisplay(tag.Origin), tag.AxisX, tag.AxisY, tag.AxisZ);
                else Label(bolt.Vertices.Length >= 3 ? At(2) : Vector3.Zero, "Degenerate or absent bolt", Brushes.Gold);
            }
        }

        if (settings.Atlas is { } pick && pick.First + 3 <= vertices.Length)
            for (int i = 0; i < 3; i++)
            {
                var p = vertices[pick.First + i].Position;
                Line(p, vertices[pick.First + (i + 1) % 3].Position, Axes[i]);
                Label(p, (i + 1).ToString(), Axes[i].Brush);
            }
        foreach (var check in settings.Checks)
            foreach (var edge in check.Edges)
                if (Math.Max(edge.A, edge.B) < vertices.Length)
                    Line(vertices[edge.A].Position, vertices[edge.B].Position, edge.Uses == 1 ? Ray : Axes[0]);

        int bone = settings.ShowWeights && !settings.HeatMap && viewport.SelectedNode is { Kind: ModelPart.Bone } joint ? joint.Index : -1;
        if (!settings.Wireframe && !settings.Normals && !settings.Indices && bone < 0) return;
        int budget = 60000;
        foreach (var s in scene.Surfaces)
        {
            bool labels = settings.Indices && viewport.SelectedNode is { Kind: ModelPart.Surface } node && node.Index == s.Index;
            if (!labels && !settings.Wireframe && !settings.Normals && bone < 0) continue;
            var seen = new HashSet<int>();
            for (int i = 0; i < s.Count; i += 3)
            {
                if (--budget < 0) return;
                var triangle = vertices.Slice(s.First + i, 3);
                if (labels && i < 768) Label((triangle[0].Position + triangle[1].Position + triangle[2].Position) / 3,
                    $"T{i / 3}", Brushes.Gold);
                for (int j = 0; j < 3; j++)
                {
                    var v = triangle[j];
                    if (settings.Wireframe) Line(v.Position, triangle[(j + 1) % 3].Position, Wire);
                    if (s.Indices.IsDefault || !seen.Add(s.Indices[i + j])) continue;
                    if (bone >= 0 && scene.Affected(s.Index, s.Indices[i + j], bone, settings.Threshold) && project(v.Position) is { } point)
                        dc.DrawEllipse(Brushes.Gold, DotBorder, point, 3, 3);
                    if (settings.Normals) Line(v.Position, v.Position + v.Normal * .1f, Normal);
                    if (labels && seen.Count <= 256) Label(v.Position, $"V{s.Indices[i + j]}");
                }
            }
        }
    }
}
