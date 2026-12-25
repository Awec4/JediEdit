using System.Linq;

namespace JediEdit.ViewModels;

/// <summary>Help text for screen readers: the state the form otherwise shows only by color.</summary>
internal static class AccessibleText
{
    public static string Help(bool edited, params string?[] details) =>
        string.Join(". ", new[] { edited ? "Edited" : null }.Concat(details)
            .Where(d => !string.IsNullOrWhiteSpace(d)).Select(d => d!.Trim().TrimEnd('.')));
}
