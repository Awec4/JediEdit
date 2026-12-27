using System;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;

namespace JediEdit.ViewModels;

/// <summary>Reads a template field's authored value from a scope. Repeated-key
/// fields (.npc `weapon` / `saberStyle`) expose all authored lines joined with
/// `|` so existing checkbox-list editors can bind them.</summary>
internal static class FormFieldBinding
{
    public static IEnumerable<FieldViewModel> CreateFields(List<FaToken> scope, FieldTemplate field,
        EnumDataService enums, AssetIndex assets, bool isTopLevel, Action changed, bool lastWins)
    {
        if (field.Type == "list")
        {
            yield return new ListFieldViewModel(field, scope, assets, changed) { GameId = enums.Game?.TemplateId() };
            yield break;
        }

        if (!field.PerOccurrence)
        {
            var single = FieldViewModelFactory.Create(
                field, ReadValue(scope, field, lastWins), enums, assets, isTopLevel, changed);
            single.LastValueWins = lastWins;
            if (EffectiveKey(scope, field, lastWins) is { } authored) single.Key = authored;
            yield return single;
            yield break;
        }

        int occurrence = 0;
        foreach (var token in scope.OfType<FaKeyValueToken>().Where(t =>
                     t.Key.Equals(field.Field, StringComparison.OrdinalIgnoreCase)))
        {
            var editor = FieldViewModelFactory.Create(field, token.Value, enums, assets, isTopLevel, changed);
            editor.BindOccurrence(token, ++occurrence);
            yield return editor;
        }
        if (field.Type == "directive")
        {
            var next = new TextFieldViewModel(field, "", isTopLevel, changed);
            next.BindOccurrence(null, ++occurrence);
            yield return next;
        }
    }

    /// <summary>The authored spelling of an aliased key, so that edits keep it, or null.</summary>
    private static string? EffectiveKey(IReadOnlyCollection<FaToken> scope, FieldTemplate field, bool lastWins)
    {
        if (field.Aliases == null) return null;
        var matches = scope.OfType<FaKeyValueToken>().Where(t => field.Matches(t.Key));
        return (lastWins ? matches.LastOrDefault() : matches.FirstOrDefault())?.Key;
    }

    public static string ReadValue(IReadOnlyCollection<FaToken> scope, FieldTemplate field, bool lastWins)
    {
        var tokens = scope
            .OfType<FaKeyValueToken>()
            .Where(t => t.Key.Equals(field.Field, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (field.Type == "presence") return tokens.Count > 0 ? "1" : "0";
        if (field.Repeated)
        {
            return string.Join("|", tokens.Select(t => t.Value));
        }

        return FaDocument.FindEffective(scope, EffectiveKey(scope, field, lastWins) ?? field.Field, lastWins)?.Value ?? field.Default ?? string.Empty;
    }
}
