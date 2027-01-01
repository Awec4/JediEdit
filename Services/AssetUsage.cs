using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;

namespace JediEdit.Services;

internal sealed class UsageLimitException(string path) :
    IOException($"Reference scan stopped at oversized text file {path}.");

/// <summary>Collect incoming names once per inventory. A declaration in its own
/// file (including another copy at the same game path) is not an incoming edge.</summary>
internal sealed partial class AssetUsage(GameKind? kind, int textLimit = FileService.MaxTextEntryBytes)
{
    private readonly GameAssetNames _game = new(kind);
    private readonly HashSet<string> _maps = new(StringComparer.OrdinalIgnoreCase);
    private static readonly string[] ImageSuffixes =
        ["_rt", "_lf", "_bk", "_ft", "_up", "_dn", "_na", "_n", "_nh", "_specgloss", "_rmo", "_orm"];
    private static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;
    private static readonly string[] Prefixes = ["sound/", "effects/", "models/players/", "textures/"];
    private readonly Dictionary<string, string> _literals = new(Names);
    private readonly Dictionary<string, Incoming> _incoming = new(Names);
    private readonly Dictionary<string, List<UsageSource>> _mapSources = new(Names);
    private readonly Dictionary<string, List<string>> _aliases = new(Names);
    private readonly byte[] _buffer = new byte[65536];
    internal int Modules { get; private set; }

    // Collect a file separately until its read, checksum and final stamp all succeed.
    internal sealed record References(int Modules, AssetLookup[] Lookups, string[] Maps,
        KeyValuePair<string, string>[] Literals, KeyValuePair<string, List<string>>[] Aliases);

    internal References Capture() => new(Modules, [.. _lookups], [.. _maps], [.. _literals], [.. _aliases]);

    internal void Merge(References input, UsageSource source)
    {
        Modules += input.Modules;
        foreach (var lookup in input.Lookups)
            Register(source with { Line = lookup.Line }, lookup);
        _maps.UnionWith(input.Maps);
        foreach (string map in input.Maps)
        {
            if (!_mapSources.TryGetValue(map, out var sources)) _mapSources[map] = sources = [];
            sources.Add(source);
        }
        foreach (var (name, literal) in input.Literals)
        {
            string key = input.Modules > 0 && _game.AddFormat(name)
                ? name.Replace("%i", "%d", StringComparison.Ordinal) : name;
            _incoming[key] = new(source, literal, _incoming.GetValueOrDefault(key));
        }
        foreach (var (path, values) in input.Aliases)
        {
            if (!_aliases.TryGetValue(path, out var aliases)) _aliases[path] = aliases = [];
            aliases.AddRange(values);
        }
    }

    internal void ResetInput()
    {
        _literals.Clear();
        _lookups.Clear();
        _maps.Clear();
        _aliases.Clear();
        Modules = 0;
    }

    internal static bool IsModule(string ext) => ext is ".dll" or ".so" or ".dylib" or ".exe" or ".qvm";

    internal bool Reads(string path)
    {
        string ext = EntryPaths.Extension(path).ToLowerInvariant();
        return KnownFormats.IsTextFormat(path) || IsModule(ext) || kind == GameKind.MB2 && ext is ".mbfont" or ".mbwo" or ".info" ||
            ext is ".bsp" or ".glm" or ".md3" or ".ibi" or ".map" or ".skin" or ".surf"
                or ".arena" or ".bot" or ".menu" or ".inc" or ".icarus" or ".script" or ".str"
                or ".snd" or ".voice" or ".c" or ".cpp" or ".h" or ".lua";
    }

    internal void Read(string path, Stream input, CancellationToken token)
    {
        string ext = EntryPaths.Extension(path).ToLowerInvariant();
        if (ext == ".bsp")
        {
            string map = path.Replace('\\', '/');
            _maps.Add(EntryPaths.Stem(map));
            if (map.StartsWith("maps/", StringComparison.OrdinalIgnoreCase))
                _maps.Add(map[5..^4]);
        }
        if (ext == ".map")
        {
            // Brush and entity lines can fill much more than the editable document budget.
            using var reader = new StreamReader(input, Encoding.UTF8, true, _buffer.Length, leaveOpen: true);
            while (reader.ReadLine() is { } line)
            {
                token.ThrowIfCancellationRequested();
                foreach (var word in AssetReferences.Words(line)) AddWords(word);
            }
            return;
        }
        if (IsModule(ext) || ext is ".bsp" or ".glm" or ".md3" or ".ibi")
        {
            ReadStrings(path, input, token);
            return;
        }

        using var bytes = new MemoryStream();
        int count;
        while ((count = input.Read(_buffer)) > 0)
        {
            token.ThrowIfCancellationRequested();
            if (bytes.Length + count > textLimit)
                throw new UsageLimitException(path);
            bytes.Write(_buffer, 0, count);
        }
        var file = new GameFile(bytes.ToArray(), path, null, null, 0);
        ReadText(path, file.CurrentText, token, file);
    }

    internal void ReadText(string path, string text, CancellationToken token, GameFile? file = null)
    {
        string ext = EntryPaths.Extension(path).ToLowerInvariant();
        bool ambient = Names.Equals(path.Replace('\\', '/'), "sound/sound.txt");
        if (ambient || Names.Equals(EntryPaths.FileName(path), "animevents.cfg"))
            ReadSoundVariants(text, ambient, token);
        bool fontName = false;
        foreach (string word in AssetReferences.Words(text))
        {
            token.ThrowIfCancellationRequested();
            AddWords(word);
            if (ext == ".menu")
            {
                if (fontName && !word.Contains('/') && !word.Contains('\\'))
                    AddWords("fonts/" + word, word);
                fontName = word.EndsWith("font", StringComparison.OrdinalIgnoreCase);
            }
        }
        if (Names.Equals(path.Replace('\\', '/'), "ext_data/dms.dat"))
        {
            ReadLevelTracks(FaParser.Parse(text));
            return;
        }
        if (ext is not (".mbch" or ".scl" or ".mbtc" or ".team" or ".sab" or ".shader" or ".mtr")) return;
        file ??= new GameFile(Encoding.UTF8.GetBytes(text), path, null, null, 0);
        var document = file.ParseText(text);
        if (!_aliases.TryGetValue(path, out var aliases)) _aliases[path] = aliases = [];
        aliases.AddRange(ext is ".sab" or ".shader" or ".mtr"
            ? GameEntry.TopLevelBlocks(document).Select(b => b.Key)
            : MapLink.FileAliases(file, document));
    }

    private void ReadSoundVariants(string text, bool ambient, CancellationToken token)
    {
        using var reader = new StringReader(text);
        while (reader.ReadLine() is { } line)
        {
            token.ThrowIfCancellationRequested();
            var words = AssetReferences.Words(line).ToArray();
            if (words.Length < 3) continue;
            if (ambient)
            {
                // subWaves gives the folder once followed by the sound names on that line.
                if (Names.Equals(words[0], "subWaves"))
                    foreach (var wave in words.Skip(2)) AddWords($"sound/{words[1]}/{wave}", $"subWaves {words[1]} {wave}");
                continue;
            }

            int index = Names.Equals(words[1], "AEV_SOUND") ? 3 : Names.Equals(words[1], "AEV_SOUNDCHAN") ? 4 : -1;
            if (index < 0 || words.Length <= index + 2 ||
                !int.TryParse(words[index + 1], out int low) || !int.TryParse(words[index + 2], out int high) ||
                low <= 0 || high < low) continue;
            string pattern = words[index].Replace("%i", "%d", StringComparison.Ordinal);
            if (!pattern.Contains("%d", StringComparison.Ordinal)) continue;
            // MAX_RANDOM_ANIM_SOUNDS is eight in single player and four in multiplayer.
            int limit = kind is GameKind.JA or GameKind.SWGL ? 8 : 4;
            for (int offset = 0; offset < limit && offset <= high - low; offset++)
                AddWords(pattern.Replace("%d", (low + offset).ToString(System.Globalization.CultureInfo.InvariantCulture),
                    StringComparison.Ordinal), derivedFrom: words[index]);
        }
    }

    // OpenJK builds paths under the level directory. Exit tracks are named
    // separately in musicfiles, which can be shared by several levels.
    private void ReadLevelTracks(FaDocument document)
    {
        var levels = document.FindBlock("levelmusic");
        if (levels == null) return;
        var tracks = document.FindBlock("musicfiles")?.Children.OfType<FaBlockToken>()
            .ToLookup(track => track.Key, Names);
        foreach (var level in levels.Children.OfType<FaBlockToken>())
        foreach (var field in level.Children.OfType<FaKeyValueToken>())
        {
            if (field.Key.ToLowerInvariant() is not ("action" or "explore" or "boss") ||
                Names.Equals(field.Value, "placeholder")) continue;
            AddWords($"music/{level.Key}/{field.Value}.mp3", $"{level.Key} / {field.Key} {field.Value}");
            if (tracks == null) continue;
            foreach (var track in tracks[field.Value])
            foreach (var exit in track.Children.OfType<FaBlockToken>().Where(b => Names.Equals(b.Key, "exit")))
            foreach (var next in exit.Children.OfType<FaKeyValueToken>().Where(t => Names.Equals(t.Key, "nextfile")))
                AddWords($"music/{level.Key}/{next.Value}.mp3", $"{level.Key} / {field.Value} / exit / nextfile {next.Value}");
        }
    }

    // Stream printable literals across chunk boundaries without loading entire maps or executing modules.
    internal void ReadStrings(string path, Stream input, CancellationToken token, bool forceModule = false)
    {
        Span<char> literal = stackalloc char[1024];
        bool module = forceModule || IsModule(Path.GetExtension(path).ToLowerInvariant());
        // The version string can follow the registrations. Decide once for the
        // entire module before merging any names, even in a renamed package.
        HashSet<string>? literals = module ? new(StringComparer.Ordinal) : null;
        Span<char> wide = stackalloc char[1024];
        int wideLength = 0;
        byte previous = 0;
        int length = 0;
        bool header = !module && path.EndsWith(".glm", StringComparison.OrdinalIgnoreCase);
        int count;
        while ((count = header ? input.ReadAtLeast(_buffer, 136, throwOnEndOfStream: false) : input.Read(_buffer)) > 0)
        {
            token.ThrowIfCancellationRequested();
            if (header)
            {
                // Ghoul2 resolves animation.cfg beside the skeleton named in the MDXM header.
                header = false;
                if (count >= 136 && _buffer.AsSpan().StartsWith("2LGM"u8))
                {
                    string skeleton = Encoding.ASCII.GetString(_buffer, 72, 64).Split('\0')[0].Replace('\\', '/');
                    int slash = skeleton.LastIndexOf('/');
                    if (slash > 0) AddWords(skeleton[..slash] + "/animation.cfg", skeleton);
                }
            }
            foreach (byte b in _buffer.AsSpan(0, count))
            {
                if (module)
                {
                    // Game modules can store paths as UTF-16LE as well as narrow strings.
                    if (previous is >= 32 and <= 126 && b == 0)
                    {
                        if (wideLength < wide.Length) wide[wideLength++] = (char)previous;
                    }
                    else if (wideLength > 0 && (previous != 0 || b is < 32 or > 126))
                    {
                        if (wideLength > 1) literals!.Add(new string(wide[..wideLength]));
                        wideLength = 0;
                    }
                    previous = b;
                }
                if (b is >= 32 and <= 126)
                {
                    if (length < literal.Length) literal[length++] = (char)b;
                    continue;
                }
                if (length > 0 && (module && b == 0 || length >= 3 &&
                    (b == 0 || literal[..length].ContainsAny('/', '\\'))))
                    Collect(new string(literal[..length]));
                length = 0;
            }
        }
        if (length > 0) Collect(new string(literal[..length]));
        if (literals == null) return;
        if (wideLength > 1) literals.Add(new string(wide[..wideLength]));
        if (kind != GameKind.MB2 && literals.Any(s => s.Contains("Movie Battles II", StringComparison.OrdinalIgnoreCase)))
            return;
        if (kind != GameKind.SWGL && (IsSwglModule(EntryPaths.FileName(path)) ||
            literals.Any(s => s.StartsWith("SWGL MP", StringComparison.OrdinalIgnoreCase) ||
                              s.StartsWith("SWGL SP", StringComparison.OrdinalIgnoreCase) || IsSwglModule(s))))
            return;
        Modules++;
        foreach (string value in literals)
        {
            token.ThrowIfCancellationRequested();
            string name = value.Replace('\\', '/');
            if (AssetLookup.IsPath(name)) _lookups.Add(new(name, null, !GameAssetNames.Supported(name)));
            if (GameAssetNames.Supported(name)) AddWords(value);
        }

        void Collect(string value)
        {
            if (literals == null) AddWords(value);
            else literals.Add(value);
        }
    }

    // SWGL's client module has no version banner, but its exported filename
    // survives even if a package author renames the DLL.
    private static bool IsSwglModule(string name) =>
        (name.StartsWith("swgl", StringComparison.OrdinalIgnoreCase) ||
         name.StartsWith("rdmp_swgl", StringComparison.OrdinalIgnoreCase) ||
         name.StartsWith("rdsp_swgl", StringComparison.OrdinalIgnoreCase)) &&
        IsModule(Path.GetExtension(name).ToLowerInvariant());

    private void AddWords(string value, string? derivedFrom = null)
    {
        Add(value);
        if (value.AsSpan().IndexOfAny(" ,|\";=+()") >= 0)
            foreach (var part in value.Split([' ', ',', '|', '"', ';', '=', '+', '(', ')'], StringSplitOptions.RemoveEmptyEntries))
                Add(part);

        void Add(string raw)
        {
            string name = raw.Trim().Replace('\\', '/').TrimStart('/');
            if (name.Length == 0 || name is "{" or "}" or "[" or "]") return;
            Record(name);
            int slash = name.IndexOf('/');
            if (slash > 0 && name.LastIndexOf('/') == slash)
                Record("models/players/" + name[..slash]);
            if (Path.GetExtension(name).ToLowerInvariant() is ".wav" or ".mp3" or ".png" or ".tga" or ".jpg" or ".efx")
                Record(name[..^4]);
        }

        void Record(string name)
        {
            _literals.TryAdd(name, derivedFrom ?? value);
        }
    }

    internal static DiagnosticIssue Issue(string path) => new(DiagnosticSeverity.Information, path,
        "No incoming references found in the scanned assets or game modules.",
        DiagnosticCodes.UnreferencedAsset, "Check runtime uses before deleting.", DiagnosticFixKind.None,
        null, null, null);

    internal bool IsUnused(string path) => Evaluate(path, null);

    private bool Evaluate(string path, AssetExplanation? trace)
    {
        string name = path.Replace('\\', '/').ToLowerInvariant();
        string ext = Path.GetExtension(name);
        if (IsModule(ext) || KnownFormats.IsWeaponData(name) ||
            ext is ".wpn" or ".npc" or ".veh" or ".vwp" or ".map" or ".bsp" or ".ent" or ".aas" or ".nav")
        {
            if (trace == null) return false;
            trace.Exclusions.Add($"The scan checks {ext} as an input and excludes it from removal candidates.");
        }
        string stem = EntryPaths.Stem(name);
        string bare = name[..^ext.Length];
        if (ImplicitUse(name, bare, ext, stem, Used, MapUsed))
        {
            if (trace == null) return false;
            trace.Exclusions.Add($"{kind?.DisplayName() ?? "OpenJK"} loader rule for {name} (automatic path or directory lookup).");
        }
        if (Used(name) || (ext != ".mbfont" || kind == GameKind.MB2) && Used(bare) ||
            _aliases.TryGetValue(path, out var aliases) && aliases.Any(Used)) return false;
        if (ext is ".efx" or ".sab" or ".mbch" or ".mbtc" or ".scl" or ".team" or ".jkb" &&
            (Used(stem) || Used(EntryPaths.FileName(name)))) return false;
        foreach (string prefix in Prefixes)
            if (bare.StartsWith(prefix, StringComparison.Ordinal) && (Used(name[prefix.Length..]) || Used(bare[prefix.Length..])))
                return false;
        var parts = name.Split('/');
        if (parts.Length >= 4 && parts[0] == "models" && parts[1] == "players" &&
            (Used(parts[2]) || Used("models/players/" + parts[2]) ||
             ext == ".skin" && stem.StartsWith("model_", StringComparison.Ordinal) && Used(stem[6..]))) return false;
        return !(parts.Length >= 4 && parts[0] == "sound" && parts[1] == "chars" && Used(parts[2]));

        bool Used(string key)
        {
            if (trace != null)
            {
                DescribeLookup(trace, key, path);
                // Visit every applicable spelling when collecting explanations.
                return false;
            }
            if (_game.Contains(key)) return true;
            for (var hit = _incoming.GetValueOrDefault(key.Replace('\\', '/')); hit != null; hit = hit.Next)
                if (!Names.Equals(hit.Source.Path, path)) return true;
            return false;
        }

        bool MapUsed(string map)
        {
            if (trace == null) return _maps.Contains(map);
            if (_mapSources.TryGetValue(map, out var sources))
                foreach (var source in sources) trace.Add(source, source.Path, $"map {map}", path);
            return false;
        }
    }

    private bool ImplicitUse(string name, string bare, string ext, string stem, Func<string, bool> used, Func<string, bool> mapUsed)
    {
        // These loaders enumerate a directory rather than requesting individual filenames.
        int slash = name.LastIndexOf('/');
        string folder = slash > 0 ? name[..slash] : "";
        if (ext == ".sab" && folder == "ext_data/sabers" ||
            ext is ".arena" or ".bot" && folder == "scripts" ||
            ext == ".str" && name.StartsWith("strings/", StringComparison.Ordinal)) return true;
        if (kind == GameKind.MB2)
        {
            if (ext == ".txt" && folder == "ui/hudvariants") return true;
            if (ext == ".cfg" && folder is "ui/cfg/layout" or "ui/cfg/gfx" or "ui/cfg/colortxt"
                or "ui/cfg/slider" or "ui/cfg/scroll" or "ui/cfg/hud") return true;
        }
        if (kind == GameKind.SWGL)
        {
            if (ext == ".itm" && folder == "ext_data") return true;
            if (ext == ".cfg" && folder == "ext_data/characters" && IsCharacterConfig(stem)) return true;
        }
        if (kind == GameKind.JA && (name == "fffx/fffx.cfg" ||
            ext == ".ifr" && folder.StartsWith("fffx/", StringComparison.Ordinal) &&
            used("fffx/" + folder.Split('/')[1]))) return true;
        if (kind is GameKind.JA or GameKind.SWGL)
        {
            if (ext == ".glm" && bare.StartsWith("models/weapons2/", StringComparison.Ordinal) &&
                bare.EndsWith("_w", StringComparison.Ordinal) && used(bare[..^2] + ".md3")) return true;
            if (ext == ".weather" && bare.StartsWith("maps/", StringComparison.Ordinal) && mapUsed(bare[5..])) return true;
            if (folder == "menu/video" && stem is "tc_french" or "tc_german" or "tc_spanish" &&
                ext is ".jpg" or ".png" or ".tga") return true;
        }
        if (ext == ".eal" && bare.StartsWith("eagle/", StringComparison.Ordinal) && mapUsed(bare[6..])) return true;
        if (ext == ".fcf" && folder is "forcecfg/light" or "forcecfg/dark") return true;
        if (ext == ".roq" && folder == "video" && (used(stem) || used(stem + ext))) return true;
        if (ext is ".mp3" or ".wav" && VoiceVariantUsed(bare, used, mapUsed)) return true;
        if (ext == ".wnt" && bare.StartsWith("botroutes/", StringComparison.Ordinal) &&
            mapUsed(bare["botroutes/".Length..])) return true;
        if (ext is ".ibi" or ".rof" && bare.StartsWith("scripts/", StringComparison.Ordinal) &&
            used(bare["scripts/".Length..])) return true;
        if (ext == ".md3")
        {
            // Both renderers try up to two lower detail models alongside the requested MD3.
            if (bare.EndsWith("_1", StringComparison.Ordinal) || bare.EndsWith("_2", StringComparison.Ordinal))
            {
                bare = bare[..^2];
                if (used(bare + ext) || used(bare)) return true;
            }
            if (!bare.StartsWith("models/weapons2/", StringComparison.Ordinal)) return false;
            if (bare.EndsWith("_hand", StringComparison.Ordinal) && used(bare[..^5] + ext)) return true;
            if (bare.EndsWith("_barrel", StringComparison.Ordinal) && used(bare[..^7] + ext)) return true;
        }
        if (ext is not (".jpg" or ".tga" or ".png" or ".hdr")) return false;
        if (bare.StartsWith("levelshots/", StringComparison.Ordinal))
        {
            string map = bare["levelshots/".Length..];
            if (mapUsed(map) || map.EndsWith("_small", StringComparison.Ordinal) && mapUsed(map[..^6]) ||
                kind == GameKind.MB2 && map.EndsWith('2') && mapUsed(map[..^1])) return true;
        }
        if (name.StartsWith("maps/", StringComparison.Ordinal) && ext is ".tga" or ".hdr" &&
            stem.Length == 7 && stem[..3] is "lm_" or "dm_" && !stem.AsSpan(3).ContainsAnyExceptInRange('0', '9') &&
            folder.Length > 5 && mapUsed(folder[5..])) return true;
        foreach (string suffix in ImageSuffixes)
            if (bare.EndsWith(suffix, StringComparison.Ordinal) && used(bare[..^suffix.Length])) return true;
        return false;
    }

    private bool VoiceVariantUsed(string bare, Func<string, bool> used, Func<string, bool> mapUsed)
    {
        // The engine substitutes the selected language after resolving sound/chars.
        if (bare.Length <= 12) return false;
        bool localized = bare.StartsWith("sound/chr_", StringComparison.Ordinal) &&
            bare[10] is 'd' or 'e' or 'f' && bare[11] == '/';
        if (!localized && !bare.StartsWith("sound/chars/", StringComparison.Ordinal)) return false;
        string voice = bare[12..];
        if (localized && UsedVoice(voice)) return true;
        if (kind is not (GameKind.JA or GameKind.SWGL)) return false;
        if (voice.StartsWith("tiervictory/", StringComparison.Ordinal))
            return mapUsed(voice["tiervictory/".Length..]);
        // ICARUS substitutes both the player's voice folder and gendered dialogue prefixes.
        if (voice.StartsWith("jaden_fmle/", StringComparison.Ordinal))
            return UsedVoice("jaden_male/" + voice["jaden_fmle/".Length..]);
        int file = voice.LastIndexOf('/') + 1;
        return file > 0 && voice.AsSpan(file).StartsWith("ms_", StringComparison.Ordinal) &&
            UsedVoice(voice[..file] + "mr_" + voice[(file + 3)..]);

        bool UsedVoice(string relative)
        {
            if (used("sound/chars/" + relative) || used("chars/" + relative)) return true;
            int slash = relative.IndexOf('/');
            return slash > 0 && relative.AsSpan(slash).StartsWith("/misc/") && used(relative[..slash]);
        }
    }

    private static bool IsCharacterConfig(string stem)
    {
        // UI_LoadCharacterCfg tries faction_code_variant, its _NPC or _def
        // version and finally default.cfg. Codes and variants can contain underscores.
        if (stem.EndsWith("_def", StringComparison.Ordinal) || stem.EndsWith("_npc", StringComparison.Ordinal))
            stem = stem[..^4];
        return stem.Split('_') is { Length: >= 3 } parts &&
            parts.All(p => p.Length > 0 && p.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'));
    }
}
