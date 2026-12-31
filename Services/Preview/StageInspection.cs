using System;
using System.Linq;
using System.Numerics;
using JediEdit.Rendering;

namespace JediEdit.Services.Preview;

internal enum StageInput { Composite, RGB, Red, Green, Blue, Alpha, Normal, Roughness, Metalness, Occlusion }

internal static class StageInspection
{
    private static readonly Lazy<TextureImage> Gradient = new(() => Pattern(false));
    private static readonly Lazy<TextureImage> Grid = new(() => Pattern(true));

    internal static TextureImage Extract(PreparedPass pass, StageInput channel, TimeSpan time)
    {
        var lighting = pass.Lighting;
        var layout = lighting?.Layout ?? SpecularLayout.Constant;
        var source = channel switch
        {
            StageInput.Normal => lighting?.Normal,
            >= StageInput.Roughness => layout == SpecularLayout.Constant ? null : lighting?.Specular,
            _ => pass.Sample(time).Image
        };
        if (source == null)
        {
            byte value = channel == StageInput.Metalness ? (byte)0 : (byte)255;
            return new(1, 1, channel == StageInput.Normal ? new byte[] { 128, 128, 255, 255 }
                : new byte[] { value, value, value, 255 });
        }

        var pixels = source.Rgba.ToArray();
        for (int i = 0; i < pixels.Length; i += 4)
        {
            byte r = pixels[i], g = pixels[i + 1], b = pixels[i + 2], a = pixels[i + 3];
            if (channel == StageInput.Normal)
            {
                var scale = lighting!.NormalScale;
                var normal = Vector3.Normalize(new Vector3((r - 127.5f) * scale.X, (g - 127.5f) * scale.Y, b - 127.5f));
                for (int j = 0; j < 3; j++) pixels[i + j] = (byte)MathF.Round((normal[j] + 1) * 127.5f);
            }
            else if (channel != StageInput.RGB)
            {
                var (occlusion, roughness, metal) = layout switch
                {
                    SpecularLayout.RoughnessMetalOcclusion => (b, r, g),
                    SpecularLayout.MetalOcclusionRoughness => (g, a, r),
                    SpecularLayout.SpecularGloss => ((byte)255, (byte)(255 - a), (byte)0),
                    _ => (r, g, b)
                };
                pixels[i] = pixels[i + 1] = pixels[i + 2] = channel switch
                {
                    StageInput.Red => r, StageInput.Green => g, StageInput.Blue => b, StageInput.Alpha => a,
                    StageInput.Occlusion => occlusion, StageInput.Roughness => roughness, _ => metal
                };
            }
            pixels[i + 3] = 255;
        }
        return new(source.Width, source.Height, pixels);
    }

    internal static Vector2 Address(Vector2 uv, TextureAddress address) => address == TextureAddress.ClampToEdge
        ? Vector2.Clamp(uv, Vector2.Zero, Vector2.One) : uv - new Vector2(MathF.Floor(uv.X), MathF.Floor(uv.Y));

    internal static PreparedMaterial Inspect(PreparedMaterial surface, PreparedPass selected, TextureImage? channel,
        bool grid, bool synthetic)
    {
        var definition = selected.Definition;
        var input = new MaterialPass(definition.Stage, definition.Path, definition.Address, definition.Usage)
            { Modifiers = definition.Modifiers };
        if (channel != null) surface = surface with { Passes = new PreparedPass[] { new(input, channel, null) } };
        else if (synthetic)
        {
            var passes = surface.Passes.ToArray().SelectMany(p =>
            {
                if (p.Definition.Path.StartsWith("$lightmap", StringComparison.OrdinalIgnoreCase))
                    return new[] { p with { Image = Gradient.Value, Diagnostic = null } };
                if (!p.Definition.FoldedLightmap) return new[] { p };
                var light = input with { Blend = BlendMode.Filter, WriteDepth = false, Modifiers = default };
                return new[] { p, new PreparedPass(light, Gradient.Value, null) };
            }).ToArray();
            surface = surface with { Passes = passes };
        }
        if (grid)
        {
            var overlay = new PreparedPass(input with { Blend = BlendMode.Alpha, WriteDepth = false }, Grid.Value, null);
            surface = surface with { Passes = surface.Passes.ToArray().Append(overlay).ToArray() };
        }
        return surface;
    }

    // 8 × 8 cells with a two-digit row and column address.
    private static TextureImage Pattern(bool grid)
    {
        int[] glyphs = [0x7b6f, 0x2492, 0x73e7, 0x73cf, 0x5bc9, 0x79cf, 0x79ef, 0x7249];
        const int size = 512;
        var rgba = new byte[size * size * 4];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            int i = (y * size + x) * 4;
            if (!grid)
            {
                rgba[i] = rgba[i + 1] = rgba[i + 2] = (byte)((x + y) * 255 / (2 * (size - 1)));
                rgba[i + 3] = 255;
                continue;
            }
            int u = x % 64, v = y % 64;
            int digit = u < 32 ? x / 64 : y / 64;
            int col = (u < 32 ? u - 18 : u - 34), row = v - 22;
            bool ink = col is >= 0 and < 12 && row is >= 0 and < 20 &&
                (glyphs[digit] & (1 << (14 - row / 4 * 3 - col / 4))) != 0;
            bool line = u < 2 || v < 2;
            rgba[i] = 255;
            rgba[i + 1] = line ? (byte)180 : (byte)255;
            rgba[i + 2] = line ? (byte)0 : (byte)255;
            rgba[i + 3] = ink || line ? (byte)255 : (byte)0;
        }
        return new(size, size, rgba);
    }
}
