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
            this.RaisePropertyChanged(nameof(OperandHint));
            this.RaisePropertyChanged(nameof(HasMapTarget));
            this.RaisePropertyChanged(nameof(HasArenaTarget));
            RangeOperands = value?.Operands ?? "";
            RangeError = "";
        }
    }

    public bool HasMapTarget => SelectedRange?.MapTarget != null;
    public bool HasArenaTarget => SelectedRange?.ArenaTarget != null;

    public async System.Threading.Tasks.Task OpenMapTarget()
    {
        if (SelectedRange?.MapTarget is { } map) await OpenFileInFormAsync(map);
    }

    public async System.Threading.Tasks.Task OpenArenaTarget()
    {
        if (SelectedRange?.ArenaTarget is { } arena) await OpenEntryAsync(arena);
    }

    public string OperandHint => SelectedRange?.Hint ?? "Start frame, frame count, loop frames, frames per second";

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
        if (file != null && _activeProfile is { } profile && file.Extension == ".cfg")
        {
            string name = EntryPaths.FileName(file.EntryPath);
            if (profile.Kind == GameKind.MB2 && name.Equals("saberauth.cfg", StringComparison.OrdinalIgnoreCase))
                AnimationRanges = AnimationRange.Sabers(Editor.Text ?? "", profile.Assets);
            if (name.Equals("animevents.cfg", StringComparison.OrdinalIgnoreCase) ||
                profile.Kind == GameKind.MB2 && name.StartsWith("animevents_", StringComparison.OrdinalIgnoreCase))
                AnimationRanges = AnimationRange.Events(Editor.Text ?? "", AnimationEvents.SiblingClips(profile, file));
            if (name.Equals("sounds.cfg", StringComparison.OrdinalIgnoreCase) ||
                profile.Kind is GameKind.MB2 or GameKind.SWGL && name.StartsWith("sounds_", StringComparison.OrdinalIgnoreCase))
                AnimationRanges = AnimationRange.Sounds(Editor.Text ?? "", profile.Assets);
        }
        if (file?.NormalizedPath == KnownFormats.MapList && _activeProfile is { Kind: GameKind.MB2 } mb2)
            AnimationRanges = AnimationRange.Maps(Editor.Text ?? "", mb2, _allRows);
        var matches = AnimationRanges.Where(r => r.Name.Equals(previous?.Name, StringComparison.OrdinalIgnoreCase)).ToList();
        var selected = matches.Count == 1 ? matches[0] :
            matches.FirstOrDefault(r => r.Occurrence == previous?.Occurrence && r.Operands == previous.Operands)
            ?? matches.FirstOrDefault(r => r.Operands == previous?.Operands)
            ?? matches.FirstOrDefault(r => r.Occurrence == previous?.Occurrence);
        this.RaisePropertyChanged(nameof(AnimationRanges));
        this.RaisePropertyChanged(nameof(HasAnimationRanges));
        SelectedRange = previous == null ? AnimationRanges.FirstOrDefault() : selected ??
            (previous.Pattern == null ? null : AnimationRanges.ElementAtOrDefault(previous.Occurrence));
    }

    public void ApplyRange()
    {
        if (SelectedRange is not { } range || !Editor.IsEnabled) return;
        if (range.Source != Editor.Text)
        {
            RefreshAnimationRanges();
            RangeError = "Raw text changed. Review the selected field before applying.";
            return;
        }
        if (range.Pattern != null)
        {
            RangeError = "";
            if (range.FrameCount is int count &&
                (!int.TryParse(RangeOperands, out int offset) || (uint)offset >= count))
                RangeError = $"Frame offset must be between 0 and {count - 1}.";
            else if (!range.Accepts(RangeOperands)) RangeError = "Check the field value.";
            else if (RangeOperands != range.Operands)
                ApplyEditorText(range.Source[..range.Offset] + RangeOperands + range.Source[(range.Offset + range.Operands.Length)..]);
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
        if (RangeOperands == range.Operands) return;
        var parts = RangeOperands.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        int i = 0;
        string replacement = Regex.Replace(range.Operands, @"\S+", _ => parts[i++]);
        ApplyEditorText(range.Source[..range.Offset] + replacement + range.Source[(range.Offset + range.Operands.Length)..]);
        if (frames == null) RangeError = "Skeleton bounds unchecked. No single readable GLA was found beside this file.";
    }
}

public sealed record AnimationRange(int Occurrence, string Source, string Name, int Offset, string Operands)
{
    internal GameFile? MapTarget { get; init; }
    internal EntryRowViewModel? ArenaTarget { get; init; }
    internal string? MapWarning { get; init; }
    public string? Hint { get; init; }
    internal int? FrameCount { get; init; }
    internal string? Pattern { get; init; }
    internal bool Accepts(string value) => Pattern != null
        ? Regex.IsMatch(value, @"\A(?:" + Pattern + @")\z")
        : AnimationClip.ParseLine(Name, value, int.MaxValue) != null;

    private static Match[] Lines(string text) => Regex.Matches(text, @"[^\r\n]+")
        .Where(m => !string.IsNullOrWhiteSpace(m.Value)).ToArray();

    private static AnimationRange Field(int index, string text, Match line, string label, string hint, string pattern)
        => new(index, text, label, line.Index + line.Length - line.Value.TrimStart().Length, line.Value.Trim())
            { Hint = hint, Pattern = pattern };

    internal static List<AnimationRange> Events(string text,
        IReadOnlyDictionary<string, AnimationClip>? clips = null)
    {
        string body = text.TrimStart('\uFEFF');
        var doc = FaParser.Parse(body, anonymousNestedBlocks: false, commentsEndWords: true);
        var result = new List<AnimationRange>();
        int record = 0;
        foreach (var (line, upper) in AnimationEvents.Records(doc))
        {
            record++;
            if (line.IsValueQuoted || line.IsKeyQuoted || line.KeySeparator.IndexOfAny(['\r', '\n']) >= 0) continue;
            var parts = Regex.Matches(line.Value, @"\S+");
            if (parts.Count < 3) continue;
            string[] labels = parts[0].Value.ToUpperInvariant() switch
            {
                "AEV_EFFECT" when parts.Count == 4 => ["Frame", "Effect", "Bolt"],
                "AEV_EFFECT" => ["Frame", "Effect", "Bolt", "Chance"],
                "AEV_SOUND" => ["Frame", "Sound", "Low", "High", "Chance"],
                "AEV_FOOTSTEP" => ["Frame", "Footstep", "Chance"],
                _ => []
            };
            if (parts.Count != labels.Length + 1 || !int.TryParse(parts[1].Value, out int frame)) continue;
            int? count = clips?.GetValueOrDefault(line.Key)?.Count;
            string status = count == null ? "Clip bounds unchecked" :
                (uint)frame >= count.Value ? $"Offset outside clip (0 to {count - 1})" : $"Offset range 0 to {count - 1}";
            int start = text.Length - body.Length + doc.OffsetOf(line) + line.Key.Length + line.KeySeparator.Length;
            for (int i = 1; i < parts.Count; i++)
            {
                var part = parts[i];
                string label = labels[i - 1];
                string pattern = label switch
                {
                    "Frame" => @"\d+",
                    "Low" or "High" => @"-?\d+",
                    "Chance" => @"(?:\d{1,2}|100)",
                    _ => @"(?!\S*//)[^\s""{}\p{Cc}]+"
                };
                if (label != "Frame" && !Regex.IsMatch(part.Value, "^" + pattern + "$")) continue;
                result.Add(new(result.Count, text, $"#{record} {(upper ? "Upper" : "Lower")} / {line.Key} {parts[0].Value} @{parts[1].Value} / {label}",
                    start + part.Index, part.Value)
                {
                    Pattern = pattern,
                    Hint = $"{label} / {status}",
                    FrameCount = label == "Frame" ? count ?? int.MaxValue : null
                });
            }
        }
        return result;
    }

    internal static List<AnimationRange> Maps(string text, GameProfile profile, IEnumerable<EntryRowViewModel> rows)
    {
        var arenas = rows.Where(r => r.Extension == ".arena" && !r.Entry.IsShadowed)
            .ToLookup(r => r.Entry.ResolveBlock() is { } block
                ? FaDocument.FindEffective(block.Children, "map", true)?.Value : null, StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<AnimationRange>();
        int number = 0;
        foreach (Match line in Regex.Matches(text, @"[^\r\n]*(?:\r\n?|\n|$)"))
        {
            number++;
            string name = line.Value.Trim();
            if (!Regex.IsMatch(name, @"^[\w.-]+$")) continue;
            var map = profile.ArenaMap(name);
            var declaration = arenas[name].FirstOrDefault();
            string bsp = map?.EntryPath ?? "Missing BSP";
            string arena = declaration?.Entry.File.EntryPath ?? "Missing arena";
            string repeated = seen.Add(name) ? "" : " (repeated)";
            result.Add(Field(result.Count, text, line, $"Line {number} / {name}{repeated}", $"{bsp} / {arena}", @"[\w.-]+") with
            {
                MapTarget = map,
                ArenaTarget = declaration,
                MapWarning = map == null || declaration == null || repeated.Length != 0
                    ? $"{name}{repeated} / {bsp} / {arena}" : null
            });
        }
        return result;
    }

    internal static List<AnimationRange> Sounds(string text, AssetIndex assets)
    {
        var lines = Lines(text);
        if (lines.Length != 2) return [];
        string prefix = $"sound/chars/{lines[0].Value.Trim().Trim('/')}/";
        bool found = assets.GetNames(AssetKind.Sound).Any(path =>
            path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        var folder = Field(0, text, lines[0], "Sound folder", found ? prefix : $"Missing folder {prefix}", @"[\w./-]+");
        var gender = Field(1, text, lines[1], "Gender", "Gender (m or f)", "[mf]");
        return folder.Accepts(folder.Operands) && gender.Accepts(gender.Operands) ? [folder, gender] : [];
    }

    internal static List<AnimationRange> Sabers(string text, AssetIndex assets)
    {
        var lines = Lines(text);
        if (lines.Length % 7 != 0) return [];
        var known = assets.GetNames(AssetKind.Saber).ToHashSet(StringComparer.OrdinalIgnoreCase);
        known.Add("none");
        var result = new List<AnimationRange>();
        for (int i = 0; i < lines.Length; i += 7)
        {
            string group = lines[i].Value.Trim();
            if (!Regex.IsMatch(group, @"^(all_sabers|sabers_\S+)$", RegexOptions.IgnoreCase)) return [];
            for (int j = 1; j <= 6; j++)
            {
                bool number = j % 2 == 0;
                string value = lines[i + j].Value.Trim();
                string label = number ? "Number" : "Saber";
                string missing = !number && !known.Contains(value) ? $" (missing {value})" : "";
                var field = Field(result.Count, text, lines[i + j],
                    $"{i / 7 + 1}. {group} / {(j + 1) / 2} {label}{missing}", label, number ? @"[+-]?\d+" : @"\S+");
                if (!field.Accepts(value)) return [];
                result.Add(field);
            }
        }
        return result;
    }

    public override string ToString() => Pattern == null ? $"{Name} (#{Occurrence})" : Name;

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
