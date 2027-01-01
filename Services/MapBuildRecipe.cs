using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace JediEdit.Services;

internal sealed record MapBuildRecipe(string Tool, string Input, string Revision, string Output, string Destination)
{
    internal static MapBuildRecipe Create(string tool, string input, ReadOnlySpan<byte> source)
    {
        if (!Path.IsPathFullyQualified(tool) ||
            !Regex.IsMatch(input, @"\A(?:[\w-]+/)*[\w-]+\.map\z", RegexOptions.IgnoreCase))
            throw new InvalidDataException("Expected an absolute local tool path and a relative map name.");
        string output = Path.ChangeExtension(input, ".bsp");
        return new(tool, input, Convert.ToHexString(SHA256.HashData(source)), output, "maps/" + Path.GetFileName(output));
    }

    internal string Preview => $"Build preview only\n{Tool}\n{Input} / SHA-256 {Revision}\nExpected {Output} -> {Destination}";

    internal void Validate(MapBuildRecipe current, string path, ReadOnlySpan<byte> result)
    {
        if (current != this || path != Output || result.IsEmpty)
            throw new InvalidDataException("Stale recipe, unexpected path or missing BSP.");
    }
}
