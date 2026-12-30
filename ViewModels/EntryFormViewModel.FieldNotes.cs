using System;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Models.Game;
using JediEdit.Services;

namespace JediEdit.ViewModels;

public sealed partial class EntryFormViewModel
{
    internal IEnumerable<(FieldViewModel Field, FieldNoteKey Key)> NoteTargets()
    {
        string entry = GridValueResolver.ResolveEntryName(_file.Document, _template, _targetBlock) ?? _file.FileName;
        int index = TopLevelBlockIndex(_file.Document, _targetBlock);
        string source = _file.SourcePk3Path ?? _file.LoosePath ?? "";
        string path = _file.LoosePath is { } loose ? AssetMember.LooseGamePath(loose) : _file.EntryPath;
        foreach (var (block, fields) in Scopes())
        {
            var occurrences = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var field in fields)
            {
                int occurrence = occurrences.GetValueOrDefault(field.Key);
                occurrences[field.Key] = occurrence + 1;
                yield return (field, new(path, source, _file.ArchiveIndex, entry, index, block, field.Key, occurrence));
            }
        }
    }

    private IEnumerable<(string, IEnumerable<FieldViewModel>)> Scopes()
    {
        yield return (_targetBlock?.Key ?? _template.HeaderBlock ?? "(file)", Sections.SelectMany(s => s.Fields));
        foreach (var scope in FromBlocks(Blocks, "")) yield return scope;
        foreach (var scope in FromLists(BlockLists, "")) yield return scope;

        static IEnumerable<(string, IEnumerable<FieldViewModel>)> FromBlocks(IEnumerable<FormBlockViewModel> blocks, string parent)
        {
            int index = 0;
            foreach (var block in blocks)
            {
                string path = $"{parent}{block.Block.Key} {block.Block.HeaderValue}#{++index}";
                yield return (path, block.Fields);
                foreach (var scope in FromBlocks(block.Groups, path + "/")) yield return scope;
                foreach (var scope in FromLists(block.BlockLists, path + "/")) yield return scope;
            }
        }

        static IEnumerable<(string, IEnumerable<FieldViewModel>)> FromLists(IEnumerable<FormBlockListViewModel> lists, string parent)
        {
            foreach (var list in lists)
            {
                int index = 0;
                foreach (var instance in list.Instances)
                {
                    string path = $"{parent}{list.BlockName}/{instance.Block.Key}#{++index}";
                    yield return (path, instance.Fields);
                    foreach (var scope in FromLists(instance.BlockLists, path + "/")) yield return scope;
                }
            }
        }
    }
}

public sealed partial class MainViewModel
{
    internal FieldNotesViewModel? CreateFieldNotes(FieldViewModel? field = null, string? directory = null)
    {
        if (_activeProfile == null) return null;
        var store = new FieldNoteStore(_activeProfile.Settings.Id, directory);
        var target = field == null ? null : Form?.NoteTargets().FirstOrDefault(t => t.Field == field).Key;

        // Only construct forms for entries that have notes. Hidden grid rows still count.
        var addressed = store.Notes.Select(n => (n.Target.Source, n.Target.Member, n.Target.EntryIndex)).ToHashSet();
        var found = new HashSet<FieldNoteKey>();
        foreach (var row in _allRows)
        {
            var entry = row.Entry;
            var file = entry.File;
            if (!addressed.Contains((file.SourcePk3Path ?? file.LoosePath ?? "", file.ArchiveIndex, entry.BlockIndex))) continue;
            if (BuildFormCore(entry, _activeProfile) is { } form)
                foreach (var pair in form.NoteTargets()) found.Add(pair.Key);
        }
        return new FieldNotesViewModel(store, found, target, field?.InitialValue ?? "", field?.Value ?? "");
    }
}
