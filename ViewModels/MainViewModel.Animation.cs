using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services.Preview;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed partial class MainViewModel
{
    public IReadOnlyList<AnimationRange> AnimationRanges { get; private set; } = [];
    public bool HasAnimationRanges => AnimationRanges.Count > 0;
    private AnimationRange? _range;
    public AnimationRange? SelectedRange
    {
        get => _range;
        set
        {
            this.RaiseAndSetIfChanged(ref _range, value);
            RangeOperands = value?.Operands ?? "";
            RangeError = "";
        }
    }

    private string _operands = "";
    public string RangeOperands
    {
        get => _operands;
        set => this.RaiseAndSetIfChanged(ref _operands, value);
    }

    private string _errorMessage = "";
    public string RangeError
    {
        get => _errorMessage;
        private set => this.RaiseAndSetIfChanged(ref _errorMessage, value);
    }

    private void RefreshAnimationRanges()
    {
        var file = SelectedRow?.Entry.File;
        int index = SelectedRange?.Index ?? 0;
        AnimationRanges = file != null && EntryPaths.FileName(file.EntryPath)
            .Equals("animation.cfg", StringComparison.OrdinalIgnoreCase)
            ? AnimationRange.Read(Editor.Text ?? "") : [];
        this.RaisePropertyChanged(nameof(AnimationRanges));
        this.RaisePropertyChanged(nameof(HasAnimationRanges));
        SelectedRange = AnimationRanges.ElementAtOrDefault(index) ?? AnimationRanges.FirstOrDefault();
    }

    public void ApplyRange()
    {
        if (SelectedRange is not { } range || !Editor.IsEnabled) return;
        if (range.Source != Editor.Text || AnimationClip.ParseLine(range.Name, RangeOperands, int.MaxValue) == null)
        {
            RangeError = "Check the source, nonnegative start, positive count, loop (-1 to count) and nonzero rate.";
            return;
        }
        RangeError = "";
        var parts = RangeOperands.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        int i = 0;
        string replacement = Regex.Replace(range.Operands, @"\S+", _ => parts[i++]);
        ApplyEditorText(range.Source[..range.Offset] + replacement + range.Source[(range.Offset + range.Operands.Length)..]);
    }
}

public sealed record AnimationRange(int Index, string Source, string Name, int Offset, string Operands)
{
    public override string ToString() => Name;

    internal static List<AnimationRange> Read(string text)
    {
        string body = text.TrimStart('\uFEFF');
        var document = FaParser.Parse(body, anonymousNestedBlocks: false, commentsEndWords: true);
        var result = new List<AnimationRange>();
        foreach (var line in document.Tokens.OfType<FaKeyValueToken>())
        {
            if (line.IsKeyQuoted || line.IsValueQuoted || !Regex.IsMatch(line.Key, @"^[A-Za-z_]\w*$") ||
                line.KeySeparator.IndexOfAny(['\r', '\n']) >= 0 || line.Value.IndexOfAny(['\r', '\n']) >= 0 ||
                AnimationClip.ParseLine(line.Key, line.Value, int.MaxValue) == null) continue;
            int offset = text.Length - body.Length + document.OffsetOf(line) + line.Key.Length + line.KeySeparator.Length;
            result.Add(new(result.Count, text, line.Key, offset, line.Value));
        }
        return result;
    }
}
