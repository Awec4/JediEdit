using System.Numerics;
using JediEdit.Models.Game;
using JediEdit.Rendering;
using JediEdit.Services.Preview;
using JediEdit.ViewModels;
using static JediEdit.Tests.ModelFixtures;

namespace JediEdit.Tests;

public sealed class EquipmentTests : TempFolderTests
{
    private ModelPreviewViewModel Open(byte[] character)
    {
        File.WriteAllBytes(Path.Combine(_dir, "body.glm"), character);
        File.WriteAllBytes(Path.Combine(_dir, "hilt.glm"), Glm("static", Mesh("grip", default)));
        var vm = new ModelPreviewViewModel();
        vm.SetContext(new GameProfile(new ProfileSettings { GameDirectory = _dir }), null);
        vm.Path = "body.glm";
        vm.EquipmentPath = "hilt.glm";
        vm.Active = true;
        return vm;
    }

    [Fact]
    public async Task GripTracksBothHandsDuringRotationAndTranslation()
    {
        File.WriteAllBytes(Path.Combine(_dir, "rig.gla"), Gla((Turn(0), default), (Turn(90), Vector3.UnitX)));
        var vm = Open(Glm("rig", Mesh("body", default), Tag("*R_HAND", Vector3.UnitX),
            Tag("*l_hand", -Vector3.UnitX)));
        foreach (bool left in new[] { false, true, false })
        {
            vm.LeftHand = left;
            await vm.Loading;
            var scene = Assert.IsType<ModelPreviewScene>(vm.Preview);
            Assert.Equal(6, scene.Vertices.Length);
            var grip = scene.Surfaces[1];
            Assert.Equal(("grip", "textures/test", 3, 3, -1), (grip.Name, grip.Shader, grip.First, grip.Count, grip.Owner));
            Assert.Equal([0, 1, 2], grip.Indices);
            Assert.Equal(2, scene.Batches.Length);
            var animation = Assert.IsType<GlmAnimation>(scene.Glm);
            var player = new GlmAnimation.Player(animation);
            var vertices = new PreviewVertex[6];
            foreach (float fraction in new[] { 0f, .5f, 1f })
            {
                player.WriteVertices(new(0, 1, fraction), vertices);
                if (fraction == 0) Assert.Equal(scene.Vertices.ToArray(), vertices);
                var hand = Vector3.Transform(Vector3.UnitX, Turn(90 * fraction)) * (left ? -1 : 1);
                var offset = new Vector3(-hand.Y, 0, -hand.X) * animation.Scale;
                Near(vertices[0].Position + offset, vertices[3].Position);
                Near(vertices[3].Position + Vector3.UnitY * animation.Scale, vertices[4].Position);
            }
        }
        vm.DetachEquipment();
        await vm.Loading;
        Assert.Single(vm.Preview!.Surfaces);
    }

    [Fact]
    public async Task MissingBoltOrUnreadableWeaponLeavesBindPoseVisible()
    {
        var vm = Open(Glm("absent", Mesh("body", default), Tag("*r_hand", default)));
        await vm.Loading;
        Assert.Equal(6, vm.Preview!.Vertices.Length);
        vm.LeftHand = true;
        await vm.Loading;
        Assert.Contains("left hand", vm.Preview!.Warnings);
        Assert.Equal(3, vm.Preview.Vertices.Length);
        vm.LeftHand = false;
        vm.EquipmentPath = "missing.md3";
        await vm.Loading;
        Assert.Contains("Cannot attach missing.md3", vm.Preview!.Warnings);
        Assert.Single(vm.Preview.Surfaces);
    }

    [Fact]
    public async Task Md3WeaponUsesInterpolatedTagAndAuthoredFirstFrame()
    {
        var body = Md3ReaderTests.Fixture();
        for (int i = 0; i < 2; i++)
            "tag_weapon"u8.CopyTo(body.AsSpan(108 + 2 * 56 + i * 112));
        File.WriteAllBytes(Path.Combine(_dir, "body.md3"), body);
        File.WriteAllBytes(Path.Combine(_dir, "weapon.md3"), Md3ReaderTests.Fixture());
        var vm = new ModelPreviewViewModel();
        vm.SetContext(new GameProfile(new ProfileSettings { GameDirectory = _dir }), null);
        vm.Path = "body.md3";
        vm.EquipmentPath = "weapon.md3";
        vm.Active = true;
        await vm.Loading;
        var combined = Assert.IsType<ModelPreviewScene>(vm.Preview);
        var vertices = new PreviewVertex[12];
        var md3 = combined.Md3!;
        md3.WriteVertices(default, vertices);
        Assert.Equal(combined.Vertices.ToArray(), vertices);
        var scale = Vector3.Distance(vertices[0].Position, vertices[2].Position) / MathF.Sqrt(2);
        foreach (float fraction in new[] { 0f, .5f, 1f })
        {
            var sample = new Md3Sample(0, 1, fraction);
            md3.WriteVertices(sample, vertices);
            var tag = Assert.Single(md3.Markers(sample));
            Near(tag.Origin + tag.TagDirection!.Value * scale, vertices[8].Position);
        }
    }

    private static void Near(Vector3 expected, Vector3 actual) =>
        Assert.True(Vector3.Distance(expected, actual) < .001f, $"Expected {expected}, got {actual}");
}
