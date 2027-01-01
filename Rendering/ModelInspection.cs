using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using JediEdit.Models.Preview;
using JediEdit.Services.Preview;

namespace JediEdit.Rendering;

public enum ModelPart { Surface, Bolt, Bone, Tag }

public sealed class ModelNode(ModelPart kind, int index, string name, string details)
{
    public ModelPart Kind => kind;
    public int Index => index;
    public string Name => name;
    public string Label => $"{kind} {index} · {name}";
    public string Details => details;
    public List<ModelNode> Children { get; } = [];
}

internal readonly record struct ModelHighlight(Vector3 Minimum, Vector3 Maximum);

public sealed partial record ModelPreviewScene
{
    internal GlmModel? GlmMesh { get; private init; }
    internal GlaAnimation? Skeleton { get; init; }
    private Md3Model? SourceMd3 { get; init; }

    internal string TagFrames(string name)
    {
        if (SourceMd3 is not { } model) return "";
        return string.Join(Environment.NewLine, model.Frames.Select((frame, index) =>
        {
            var tag = frame.Tags.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));
            return tag.Name == null ? $"Frame {index + 1} / missing {name}"
                : $"Frame {index + 1} / origin {tag.Origin} / X {tag.AxisX} / Y {tag.AxisY} / Z {tag.AxisZ}";
        }));
    }

    internal ModelNode[] Inspect()
    {
        var roots = new List<ModelNode>();
        if (GlmMesh is { } mesh)
        {
            var nodes = mesh.Surfaces.Select((s, i) =>
            {
                string parent = s.Parent < 0 ? "Root" : $"Parent {s.Parent} · {mesh.Surfaces[s.Parent].Name}";
                string visibility = s.IsBolt ? "" : !VisibleGlm.Contains(s) ? " · hidden" : "";
                return new ModelNode(s.IsBolt ? ModelPart.Bolt : ModelPart.Surface, i, s.Name,
                    $"{parent}{visibility} · {s.Vertices.Length} vertices · {s.Indices.Length / 3} triangles · {s.Shader} · bones {string.Join(", ", s.BoneReferences)}");
            }).ToArray();
            for (int i = 0; i < nodes.Length; i++)
            {
                var surface = mesh.Surfaces[i];
                if (surface.Parent < 0) roots.Add(nodes[i]);
                foreach (int child in surface.Children) nodes[i].Children.Add(nodes[child]);
            }
        }
        if (Skeleton is { } rig)
        {
            var bones = rig.Bones.Select((b, i) => new ModelNode(ModelPart.Bone, i, b.Name,
                b.Parent < 0 ? "Root" : $"Parent {b.Parent} · {rig.Bones[b.Parent].Name}")).ToArray();
            foreach (int i in rig.ParentFirst)
            {
                int parent = rig.Bones[i].Parent;
                if (parent < 0) roots.Add(bones[i]);
                else bones[parent].Children.Add(bones[i]);
            }
        }
        if (SourceMd3 is { } md3)
        {
            roots.AddRange(md3.Surfaces.Select((s, i) => new ModelNode(ModelPart.Surface, i, s.Name,
                $"{s.Frames[0].Length} vertices · {s.Indices.Length / 3} triangles · {string.Join(", ", s.Shaders.Select(shader => shader.Name))}")));
            roots.AddRange(md3.Frames[0].Tags.Select((t, i) => new ModelNode(ModelPart.Tag, i, t.Name, "MD3 attachment point")));
        }
        return roots.ToArray();
    }

    private HashSet<GlmSurface> VisibleGlm { get; init; } = [];

    internal ModelHighlight? Highlight(ModelNode node, Md3Sample sample, Matrix4x4[]? bones)
    {
        bones ??= InitialBones;
        Vector3 Position(Vector3 p) => Display((p - Center) * Scale);
        if (node.Kind == ModelPart.Bone && Skeleton is { } rig && (uint)node.Index < rig.Bones.Length)
        {
            var origin = rig.Bones[node.Index].BindPose.Translation;
            var point = Position(bones == null ? origin : Vector3.Transform(origin, bones[node.Index]));
            return new(point, point);
        }
        var min = new Vector3(float.PositiveInfinity);
        var max = new Vector3(float.NegativeInfinity);
        void Include(Vector3 p)
        {
            min = Vector3.Min(min, p);
            max = Vector3.Max(max, p);
        }
        if (GlmMesh is { } mesh && (uint)node.Index < mesh.Surfaces.Length)
        {
            var s = mesh.Surfaces[node.Index];
            if (node.Kind == ModelPart.Bolt && s.Vertices.Length >= 3)
                Include(Position(VehiclePose.Position(s, 2, bones)));
            else if (node.Kind == ModelPart.Surface)
                for (int i = 0; i < s.Vertices.Length; i++) Include(Position(VehiclePose.Position(s, i, bones)));
        }
        else if (SourceMd3 is { } md3)
        {
            if (node.Kind == ModelPart.Tag && (uint)node.Index < Markers.Length)
                Include(Md3!.Markers(sample)[node.Index].Origin);
            else if (node.Kind == ModelPart.Surface && (uint)node.Index < md3.Surfaces.Length)
            {
                var frames = md3.Surfaces[node.Index].Frames;
                for (int i = 0; i < frames[0].Length; i++)
                {
                    var p = (Vector3.Lerp(frames[sample.First][i].Position, frames[sample.Second][i].Position,
                        sample.Fraction) - Center) * Scale;
                    Include(new(p.X, p.Z, -p.Y));
                }
            }
        }
        return float.IsFinite(min.X) ? new(min, max) : null;
    }
}
