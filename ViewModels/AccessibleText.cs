using System.Linq;

namespace JediEdit.ViewModels;

/// <summary>Field state and guidance for screen readers.</summary>
internal static class AccessibleText
{
    public static string Help(bool edited, params string?[] details) =>
        string.Join(". ", new[] { edited ? "Edited" : null }.Concat(details)
            .Where(d => !string.IsNullOrWhiteSpace(d)).Select(d => d!.Trim().TrimEnd('.')));
}
