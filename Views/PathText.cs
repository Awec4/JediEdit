using System;
using Avalonia.Data.Converters;

namespace JediEdit.Views;

/// <summary>Lets a long path wrap after a folder separator. Without it the only break in a
/// Windows path is after the drive letter. For display only, since it adds characters: text
/// that can be copied needs <see cref="Unwrap"/>.</summary>
public static class PathText
{
    private const char Break = '\u200B';

    public static readonly IValueConverter Wrapping = new FuncValueConverter<string?, string?>(Wrap);

    public static string? Wrap(string? text) => text?
        .Replace("\\", "\\" + Break, StringComparison.Ordinal)
        .Replace("/", "/" + Break, StringComparison.Ordinal);

    public static string Unwrap(string text) => text.Replace(Break.ToString(), "", StringComparison.Ordinal);
}
