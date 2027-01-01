using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.Services.Preview;

namespace JediEdit.ViewModels;

public sealed partial class AssetBrowserViewModel
{
    internal string? SkeletalTool { get; init; }
    public bool CanBuildSkeleton => CanAdd && CanReplace && !string.IsNullOrWhiteSpace(SkeletalTool) &&
        Selected!.GamePath.EndsWith(".car", StringComparison.OrdinalIgnoreCase);

    internal async Task BuildSkeletonAsync(CancellationToken token,
        Func<ProcessStartInfo, CancellationToken, Task<(int, string)>>? runner = null)
    {
        if (!CanBuildSkeleton) throw new InvalidOperationException("Select an archived CAR and configure G2C.");
        var car = Selected!;
        var member = car.Member;
        string path = car.GamePath;
        var original = car.Change;
        CheckTextConflict(car);
        var (recipe, bytes) = await Task.Run(() =>
        {
            var data = SaveService.ReadMember(member, original?.Payload, FileSizeLimits.MiB, token);
            return (SkeletalRecipe.Parse(path, data), data);
        }, token);

        AssetRow? Lookup(string name)
        {
            var row = _all.FirstOrDefault(r => SameSource(r, member.Source) && !r.Deleted &&
                r.GamePath.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (row?.Ambiguous == true) throw new InvalidDataException($"Ambiguous skeletal build member {name}.");
            if (row != null) CheckTextConflict(row);
            return row;
        }

        var inputs = recipe.Sources.Select(name =>
        {
            var row = Lookup(name) ?? throw new InvalidDataException($"Missing {name} in this PK3.");
            return (Name: name, Row: row, Edit: row.Change);
        }).Append((Name: path, Row: car, Edit: original)).ToArray();
        var outputs = new[] { recipe.Animation, recipe.Mesh }.Select(name =>
        {
            var target = Lookup(name);
            if (target?.Change != null && (target.Change.Payload is not BuildReplacement { SkeletalFiles: { } files } ||
                !files.ContainsKey(path) || !files.ContainsKey(recipe.Animation) || !files.ContainsKey(recipe.Mesh)))
                throw new InvalidDataException($"Resolve staged changes to {name} first.");
            return (Name: name, Row: target, Edit: target?.Change);
        }).ToArray();

        void CheckCurrent()
        {
            token.ThrowIfCancellationRequested();
            member.Stamp.Verify(member.Source);
            if (Selected != car || !CanBuildSkeleton) throw new InvalidOperationException("Select the CAR again.");
            void Verify(string name, AssetRow? row, AssetEdit? edit)
            {
                if (Lookup(name) != row || !ReferenceEquals(row?.Change, edit))
                    throw new InvalidDataException($"Build member changed: {name}.");
                if (edit?.Payload is FileReplacement file) file.Stamp.Verify(file.Path);
            }
            foreach (var (name, row, edit) in inputs) Verify(name, row, edit);
            foreach (var (name, row, edit) in outputs)
            {
                Verify(name, row, edit);
                ValidatePath(member.Source, name, row);
            }
        }
        CheckCurrent();

        var payloads = await Task.Run(async () =>
        {
            var snapshot = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase) { [path] = bytes };
            int remaining = AssetResolver.MaxAssetBytes - bytes.Length;
            foreach (var (name, row, edit) in inputs)
            {
                if (row == car) continue;
                snapshot[name] = SaveService.ReadMember(row.Member, edit?.Payload, remaining, token);
                remaining -= snapshot[name].Length;
            }
            var (mesh, animation) = await recipe.RunAsync(SkeletalTool!, snapshot, token, runner);
            // Re-read the archive and staged files. Timestamps alone can survive an in-place edit.
            foreach (var (name, row, edit) in inputs)
            {
                var current = SaveService.ReadMember(row.Member, edit?.Payload, snapshot[name].Length, token);
                if (!current.AsSpan().SequenceEqual(snapshot[name]))
                    throw new InvalidDataException($"Build input changed: {name}.");
            }
            var revisions = snapshot.ToDictionary(k => k.Key, k => Convert.ToHexString(SHA256.HashData(k.Value)),
                StringComparer.OrdinalIgnoreCase);
            BuildReplacement Output(string name, byte[] data)
            {
                var result = new BuildReplacement(data, "Build skeleton") { SkeletalFiles = revisions };
                revisions.Add(name, result.Sha256);
                return result;
            }
            return new[] { Output(recipe.Animation, animation), Output(recipe.Mesh, mesh) };
        }, token);

        var steps = outputs.Select((output, i) =>
        {
            var row = output.Row ?? new AssetRow(AssetMember.ArchiveRoot(member.Source, member.Stamp));
            var edit = output.Edit != null ? output.Edit with { Payload = payloads[i] } :
                new AssetEdit(row.Member, output.Row?.GamePath ?? output.Name, payloads[i], IsNew: output.Row == null);
            return new Step(row, output.Edit, edit);
        }).ToArray();
        void Publish(bool clearHistory)
        {
            CheckCurrent();
            if (clearHistory) _histories.Remove(member.Source);
            else RecordGroup(member.Source, steps);
            foreach (var step in steps) ApplyStep(step.Row, step.After);
            Status = $"Staged {recipe.Mesh} and {recipe.Animation}.";
        }
        if (PayloadBytes(steps) > HistoryLimit)
            throw new AssetHistoryLimitException(member.Source, () => Publish(true));
        Publish(false);
    }
}
