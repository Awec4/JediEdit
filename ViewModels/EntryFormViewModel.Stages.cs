using System.Collections.Generic;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Services;
using JediEdit.Services.Preview;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed partial class EntryFormViewModel
{
    public bool ShowStages => _targetBlock != null && _template.Fields.Any(f => f.Type == "anonymousBlocks");
    /// <summary>True for effects, whose primitives are ordered blocks at the top of the file.</summary>
    public bool ShowPrimitives => _template.RepeatedBlocks != null;
    public IReadOnlyList<string> PrimitiveTypes => _template.RepeatedBlocks?.BlockNames ?? [];

    private string? _newPrimitiveType;
    public string? NewPrimitiveType
    {
        get => _newPrimitiveType ?? PrimitiveTypes.FirstOrDefault();
        set => this.RaiseAndSetIfChanged(ref _newPrimitiveType, value);
    }

    private FaBlockToken? SelectedStage => SelectedTab is FormBlockViewModel tab && (ShowPrimitives || tab.Block.IsAnonymous)
        ? tab.Block : null;

    // The blocks that the buttons add, copy and move: stages of a material or primitives of an effect.
    private List<FaToken>? StageScope => ShowPrimitives ? _file.Document.Tokens : _targetBlock?.Children;
    private FaBlockToken[] Stages => _template.RepeatedBlocks is { } repeated
        ? TemplateBlocks.Repeated(_file.Document.Tokens, repeated).Select(b => b.Block).ToArray()
        : _targetBlock?.Children.OfType<FaBlockToken>().Where(b => b.IsAnonymous).ToArray() ?? [];
    public bool HasSelectedStage => SelectedStage != null;
    public bool CanMoveStageUp => HasSelectedStage && SelectedStage != Stages.FirstOrDefault();
    public bool CanMoveStageDown => HasSelectedStage && SelectedStage != Stages.LastOrDefault();

    public MaterialPreview? CreateMaterialPreview()
    {
        if (_profile == null || !ShowStages || !_file.Document.Tokens.Contains(_targetBlock!)) return null;
        Commit();
        if (Error.Length > 0) return null;
        var material = MaterialCompiler.Compile(_targetBlock!);
        if (material.Passes.Count == 0)
        {
            Error = "No supported map, clampMap or animMap stages to preview. " + string.Join(" ", material.Diagnostics);
            return null;
        }
        return MaterialPreview.Create(_profile, _file, _targetBlock!, material, System.Array.IndexOf(Stages, SelectedStage) + 1);
    }

    /// <summary>Captures the effect, so playing it cannot change the document.</summary>
    public EffectPreview? CreateEffectPreview()
    {
        if (_profile == null || !ShowPrimitives) return null;
        Commit();
        if (Error.Length > 0) return null;
        var effect = EffectReader.Read(_file.Document);
        if (effect.Primitives.IsEmpty)
        {
            Error = "This effect has no primitives to preview.";
            return null;
        }
        return new(_file.EntryPath, effect, _profile);
    }

    private bool PrepareStageEdit()
    {
        if (!ShowPrimitives && (!ShowStages || !_file.Document.Tokens.Contains(_targetBlock!))) return false;
        Commit();
        if (Error.Length > 0) return false;
        if (ShowPrimitives)
        {
            if (_file.Document.Tokens.OfType<FaBlockToken>().All(b => b.IsClosed)) return true;
            Error = "Close the braces in Raw before changing primitives.";
            return false;
        }

        if (!_targetBlock!.IsClosed || Stages.Any(stage => !stage.IsClosed))
        {
            Error = "Close the material and stage braces in Raw before changing stages.";
            return false;
        }
        return true;
    }

    public void AddStage()
    {
        if (!PrepareStageEdit()) return;
        var parent = _targetBlock!;
        string eol = parent.PreferredLineEnding;
        string indent = parent.ChildIndent;
        string? initial = _template.Fields.First(f => f.Type == "anonymousBlocks").Default;
        var stage = new FaBlockToken
        {
            BraceOnSameLine = true,
            LeadingWhitespace = indent,
            BraceLineEnding = eol,
            CloseLeadingWhitespace = indent,
            CloseLineEnding = eol
        };
        if (!string.IsNullOrWhiteSpace(initial))
        {
            var parts = initial.Split(' ', 2);
            stage.InsertDirective(parts[0], parts.Length > 1 ? parts[1] : "");
        }
        parent.Children.Add(stage);
        FinishStageEdit(stage);
    }

    public void AddPrimitive()
    {
        if (NewPrimitiveType is not { } type || !PrepareStageEdit()) return;
        FinishStageEdit(_file.Document.AddBlock(type));
    }

    public void DuplicateStage()
    {
        if (SelectedStage is not { } stage || !PrepareStageEdit()) return;
        var copy = FaParser.Parse(stage.RawText, anonymousNestedBlocks: ShowStages, commentsEndWords: true, bracketLists: ShowPrimitives)
            .Tokens.OfType<FaBlockToken>().Single();
        var children = StageScope!;
        if (ShowPrimitives) _file.Document.InsertBlock(children, children.IndexOf(stage) + 1, copy);
        else children.Insert(children.IndexOf(stage) + 1, copy);
        FinishStageEdit(copy);
    }

    public void RemoveStage()
    {
        if (SelectedStage is not { } stage || !PrepareStageEdit()) return;
        var stages = Stages;
        int index = System.Array.IndexOf(stages, stage);
        StageScope!.Remove(stage);
        FinishStageEdit(stages.ElementAtOrDefault(index + 1) ?? stages.ElementAtOrDefault(index - 1));
    }

    public void MoveStageUp() => MoveStage(-1);
    public void MoveStageDown() => MoveStage(1);

    private void MoveStage(int direction)
    {
        if (SelectedStage is not { } stage || !PrepareStageEdit()) return;
        var stages = Stages;
        int index = System.Array.IndexOf(stages, stage);
        if (stages.ElementAtOrDefault(index + direction) is not { } other) return;
        _file.Document.SwapBlocks(StageScope!, stage, other);
        FinishStageEdit(stage);
    }

    private void FinishStageEdit(FaBlockToken? selected)
    {
        _file.MarkEdited();
        RebuildFromDocument();
        if (selected != null) SelectedTab = Blocks.First(tab => tab.Block == selected);
        _changed();
    }
}
