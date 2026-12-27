using System.Numerics;
using System.Text;
using JediEdit.Models.Game;
using JediEdit.Models.Preview;
using JediEdit.Rendering;
using JediEdit.Services.Preview;

namespace JediEdit.Tests;

/// <summary>Effects from text. A semicolon stands for a new line, because effect files have one value per line.</summary>
internal static class EffectFixtures
{
    internal static GameFile File(string name, string text, string? archive = null, int order = 0) =>
        new(Encoding.UTF8.GetBytes(text.Replace(';', '\n')), $"effects/{name}.efx", archive, null, order);

    internal static GameProfile Profile(params (string Name, string Text)[] effects)
    {
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        for (int i = 0; i < effects.Length; i++) profile.AddFile(File(effects[i].Name, effects[i].Text, null, i));
        return profile;
    }

    /// <summary>Loads the effect "test", which can start the others.</summary>
    internal static EffectDefinition Load(string text, params (string Name, string Text)[] nested)
    {
        var profile = Profile([("test", text), .. nested]);
        return EffectLoader.Load(profile, profile.Files[0]);
    }

    internal static EffectParticle[] At(EffectSimulator simulator, double milliseconds)
    {
        simulator.Seek(TimeSpan.FromMilliseconds(milliseconds));
        return simulator.Live.ToArray();
    }

    /// <summary>The label of each copy and how it looks at a time.</summary>
    internal static (string Label, EffectSample Sample)[] Samples(EffectSimulator simulator, double milliseconds) =>
        [.. At(simulator, milliseconds).Select(copy =>
        {
            var primitive = simulator.Effect.AllPrimitives[copy.Primitive];
            return (primitive.Label, EffectMotion.Sample(primitive, copy, milliseconds));
        })];

    /// <summary>From this distance one game unit is one display unit.</summary>
    internal static EffectScene Scene(EffectDefinition effect, GameProfile? profile = null, EffectGround? ground = null, int seed = 0) =>
        new(effect, Prepare(effect, profile), new(default, 5), seed, ground: ground) { ShowFloor = false };

    internal static EffectMaterials Prepare(EffectDefinition effect, GameProfile? profile = null) =>
        EffectMaterials.PrepareAsync(effect, profile ?? Profile(), GameRenderer.Classic).GetAwaiter().GetResult();

    /// <summary>The vertices of a frame in game units, with Z up.</summary>
    internal static PreviewVertex[] Build(EffectScene scene, double milliseconds, OrbitCamera? camera = null) =>
        [.. scene.Build(TimeSpan.FromMilliseconds(milliseconds), camera ?? new(), 1).Vertices.ToArray()
            .Select(v => v with { Position = new(v.Position.X, -v.Position.Z, v.Position.Y) })];

    internal static void Near(Vector3 expected, Vector3 actual, float tolerance = .01f) =>
        Assert.True(Vector3.Distance(expected, actual) < tolerance, $"Expected {expected}, got {actual}");
}
