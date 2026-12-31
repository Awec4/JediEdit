using System;
using System.Linq;
using System.Numerics;
using JediEdit.Services.Preview;

namespace JediEdit.Rendering;

public enum GlowDisplay { Soft, Off, Sharp, Mask }
public enum BlendDisplay { Authored, Opaque, Alpha, Additive }

public readonly record struct PreviewDrawing(GlowDisplay Glow = GlowDisplay.Soft, bool Compensate = false,
    bool Nearest = false, int Picmip = 0, BlendDisplay Blend = BlendDisplay.Authored, bool White = false)
{
    internal MaterialPass Inspect(MaterialPass pass) => Blend == BlendDisplay.Authored ? pass :
        pass with { Blend = Blend switch
        {
            BlendDisplay.Alpha => BlendMode.Alpha,
            BlendDisplay.Additive => BlendMode.Add,
            _ => BlendMode.Opaque
        } };

    internal static TextureImage Reduce(TextureImage image, int levels)
    {
        for (int n = 0; n < Math.Clamp(levels, 0, 3) && (image.Width > 1 || image.Height > 1); n++)
        {
            var source = image.Rgba.Span;
            int w = Math.Max(1, image.Width / 2), h = Math.Max(1, image.Height / 2);
            var data = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int left = 2 * x, right = Math.Min(left + 1, image.Width - 1);
                int top = 2 * y * image.Width, bottom = Math.Min(2 * y + 1, image.Height - 1) * image.Width;
                for (int c = 0; c < 4; c++)
                    data[(y * w + x) * 4 + c] = (byte)((source[(top + left) * 4 + c] + source[(top + right) * 4 + c]
                        + source[(bottom + left) * 4 + c] + source[(bottom + right) * 4 + c] + 2) / 4);
            }
            image = new(w, h, data);
        }
        return image;
    }
}

public sealed partial class PreviewSession
{
    internal PreviewDrawing Drawing { get; set; }
    internal Vector4 Background { get; set; } = new(.045f, .065f, .105f, 1);
    internal float Units { get; set; } = 1;
    private PreviewVertex[] _deformed = [];
    private Vector3[] _weights = [];
    private UvLayout? _checker;
    internal void SetModelMaterials(ModelPreviewScene model, ReadOnlyMemory<MaterialBatch> batches, int bone, UvLayout? checker = null)
    {
        _checker = checker;
        if (checker != null)
            batches = batches.ToArray().Select(b => b.First == checker.First ? b with { Material = UvLayout.Checker } : b).ToArray();
        _weights = bone >= 0 && model.GlmMesh != null ? model.WeightColours(bone) : [];
        if (_weights.Length > 0)
        {
            MaterialBatch[] painted = [new(0, batches.IsEmpty ? model.Vertices.Length : _weights.Length, ModelPreviewScene.VertexPaint),
                .. batches.ToArray().Where(b => b.First >= _weights.Length)];
            batches = painted;
        }
        SetBatches(batches);
    }
    private bool _geometryDirty = true;
    private ReadOnlyMemory<PreviewVertex> _current;
    internal ReadOnlyMemory<PreviewVertex> Geometry
    {
        get
        {
            if (!_geometryDirty) return _current;
            _geometryDirty = false;
            _current = _vertices;
            bool active = false;
            if (_surface != null) Apply(_surface, 0, _vertices.Length, SampleTime);
            foreach (var batch in _batches.Span) Apply(batch.Material, batch.First, batch.Count, SampleTime - batch.Start);
            if (_checker != null)
            {
                Copy();
                _checker.Paint(_deformed);
            }
            if (_weights.Length > 0)
            {
                Copy();
                for (int i = 0; i < _weights.Length; i++)
                    _deformed[i] = _deformed[i] with { Color = _weights[i] };
            }
            return _current;

            void Copy()
            {
                if (active) return;
                if (_deformed.Length != _vertices.Length) _deformed = new PreviewVertex[_vertices.Length];
                _vertices.Span.CopyTo(_deformed);
                _current = _deformed;
                _tangentsCurrent = false;
                active = true;
            }

            void Apply(PreparedMaterial material, int first, int count, TimeSpan time)
            {
                if (material.Bulges.IsEmpty) return;
                Copy();
                foreach (ref var vertex in _deformed.AsSpan(first, count))
                {
                    float distance = 0;
                    foreach (var bulge in material.Bulges.Span) distance += bulge.Offset(vertex.UV.X, time);
                    if (float.IsFinite(distance))
                        vertex = vertex with { Position = vertex.Position + vertex.Normal * (distance * Units) };
                }
            }
        }
    }
}
