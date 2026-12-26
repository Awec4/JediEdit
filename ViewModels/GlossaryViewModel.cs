using System;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Models.Game;
using JediEdit.Services;
using ReactiveUI;

namespace JediEdit.ViewModels;

/// <summary>Where to open the glossary: an enum list and optionally one of its values.</summary>
public sealed record GlossaryTarget(string EnumId, string? Value = null);

/// <summary>One enum list. The entry without an id stands for all of them.</summary>
public sealed record GlossaryTopic(string? Id, string Title)
{
    // Screen readers get a dropdown's value from here.
    public override string ToString() => Title;
}

public sealed class GlossaryEntry
{
    private readonly string _text;

    public GlossaryEntry(EnumValue value, GlossaryTopic topic)
    {
        Topic = topic;
        Token = value.Value;
        Label = value.IsIncomplete ? $"{value.DisplayLabel} (incomplete)" : value.DisplayLabel;
        _text = string.Join(Environment.NewLine + Environment.NewLine, value.HelpLines());
        MaxRank = value.MaxRank is > 0 ? value.MaxRank : null;
    }

    public GlossaryTopic Topic { get; }
    public string Token { get; }
    public string Label { get; }
    public int? MaxRank { get; }
    public bool IsDocumented => _text.Length > 0;
    public string Status => IsDocumented ? string.Empty : "No description";

    public string Details => (IsDocumented ? _text : "This value has no description yet.") +
        (MaxRank is { } rank ? $"{Environment.NewLine}{Environment.NewLine}Highest rank: {rank}" : string.Empty);

    internal bool NameMatches(IEnumerable<string> words) => words.All(InName);
    internal bool Matches(IEnumerable<string> words) => words.All(w => InName(w) || Has(_text, w));

    private bool InName(string word) => Has(Label, word) || Has(Token, word);
    private static bool Has(string text, string word) => text.Contains(word, StringComparison.OrdinalIgnoreCase);

    // Screen readers get the row's name from here.
    public override string ToString() =>
        string.Join(", ", new[] { Label, Token, Topic.Title, Status }.Where(s => s.Length > 0).Distinct());
}

/// <summary>Searchable view of the enum data that the active game's forms use.</summary>
public sealed class GlossaryViewModel : ViewModelBase
{
    private static readonly GlossaryTopic AllTopics = new(null, "All topics");
    private readonly List<GlossaryEntry> _entries = [];
    private readonly string? _missingValue;
    private readonly GlossaryTopic _openedTopic;

    public GlossaryViewModel(TemplateService templates, EnumDataService enums, GlossaryTarget? target = null)
    {
        GameName = enums.Game?.DisplayName() ?? "All games";
        string? game = enums.Game?.TemplateId();
        var fields = templates.Templates.Where(t => game == null || t.Games.Count == 0 ||
                t.Games.Contains(game, StringComparer.OrdinalIgnoreCase))
            .SelectMany(t => Flatten(t.Fields.Concat(t.DynamicFields.Select(d => d.Field)), game))
            .Where(f => f.EnumRef != null)
            .ToLookup(f => f.EnumRef!, StringComparer.OrdinalIgnoreCase);

        // A form can be open for a format that belongs to another game. Its list is still needed.
        var ids = fields.Select(f => f.Key).Append(target?.EnumId).Distinct(StringComparer.OrdinalIgnoreCase);
        var topics = new List<(GlossaryTopic Topic, List<GlossaryEntry> Entries)>();
        foreach (string? id in ids)
        {
            if (enums.GetEnum(id) is not { } data) continue;
            var topic = new GlossaryTopic(data.Id, TitleOf(data.Id));
            topics.Add((topic, data.Values.Concat(fields[data.Id].SelectMany(f => f.StandaloneValues ?? []))
                .DistinctBy(v => v.Value, StringComparer.OrdinalIgnoreCase)
                .Select(v => new GlossaryEntry(v, topic)).ToList()));
        }

        // Lists that only name their values, such as animations, would bury the explanations.
        topics = topics.OrderByDescending(t => t.Entries.Any(e => e.IsDocumented))
            .ThenBy(t => t.Topic.Title, StringComparer.OrdinalIgnoreCase).ToList();
        _entries.AddRange(topics.SelectMany(t => t.Entries));
        Topics = [AllTopics, .. topics.Select(t => t.Topic).OrderBy(t => t.Title, StringComparer.OrdinalIgnoreCase)];

        _selectedTopic = target == null ? AllTopics : Topics.FirstOrDefault(t => IsId(t, target.EnumId)) ?? AllTopics;
        _openedTopic = _selectedTopic;
        if (target != null && !string.IsNullOrWhiteSpace(target.Value))
        {
            _selected = _entries.FirstOrDefault(e => IsId(e.Topic, target.EnumId) &&
                e.Token.Equals(target.Value.Trim(), StringComparison.OrdinalIgnoreCase));
            if (_selected == null) _missingValue = target.Value.Trim();
        }

        HasTarget = target != null;
        Refresh();
    }

    public string GameName { get; }

    /// <summary>True when the glossary was opened from a field.</summary>
    public bool HasTarget { get; }

    public IReadOnlyList<GlossaryTopic> Topics { get; }

    private GlossaryTopic _selectedTopic;
    public GlossaryTopic SelectedTopic
    {
        get => _selectedTopic;
        set
        {
            this.RaiseAndSetIfChanged(ref _selectedTopic, value ?? AllTopics);
            Refresh();
        }
    }

    private string _filter = string.Empty;
    public string Filter
    {
        get => _filter;
        set
        {
            this.RaiseAndSetIfChanged(ref _filter, value ?? string.Empty);
            Refresh();
        }
    }

    private bool _documentedOnly;
    public bool DocumentedOnly
    {
        get => _documentedOnly;
        set
        {
            this.RaiseAndSetIfChanged(ref _documentedOnly, value);
            Refresh();
        }
    }

    private IReadOnlyList<GlossaryEntry> _rows = [];
    public IReadOnlyList<GlossaryEntry> Rows
    {
        get => _rows;
        private set => this.RaiseAndSetIfChanged(ref _rows, value);
    }

    private GlossaryEntry? _selected;
    public GlossaryEntry? Selected
    {
        get => _selected;
        set => this.RaiseAndSetIfChanged(ref _selected, value);
    }

    private string _summary = string.Empty;
    public string Summary
    {
        get => _summary;
        private set => this.RaiseAndSetIfChanged(ref _summary, value);
    }

    private void Refresh()
    {
        // The list clears the selection when its rows are replaced.
        var selected = Selected;
        string[] words = Filter.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Rows = _entries.Where(e => (SelectedTopic.Id == null || e.Topic == SelectedTopic) &&
                (!DocumentedOnly || e.IsDocumented) && e.Matches(words))
            .OrderByDescending(e => e.NameMatches(words)).ToList();
        Selected = selected != null && Rows.Contains(selected) ? selected : Rows.FirstOrDefault();

        int undocumented = Rows.Count(e => !e.IsDocumented);
        string count = Rows.Count == 0
            ? SelectedTopic.Id == null ? "No matches" : $"No matches in {SelectedTopic.Title}. Choose {AllTopics.Title} to search every list."
            : (Rows.Count == 1 ? "1 value" : $"{Rows.Count} values") +
              (undocumented > 0 ? $", {undocumented} without a description" : string.Empty);
        Summary = _missingValue != null && SelectedTopic == _openedTopic && Filter.Length == 0 && !DocumentedOnly
            ? $"'{_missingValue}' is not a listed value. {count}" : count;
    }

    private static bool IsId(GlossaryTopic topic, string id) => string.Equals(topic.Id, id, StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<FieldTemplate> Flatten(IEnumerable<FieldTemplate> fields, string? game) =>
        fields.Where(f => game == null || f.IsForGame(game)).SelectMany(f => Flatten(f.Fields, game).Prepend(f));

    private static string TitleOf(string id)
    {
        string title = string.Join(' ', id.Split('_').Select(word => word switch
        {
            "npc" or "jkb" or "sab" or "swgl" => word.ToUpperInvariant(),
            "veh" => "vehicle",
            "anims" => "animations",
            "funcs" => "functions",
            _ => word
        }));
        return char.ToUpperInvariant(title[0]) + title[1..];
    }
}
