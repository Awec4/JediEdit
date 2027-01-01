using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace JediEdit.Services.Audio;

/// <summary>A path with one of its digit runs taken as the number of a variant.</summary>
internal sealed record VariantName(string Before, string Digits, string After, string Extension)
{
    public int Number => int.Parse(Digits, CultureInfo.InvariantCulture);
    internal string WithNumber(int number, int width) =>
        Before + number.ToString(CultureInfo.InvariantCulture).PadLeft(width, '0') + After + Extension;
}

internal sealed record VariantSet<T>(string Name, IReadOnlyList<(T Item, VariantName Name)> Items)
{
    public override string ToString() => Name;

    /// <summary>Numbers between the first and the last variant that no file has, as ranges.</summary>
    internal IReadOnlyList<(int First, int Last)> Gaps()
    {
        var numbers = Items.Select(i => i.Name.Number).Distinct().Order().ToArray();
        return numbers.Zip(numbers.Skip(1)).Where(p => p.Second > p.First + 1).Select(p => (p.First + 1, p.Second - 1)).ToArray();
    }
}

/// <summary>Finds sounds that differ only in a number, such as <c>step1.wav</c> and <c>step2.wav</c>.</summary>
internal static partial class SoundVariants
{
    // Longer runs are dates or identifiers.
    [GeneratedRegex("[0-9]+", RegexOptions.CultureInvariant)]
    private static partial Regex DigitRuns();

    /// <summary>Groups by folder and by the name around one number. A name with several numbers joins the larger set,
    /// then the one with the later number. The extension may differ because the game ignores it in references.</summary>
    internal static IReadOnlyList<VariantSet<T>> Group<T>(IEnumerable<T> items, Func<T, string> path)
    {
        var sets = new Dictionary<string, List<(T Item, VariantName Name)>>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in items)
        {
            string full = path(item);
            int folder = full.LastIndexOf('/') + 1, dot = full.LastIndexOf('.');
            if (dot < folder) dot = full.Length;
            foreach (Match run in DigitRuns().Matches(full[folder..dot]))
            {
                if (run.Length > 9) continue;
                int start = folder + run.Index, end = start + run.Length;
                string key = $"{full[..start]}#{full[end..dot]}";
                if (!sets.TryGetValue(key, out var list)) sets[key] = list = [];
                list.Add((item, new(full[..start], run.Value, full[end..dot], full[dot..])));
            }
        }
        var taken = new HashSet<T>();
        var result = new List<VariantSet<T>>();
        foreach (var (key, list) in sets.OrderByDescending(s => s.Value.Select(v => v.Name.Number).Distinct().Count())
                     .ThenByDescending(s => s.Value[0].Name.Before.Length).ThenBy(s => s.Key, StringComparer.OrdinalIgnoreCase))
        {
            var free = list.Where(v => !taken.Contains(v.Item)).ToArray();
            if (free.Select(v => v.Name.Number).Distinct().Count() < 2) continue;
            foreach (var (item, _) in free) taken.Add(item);
            result.Add(new(key, free.OrderBy(v => v.Name.Number).ThenBy(v => path(v.Item), StringComparer.OrdinalIgnoreCase).ToArray()));
        }
        return result.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    /// <summary>Repeats all positions forever in a shuffled order. The same seed gives the same order.
    /// A position never follows itself unless it is the only one.</summary>
    internal static IEnumerable<int> Shuffle(int count, int seed)
    {
        var random = new Random(seed);
        int previous = -1;
        while (count > 0)
        {
            int[] round = Enumerable.Range(0, count).ToArray();
            random.Shuffle(round);
            if (count > 1 && round[0] == previous) (round[0], round[^1]) = (round[^1], round[0]);
            foreach (int position in round) yield return position;
            previous = round[^1];
        }
    }
}
