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

    private GameFile? _rangeFile;

    private void RefreshAnimationRanges()
    {
        var file = SelectedRow?.Entry.File;
        var previous = file == _rangeFile ? SelectedRange : null;
        _rangeFile = file;
        AnimationRanges = file != null && file.FileName.Equals("animation.cfg", StringComparison.OrdinalIgnoreCase)
            ? AnimationRange.Read(Editor.Text ?? "") : [];
        var matches = AnimationRanges.Where(r => r.Name.Equals(previous?.Name, StringComparison.OrdinalIgnoreCase)).ToList();
        var selected = matches.Count == 1 ? matches[0] :
            matches.FirstOrDefault(r => r.Occurrence == previous?.Occurrence && r.Operands == previous.Operands)
            ?? matches.FirstOrDefault(r => r.Operands == previous?.Operands)
            ?? matches.FirstOrDefault(r => r.Occurrence == previous?.Occurrence);
        this.RaisePropertyChanged(nameof(AnimationRanges));
        this.RaisePropertyChanged(nameof(HasAnimationRanges));
        SelectedRange = previous == null ? AnimationRanges.FirstOrDefault() : selected;
    }

    public void ApplyRange()
    {
        if (SelectedRange is not { } range || !Editor.IsEnabled) return;
        if (range.Source != Editor.Text)
        {
            RefreshAnimationRanges();
            RangeError = "Raw text changed. Review the selected clip before applying.";
            return;
        }
        if (AnimationClip.ParseLine(range.Name, RangeOperands, int.MaxValue) is not { } clip)
        {
            RangeError = "Check the nonnegative start, positive count, loop (-1 to count) and nonzero rate.";
            return;
        }
        int? frames = _activeProfile != null && _rangeFile != null
            ? AnimationClip.SiblingFrames(_activeProfile, _rangeFile) : null;
        if (frames is int limit && clip.Start > limit - clip.Count)
        {
            RangeError = $"The skeleton has {limit} frames. The last frame must be at most {limit - 1}.";
            return;
        }
        RangeError = "";
        var parts = RangeOperands.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        int i = 0;
        string replacement = Regex.Replace(range.Operands, @"\S+", _ => parts[i++]);
        ApplyEditorText(range.Source[..range.Offset] + replacement + range.Source[(range.Offset + range.Operands.Length)..]);
        if (frames == null) RangeError = "Skeleton bounds unchecked. No single readable GLA was found beside this file.";
    }
}

public sealed record AnimationRange(int Occurrence, string Source, string Name, int Offset, string Operands)
{
    public override string ToString() => $"{Name} (#{Occurrence})";

    internal static List<AnimationRange> Read(string text)
    {
        string body = text.TrimStart('\uFEFF');
        var document = FaParser.Parse(body, anonymousNestedBlocks: false, commentsEndWords: true);
        var result = new List<AnimationRange>();
        var occurrences = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in document.Tokens.OfType<FaKeyValueToken>())
        {
            if (line.IsKeyQuoted || line.IsValueQuoted || !Regex.IsMatch(line.Key, @"^[A-Za-z_]\w*$") ||
                line.KeySeparator.IndexOfAny(['\r', '\n']) >= 0 || line.Value.IndexOfAny(['\r', '\n']) >= 0 ||
                AnimationClip.ParseLine(line.Key, line.Value, int.MaxValue) == null) continue;
            int offset = text.Length - body.Length + document.OffsetOf(line) + line.Key.Length + line.KeySeparator.Length;
            int occurrence = occurrences[line.Key] = occurrences.GetValueOrDefault(line.Key) + 1;
            result.Add(new(occurrence, text, line.Key, offset, line.Value));
        }
        return result;
    }
}
