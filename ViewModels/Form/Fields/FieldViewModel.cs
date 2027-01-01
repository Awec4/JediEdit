using System;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using ReactiveUI;

namespace JediEdit.ViewModels;

/// <summary>Base class for one field editor; commits through FaDocument.</summary>
public abstract class FieldViewModel : ViewModelBase
{
    private bool _initialized;
    private string _initialValue = string.Empty;
    internal string InitialValue => _initialValue;

    protected FieldViewModel(FieldTemplate template, string value, bool isTopLevel, Action changed)
    {
        FieldTemplate = template;
        Key = template.Field;
        Label = template.Label;
        IsTopLevel = isTopLevel;
        _value = value;
        ChangedCallback = changed;
    }

    public FieldTemplate FieldTemplate { get; }
    public string Key { get; internal set; }
    public string Label { get; private set; }
    private FaKeyValueToken? _occurrence;

    internal void BindOccurrence(FaKeyValueToken? token, int number)
    {
        _occurrence = token;
        Label = $"{Label} {number}";
    }
    public bool IsTopLevel { get; }

    /// <summary>Which duplicate of the key this editor shows and changes.</summary>
    internal bool LastValueWins { get; set; }

    /// <summary>The exact token this editor is bound to, for per-occurrence
    /// fields (directives); null for fields that resolve their token by key.</summary>
    internal FaKeyValueToken? OccurrenceToken => _occurrence;

    protected Action ChangedCallback { get; }

    private string _value;
    public string Value
    {
        get => _value;
        set
        {
            if (string.Equals(_value, value, StringComparison.Ordinal))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref _value, value);
            this.RaisePropertyChanged(nameof(CanGoToReference));
            if (_initialized)
            {
                IsDirty = true;
            }
        }
    }

    /// <summary>True when the field names another asset.</summary>
    public bool IsReference => AssetReferences.KindOf(FieldTemplate) != null && FieldTemplate.IsReferenceForGame(GameId);

    /// <summary>The game whose rules apply, or null without a profile.</summary>
    internal string? GameId { get; set; }

    /// <summary>False while the field is blank or holds a built-in name such as $lightmap.</summary>
    public bool CanGoToReference => References().Count > 0;

    /// <summary>True when the field names sounds that can be played beside it.</summary>
    public bool IsSound => IsReference && AssetReferences.KindOf(FieldTemplate) == "sound";

    /// <summary>True while the sound of this field loads or plays.</summary>
    public bool IsSoundActive
    {
        get;
        internal set
        {
            if (field == value) return;
            field = value;
            this.RaisePropertyChanged();
            this.RaisePropertyChanged(nameof(PlayLabel));
            this.RaisePropertyChanged(nameof(PlayName));
        }
    }

    public string PlayLabel => IsSoundActive ? "Stop" : "Play";
    public string PlayName => $"{PlayLabel} {AccessibleName}";

    /// <summary>Which copy was played, or why nothing was.</summary>
    public string SoundNote { get; internal set => this.RaiseAndSetIfChanged(ref field, value); } = "";

    /// <summary>The assets the current text names. See <see cref="AssetReferences.Parse"/>.</summary>
    internal virtual IReadOnlyList<AssetReference> References(Func<string, string?>? sibling = null) =>
        AssetReferences.Parse(FieldTemplate, Key, Value, sibling, GameId);

    /// <summary>The enum list that explains this field's values, or null if there is none.</summary>
    public string? GlossaryId { get; internal set; }

    public bool HasGlossary => GlossaryId != null;

    /// <summary>The value to explain first. Fields with several values use the first selected one.</summary>
    protected virtual string? GlossaryValue => Value;

    /// <summary>Where the glossary explains <paramref name="item"/>, one of this field's options,
    /// or the field's current value when it is not an option.</summary>
    public GlossaryTarget? GlossaryTargetFor(object? item = null) => GlossaryId == null ? null : new(GlossaryId, item switch
    {
        FlagItemViewModel flag => flag.Value,
        LevelRowViewModel row => row.Token,
        BitmaskBitViewModel bit => bit.Value,
        EnumOptionViewModel option => option.Value,
        _ => GlossaryValue
    });

    private bool _isDirty;

    /// <summary>True once the user (or a generator) changed this editor after load.
    /// Commit only touches dirty fields so merely browsing the form never writes.</summary>
    public bool IsDirty
    {
        get => _isDirty;
        private set
        {
            this.RaiseAndSetIfChanged(ref _isDirty, value);
            this.RaisePropertyChanged(nameof(IsEdited));
            this.RaisePropertyChanged(nameof(StateText));
            this.RaisePropertyChanged(nameof(AccessibleHelp));
        }
    }

    /// <summary>Called by subclasses at the end of their constructor: editor values
    /// assigned during construction are not user edits.</summary>
    protected void EndInit()
    {
        _initialValue = Value;
        _initialized = true;
    }

    // Returning to the initial value still needs a commit if an intermediate value was written.
    public bool IsEdited => IsDirty && !string.Equals(Value, _initialValue, StringComparison.Ordinal);

    public string StateText => HasError ? Error : IsEdited ? "Edited" : string.Empty;

    private bool _canEdit = true;
    public bool CanEdit
    {
        get => _canEdit;
        internal set => this.RaiseAndSetIfChanged(ref _canEdit, value);
    }

    private string? _tagRestriction;
    public string? TagRestriction
    {
        get => _tagRestriction;
        internal set
        {
            this.RaiseAndSetIfChanged(ref _tagRestriction, value);
            this.RaisePropertyChanged(nameof(AccessibleHelp));
        }
    }

    private string _error = string.Empty;
    public string Error
    {
        get => _error;
        set
        {
            IsRejected = false;
            bool changed = !string.Equals(_error, value, StringComparison.Ordinal);
            this.RaiseAndSetIfChanged(ref _error, value);
            if (changed)
            {
                this.RaisePropertyChanged(nameof(HasError));
                this.RaisePropertyChanged(nameof(StateText));
                this.RaisePropertyChanged(nameof(AccessibleHelp));
            }
        }
    }

    /// <summary>True when the last commit refused the value, so it is not in the
    /// document. Other errors describe values that were written.</summary>
    internal bool IsRejected { get; private set; }

    // A composite editor can have input that cannot yet be encoded in Value.
    private string? _inputError;
    internal void SetInputError(string? message)
    {
        if (_inputError == message) return;
        _inputError = message;
        if (message == null) Error = string.Empty;
        else Reject(message);
    }

    /// <summary>Reports why a commit refuses the value. Returns false, as the commit does.</summary>
    protected bool Reject(string error)
    {
        Error = error;
        IsRejected = true;
        return false;
    }

    /// <summary>True when the field has a validation error (drives the error
    /// visual state in the form pane, M8).</summary>
    public bool HasError => _error.Length > 0;

    private string _note = string.Empty;

    /// <summary>Read-only information shown below the editor.</summary>
    public string Note
    {
        get => _note;
        set
        {
            this.RaiseAndSetIfChanged(ref _note, value);
            this.RaisePropertyChanged(nameof(HasNote));
            this.RaisePropertyChanged(nameof(AccessibleHelp));
        }
    }

    public bool HasNote => _note.Length > 0;

    /// <summary>Tooltip for <see cref="Note"/>.</summary>
    public string? NoteHelp { get; set; }

    public bool HasRelationJump => _relationTarget != null;

    /// <summary>Button text for the relation jump, naming the target field.</summary>
    public string RelationJumpText => _relationTarget == null
        ? string.Empty
        : $"Go to {_relationTarget.Label}";

    private FieldViewModel? _relationTarget;

    /// <summary>The editor instance a relation note jumps to, resolved in the field's
    /// own scope first (AUD-22). Null when no relation matches or the target is not shown.</summary>
    internal FieldViewModel? RelationTarget
    {
        get => _relationTarget;
        set
        {
            this.RaiseAndSetIfChanged(ref _relationTarget, value);
            this.RaisePropertyChanged(nameof(HasRelationJump));
            this.RaisePropertyChanged(nameof(RelationJumpText));
        }
    }

    private bool _isVisible = true;

    /// <summary>Conditional visibility (M10): fields with a visibleWhen rule or a
    /// variant slot rule are hidden from the form while the rule does not hold.
    /// Hidden fields keep their pending edits and document values.</summary>
    public bool IsVisible
    {
        get => _isVisible;
        set => this.RaiseAndSetIfChanged(ref _isVisible, value);
    }

    public string AccessibleName => string.IsNullOrWhiteSpace(Label) ? Key : Label;

    public string AccessibleHelp =>
        AccessibleText.Help(IsEdited, Error, TagRestriction, Note, FieldTemplate.Description);

    public abstract string EditorKind { get; }

    /// <summary>Converts the editor value to the text stored in the document.
    /// Enum fields with <see cref="FieldTemplate.StoreEnumIndex"/> write the
    /// selected option's index instead of its token.</summary>
    protected virtual string CommitValue(EnumDataService enums) => Value;

    /// <summary>Applies the editor value; returns true when the document changed.</summary>
    public virtual bool Commit(
        FaDocument document, string? blockKey, EnumDataService enums, FaBlockToken? targetBlock = null)
    {
        if (_inputError != null) return Reject(_inputError);
        if (!IsDirty)
        {
            Error = string.Empty;
            return false;
        }

        // Reads, writes and removals must all resolve to the same scope.
        blockKey = IsTopLevel ? null : blockKey ?? targetBlock?.Key ?? "ClassInfo";
        string commitValue = CommitValue(enums);

        if (TagRestriction != null && !string.IsNullOrWhiteSpace(Value))
        {
            // Another field can restrict a value that is already written.
            string? written = (_occurrence ?? FindToken(document, blockKey, targetBlock))?.Value;
            if (!string.Equals(written, commitValue, StringComparison.Ordinal)) return Reject(TagRestriction);
            Error = TagRestriction;
            return false;
        }

        // A raw double quote would terminate a quoted FA value and corrupt the
        // token stream, and the game parser has no portable escape syntax.
        // Reject it before it reaches the document.
        if (commitValue.Contains('"'))
        {
            return Reject("Value cannot contain a double quote (\").");
        }

        if (FieldTemplate.Type is "directive" or "presence" && targetBlock != null)
        {
            return CommitDirective(targetBlock);
        }

        if (_occurrence != null)
        {
            if (ScopeTokens(document, blockKey, targetBlock)?.Contains(_occurrence) != true)
                return false;

            Error = MbchValidator.ValidateValue(Key, commitValue, FieldTemplate, enums, _occurrence.IsValueQuoted, document.Encoding)?.Message ?? string.Empty;
            if (string.Equals(_occurrence.Value, commitValue, StringComparison.Ordinal)) return false;
            _occurrence.SetValue(commitValue, _occurrence.IsValueQuoted);
            return true;
        }

        if (FieldTemplate.Repeated)
        {
            return CommitRepeated(document, blockKey, enums, targetBlock);
        }

        var original = FindToken(document, blockKey, targetBlock)?.Value;
        if (string.Equals(original, commitValue, StringComparison.Ordinal))
        {
            // The user typed and reverted (or re-committed an already-written
            // value). The document is unchanged, but its validation state must
            // still be reported: an invalid value already written stays invalid
            // on subsequent commits until the user fixes it.
            var existingIssue = MbchValidator.ValidateValue(Key, commitValue, FieldTemplate, enums, encoding: document.Encoding);
            Error = existingIssue?.Message ?? string.Empty;
            return false;
        }

        // Never append keys that exist nowhere in the file and have no content.
        if (original == null && string.IsNullOrWhiteSpace(commitValue))
        {
            Error = string.Empty;
            return false;
        }

        bool quoted = ResolveQuotes(document, blockKey, targetBlock);
        if (string.IsNullOrWhiteSpace(commitValue) && (!quoted || !IsTextType(FieldTemplate.Type)))
        {
            // The class parsers skip line breaks before a value, so a bare key would
            // take the next line as its value. Clearing the field unsets the key.
            Error = string.Empty;
            // All occurrences go, so that no shadowed line takes over.
            return (FieldTemplate.Aliases ?? []).Prepend(FieldTemplate.Field).Append(Key)
                .Sum(key => document.RemoveValueAll(blockKey, key, targetBlock)) > 0;
        }

        document.SetValue(blockKey, Key, commitValue, quoted, targetBlock, FieldTemplate.Leading, LastValueWins);
        var issue = MbchValidator.ValidateValue(Key, commitValue, FieldTemplate, enums, quoted, document.Encoding);
        Error = issue?.Message ?? string.Empty;
        return true;
    }

    private bool CommitDirective(FaBlockToken block)
    {
        Error = string.Empty;
        var token = FieldTemplate.PerOccurrence
            ? _occurrence
            : FaDocument.FindEffective(block.Children, Key, LastValueWins);
        if (token != null && !block.Children.Contains(token)) return false;
        bool flag = FieldTemplate.Type == "presence";
        if (flag ? Value != "1" : string.IsNullOrWhiteSpace(Value))
        {
            if (token == null) return false;
            int removedIndex = block.Children.IndexOf(token);
            FaDocument.RemoveLine(block.Children, removedIndex);
            if (removedIndex == 0)
            {
                block.FoldFirstChildLeadingWhitespace();
            }
            _occurrence = null;
            // A later focus change must not remove another line with the same key.
            IsDirty = false;
            return true;
        }

        if (token != null && (flag || token.Value == Value))
        {
            Error = flag ? string.Empty : MbchValidator.PatternIssue(Key, Value, FieldTemplate)?.Message ?? string.Empty;
            return false;
        }

        if (!flag && (Value.IndexOfAny(['{', '}', '\r', '\n']) >= 0 || Value.Contains("//")))
        {
            return Reject("Enter one directive value without braces or comments.");
        }

        Error = MbchValidator.PatternIssue(Key, Value, FieldTemplate)?.Message ?? string.Empty;
        if (token == null)
            _occurrence = block.InsertDirective(Key, flag ? "" : Value);
        else
            token.SetValue(Value, token.IsValueQuoted);
        return true;
    }

    private bool CommitRepeated(
        FaDocument document, string? blockKey, EnumDataService enums, FaBlockToken? targetBlock)
    {
        var scope = ScopeTokens(document, blockKey, targetBlock);
        if (scope == null)
        {
            Error = "The target block no longer exists.";
            return false;
        }

        bool changed = WriteRepeated(document, blockKey, targetBlock, scope, Value);
        var issue = MbchValidator.ValidateValue(Key, Value, FieldTemplate, enums, encoding: document.Encoding);
        Error = issue?.Message ?? string.Empty;
        return changed;
    }

    internal bool WriteRepeated(FaDocument document, string? blockKey, FaBlockToken? targetBlock,
        List<FaToken> scope, string value)
    {
        var existing = scope.OfType<FaKeyValueToken>()
            .Where(t => t.Key.Equals(Key, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var desired = value
            .Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

        bool changed = existing.Count != desired.Count;
        if (!changed)
        {
            for (int i = 0; i < desired.Count; i++)
            {
                if (!string.Equals(existing[i].Value, desired[i], StringComparison.Ordinal))
                {
                    changed = true;
                    break;
                }
            }
        }

        if (changed)
        {
            for (int i = 0; i < desired.Count; i++)
            {
                if (i < existing.Count)
                {
                    bool quote = existing[i].IsValueQuoted || DefaultQuoting(desired[i]);
                    existing[i].SetValue(desired[i], quote);
                }
                else
                {
                    document.AddValue(blockKey, Key, desired[i], DefaultQuoting(desired[i]), targetBlock);
                }
            }

            for (int i = desired.Count; i < existing.Count; i++)
            {
                document.RemoveToken(blockKey, existing[i], targetBlock);
            }
        }

        return changed;
    }

    private bool DefaultQuoting(string value)
    {
        if (FieldTemplate.Unquoted)
        {
            return false;
        }

        if (FieldTemplate.Quoted ||
            MustQuoteType(FieldTemplate.Type) ||
            (FieldTemplate.Type == "string" && Key.Equals("name", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return FieldTemplate.Type == "string" && RequiresQuoting(value);
    }

    private List<FaToken>? ScopeTokens(FaDocument document, string? blockKey, FaBlockToken? targetBlock)
    {
        if (blockKey == null)
        {
            return document.Tokens;
        }

        return targetBlock?.Children ?? document.FindBlock(blockKey)?.Children;
    }

    private FaKeyValueToken? FindToken(FaDocument document, string? blockKey, FaBlockToken? targetBlock) =>
        ScopeTokens(document, blockKey, targetBlock) is { } scope
            ? FaDocument.FindEffective(scope, Key, LastValueWins)
            : null;

    /// <summary>Chooses quoting for a commit: preserve the authored token's
    /// quoting (e.g. WeaponName "Sharp Claws"), otherwise use the template hint
    /// or the field type's required quoting. New unquoted string values that
    /// contain whitespace, closing braces or comment markers are quoted so they stay one token.</summary>
    internal bool ResolveQuotes(FaDocument document, string? blockKey, FaBlockToken? targetBlock = null, string? proposed = null)
    {
        var existing = FindToken(document, blockKey, targetBlock);
        if (existing?.IsValueQuoted == true)
        {
            return true;
        }

        if (FieldTemplate.Unquoted)
        {
            return EndsUnquoted(proposed ?? Value);
        }

        if (FieldTemplate.Quoted ||
            MustQuoteType(FieldTemplate.Type) ||
            (FieldTemplate.Type == "string" && Key.Equals("name", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return FieldTemplate.Type == "string" ? RequiresQuoting(proposed ?? Value) : EndsUnquoted(proposed ?? Value);
    }

    private static bool MustQuoteType(string type) =>
        type is "multilineString" or "modelRef" or "skinRef" or "shaderRef"
            or "soundRef" or "effectRef" or "fileRef" or "vector3";

    /// <summary>Types for which the game accepts a quoted blank value.</summary>
    private static bool IsTextType(string type) => type == "string" || MustQuoteType(type);

    /// <summary>Text that would end an unquoted value early, or open or end a block.</summary>
    private static bool EndsUnquoted(string value) =>
        value.StartsWith('{') || value.Contains('}') || value.Contains("//", StringComparison.Ordinal) || value.Contains("/*", StringComparison.Ordinal);

    protected internal static bool RequiresQuoting(string value)
    {
        if (value.Length == 0)
        {
            return true;
        }

        foreach (char c in value)
        {
            if (char.IsWhiteSpace(c))
            {
                return true;
            }
        }

        return value.StartsWith('{') || value.Contains('}') ||
               value.Contains("//", StringComparison.Ordinal) ||
               value.StartsWith("/*", StringComparison.Ordinal);
    }

}
