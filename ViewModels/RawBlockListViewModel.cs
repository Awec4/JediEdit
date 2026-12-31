using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using ReactiveUI;
using ReactiveUI.Primitives;

namespace JediEdit.ViewModels;

/// <summary>
/// Raw-text tabs for blocks whose keys are free-form lines (for example .jkb
/// chat groups and EmotionalAttachments). Each block's inner text is edited as
/// one multiline string; untouched blocks keep their original tokens.
/// </summary>
public sealed class FormRawBlockListViewModel : ViewModelBase, IFormTab
{
    public FormRawBlockListViewModel(GameFile file, FieldTemplate template)
    {
        Title = string.IsNullOrWhiteSpace(template.Label) ? template.Field : template.Label;
        Description = template.Description ?? string.Empty;
        Blocks = [];

        foreach (var block in ResolveBlocks(file.Document, template))
        {
            Blocks.Add(new FormRawBlockViewModel(block));
        }
    }

    public string Title { get; }

    public string Description { get; }

    public bool HasDescription => Description.Length > 0;

    public ObservableCollection<FormRawBlockViewModel> Blocks { get; }

    private static IEnumerable<FaBlockToken> ResolveBlocks(FaDocument document, FieldTemplate template)
    {
        if (!string.IsNullOrWhiteSpace(template.Marker))
        {
            List<FaToken> tokens = document.Tokens;
            int markerIndex = tokens.FindIndex(token =>
                token is FaKeyValueToken kv &&
                    kv.Key.Equals(template.Marker, StringComparison.OrdinalIgnoreCase)
                || token is FaBlockToken block &&
                    block.Key.Equals(template.Marker, StringComparison.OrdinalIgnoreCase));
            if (markerIndex < 0)
            {
                yield break;
            }

            for (int i = markerIndex + 1; i < tokens.Count; i++)
            {
                if (tokens[i] is FaBlockToken block)
                {
                    yield return block;
                }
            }

            yield break;
        }

        if (!string.IsNullOrWhiteSpace(template.BlockName))
        {
            foreach (var block in document.FindBlocksByPrefix(template.BlockName))
            {
                yield return block;
            }
        }
    }

    /// <summary>Index of the only block the last commit changed, or null when it
    /// changed none or several. Identifies the block in the undo history.</summary>
    internal int? CommittedBlock { get; private set; }

    public bool Commit(FaDocument document)
    {
        var changed = new List<int>();
        for (int i = 0; i < Blocks.Count; i++)
        {
            if (Blocks[i].Commit()) changed.Add(i);
        }

        CommittedBlock = changed.Count == 1 ? changed[0] : null;
        // No MarkEdited here: the outer form commit is the single recording
        // point, so a mixed commit is one undo step under the outer label.
        return changed.Count > 0;
    }
}

public sealed class FormRawBlockViewModel : ViewModelBase
{
    private readonly FaBlockToken _block;
    private readonly string _braceTrailing;
    private readonly string _braceLineEnding;
    private string _original;
    private readonly string _initialValue;
    private bool _initialized;

    public FormRawBlockViewModel(FaBlockToken block)
    {
        _block = block;
        _braceTrailing = block.BraceTrailing;
        _braceLineEnding = block.BraceLineEnding;
        Title = string.IsNullOrEmpty(block.HeaderValue)
            ? block.Key
            : $"{block.Key} {block.HeaderValue}";
        _original = FaSerializer.Serialize(block.Children);
        _value = _original;
        _initialValue = _original;
        _initialized = true;
    }

    public string Title { get; }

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
            if (_initialized)
            {
                IsDirty = true;
            }
        }
    }

    private bool _isDirty;

    public bool IsDirty
    {
        get => _isDirty;
        private set
        {
            this.RaiseAndSetIfChanged(ref _isDirty, value);
            this.RaisePropertyChanged(nameof(IsEdited));
            this.RaisePropertyChanged(nameof(AccessibleHelp));
        }
    }

    public bool IsEdited => IsDirty && !string.Equals(Value, _initialValue, StringComparison.Ordinal);

    public string AccessibleHelp => AccessibleText.Help(IsEdited);

    public bool Commit()
    {
        if (!IsDirty || string.Equals(Value, _original, StringComparison.Ordinal))
        {
            return false;
        }

        string eol = _block.HeaderLineEnding.Length > 0
            ? _block.HeaderLineEnding
            : _block.BraceLineEnding.Length > 0 ? _block.BraceLineEnding
            : _block.CloseLineEnding.Length > 0 ? _block.CloseLineEnding : "\r\n";
        string text = NormalizeLineEndings(Value, eol);
        if (text.Length > 0 && !text.EndsWith("\n", StringComparison.Ordinal) &&
            !text.EndsWith("\r", StringComparison.Ordinal))
        {
            text += eol;
        }

        _block.ReplaceChildren(FaParser.ParseFragment(text), _braceTrailing, _braceLineEnding);
        _original = Value;
        return true;
    }

    private static string NormalizeLineEndings(string text, string eol) =>
        Regex.Replace(text, "\r\n|\r|\n", eol);
}
