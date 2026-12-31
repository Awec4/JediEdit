using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Models.Game;
using JediEdit.Services.Preview;

namespace JediEdit.Rendering;

internal static class ModelCapture
{
    internal static async Task<PreviewSession> PrepareAsync(GameProfile profile, string path, string skinPath,
        int frame, float yaw, float pitch, CancellationToken token = default, Action<string>? warn = null)
    {
        var assets = new AssetResolver(profile);
        var (mesh, gla) = ModelValidation.Check(assets, path, token);
        var skin = SkinResolver.Load(assets, path, skinPath, token);
        if (skin.Warning != null) throw new InvalidDataException(skin.Warning);
        if (frame < 0 || frame >= gla.FrameCount)
            throw new InvalidDataException($"Invalid GLA frame {frame}. Expected 0 through {gla.FrameCount - 1}.");
        var scene = ModelPreviewScene.Create(mesh, token, skin, gla);
        scene = await ModelMaterialResolver.PrepareAsync(scene, profile, token);
        RequireMaterials(scene);
        if (scene.Warnings.Length > 0) warn?.Invoke(scene.Warnings);

        var vertices = new PreviewVertex[scene.Vertices.Length];
        new GlmAnimation.Player(scene.Glm!).WriteVertices(new(frame, frame, 0), vertices);
        var session = new PreviewSession(vertices) { Units = scene.EffectScale };
        session.SetModel(vertices, batches: scene.ColourBatches());
        session.Camera.SetAngles(yaw, pitch);
        return session;
    }

    internal static void RequireMaterials(ModelPreviewScene scene)
    {
        if (scene.Batches.IsEmpty || scene.Surfaces.Any(s => string.IsNullOrEmpty(s.Shader)) ||
            HasMaterialErrors(scene.Batches.Span))
            throw new InvalidDataException($"Incomplete model materials. {scene.Warnings}");
    }

    internal static bool HasMaterialErrors(ReadOnlySpan<MaterialBatch> batches)
    {
        foreach (var batch in batches)
        foreach (var pass in batch.Material.Passes.Span)
            if (pass.Diagnostic != null) return true;
        return false;
    }
}
