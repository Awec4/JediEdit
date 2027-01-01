using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Services;
using JediEdit.Services.Audio;

namespace JediEdit.ViewModels;

public sealed partial class EntryFormViewModel
{
    private readonly Func<AssetReference, Task>? _openReference;
    private MapTargets? _targets;

    internal async Task LoadMapTargetsAsync(CancellationToken token)
    {
        if (_profile == null || _file.Extension != ".siege") return;
        await Task.Yield();
        MapTargets result;
        try
        {
            result = await Task.Run(() => _profile.MapTargets.Read(_profile, _file.EntryPath, token), token);
        }
        catch (OperationCanceledException) { return; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {
            result = MapTargets.Empty($"Map targets unavailable. {ex.Message}");
        }
        if (token.IsCancellationRequested) return;
        _targets = result;
        RefreshTargetSuggestions();
    }

    private void RefreshTargetSuggestions()
    {
        if (_targets == null) return;
        foreach (var (_, field) in AllFormFields())
            if (field is RefFieldViewModel { FieldTemplate.RefKind: "mapTarget" } target) target.SetTargets(_targets);
    }

    /// <summary>The assets a field names, using its current text.</summary>
    public IReadOnlyList<AssetReference> ReferencesIn(FieldViewModel field)
    {
        var scope = FieldScopes().FirstOrDefault(fields => fields.Contains(field)) ?? [];
        return field.References(key =>
            scope.FirstOrDefault(f => f.Key.Equals(key, StringComparison.OrdinalIgnoreCase))?.Value);
    }

    internal SoundOptions SoundOptions { get; init; } = new();
    /// <summary>Plays the sounds that fields name, or null without a profile.</summary>
    internal FieldSoundViewModel? Sound => _profile == null ? null : field ??= new(_profile, SoundOptions);

    public Task GoToReferenceAsync(AssetReference reference) => _openReference?.Invoke(reference) ?? Task.CompletedTask;

    /// <summary>Groups of fields that belong to the same block of the document.</summary>
    private IEnumerable<IReadOnlyCollection<FieldViewModel>> FieldScopes()
    {
        yield return Sections.SelectMany(s => s.Fields).ToList();
        foreach (var block in Blocks) yield return block.AllFields.ToList();
        foreach (var list in BlockLists.Concat(Blocks.SelectMany(b => b.BlockLists)))
        {
            foreach (var fields in InList(list)) yield return fields;
        }

        static IEnumerable<IReadOnlyCollection<FieldViewModel>> InList(FormBlockListViewModel list) =>
            list.Instances.SelectMany(i => i.BlockLists.SelectMany(InList).Prepend(i.Fields));
    }
}
