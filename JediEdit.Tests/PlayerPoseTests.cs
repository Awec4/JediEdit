using System.Numerics;
using System.Text;
using JediEdit.Models.Preview;
using JediEdit.Rendering;
using JediEdit.Services.Preview;
using JediEdit.Views;
using SkiaSharp;
using static JediEdit.Tests.ModelFixtures;

namespace JediEdit.Tests;

public sealed class PlayerPoseTests : TempFolderTests
{
    [Fact]
    public void MeasuredBoxHasOneScaleAcrossDepthAndViewsAndOrbitReturns()
    {
        var camera = new OrbitCamera { FieldOfViewDegrees = 30 };
        camera.Orbit(17, 22);
        camera.Pan(10, 15, 600);
        var before = camera.ViewProjection(2);
        float Width(float depth)
        {
            var p = camera.ViewProjection(2);
            var a = Vector4.Transform(new Vector4(depth * camera.Forward - camera.Right, 1), p);
            var b = Vector4.Transform(new Vector4(depth * camera.Forward + camera.Right, 1), p);
            return b.X / b.W - a.X / a.W;
        }
        Assert.NotEqual(Width(0), Width(2));
        camera.View = ModelView.Front;
        camera.Zoom(2);
        float width = Width(0);
        foreach (var (view, direction) in new[] { (ModelView.Front, -Vector3.UnitX), (ModelView.Side, -Vector3.UnitZ),
                     (ModelView.Rear, Vector3.UnitX), (ModelView.Top, -Vector3.UnitY) })
        {
            camera.View = view;
            camera.Orbit(70, 50);
            EffectFixtures.Near(direction, camera.Forward, .0001f);
            Assert.Equal(width, Width(0), .00001f);
            Assert.Equal(width, Width(2), .00001f);
        }
        camera.Reset();
        camera.View = ModelView.Perspective;
        Assert.Equal(before, camera.ViewProjection(2));
    }

    [Fact]
    public void ComparesOnlyBindJointsAndResolvesClipsByName()
    {
        static GlaBone Bone(string name, int parent, float z) =>
            new(name, 0, parent, Matrix4x4.CreateTranslation(0,0,z), Matrix4x4.CreateTranslation(0,0,-z));
        var hip = Bone("hip", -1, 5);
        var head = Bone("head", 0, 10);
        var joints = JointComparison.Compare([hip, head, Bone("leg",0,2), Bone("foot",2,0)],
            [hip, head, Bone("Leg",0,1), Bone("foot",2,0), Bone("wrist",0,7)]).ToArray();
        var leg = joints.Single(j => j.Joint == "leg");
        Assert.Equal(3, leg.Length);
        Assert.Equal(4, leg.Reference);
        Assert.Equal(.3f, leg.Ratio);
        Assert.Equal(.4f, leg.ReferenceRatio);
        Assert.Null(joints.Single(j => j.Joint == "wrist").Length);
        var poses = PlayerPose.Resolve([new("both_run1", 7, 3, 0, 15), new("OTHER", 0, 1, 0, 1), new("BOTH_STAND1", 4, 2, 0, 12)]);
        Assert.Equal(new[] { 4, 7 }, poses.Where(p => p.Clip != null).Select(p => p.Clip!.Start));
        Assert.Contains("unavailable", poses.Single(p => p.Action == "Walk").ToString());
    }

    [Fact]
    public void EveryPlayerTestClipResolvesByNameAndReportsAreCultureIndependent()
    {
        string[] names = ["BOTH_STAND1", "BOTH_WALK1", "BOTH_RUN1", "BOTH_STRAFE_LEFT1", "BOTH_STRAFE_RIGHT1",
            "BOTH_JUMP1", "BOTH_CROUCH1", "BOTH_ROLL_F", "BOTH_SABERFAST_STANCE", "BOTH_SABERSLOW_STANCE",
            "BOTH_SABERDUAL_STANCE", "BOTH_SABERSTAFF_STANCE", "BOTH_A1_T__B_", "BOTH_A2_T__B_",
            "BOTH_A3_T__B_", "BOTH_ATTACK1", "BOTH_PAIN1", "BOTH_KNOCKDOWN1", "BOTH_DEATH1"];
        var poses = PlayerPose.Resolve([.. names.Reverse().Select(n => new AnimationClip(n, 0, 2, 0, 10))]);
        Assert.Equal(names, poses.Select(p => p.Clip?.Name));
        Assert.Empty(JointComparison.Compare([], []));
        Assert.Null(GripOffset.Compare(Matrix4x4.Identity, Matrix4x4.CreateScale(0)));
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new("fr-FR");
            Assert.Contains("1.25", new JointComparison("hip", 1.25f, 1, .25f, .3f).ToString());
            Assert.Contains("3.5", new GripOffset(default, 3.5f).ToString());
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = culture; }
    }

    [Fact]
    public void HandLocalGripPreservesTranslationAndDetectsHalfTurn()
    {
        var hand = Matrix4x4.CreateRotationZ(1) * Matrix4x4.CreateTranslation(5,6,7);
        var local = Matrix4x4.CreateRotationY(MathF.PI) * Matrix4x4.CreateTranslation(1,2,3);
        var delta = GripOffset.Compare(hand, local * hand)!.Value;
        EffectFixtures.Near(new(1,2,3), delta.Offset, .00001f);
        Assert.Equal(180, delta.Degrees, .001f);
        Assert.Null(GripOffset.Compare(hand, null));
    }

    [Fact]
    public void AtlasExportFiltersSurfacePreservesSeamsAndRestoresOriginalSkinAfterStretch()
    {
        var token = TestContext.Current.CancellationToken;
        var mesh = GlmReader.Read(Glm("rig", Mesh("head", default), Mesh("sleeve", default)), token);
        var scene = ModelPreviewScene.Create(mesh, token);
        var pass = new PreparedPass(new(1, "cloth", TextureAddress.Repeat, TextureUsage.SrgbColor),
            new(32,16,new byte[2048]), null);
        var material = new PreparedMaterial(VisibleFaces.Front, new[] { pass });
        var vertices = scene.Vertices.ToArray();
        PreviewVertex a = new(default, Vector3.One, new(.125f,.25f)),
            b = new(Vector3.UnitX, Vector3.One, new(.375f,.25f)),
            c = new(Vector3.UnitY, Vector3.One, new(.125f,.75f));
        vertices[0] = a with { UV = new(.875f,.5f) };
        vertices[3] = a;
        vertices[4] = b;
        vertices[5] = c;
        scene = scene with { Vertices = vertices, Batches = new MaterialBatch[] { new(0,3,material), new(3,3,material) } };
        var layout = UvLayout.Select(scene, 1, default);
        Assert.Throws<InvalidDataException>(() => UvLayout.Select(scene, 3, default));
        var svg = Encoding.UTF8.GetString(layout.Export(vertices, true));
        Assert.Contains("M4 4L12 4L4 12Z", svg);
        Assert.DoesNotContain("M28 8", svg);
        using var png = SKBitmap.Decode(layout.Export(vertices, false));
        Assert.Equal((32,16), (png.Width,png.Height));
        Assert.NotEqual(0, png.GetPixel(8,4).Alpha);
        Assert.Equal(0, png.GetPixel(8,12).Alpha);
        Assert.Equal(Vector3.One, layout.Stretch(a,b,c));
        Assert.True(layout.Stretch(a,b with { Position = 3 * b.Position },c).Z < .2f);
        Assert.True(layout.Stretch(a,b,c with { Position = 3 * c.Position }).X < .2f);
        Assert.Equal(new Vector3(1,0,1), layout.Stretch(a,b,c with { UV = a.UV }));
        var session = new PreviewSession(vertices);
        session.SetModelMaterials(scene, scene.Batches, -1, layout);
        Assert.NotEqual(a.UV, session.Geometry.Span[3].UV);
        Assert.Equal(vertices[0], session.Geometry.Span[0]);
        session.SetModelMaterials(scene, scene.Batches, -1);
        Assert.Equal(a, session.Geometry.Span[3]);
        Assert.Same(material, session.Material.Batches.Span[1].Material);
    }

    [Fact]
    public async Task PortraitUsesSkinNameAndChosenCropAndKeepsCustomImageOnCancel()
    {
        Assert.Equal("blue", PlayerImages.SkinName("models/players/actor/model_blue.skin"));
        Assert.Equal("default", PlayerImages.SkinName("model.skin"));
        using var bitmap = new SKBitmap(32,16);
        bitmap.Erase(SKColors.Transparent);
        bitmap.Erase(SKColors.Blue, new(16,0,32,16));
        var bytes = PlayerImages.Crop(bitmap,1,0,1);
        using var icon = SKBitmap.Decode(bytes);
        Assert.Equal((256,256), (icon.Width,icon.Height));
        Assert.Equal(SKColors.Blue, icon.GetPixel(128,128));
        using var other = SKBitmap.Decode(PlayerImages.Crop(bitmap,0,0,1));
        Assert.Equal(0, other.GetPixel(128,128).Alpha);
        string target = Path.Combine(_dir,"icon_blue.png");
        File.WriteAllBytes(target,[5,6]);
        await ModelTools.PublishAsync(target,".png",bytes,() => Task.FromResult(false));
        Assert.Equal(new byte[] { 5,6 }, File.ReadAllBytes(target));
    }
}
