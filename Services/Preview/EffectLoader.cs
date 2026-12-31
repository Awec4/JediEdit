using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JediEdit.Models.Game;
using JediEdit.Models.Preview;

namespace JediEdit.Services.Preview;

/// <summary>Reads an effect together with the effects it starts, using the files the game would use.</summary>
public static class EffectLoader
{
    public const int MaxNested = 64;

    /// <summary>Call on the UI thread, because it reads unsaved edits.</summary>
    public static EffectDefinition Load(GameProfile profile, GameFile file)
    {
        var root = EffectReader.Read(file.Document, file) with { Name = Key(AssetReferences.EffectName(file)) };
        if (root.Primitives.All(p => p.Starts.IsEmpty)) return root;

        var winners = profile.Files.Where(EffectDependencies.IsSource).GroupBy(f => Key(AssetReferences.EffectName(f)))
            .ToDictionary(g => g.Key, g => g.ToList());
        var resolver = new AssetResolver(profile);
        var effects = new Dictionary<string, EffectDefinition> { [root.Name] = root };
        var order = new List<EffectDefinition> { root };
        var problems = new List<string>();
        var missing = new HashSet<string>();
        for (int i = 0; i < order.Count; i++)
        {
            foreach (var primitive in order[i].Primitives)
            {
                foreach (string name in primitive.Starts)
                {
                    string key = Key(name);
                    if (effects.ContainsKey(key) || missing.Contains(key)) continue;
                    if (order.Count > MaxNested)
                    {
                        problems.Add($"The preview only starts {MaxNested} different nested effects.");
                        return Finish();
                    }

                    if (Read(key) is not { } effect)
                    {
                        missing.Add(key);
                        problems.Add($"{primitive.Label}: Missing effect '{name}'.");
                        continue;
                    }

                    effect = effect with
                    {
                        Name = key, Primitives = [.. effect.Primitives.Select(p => p with { Label = $"{key} · {p.Label}" })]
                    };
                    effects.Add(key, effect);
                    order.Add(effect);
                }
            }
        }

        return Finish();

        EffectDefinition Finish()
        {
            FindCycles(root, effects, problems);
            return root with { Nested = [.. order.Skip(1)], Problems = [.. problems] };
        }

        EffectDefinition? Read(string key)
        {
            if (winners.TryGetValue(key, out var files))
            {
                var winner = DuplicateResolver.Winner(files)!;
                return EffectReader.Read(winner.Document, winner);
            }
            // A loose file in the game folder that is not part of the profile's file list.
            string path = $"effects/{key}.efx";
            try
            {
                if (AssetIndex.GamePath(path) == null || resolver.Resolve(path) is not { } source) return null;
                byte[] bytes = AssetResolver.ReadSource(source, AssetResolver.MaxAssetBytes);
                var loose = new GameFile(bytes, path, null, source.LoosePath, 0);
                return EffectReader.Read(loose.Document, loose);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                return null;
            }
        }
    }

    internal static string Key(string name) => AssetReferences.KeyOf(new AssetReference("effect", name)).Name;

    private static void FindCycles(EffectDefinition root, Dictionary<string, EffectDefinition> effects, List<string> problems)
    {
        var path = new List<string>();
        var done = new HashSet<string>();
        Visit(root);

        // The depth is at most the number of nested effects.
        void Visit(EffectDefinition effect)
        {
            path.Add(effect.Name);
            foreach (string key in effect.Primitives.SelectMany(p => p.Starts).Select(Key).Distinct())
            {
                int start = path.IndexOf(key);
                if (start >= 0)
                    problems.Add($"{string.Join(" → ", path.Skip(start).Append(key))} starts itself again and may never end. " +
                        $"The preview stops after {EffectSimulator.MaxDepth} nested effects.");
                else if (!done.Contains(key) && effects.TryGetValue(key, out var next)) Visit(next);
            }

            path.RemoveAt(path.Count - 1);
            done.Add(effect.Name);
        }
    }
}
