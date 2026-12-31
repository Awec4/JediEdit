using System;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;

namespace JediEdit.Services.Preview;

// Retain token identity. A moved block can still be found, a reparse must never retarget a pinned warning.
internal sealed record PreviewWarning(GameFile File, FaBlockToken? Parent, FaBlockToken Block, string Label, string Message)
{
    public override string ToString() =>
        Message.StartsWith(Label + " ", StringComparison.Ordinal) || Message.StartsWith(Label + ":", StringComparison.Ordinal)
            ? Message : $"{Label} · {Message}";

    internal bool Matches(GameEntry entry) => ReferenceEquals(entry.File, File) &&
        (Parent == null ? entry.BlockIndex < 0 && File.Document.Tokens.Contains(Block) :
            ReferenceEquals(entry.ResolveBlock(), Parent) && Parent.Children.Contains(Block));

    internal static PreviewWarning[] Stages(GameFile file, FaBlockToken block, CompiledMaterial material)
    {
        var stages = block.Children.OfType<FaBlockToken>().Where(b => b.IsAnonymous).ToArray();
        return stages.Select((stage, i) => new PreviewWarning(file, block, stage, $"Stage {i + 1}",
            string.Join(" ", material.StageDiagnostics.GetValueOrDefault(i + 1) ?? []))).ToArray();
    }
}
