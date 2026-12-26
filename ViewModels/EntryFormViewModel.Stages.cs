using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Services.Preview;

namespace JediEdit.ViewModels;

public sealed partial class EntryFormViewModel
{
    public bool ShowStages => _targetBlock != null && _template.Fields.Any(f => f.Type == "anonymousBlocks");
    private FaBlockToken? SelectedStage => SelectedTab is FormBlockViewModel { Block.IsAnonymous: true } tab
        ? tab.Block : null;
    private FaBlockToken[] Stages => _targetBlock?.Children.OfType<FaBlockToken>().Where(b => b.IsAnonymous).ToArray() ?? [];
    public bool HasSelectedStage => SelectedStage != null;
    public bool CanMoveStageUp => HasSelectedStage && SelectedStage != Stages.FirstOrDefault();
    public bool CanMoveStageDown => HasSelectedStage && SelectedStage != Stages.LastOrDefault();

    public (CompiledMaterial Material, TextureLoader Textures, int Stage)? CreateMaterialPreview()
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
        return (material, _profile.Textures, System.Array.IndexOf(Stages, SelectedStage) + 1);
    }

    private bool PrepareStageEdit()
    {
        if (!ShowStages || !_file.Document.Tokens.Contains(_targetBlock!)) return false;
        Commit();
        if (Error.Length > 0) return false;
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

    public void DuplicateStage()
    {
        if (SelectedStage is not { } stage || !PrepareStageEdit()) return;
        var copy = FaParser.Parse(stage.RawText, anonymousNestedBlocks: true, commentsEndWords: true).Tokens.OfType<FaBlockToken>().Single();
        var children = _targetBlock!.Children;
        children.Insert(children.IndexOf(stage) + 1, copy);
        FinishStageEdit(copy);
    }

    public void RemoveStage()
    {
        if (SelectedStage is not { } stage || !PrepareStageEdit()) return;
        var stages = Stages;
        int index = System.Array.IndexOf(stages, stage);
        _targetBlock!.Children.Remove(stage);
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
        var children = _targetBlock!.Children;
        int a = children.IndexOf(stage);
        int b = children.IndexOf(other);
        (children[a], children[b]) = (children[b], children[a]);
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
