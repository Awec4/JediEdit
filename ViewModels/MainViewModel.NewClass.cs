using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;

namespace JediEdit.ViewModels;

public sealed partial class MainViewModel
{
    public bool CanCreateClass => SelectedRow?.Entry.File is { Extension: ".mbch", IsUnavailable: false };

    internal async Task CreateClassAsync(Func<string, Task<string?>> prompt)
    {
        if (IsBusy || !CanCreateClass || _activeProfile is not { } profile) return;
        CommitPendingEditorEdits();
        var source = SelectedRow!.Entry.File;
        var document = source.ParseCopy(source.EditedText);
        var token = document.FindBlock("ClassInfo")?.Children.OfType<FaKeyValueToken>()
            .FirstOrDefault(t => t.Key.Equals("name", StringComparison.OrdinalIgnoreCase));
        if (token == null || (token.IsValueQuoted && !token.HasClosingQuote))
        {
            await _notify("Cannot create class", "The source needs a complete name field in ClassInfo.");
            return;
        }

        string message = $"Copy {source.FileName} to a new loose .mbch file.";
        if (source.HasPendingEdits) message += " The copy will include unsaved edits.";
        string? name = (await prompt(message))?.Trim();
        if (name == null) return;
        if (name.Length == 0 || name.Contains('"') || name.Any(char.IsControl))
        {
            await _notify("Cannot create class", "Enter a class name without double quotes or control characters.");
            return;
        }

        string? target = await _saves.PickClassTargetAsync(source);
        if (target == null || profile != _activeProfile) return;
        string stem = Path.GetFileNameWithoutExtension(target);
        if (string.IsNullOrWhiteSpace(stem) || !Path.GetExtension(target).Equals(".mbch", StringComparison.OrdinalIgnoreCase)
            || Path.Exists(target))
        {
            await _notify("Cannot create class", "Choose a new .mbch file that does not already exist.");
            return;
        }

        foreach (var file in profile.Files.Where(f => f.Extension is ".mbch" or ".scl"))
        {
            var aliases = MapLink.FileAliases(file, file.Document);
            if (aliases.Contains(name, StringComparer.OrdinalIgnoreCase) ||
                aliases.Contains(stem, StringComparer.OrdinalIgnoreCase))
            {
                await _notify("Cannot create class", $"The class name or file name conflicts with {file.SourceLocation}.");
                return;
            }
        }

        token.SetValue(name, token.IsValueQuoted || FieldViewModel.RequiresQuoting(name));
        var copy = new GameFile(source.RawBytes, Path.GetFileName(target), null, target, 0);
        copy.ReplaceDocument(document);
        if (!await _saves.WriteNewClassAsync(copy) || profile != _activeProfile) return;

        await OpenPathsAsync([], [target]);
        var row = _allRows.FirstOrDefault(r => ProfileSettings.PathComparer.Equals(r.Entry.File.LoosePath, target));
        if (row != null && await OpenEntryAsync(row)) ShowTransientStatus($"Created class: {target}");
    }
}
