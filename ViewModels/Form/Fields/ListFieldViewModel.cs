using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using ReactiveUI;
using ReactiveUI.Primitives;

namespace JediEdit.ViewModels;

/// <summary>One name in a <see cref="ListFieldViewModel"/>.</summary>
public sealed class ListRowViewModel(ListFieldViewModel owner, FaToken? token, string text) : ViewModelBase
{
    /// <summary>The pair or list entry the name comes from, or null for a new row.</summary>
    internal FaToken? Token { get; set; } = token;

    private string _text = text;
    public string Text
    {
        get => _text;
        set
        {
            if (string.Equals(_text, value, StringComparison.Ordinal)) return;
            this.RaiseAndSetIfChanged(ref _text, value);
            owner.Update();
        }
    }

    public ListFieldViewModel Owner => owner;
    public string AccessibleName => $"{owner.AccessibleName} {owner.Rows.IndexOf(this) + 1}";
    public string RemoveName => $"Remove {AccessibleName}";
    internal void RefreshName()
    {
        this.RaisePropertyChanged(nameof(AccessibleName));
        this.RaisePropertyChanged(nameof(RemoveName));
    }
}

/// <summary>Names written as plain values or as <c>key [ ... ]</c> lists. The game adds up every
/// occurrence, so the rows come from all of them, and each edit changes only the line it belongs to.</summary>
public sealed class ListFieldViewModel : FieldViewModel
{
    // Only tells edits apart. A name can contain any other character, but no line break.
    private const string Separator = "\n";

    public ListFieldViewModel(FieldTemplate template, IEnumerable<FaToken> scope, AssetIndex assets, Action changed)
        : base(template, string.Join(Separator, Tokens(scope, template).Select(Text)), false, changed)
    {
        var kind = template.RefKind ?? AssetReferences.KindOf(template);
        FolderChoices = assets.Suggestions.For(kind);
        CategorySource = AssetCategorySource.For(assets, kind);
        Suggestions = RefFieldViewModel.BuildSuggestions(kind, assets);
        Rows = new(Tokens(scope, template).Select(t => new ListRowViewModel(this, t, Text(t))));
        AddCommand = ReactiveCommand.Create(Add);
        RemoveCommand = ReactiveCommand.Create<ListRowViewModel>(Remove);
        EndInit();
    }

    public ObservableCollection<ListRowViewModel> Rows { get; }
    public FolderChoices FolderChoices { get; }
    public AssetCategorySource? CategorySource { get; }
    public IReadOnlyList<string> Suggestions { get; }
    public ReactiveCommand<RxVoid, RxVoid> AddCommand { get; }
    public ReactiveCommand<ListRowViewModel, RxVoid> RemoveCommand { get; }
    public string AddName => $"Add to {AccessibleName}";
    public override string EditorKind => "list";

    public void Add()
    {
        Rows.Add(new ListRowViewModel(this, null, ""));
        Update();
    }

    public void Remove(ListRowViewModel row)
    {
        Rows.Remove(row);
        foreach (var other in Rows) other.RefreshName();
        Update();
    }

    internal void Update() => Value = string.Join(Separator, Rows.Select(r => r.Text));

    internal override IReadOnlyList<AssetReference> References(Func<string, string?>? sibling = null) =>
        Rows.SelectMany(r => AssetReferences.Parse(FieldTemplate, Key, r.Text, sibling, GameId)).ToList();

    private static IEnumerable<FaToken> Tokens(IEnumerable<FaToken> scope, FieldTemplate template) => scope.SelectMany(token =>
        token switch
        {
            FaKeyValueToken pair when template.Matches(pair.Key) => [pair],
            FaListToken list when template.Matches(list.Key) => list.Items,
            _ => (IEnumerable<FaToken>)[]
        });

    private static string Text(FaToken? token) => token switch
    {
        FaKeyValueToken pair => pair.Value,
        FaListItemToken item => item.Value,
        _ => string.Empty
    };

    public override bool Commit(FaDocument document, string? blockKey, EnumDataService enums, FaBlockToken? targetBlock = null)
    {
        Error = string.Empty;
        if (!IsDirty || targetBlock == null) return false;
        var scope = targetBlock.Children;
        var tokens = Tokens(scope, FieldTemplate).ToList();
        // A raw edit replaced the lines this editor was built from.
        if (Rows.Any(r => r.Token != null && !tokens.Contains(r.Token))) return false;
        if (Rows.Select(r => Problem(r.Text)).FirstOrDefault(p => p != null) is { } problem)
        {
            return Reject(problem);
        }

        bool changed = false;
        var kept = Rows.Where(r => r.Token != null && r.Text.Trim().Length > 0).ToDictionary(r => r.Token!, r => r.Text.Trim());
        foreach (var token in tokens)
        {
            if (!kept.TryGetValue(token, out string? text))
            {
                document.RemoveListEntry(scope, token, targetBlock);
            }
            else if (Text(token).Trim() != text)
            {
                if (token is FaKeyValueToken pair) pair.SetValue(text, pair.IsValueQuoted || RequiresQuoting(text));
                else ((FaListItemToken)token).SetValue(text);
            }
            else
            {
                continue;
            }

            changed = true;
        }

        foreach (var row in Rows)
        {
            string text = row.Text.Trim();
            if (text.Length == 0)
            {
                row.Token = null;
            }
            else if (row.Token == null)
            {
                row.Token = document.AddListEntry(targetBlock, FieldTemplate.Matches, FieldTemplate.Field, text,
                    (from, to) => { foreach (var r in Rows.Where(r => r.Token == from)) r.Token = to; });
                changed = true;
            }
        }

        return changed;
    }

    private static string? Problem(string text) =>
        text.IndexOfAny(['"', '\r', '\n']) >= 0 ? "A name cannot contain a double quote or a line break."
        : text.Contains("//") || text.Contains("/*") ? "A name cannot contain a comment."
        : text.Trim() is "[" or "]" or "{" or "}" ? "Enter a name instead of a bracket."
        : null;
}
