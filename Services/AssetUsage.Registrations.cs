using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using JediEdit.Models.Game;

namespace JediEdit.Services;

internal sealed record AssetRegistration(string Source, string Path, int? Member, int? Line, string Lookup,
    string? Library, bool Dynamic)
{
    internal string Verdict => Dynamic ? "Review dynamic lookup" :
        Library == null ? "Additional registration" : "Built-in " + Library;
    internal string Description => $"{Verdict} · {Lookup} · {new UsageSource(Source, Path, Member, Line == null, Line)}";
}

internal sealed partial class AssetUsage
{
    private readonly List<AssetLookup> _lookups = [];
    internal List<AssetRegistration> Registrations { get; } = [];

    internal void ReadSource(string path, Stream input, CancellationToken token)
    {
        if (input.Length > textLimit) throw new UsageLimitException(path);
        byte[] bytes = new byte[checked((int)input.Length)];
        input.ReadExactly(bytes);
        var file = new GameFile(bytes, path, null, null, 0);
        if (!file.IsTextContent) throw new InvalidDataException("Expected C or C++ source text.");
        _lookups.AddRange(AssetLookup.Parse(file.CurrentText, token));
    }

    private void Register(UsageSource source, AssetLookup lookup)
    {
        string path = lookup.Value;
        string? library = null;
        if (!lookup.Dynamic)
        {
            library = _game.BuiltIn(path);
            if (Path.GetExtension(path).ToLowerInvariant() is ".png" or ".tga" or ".jpg" or ".wav" or ".mp3" or ".efx")
                library ??= _game.BuiltIn(path[..^4]);
            if (!source.Module)
            {
                // Reuse the same extension aliases and pattern keys as a binary registration.
                _literals.Clear();
                AddWords(path);
                foreach (string name in _literals.Keys)
                {
                    string key = _game.AddFormat(name) ? name.Replace("%i", "%d", StringComparison.Ordinal) : name;
                    _incoming[key] = new(source, path, _incoming.GetValueOrDefault(key));
                }
                _literals.Clear();
            }
        }
        Registrations.Add(new(source.Source, source.Path, source.Index, lookup.Line, path, library, lookup.Dynamic));
    }
}

internal sealed record AssetLookup(string Value, int? Line, bool Dynamic)
{
    private static readonly string[] Calls = ["RegisterShader", "RegisterShaderNoMip", "RegisterSound",
        "RegisterModel", "RegisterSkin", "RegisterEffect", "RegisterFont", "RegisterShaderNoMipNoLightmap",
        "SoundIndex", "ModelIndex", "EffectIndex"];
    private static readonly string[] Roots = ["models/", "sound/", "music/", "gfx/", "textures/", "effects/",
        "fonts/", "menu/", "video/", "levelshots/", "scripts/", "maps/", "ui/", "ext_data/", "botfiles/"];

    internal static bool IsPath(string value) =>
        value.Length is > 2 and <= 1024 && Roots.Any(prefix => value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) &&
        !value.Any(char.IsControl) && AssetIndex.GamePath(value) != null;

    // Match registrations and literal asset tables. Never expand macros or evaluate an expression.
    internal static IEnumerable<AssetLookup> Parse(string text, CancellationToken token)
    {
        string? function = null, call = null, literal = null;
        int depth = 0, line = 0;
        bool unsupported = false, argumentDone = false;
        foreach (var part in Tokens(text, token))
        {
            if (depth == 0)
            {
                if (part.Quoted)
                {
                    string path = part.Text.Replace('\\', '/');
                    if (IsPath(path)) yield return new(path, part.Line, !GameAssetNames.Supported(path));
                }
                else if (part.Text == "(" && function != null && Calls.Any(c => function.EndsWith(c, StringComparison.OrdinalIgnoreCase)))
                {
                    call = function;
                    depth = 1;
                    line = part.Line;
                    literal = null;
                    unsupported = argumentDone = false;
                }
                function = part.Quoted ? null : part.Text;
                continue;
            }

            if (!part.Quoted && part.Text == ")")
            {
                if (--depth != 0) continue;
                string name = literal?.Replace('\\', '/') ?? call!;
                yield return new(name, line, unsupported || literal == null || !GameAssetNames.Supported(name) ||
                    AssetIndex.GamePath(name) == null);
                function = null;
            }
            else if (!part.Quoted && part.Text == "(") depth++;
            else if (!part.Quoted && part.Text == ",") argumentDone = true;
            else if (!argumentDone)
            {
                if (part.Quoted)
                {
                    if (literal == null) line = part.Line;
                    if ((literal?.Length ?? 0) + part.Text.Length <= 1024) literal += part.Text;
                    else unsupported = true;
                }
                else if (part.Text is not ("va" or "VA" or "L")) unsupported = true;
            }
        }
    }

    private static IEnumerable<(string Text, int Line, bool Quoted)> Tokens(string text, CancellationToken token)
    {
        int line = 1;
        for (int i = 0; i < text.Length;)
        {
            token.ThrowIfCancellationRequested();
            char c = text[i++];
            if (c == '\n') line++;
            if (char.IsWhiteSpace(c)) continue;
            if (c == '/' && i < text.Length && text[i] == '/')
            {
                while (i < text.Length && text[i] != '\n') i++;
                continue;
            }
            if (c == '/' && i < text.Length && text[i] == '*')
            {
                i++;
                while (i < text.Length)
                {
                    if (text[i] == '\n') line++;
                    if (text[i++] == '*' && i < text.Length && text[i] == '/') { i++; break; }
                }
                continue;
            }
            if (c is '"' or '\'')
            {
                int start = line;
                var value = new StringBuilder();
                while (i < text.Length)
                {
                    char next = text[i++];
                    if (next == c)
                    {
                        if (c == '"') yield return (value.ToString(), start, true);
                        break;
                    }
                    if (next == '\n') { line++; break; }
                    if (next == '\\' && i < text.Length)
                    {
                        next = text[i++];
                        if (next == '\n') { line++; continue; }
                    }
                    if (value.Length <= 1024) value.Append(next);
                }
                continue;
            }
            int index = i - 1;
            if (char.IsAsciiLetterOrDigit(c) || c == '_')
                while (i < text.Length && (char.IsAsciiLetterOrDigit(text[i]) || text[i] == '_')) i++;
            yield return (text[index..i], line, false);
        }
    }
}
