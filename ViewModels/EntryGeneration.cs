using System;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;

namespace JediEdit.ViewModels;

/// <summary>One entry and its live field bindings for the lifetime of a generation dialog.</summary>
internal sealed class EntryGeneration(EntryFormViewModel form, GameFile file, string? header, IEnumerable<RandomField> rows)
{
    internal const int Attempts = 100;
    private readonly int _revision = file.Revision;
    internal Dictionary<FieldViewModel, string> Values { get; } = [];

    internal bool IsCurrent()
    {
        if (file.Revision != _revision || form.HasPendingEdits || form.HasRejectedValue) return false;
        var current = form.AllTabs.SelectMany(s => s.TabFields).ToHashSet();
        return rows.All(row => current.Contains(row.Field));
    }

    internal IEnumerable<bool> Candidates(int seed, IReadOnlyList<(RandomField Row, Func<Random, string?> Sample)> rolls)
    {
        var random = new Random(seed);
        for (int attempt = 0; attempt < Attempts; attempt++)
        {
            Values.Clear();
            foreach (var (row, sample) in rolls)
            {
                if (sample(random) is not string value) break;
                Values[row.Field] = value;
            }
            yield return Values.Count == rolls.Count;
        }
    }

    internal string DescribeChanges() => string.Join("\n", rows.Where(r => Values.ContainsKey(r.Field)).Select(r =>
        $"{r.Label}   {(r.Field.Value.Length == 0 ? "(unset)" : r.Field.Value)} \u2192 {Values[r.Field]}"));

    internal FaDocument PreviewCopy()
    {
        var copy = file.ParseCopy(file.EditedText);
        // Keep original indices stable when a roll also inserts a missing field or attack.
        var roots = copy.Tokens.ToArray();
        var owner = form.TargetBlock == null ? null : (FaBlockToken)roots[file.Document.Tokens.IndexOf(form.TargetBlock)];
        var children = owner?.Children.ToArray();
        foreach (var row in rows.Where(r => Values.ContainsKey(r.Field)))
        {
            var field = row.Field;
            var value = Values[field];
            if (value == field.Value) continue;
            var source = row.Block ?? form.TargetBlock;
            int index = source == null ? -1 : file.Document.Tokens.IndexOf(source);
            FaBlockToken? target;
            if (row.Block is { } attack && form.TargetBlock is { } parent && owner != null)
            {
                int child = parent.Children.IndexOf(attack);
                target = child >= 0 ? (FaBlockToken)children![child] :
                    owner.Children.OfType<FaBlockToken>().LastOrDefault(b => b.Key == attack.Key && b.HeaderValue == attack.HeaderValue);
                if (target == null)
                {
                    target = new FaBlockToken { Key = attack.Key, HeaderValue = attack.HeaderValue };
                    copy.AttachBlock(target, owner);
                }
            }
            else target = source == null ? null : index >= 0 ? (FaBlockToken)roots[index]
                : copy.FindBlock(source.Key) ?? copy.AddBlock(source.Key);
            string? key = target?.Key ?? (field.IsTopLevel ? null : header);
            if (field.FieldTemplate.Repeated && target != null)
                field.WriteRepeated(copy, key, target, target.Children, value);
            else
                copy.SetValue(key, field.Key, value, field.ResolveQuotes(copy, key, target, value),
                    target, field.FieldTemplate.Leading, field.LastValueWins);
        }
        return copy;
    }

    // Exercise the same editor conversions, restrictions and block creation as a real commit.
    // A failed check must leave the live fields, editor text and undo history untouched.
    internal FaDocument? SimulateCommit()
    {
        var copy = file.Snapshot();
        var simulation = form.CopyForGeneration(copy);
        int applied = 0;
        foreach (var (current, field) in form.AllTabs.SelectMany(t => t.TabFields)
            .Zip(simulation.AllTabs.SelectMany(t => t.TabFields)))
        {
            if (!Values.TryGetValue(current, out string? value)) continue;
            if (!current.CanEdit || !field.CanEdit || current.Key != field.Key || current.Value != field.Value) return null;
            if (field.Value != value) field.Value = value;
            applied++;
        }
        if (applied != Values.Count) return null;
        simulation.Commit();
        return simulation.HasRejectedValue ? null : copy.ParseText(copy.CurrentText);
    }

    internal void Commit()
    {
        foreach (var (field, value) in Values)
            if (field.Value != value) field.Value = value;
        form.Commit();
        form.RebuildFromDocument();
    }
}
