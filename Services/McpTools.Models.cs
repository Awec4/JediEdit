using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using JediEdit.Models.Game;
using JediEdit.Rendering;
using JediEdit.Services.Preview;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace JediEdit.Services;

internal sealed partial class McpTools
{
    private string WithModel(int id, CancellationToken cancellation, Func<GameProfile, AssetMember, AssetResolver, string> read)
    {
        try
        {
            cancellation.ThrowIfCancellationRequested();
            var catalog = _catalog.Value;
            var item = catalog.Resolve(id);
            if (!item.Member.GamePath.EndsWith(".glm", StringComparison.OrdinalIgnoreCase))
                throw new McpException("Use a GLM search result ID.");
            string json = catalog.ReadModel(item.Member, assets => read(catalog.Profile, item.Member, assets));
            if (json.Length > 16384) throw new McpException("Model output exceeds the response limit.");
            return json;
        }
        catch (Exception ex) when (ex is not (McpException or OperationCanceledException))
        {
            // Only structured validation errors are safe to return without exposing local paths.
            var cause = ex.GetBaseException();
            throw new McpException(cause switch
            {
                InvalidDataException when cause.Data["field"] != null => cause.Message,
                InvalidDataException => "Invalid model data. Run model_report for details.",
                FileNotFoundException => "A required model or skeleton file is missing.",
                IOException => "Model inputs changed or could not be read. Restart the session.",
                ArgumentException => "Invalid model or skeleton game path.",
                _ => "Cannot inspect this model. Run model_report for details."
            });
        }
    }

    [McpServerTool(Name = "model_report", ReadOnly = true)]
    [Description("Validate a GLM and its GLA by search ID. Include skin, texture, portrait and hand checks unless binaryOnly is true. Choose Classic, Rend2 or Vulkan for renderer. Returns versioned JSON.")]
    public string ModelReport(int id, bool binaryOnly = false, CancellationToken cancellation = default,
        string renderer = "Classic") => WithModel(id, cancellation, (profile, member, assets) =>
    {
        if (!Enum.GetNames<GameRenderer>().Contains(renderer, StringComparer.OrdinalIgnoreCase))
            throw new McpException("Choose Classic, Rend2 or Vulkan.");
        return PlayerReport.Read(profile, member, binaryOnly, cancellation, Enum.Parse<GameRenderer>(renderer, true), assets).Json();
    });

    [McpServerTool(Name = "inspect_model", ReadOnly = true)]
    [Description("Inspect a GLM search ID. Choose surfaces, joints, bolts or influences. Use the numbered body surface for influences. Reuse nextPage with the same arguments.")]
    public string InspectModel(int id, string section = "surfaces", int surface = 0, int level = 0,
        int limit = 30, string? page = null, CancellationToken cancellation = default) => WithModel(id, cancellation, (_, member, assets) =>
    {
        if (limit is < 1 or > 100 || level < 0 || surface < 0) throw new McpException("Use limit 1–100 and nonnegative indices.");
        if (section is not ("surfaces" or "joints" or "bolts" or "influences"))
            throw new McpException("Choose surfaces, joints, bolts or influences.");
        var bytes = SaveService.ReadMember(member, null, AssetResolver.MaxAssetBytes, cancellation);
        var model = ModelValidation.ReadMesh(member.GamePath, bytes, level, cancellation);
        var skin = section == "surfaces" ? SkinResolver.Load(assets, member.GamePath, SkinResolver.Automatic, cancellation) : null;
        string? skinWarning = skin?.Warning == null ? null : skin.Path == null
            ? "Cannot load automatic skin. Using embedded materials." : "Skipped invalid automatic skin mappings.";
        var gla = section is "joints" or "bolts" ? assets.ReadBytes(model.GlaPath, cancellation: cancellation) : null;
        var rig = gla == null ? null : ModelValidation.ReadAnimation(model, assets, cancellation, _ => gla);
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        digest.AppendData(bytes);
        if (gla != null) digest.AppendData(gla);
        digest.AppendData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            id, section, surface, level, path = skin?.Path, mappings = skin?.Mappings, enabled = skin?.EnabledSurfaces, skinWarning
        }));
        string revision = Convert.ToHexString(digest.GetHashAndReset());
        string Token(int next) => $"{revision}-{next}";
        int offset = 0;
        if (page != null && (page.Length <= revision.Length + 1 || !int.TryParse(page.AsSpan(revision.Length + 1), out offset)
            || offset < 0 || Token(offset) != page)) throw new McpException("Stale page token. Start a new inspection.");
        static float[] XYZ(Vector3 v) => [v.X, v.Y, v.Z];
        var bones = section == "bolts" ? rig!.SkinMatrices(0) : default;
        IEnumerable<object> Rows()
        {
            if (section == "influences")
            {
                if (surface >= model.Surfaces.Length) throw new McpException("Unknown surface index.");
                var part = model.Surfaces[surface];
                for (int i = 0; i < part.Vertices.Length; i++)
                {
                    var weights = part.Weights[i];
                    float sum = weights.Sum(w => w.Weight);
                    if (!float.IsFinite(sum) || sum <= 0) throw new McpException($"Invalid weights on surface {surface}, vertex {i}. Expected a positive finite sum.");
                    yield return new { surface, index = i, position = XYZ(part.Vertices[i].Position),
                        uv = new[] { part.TextureCoordinates[i].X, part.TextureCoordinates[i].Y },
                        influences = weights.Select(w => new { joint = w.BoneIndex, weight = w.Weight / sum }) };
                }
            }
            else if (section == "joints")
            {
                for (int i = 0; i < rig!.Bones.Length; i++)
                {
                    var joint = rig.Bones[i];
                    yield return new { index = i, joint.Name, joint.Parent, origin = XYZ(joint.BindPose.Translation) };
                }
            }
            else if (section is "bolts" or "surfaces")
            {
                for (int i = 0; i < model.Surfaces.Length; i++)
                {
                    var part = model.Surfaces[i];
                    if (part.IsBolt != (section == "bolts")) continue;
                    if (part.IsBolt)
                    {
                        var tag = VehiclePose.Bolt(part, bones!);
                        yield return new { index = i, part.Name, part.Parent, origin = tag.HasValue ? XYZ(tag.Value.Origin) : null,
                            forward = tag.HasValue ? XYZ(-tag.Value.AxisY) : null };
                    }
                    else
                    {
                        string shader = skin!.Resolve(part.SkinName, part.Shader, false);
                        yield return new { index = i, part.Name, part.Parent, shader, vertices = part.Vertices.Length,
                            triangles = part.Indices.Length / 3, visible = skin.IsVisible(part) };
                    }
                }
            }
        }
        var rows = Rows().Skip(offset).Take(limit + 1).ToArray();
        if (page != null && rows.Length == 0) throw new McpException("Invalid page offset.");
        int take = Math.Min(limit, rows.Length);
        while (true)
        {
            cancellation.ThrowIfCancellationRequested();
            string json = JsonSerializer.Serialize(new { version = 1, id, section, level, offset, skinWarning, items = rows.Take(take),
                nextPage = rows.Length > take ? Token(offset + take) : null }, JsonSerializerOptions.Web);
            if (json.Length <= 16384 || take <= 1) return json;
            take /= 2;
        }
    });
}
