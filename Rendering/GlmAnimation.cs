using System;
using System.Collections.Immutable;
using System.Numerics;
using JediEdit.Models.Preview;
using JediEdit.Services.Preview;

namespace JediEdit.Rendering;

public sealed record GlmAnimation(GlaAnimation Skeleton, ImmutableArray<GlmSurface> Surfaces,
    Vector3 Center, float Scale)
{
    internal BladeRig? Blades { get; init; }
    internal ImmutableArray<Equipment> Attachments { get; init; } = [];

    public sealed class Player(GlmAnimation animation)
    {
        private readonly SkeletalPose _pose = new(animation.Skeleton);
        private readonly Matrix4x4[] _bones = new Matrix4x4[animation.Skeleton.Bones.Length];
        internal Matrix4x4[] Bones => _bones;
        private PreviewVertex[] _surface = [];

        public void WriteVertices(Md3Sample sample, Span<PreviewVertex> output,
            int startBone = -1, Md3Sample secondary = default, bool includeAttachments = true)
        {
            _pose.Evaluate(sample, _bones, startBone, secondary);
            int cursor = 0;
            foreach (var surface in animation.Surfaces)
            {
                if (_surface.Length < surface.Vertices.Length) _surface = new PreviewVertex[surface.Vertices.Length];
                for (int i = 0; i < surface.Vertices.Length; i++)
                {
                    var vertex = SkeletalPose.Skin(surface, i, _bones);
                    var p = (vertex.Position - animation.Center) * animation.Scale;
                    var n = vertex.Normal;
                    _surface[i] = ModelPreviewScene.LitVertex(new(-p.Y, p.X, p.Z), new(-n.Y, n.X, n.Z),
                        surface.TextureCoordinates[i], out _);
                }
                foreach (int index in surface.Indices) output[cursor++] = _surface[index];
            }
            animation.Blades?.Write(null, sample, _bones, animation.Center, animation.Scale, output[cursor..]);
            if (includeAttachments)
                foreach (var item in animation.Attachments) item.Write(null, sample, _bones, animation.Center, animation.Scale, output);
        }
    }
}
