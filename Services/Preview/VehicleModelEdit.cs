using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Models.Preview;
using JediEdit.Rendering;

namespace JediEdit.Services.Preview;

/// <summary>Private GLM working copy. Each undo record stores only touched binary fields.</summary>
public sealed class VehicleModelEdit
{
    // Null when the bytes were handed in: such an edit is staged, not exported.
    private readonly AssetSource? _source;
    private readonly byte[] _original;
    private readonly byte[] _data;
    private readonly VehiclePose _pose;
    private readonly string[] _names;
    private readonly Stack<List<Patch>> _undo = new();
    private sealed record Patch(int Offset, byte[] Bytes);

    public GlmModel Model { get; private set; }
    public string EntryPath { get; }
    public string? Archive => _source?.ArchivePath;
    public int Changes => _undo.Count;
    public bool Modified => !_data.AsSpan().SequenceEqual(_original);
    public string Pose => _pose.Label;

    /// <summary>Edits the given bytes, for a caller that stages the result. Without a profile there is no
    /// skeleton to load, so the model keeps its bind pose.</summary>
    internal VehicleModelEdit(GameProfile? profile, byte[] bytes, string gamePath, CancellationToken token = default)
        : this(profile == null ? null : new AssetResolver(profile), null, bytes, gamePath, 0, token) { }

    /// <summary>Starts from an already-parsed model, so the caller can check vehicle eligibility
    /// before the pose (and its skeleton) is loaded.</summary>
    internal VehicleModelEdit(GameProfile? profile, byte[] bytes, GlmModel model, string gamePath,
        CancellationToken token = default)
        : this(profile == null ? null : new AssetResolver(profile), null, bytes, gamePath, 0, token, model) { }

    private VehicleModelEdit(AssetResolver? resolver, AssetSource? source, byte[] bytes, string gamePath,
        int selection, CancellationToken token, GlmModel? parsed = null)
    {
        _source = source;
        _original = (byte[])bytes.Clone();
        _data = (byte[])bytes.Clone();
        Model = parsed ?? GlmReader.Read(_data, token);
        _names = Model.Surfaces.Select(s => s.Name).ToArray();
        _pose = resolver == null ? new(null, "GLM bind pose") : VehiclePose.Load(resolver, Model, selection, token);
        EntryPath = gamePath;
    }

    public VehicleModelEdit(GameProfile profile, string path, int selection = 0)
        : this(new AssetResolver(profile), path, selection) { }

    private VehicleModelEdit(AssetResolver resolver, string path, int selection)
        : this(resolver, resolver.Resolve(path) ?? throw new FileNotFoundException("Vehicle model not found.", path),
            path, selection) { }

    private VehicleModelEdit(AssetResolver resolver, AssetSource source, string path, int selection)
        : this(resolver, source, AssetResolver.ReadSource(source, AssetResolver.MaxAssetBytes), ModelEntry(source, path),
            selection, default) { }

    private static string ModelEntry(AssetSource source, string path)
    {
        string gamePath = source.EntryName.Replace('\\', '/');
        if (source.LoosePath != null)
        {
            string full = source.LoosePath.Replace('\\', '/');
            int start = full.LastIndexOf("/models/", StringComparison.OrdinalIgnoreCase);
            if (start >= 0) gamePath = full[(start + 1)..];
            else if (path.Contains('/')) gamePath = path;
        }
        return gamePath;
    }

    /// <summary>A copy of the edited model.</summary>
    internal byte[] ToBytes() => (byte[])_data.Clone();

    public ModelPreviewScene Preview(int highlight = -1) =>
        ModelPreviewScene.CreateVehicle(Model, _pose, default, highlight);

    public Vector3 Position(int index) => ToGame(VehiclePose.Position(Tag(Model, index), 2, _pose.Bones));

    public Vector3? Direction(int index) =>
        VehiclePose.BoltDirection(Tag(Model, index), _pose.Bones) is { } d ? ToGame(d) : null;

    private static Vector3 ToGame(Vector3 v) => new(-v.Y, v.X, v.Z);
    private static Vector3 ToModel(Vector3 v) => new(v.Y, -v.X, v.Z);

    private static GlmSurface Tag(GlmModel model, int index)
    {
        var tag = model.Surfaces[index];
        if (!tag.IsBolt || tag.Vertices.Length != 3)
            throw new InvalidDataException("Expected a three-vertex bolt at each detail level.");
        return tag;
    }

    public void Adjust(int index, Vector3 offset, Vector3 yawPitchRoll, bool forward = false)
    {
        if (!forward && offset == Vector3.Zero && yawPitchRoll == Vector3.Zero) return;
        if (!float.IsFinite(offset.LengthSquared()) || !float.IsFinite(yawPitchRoll.LengthSquared()))
            throw new InvalidDataException("Enter finite tag offsets and angles.");
        var angles = yawPitchRoll * (MathF.PI / 180f);
        var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, angles.X)
            * Quaternion.CreateFromAxisAngle(-Vector3.UnitY, angles.Y)
            * Quaternion.CreateFromAxisAngle(Vector3.UnitX, angles.Z);
        var patches = new List<Patch>();
        for (int level = 0; level < Model.LodCount; level++)
        {
            var tag = Tag(level == 0 ? Model : GlmReader.ReadLod(_data, level), index);
            if (forward)
            {
                var axis = VehiclePose.BoltDirection(tag, _pose.Bones)
                    ?? throw new InvalidDataException("This tag has no usable direction.");
                var d = ToGame(axis);
                var cross = Vector3.Cross(d, Vector3.UnitX);
                rotation = cross.LengthSquared() < 1e-12f
                    ? d.X > 0 ? Quaternion.Identity : Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI)
                    : Quaternion.CreateFromAxisAngle(Vector3.Normalize(cross), MathF.Atan2(cross.Length(), d.X));
            }
            if (rotation == Quaternion.Identity && offset == Vector3.Zero) continue;
            var origin = VehiclePose.Position(tag, 2, _pose.Bones);
            for (int i = 0; i < 3; i++)
            {
                var skin = Matrix4x4.Identity;
                if (_pose.Bones != null)
                {
                    skin = default;
                    foreach (var w in tag.Weights[i]) skin += _pose.Bones[w.BoneIndex] * w.Weight;
                    skin.M44 = 1;
                }
                if (!Matrix4x4.Invert(skin, out var inverse))
                    throw new InvalidDataException("Cannot invert the tag's skin transform. Try the bind pose.");
                Vector3 Rotate(Vector3 v) => ToModel(Vector3.Transform(ToGame(v), rotation));
                int address = tag.VertexOffset + i * 32;
                if (rotation != Quaternion.Identity)
                {
                    var normal = Vector3.TransformNormal(tag.Vertices[i].Normal, skin);
                    patches.Add(VectorPatch(address, Vector3.TransformNormal(Rotate(normal), inverse)));
                }
                if (i == 2 && offset == Vector3.Zero) continue;
                var point = VehiclePose.Position(tag, i, _pose.Bones);
                var adjusted = origin + Rotate(point - origin) + ToModel(offset);
                patches.Add(VectorPatch(address + 12, Vector3.Transform(adjusted, inverse)));
            }
        }
        Apply(patches, index);
    }

    private static Patch VectorPatch(int address, Vector3 v)
    {
        if (!float.IsFinite(v.LengthSquared())) throw new InvalidDataException("Invalid tag transform.");
        byte[] data = new byte[12];
        BinaryPrimitives.WriteSingleLittleEndian(data, v.X);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(4), v.Y);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(8), v.Z);
        return new(address, data);
    }

    public string ProposedName(int index, DamageRegion region)
    {
        var name = _names[index];
        if (VehiclePose.Region(name) == region) return name;
        string prefix = region switch
        {
            DamageRegion.Front => "nose_",
            DamageRegion.Back => "body_",
            DamageRegion.Left => "l_wing1_",
            DamageRegion.Right => "r_wing1_",
            DamageRegion.Unmapped => "mesh_",
            _ => throw new ArgumentOutOfRangeException(nameof(region))
        };
        return prefix + name;
    }

    public void Assign(int index, DamageRegion region)
    {
        var surface = Model.Surfaces[index];
        if (surface.IsBolt) throw new InvalidOperationException("A tag cannot be a damage surface.");
        string name = ProposedName(index, region);
        if (name == surface.Name) return;
        if (Model.Surfaces.Any(s => name.Equals(s.Name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Another surface already uses this name.");
        var bytes = EncodingDetector.Windows1252.GetBytes(name);
        if (bytes.Length > 63 || EncodingDetector.Windows1252.GetString(bytes) != name)
            throw new InvalidOperationException("The new surface name must fit in 63 Windows-1252 bytes.");
        var field = new byte[64];
        bytes.CopyTo(field, 0);
        if (name == _names[index]) _original.AsSpan(surface.NameOffset, 64).CopyTo(field);
        Apply([new(surface.NameOffset, field)], null);
    }

    private void Apply(List<Patch> patches, int? tag)
    {
        var before = new List<Patch>();
        try
        {
            foreach (var patch in patches)
            {
                var current = _data.AsSpan(patch.Offset, patch.Bytes.Length);
                if (current.SequenceEqual(patch.Bytes)) continue;
                before.Add(new(patch.Offset, current.ToArray()));
                patch.Bytes.CopyTo(current);
            }
            if (before.Count == 0) return;
            var updated = GlmReader.Read(_data);
            if (tag is int index && VehiclePose.BoltDirection(updated.Surfaces[index], _pose.Bones) == null)
                throw new InvalidDataException("The transform collapses the tag triangle.");
            Model = updated;
            _undo.Push(before);
        }
        catch
        {
            foreach (var old in before) old.Bytes.CopyTo(_data, old.Offset);
            throw;
        }
    }

    public void Undo()
    {
        if (!_undo.TryPop(out var previous)) return;
        foreach (var old in previous) old.Bytes.CopyTo(_data, old.Offset);
        Model = GlmReader.Read(_data);
    }

    public void Save(string target, string? looseEntry = null)
    {
        if (_source == null) throw new InvalidOperationException("Stage this model in Assets instead.");
        if (!Modified) throw new InvalidOperationException("Apply a change before saving.");
        string entry = Archive == null ? (looseEntry ?? EntryPath).Replace('\\', '/') : EntryPath;
        if (Archive == null && !entry.StartsWith("models/", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Enter a relative GLM path under models/.");
        SaveService.SaveModel(Archive, target, entry, _original, _data);
    }
}
