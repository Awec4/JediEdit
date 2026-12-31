using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using JediEdit.Services.Preview;

namespace JediEdit.Rendering;

// Playback state belongs to the viewport. Rebuilding a skin or a blade keeps each local clock.
internal sealed class AttachmentPlayback(TimeProvider? time = null)
{
    private readonly Dictionary<int, Player> _players = [];
    internal bool Running => _players.Values.Any(p => p.Clock.IsRunning);
    internal long ElapsedTicks { get; private set; }
    internal Matrix4x4? Muzzle { get; private set; }

    internal void Configure(ModelPreviewScene? scene)
    {
        var previous = new Dictionary<int, Player>(_players);
        _players.Clear();
        Muzzle = scene?.HeldMuzzle?.Transform;
        if (scene == null) return;
        foreach (var item in scene.Items)
        {
            var spec = item.Spec;
            var clip = item.Child.Clips.FirstOrDefault(c => c.Name == spec.Clip);
            double frame = spec.Frame;
            if (previous.TryGetValue(item.Id, out var old) && old.Item.Spec.Path == spec.Path &&
                old.Item.Spec.Frame == spec.Frame && old.Clock.Clip == clip && old.Item.Child.FrameCount == item.Child.FrameCount)
            {
                if (old.Item.Spec.Playing == spec.Playing)
                {
                    _players.Add(item.Id, new(item, old.Clock));
                    continue;
                }
                frame = old.Clock.Frame;
            }
            var clock = new Md3Timeline(time);
            clock.Reset(item.Child.FrameCount, clip);
            clock.Seek(frame);
            if (spec.Playing) clock.Toggle();
            _players.Add(item.Id, new(item, clock));
        }
    }

    internal void Suspend(bool suspend)
    {
        foreach (var player in _players.Values) player.Clock.SetSuspended(suspend);
    }

    internal string Grips(string socket) => socket.Length == 0 ? "" : string.Join(Environment.NewLine, _players.Values
        .Where(p => p.Item.Parent == null).Select(p =>
        {
            var match = p.Item.Sockets.FirstOrDefault(s => s.Name.Equals(socket, StringComparison.OrdinalIgnoreCase));
            var local = match.Name == null ? null : p.Socket(socket, match.Transform);
            var result = p.Mount is { } hand ? GripOffset.Compare(hand, local * hand) : null;
            return $"#{p.Item.Id} {p.Item.Anchor} · " + (result?.ToString() ?? $"Missing grip or anchor {socket}");
        }));

    internal void Write(ModelPreviewScene scene, Md3Sample sample, Matrix4x4[]? bones, Span<PreviewVertex> output)
    {
        ElapsedTicks = 0;
        foreach (var player in _players.Values)
        {
            player.Previous = player.Clock.Position;
            player.Clock.Tick();
            ElapsedTicks = Math.Max(ElapsedTicks, player.Elapsed);
        }
        WriteAt(scene, sample, bones, output, 0);
        // Contact sweeps may sample older child poses after this write.
        if (scene.HeldMuzzle is { } muzzle)
            Muzzle = _players[scene.Items[0].Id].Socket(muzzle.Name, muzzle.Transform);
    }

    internal void Crossings(List<Md3Timeline.Crossing> crossings)
    {
        foreach (var player in _players.Values)
            if (player.Elapsed > 0) player.Clock.Crossings(player.Previous, crossings);
    }

    internal void WriteAt(ModelPreviewScene scene, Md3Sample sample, Matrix4x4[]? bones, Span<PreviewVertex> output, long age)
    {
        foreach (var item in scene.Items)
        {
            var player = _players[item.Id];
            player.Sample(age);
            player.Mount = item.Parent == null ? item.Transform(scene.Md3, sample, bones)
                : _players[item.Parent.Id].Socket(item.Anchor, item.Local) * _players[item.Parent.Id].Mount;
            item.WriteChild(player.Vertices, player.Mount, scene.Md3 == null, scene.Center, scene.Scale, output);
        }
    }

    private sealed class Player(Equipment item, Md3Timeline clock)
    {
        internal Equipment Item => item;
        internal Md3Timeline Clock => clock;
        internal Md3Timeline.Cursor Previous;
        internal long Elapsed => clock.Position.Travel - Previous.Travel;
        private Md3Sample _sample;
        internal Matrix4x4? Mount;
        internal readonly PreviewVertex[] Vertices = item.Child.Vertices.ToArray();
        private readonly GlmAnimation.Player? _glm = item.Child.Glm is { } glm ? new(glm) : null;
        internal void Sample(long age)
        {
            _sample = age == 0 ? clock.Sample : clock.SampleAgo(Math.Min(age, Elapsed));
            _glm?.WriteVertices(_sample, Vertices);
            item.Child.Md3?.WriteVertices(_sample, Vertices);
        }

        internal Matrix4x4? Socket(string name, Matrix4x4 fallback)
        {
            bool Match(string s) => name.Equals(s, StringComparison.OrdinalIgnoreCase);
            if (item.Child.Md3 is { } md3)
                for (int i = 0; i < md3.Tags.Length; i++)
                    if (Match(md3.Tags[i].Name)) return md3.Tag(_sample, i).Transform;
            if (item.Child.GlmMesh?.Surfaces.FirstOrDefault(s => s.IsBolt && Match(s.Name)) is { } bolt)
                return VehiclePose.Bolt(bolt, _glm?.Bones)?.Transform;
            if (item.Child.Glm is { } glm && _glm != null)
                for (int i = 0; i < glm.Skeleton.Bones.Length; i++)
                    if (Match(glm.Skeleton.Bones[i].Name)) return fallback * _glm.Bones[i];
            return fallback;
        }
    }
}
