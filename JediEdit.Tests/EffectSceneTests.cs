using System.Numerics;
using System.Text;
using JediEdit.Models.Game;
using JediEdit.Models.Preview;
using JediEdit.Rendering;
using JediEdit.Services.Preview;

namespace JediEdit.Tests;

/// <summary>How copies of an effect move, look and turn into triangles at fixed times.</summary>
public sealed class EffectSceneTests
{
    private const float Tolerance = .001f;

    /// <summary>A semicolon stands for a new line, because effect files have one value per line.</summary>
    private static EffectDefinition Read(string text) => EffectReader.Read(new GameFile(
        Encoding.UTF8.GetBytes(text.Replace(';', '\n')), "effects/test.efx", null, null, 0).Document);

    private static EffectSample[] At(string text, double milliseconds, int seed = 0)
    {
        var effect = Read(text);
        var simulator = new EffectSimulator(effect, seed);
        simulator.Seek(TimeSpan.FromMilliseconds(milliseconds));
        return [.. simulator.Live.ToArray().Select(p => EffectMotion.Sample(effect.Primitives[p.Primitive], p, milliseconds))];
    }

    private static EffectScene Scene(string text, string? materials = null)
    {
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        if (materials != null) profile.AddFile(new GameFile(Encoding.UTF8.GetBytes(materials), "shaders/t.shader", null, null, 0));
        var effect = Read(text);
        var prepared = EffectMaterials.PrepareAsync(effect, profile, GameRenderer.Classic).GetAwaiter().GetResult();
        // With this extent one game unit is one display unit.
        return new(effect, prepared, 1.6f) { ShowFloor = false };
    }

    private static PreviewVertex[] Build(EffectScene scene, double milliseconds, OrbitCamera? camera = null) =>
        scene.Build(TimeSpan.FromMilliseconds(milliseconds), camera ?? new(), 1).Vertices.ToArray();

    private static void Near(Vector3 expected, Vector3 actual, float tolerance = Tolerance) =>
        Assert.True(Vector3.Distance(expected, actual) < tolerance, $"Expected {expected}, got {actual}");

    [Fact]
    public void Particle_StartMidpointAndExpiry()
    {
        const string text = """
            Particle
            {
                life 1000
                origin 5 0 0
                velocity 100 0 0
                gravity -40
                flags useAlpha
                size { start 2; end 6; flags linear }
                rgb { start 1 0 0; end 0 0 1; flags linear }
                alpha { start 1; end 0; flags linear }
            }
            """;
        var start = Assert.Single(At(text, 0));
        Near(new(0, 0, 5), start.Position);
        Assert.Equal((2, 1), (start.Size, start.Alpha));
        Assert.Equal(new Vector3(1, 0, 0), start.Color);

        var middle = Assert.Single(At(text, 500));
        Near(new(0, 0, 5 + 50 - 5), middle.Position);
        Assert.Equal(4, middle.Size, Tolerance);
        Assert.Equal(.5f, middle.Alpha, Tolerance);
        Near(new(.5f, 0, .5f), middle.Color);

        var end = Assert.Single(At(text, 1000));
        Near(new(0, 0, 5 + 100 - 20), end.Position);
        Assert.Equal(6, end.Size, Tolerance);
        Assert.Equal(0, end.Alpha, Tolerance);
        Assert.Empty(At(text, 1010));
    }

    [Theory]
    [InlineData("", 0, 1000, 250, 1)]
    [InlineData("linear", 0, 1000, 250, .75)]
    [InlineData("nonlinear", 50, 1000, 250, 1)]
    [InlineData("nonlinear", 50, 1000, 750, .5)]
    [InlineData("linear nonlinear", 50, 1000, 750, .375)]
    [InlineData("clamp", 50, 1000, 250, .5)]
    [InlineData("clamp", 50, 1000, 750, 0)]
    [InlineData("wave", 2, 1000, 500, -1)]
    [InlineData("nonlinear", 100, 1000, 1000, 1)]
    [InlineData("clamp", 0, 1000, 0, 0)]
    [InlineData("linear", 0, 0, 0, 1)]
    public void Transitions_FollowTheGameCurves(string flags, float parameter, int life, double age, float expected)
    {
        var size = Read($"Particle {{ size {{ flags {flags} }} }}").Primitives.Single().Size;
        Assert.Equal(expected, EffectMotion.Weight(size.Flags, parameter, age, life), Tolerance);
    }

    [Fact]
    public void Reader_KeepsDefaultsForMissingAndIncompleteValues()
    {
        var primitive = Read("""
            Particle
            {
                origin 1 2
                velocity 1 2 3 4 5 6
                flags usealpha unknown
                flags setShaderTime
                size { start 3; flags linear bad worse unknown }
                shaders;[;gfx/a;gfx/b;]
            }
            """).Primitives.Single();
        Assert.Equal(default, primitive.Origin);
        Assert.Equal(new EffectVectorRange(new(1, 2, 3), new(4, 5, 6)), primitive.Velocity);
        Assert.Equal(EffectFlags.UseAlpha | EffectFlags.SetShaderTime, primitive.Flags);
        Assert.Equal(new EffectRange(3), primitive.Size.Start);
        Assert.Equal(new EffectRange(1), primitive.Size.End);
        Assert.Equal(EffectTransitionFlags.None, primitive.Size.Flags);
        Assert.Equal(["gfx/a", "gfx/b"], primitive.Shaders.ToArray());
        Assert.Equal(new EffectRange(10), primitive.Radius);
    }

    [Fact]
    public void ColourIsDarkenedWithoutUseAlpha()
    {
        const string values = "rgb { start 1 .5 0; end 1 .5 0 }; alpha { start .5; end .5 }";
        var dark = Assert.Single(At($"Particle {{ {values} }}", 0));
        Near(new(.5f, .25f, 0), dark.Color);
        Assert.Equal(0, dark.Alpha);
        var clear = Assert.Single(At($"Particle {{ flags useAlpha {values} }}".Replace("useAlpha ", "useAlpha\n"), 0));
        Near(new(1, .5f, 0), clear.Color);
        Assert.Equal(.5f, clear.Alpha);
    }

    [Fact]
    public void RgbComponentInterpolation_KeepsTheRangeOnOneLine()
    {
        const string rgb = "count 30\nrgb { start 0 0 0 1 1 1; end 0 0 0 1 1 1 }";
        Assert.All(At($"Particle {{\nspawnFlags rgbComponentInterpolation\n{rgb} }}", 0),
            s => Assert.True(s.Color.X == s.Color.Y && s.Color.Y == s.Color.Z));
        Assert.Contains(At($"Particle {{\n{rgb} }}", 0), s => s.Color.X != s.Color.Y);
    }

    [Fact]
    public void SpawnShapes_StayOnTheirSurface()
    {
        var sphere = At("OrientedParticle {\ncount 40\nspawnFlags orgOnSphere axisFromSphere\nradius 7\nheight 7 }", 0);
        Assert.Equal(40, sphere.Length);
        Assert.All(sphere, s =>
        {
            Assert.Equal(7, s.Position.Length(), .01f);
            Near(Vector3.Normalize(s.Position), s.Normal, .01f);
        });
        var cylinder = At("Particle {\ncount 40\nspawnFlags orgOnCylinder\nradius 7\nheight 20 }", 0);
        Assert.All(cylinder, s =>
        {
            Assert.Equal(7, new Vector2(s.Position.X, s.Position.Y).Length(), .01f);
            Assert.InRange(s.Position.Z, -10, 10);
        });
        Assert.True(cylinder.Max(s => s.Position.Z) - cylinder.Min(s => s.Position.Z) > 10);
    }

    [Fact]
    public void RandRotAroundFwd_TurnsUpAgainstTheDefault()
    {
        // The game takes the cross product the other way round here than for the default axis.
        Assert.Equal(-15, Side(""), .01f);
        Assert.Equal(15, Side("spawnFlags randRotAroundFwd"), .01f);

        static float Side(string flags)
        {
            string text = $"Particle {{ life 1000;{flags};origin 0 3 0;velocity 0 0 5 }}";
            var start = Assert.Single(At(text, 0)).Position;
            return Vector3.Cross(start, Assert.Single(At(text, 1000)).Position - start).Z;
        }
    }

    [Fact]
    public void AxisFromCylinder_UsesTheWorldUp()
    {
        var copies = At("Particle { count 20;life 1000;spawnFlags orgOnCylinder axisFromSphere;radius 10;height 0;velocity 0 0 5 }", 1000);
        Assert.All(copies, s => Assert.Equal(5, s.Position.Z, .01f));
    }

    [Theory]
    [InlineData("Particle { delay 5000;life 50;size { start 100;end 100 } }", 100)]
    [InlineData("Light { delay 5000;life 50;size { start 100;end 100 } }", 30)]
    [InlineData("Particle { life 5000;velocity 100 0 0 }", 501)]
    [InlineData("Sound { }", 32)]
    public void Extent_CountsLateCopies(string text, float expected) =>
        Assert.Equal(expected, EffectScene.FindExtent(Read(text)), .01f);

    [Fact]
    public void OrientedParticle_OnlyUsesOrigin2OnModels()
    {
        const string text = "OrientedParticle { origin2 0 90 90 }";
        Near(Vector3.UnitZ, Assert.Single(At(text, 0)).Normal);
        Assert.Contains("origin2", EffectMaterials.Limitations(Read(text).Primitives[0]));
        Assert.Empty(EffectMaterials.Limitations(Read("OrientedParticle { }").Primitives[0]));
    }

    [Fact]
    public void RotationSlowsDown()
    {
        const string text = "Particle {\nlife 2000\nrotation 10\nrotationDelta 5 }";
        float At0 = At(text, 0)[0].Rotation, At1 = At(text, 1000)[0].Rotation, At2 = At(text, 2000)[0].Rotation;
        Assert.Equal(10, At0, Tolerance);
        Assert.InRange(At1 - At0, 35, 37);
        Assert.InRange(At2 - At1, 17, 19);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1.1f, .6f)]
    [InlineData(-2, -1.2f)]
    public void Particle_FacesTheCamera(float yaw, float pitch)
    {
        var camera = new OrbitCamera();
        camera.Orbit(yaw * 100, pitch * 100);
        var vertices = Build(Scene("Particle {\nsize { start 2; end 2 } }"), 0, camera);
        Assert.Equal(6, vertices.Length);
        Assert.All(vertices, v =>
        {
            Assert.Equal(0, Vector3.Dot(v.Position, camera.Forward), Tolerance);
            Assert.Equal(2, Math.Abs(Vector3.Dot(v.Position, camera.Right)), Tolerance);
            Assert.Equal(2, Math.Abs(Vector3.Dot(v.Position, camera.Up)), Tolerance);
            // The image is upright and not mirrored.
            Assert.Equal(v.UV.X * 2 - 1, Vector3.Dot(v.Position, camera.Right) / 2, Tolerance);
            Assert.Equal(1 - v.UV.Y * 2, Vector3.Dot(v.Position, camera.Up) / 2, Tolerance);
        });
        AssertVisible(vertices, camera);
    }

    /// <summary>One-sided materials show clockwise triangles.</summary>
    private static void AssertVisible(PreviewVertex[] vertices, OrbitCamera camera)
    {
        for (int i = 0; i < vertices.Length; i += 3)
        {
            var normal = Vector3.Cross(vertices[i + 1].Position - vertices[i].Position, vertices[i + 2].Position - vertices[i].Position);
            Assert.True(Vector3.Dot(normal, camera.Forward) > 0);
        }
    }

    [Fact]
    public void HidingOneParticle_LeavesTheOtherUnchanged()
    {
        const string text = """
            Particle { origin 1 0 0 2 0 0; 
             size { start 1 3; end 1 3 } }
            Particle { origin 3 0 0 4 0 0
             size { start 1 3; end 1 3 } }
            """;
        var scene = Scene(text);
        var both = Build(scene, 20);
        Assert.Equal(12, both.Length);
        scene.SetVisible(0, false);
        Assert.Equal(both[6..], Build(scene, 20));
        scene.SetVisible(0, true);
        scene.SetVisible(1, false);
        Assert.Equal(both[..6], Build(scene, 20));
        scene.SetVisible(0, false);
        Assert.Empty(Build(scene, 20));
        scene.SetVisible(0, true);
        scene.SetVisible(1, true);
        Assert.Equal(both, Build(scene, 20));
        Assert.Empty(Build(scene, 60));
    }

    [Fact]
    public void OrientedParticle_KeepsItsDirectionWhileOrbiting()
    {
        var scene = Scene("OrientedParticle {\nrotation 30\nsize { start 2; end 2 } }");
        var camera = new OrbitCamera();
        var before = Build(scene, 0, camera);
        camera.Orbit(120, 45);
        Assert.Equal(before, Build(scene, 0, camera));
        // Up in the game is up in the preview, so this one lies flat.
        Assert.All(before, v =>
        {
            Assert.Equal(0, v.Position.Y, Tolerance);
            Assert.Equal(2 * MathF.Sqrt(2), v.Position.Length(), Tolerance);
        });
    }

    [Fact]
    public void Line_TurnsAroundItsLengthWhileOrbiting()
    {
        var scene = Scene("Line {\norigin -1 0 0\norigin2 2 0 0\nsize { start .5; end .5 } }");
        var camera = new OrbitCamera();
        foreach (var orbit in new[] { Vector2.Zero, new(150, 40), new(-300, -20) })
        {
            camera.Orbit(orbit.X, orbit.Y);
            var vertices = Build(scene, 0, camera);
            Assert.Equal(6, vertices.Length);
            Assert.All(vertices, v =>
            {
                Assert.Equal(v.UV.Y == 0 ? -1 : 2, v.Position.Y, Tolerance);
                Assert.Equal(.5f, new Vector2(v.Position.X, v.Position.Z).Length(), Tolerance);
            });
            var side = vertices[0].Position - vertices[1].Position;
            Assert.Equal(0, Vector3.Dot(side, camera.Eye - vertices[0].Position with { X = 0, Z = 0 }), .01f);
        }
    }

    [Fact]
    public void Tail_KeepsItsLengthBehindTheMotionWhileOrbiting()
    {
        const string text = """
            Tail
            {
                life 1000
                velocity 10 0 0
                size { start .5; end .5 }
                length { start 1; end 3; flags linear }
            }
            """;
        var scene = Scene(text);
        var camera = new OrbitCamera();
        foreach (int time in new[] { 0, 500, 1000 })
        {
            camera.Orbit(70, 15);
            var vertices = Build(scene, time, camera);
            Assert.Equal(6, vertices.Length);
            float head = time * .01f, length = 1 + time * .002f;
            Assert.All(vertices, v => Assert.Equal(v.UV.Y == 0 ? head : head - length, v.Position.Y, .01f));
        }

        Assert.Empty(Build(Scene("Tail { }"), 0));
    }

    [Fact]
    public void TracedLine_HasABoundedLength()
    {
        var line = Assert.Single(At("Line { spawnFlags org2FromTrace }", 0));
        Near(new(0, 0, EffectMotion.TraceLength), line.End);
        Assert.Contains("no surface", EffectMaterials.Limitations(Read("Line { spawnFlags org2FromTrace }").Primitives[0]));
    }

    [Fact]
    public void Light_ChecksRadiusFadeAndExpiry()
    {
        var scene = Scene("""
            Light
            {
                life 1000
                origin 10 0 0
                size { start 50; end 50 }
                rgb { start 1 .5 0; end 0 0 0; flags linear }
            }
            """);
        Build(scene, 0);
        var start = Below(0);
        Near(new(1 - .04f, (1 - .04f) / 2, 0), start);
        Assert.True(Below(40).X < Below(20).X);
        Assert.True(Below(45).X > 0);
        Assert.Equal(Vector3.Zero, Below(49.5f));
        Assert.Equal(Vector3.Zero, scene.LightAt(Vector3.Zero, -Vector3.UnitZ));

        Build(scene, 500);
        Near(start / 2, Below(0));
        Build(scene, 1000);
        Near(Vector3.Zero, Below(0));
        Build(scene, 1010);
        Assert.Equal(Vector3.Zero, Below(0));
        Build(scene, 0);
        Near(start, Below(0));
        scene.SetVisible(0, false);
        Build(scene, 0);
        Assert.Equal(Vector3.Zero, Below(0));

        Vector3 Below(float side) => scene.LightAt(new(side, 0, 0), Vector3.UnitZ);
    }

    [Fact]
    public void Light_BrightensTheFloor()
    {
        var scene = Scene("Light {\nlife 100\norigin 1 0 0\nsize { start 4; end 4 } }");
        scene.ShowFloor = true;
        float lit = Build(scene, 0).Max(v => v.Color.X);
        var dark = Build(scene, 110);
        Assert.NotEmpty(dark);
        Assert.True(lit > 1.5f * dark.Max(v => v.Color.X));
    }

    [Fact]
    public void Flash_FadesWithDistanceAndDirection()
    {
        Assert.Equal(1, EffectScene.FlashStrength(new(0, 0, .001f), Vector3.UnitZ), Tolerance);
        Assert.Equal(.75f, EffectScene.FlashStrength(new(0, 0, 450), Vector3.UnitZ), Tolerance);
        Assert.Equal(0, EffectScene.FlashStrength(new(0, 0, 901), Vector3.UnitZ));
        Assert.Equal(0, EffectScene.FlashStrength(new(0, 0, -200), Vector3.UnitZ));
        Assert.True(EffectScene.FlashStrength(new(0, 0, -50), Vector3.UnitZ) > 0);
    }

    [Fact]
    public void Flash_CoversTheViewUntilItExpires()
    {
        const string look = "life 100\nshaders;[;gfx/flash;]\nrgb { start 1 1 1; end 0 0 0; flags linear }";
        const string shader = "gfx/flash { { map $whiteimage\nblendFunc GL_ONE GL_ONE\nrgbGen vertex\n} }";
        var scene = Scene($"Flash {{\n{look}\n}}", shader);
        var camera = new OrbitCamera();
        var start = Build(scene, 0, camera);
        var clip = start.Select(v => Vector4.Transform(v.Position, camera.ViewProjection(1))).Select(p => p / p.W).ToArray();
        Assert.All(clip, p => Assert.True(Math.Abs(p.X) > .99f && Math.Abs(p.Y) > .99f && p.Z is > -1 and < 1));
        AssertVisible(start, camera);
        float middle = Build(scene, 50, camera)[0].Color.X;
        Assert.Equal(start[0].Color.X / 2, middle, .01f);
        Assert.Empty(Build(scene, 110, camera));

        var small = Build(Scene($"Flash {{\nflags localizedFlash\nsize {{ start 4; end 4 }}\n{look}\n}}", shader), 0, camera);
        Assert.All(small.Select(v => Vector4.Transform(v.Position, camera.ViewProjection(1))),
            p => Assert.Equal(4 * 5 / 320f, Math.Abs(p.X / p.W), .01f));
        // The game draws no flash without a shader.
        Assert.Empty(Build(Scene("Flash { life 100 }"), 0));
    }

    [Fact]
    public async Task Materials_AreSharedAndReportWhatIsMissing()
    {
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        profile.AddFile(new GameFile(
            Encoding.UTF8.GetBytes("gfx/a { { map $whiteimage\nblendFunc GL_ONE GL_ONE\nrgbGen entity\nalphaGen oneMinusEntity\n} }"),
            "shaders/t.shader", null, null, 0));
        var effect = Read("""
            Particle {;shaders;[;gfx/a;gfx/none;];}
            Line {;shaders;[;GFX/A;];}
            Tail { }
            Sound { sounds;[;sound/a;];}
            """);
        var result = await EffectMaterials.PrepareAsync(effect, profile, GameRenderer.Classic);
        Assert.Equal(2, result.Materials.Length);
        Assert.Equal([0, 1], result.ByPrimitive[0].ToArray());
        Assert.Equal([0], result.ByPrimitive[1].ToArray());
        Assert.Empty(result.ByPrimitive[2]);
        Assert.Empty(result.ByPrimitive[3]);
        var pass = result.Materials[0].Passes.Span[0].Definition;
        Assert.Equal((ColourSource.Vertex, ColourSource.InverseVertex), (pass.Rgb, pass.Alpha));
        Assert.Contains(result.Warnings, w => w.Contains("Tail 3 has no shader"));
        Assert.Contains(result.Warnings, w => w.Contains("useAlpha"));
        Assert.DoesNotContain(result.Warnings, w => w.Contains("ntity"));

        // Rend2 does not light sprites, so they keep their colour.
        result = await EffectMaterials.PrepareAsync(effect, profile, GameRenderer.Rend2);
        pass = result.Materials[0].Passes.Span[0].Definition;
        Assert.Equal((ColourSource.Vertex, null), (pass.Rgb, pass.Lighting));
        Assert.DoesNotContain(result.Warnings, w => w.Contains("light"));
    }

    [Fact]
    public async Task Materials_NameThePrimitivesThatShareAMissingShaderOnce()
    {
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        var effect = Read(string.Join("\n", Enumerable.Repeat("Particle {;shaders;[;gfx/none;];}", 5)));
        var result = await EffectMaterials.PrepareAsync(effect, profile, GameRenderer.Classic);
        Assert.StartsWith("Particle 1, Particle 2, Particle 3 and 2 more: 'gfx/none'",
            Assert.Single(result.Warnings, w => w.Contains("useAlpha")));
    }

    [Fact]
    public void MaterialTime_StartsWithTheCopyWhenAsked()
    {
        const string shader = "gfx/a { { map $whiteimage\n} }";
        var own = Scene("Particle {\ncount 2\ndelay 100\nflags setShaderTime\nshaders;[;gfx/a;];}", shader);
        var batch = Assert.Single(own.Build(TimeSpan.FromMilliseconds(120), new(), 1).Batches.ToArray());
        Assert.Equal((12, TimeSpan.FromMilliseconds(100)), (batch.Count, batch.Start));
        var shared = Scene("Particle {\ndelay 100\nshaders;[;gfx/a;];}", shader);
        Assert.Equal(TimeSpan.Zero, Assert.Single(shared.Build(TimeSpan.FromMilliseconds(120), new(), 1).Batches.ToArray()).Start);
    }
}
