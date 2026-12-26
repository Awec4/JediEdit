using System;
using System.Collections.Generic;
using System.Globalization;

namespace JediEdit.ViewModels;

/// <summary>
/// Row sorting for the entry grid (B2 fix): numeric columns compare as numbers
/// ("1000" &gt; "200"), non-numeric/empty values sink below numeric ones, and
/// text compares without regard to case (culture-independent). Lives outside the view
/// so it is unit-testable.
/// </summary>
public static class EntryRowSort
{
    /// <summary>Row properties that hold numeric display values.</summary>
    public static readonly System.Collections.Generic.HashSet<string> NumericColumns =
        new(StringComparer.Ordinal)
        {
            nameof(EntryRowViewModel.MaxHealth),
            nameof(EntryRowViewModel.MaxArmor),
            nameof(EntryRowViewModel.ForcePool),
            nameof(EntryRowViewModel.WeaponsCount),
            nameof(EntryRowViewModel.PowerEstimate),
            nameof(EntryRowViewModel.IssueSortKey)
        };

    public static Comparer<EntryRowViewModel> Create(string propertyName, bool ascending) =>
        Comparer<EntryRowViewModel>.Create((a, b) =>
        {
            string av = GetText(a, propertyName);
            string bv = GetText(b, propertyName);
            return Compare(av, bv, NumericColumns.Contains(propertyName), ascending);
        });

    /// <summary>Sorts rows by a template grid field read through the row's
    /// GridValues bag (M7 dynamic columns).</summary>
    public static Comparer<EntryRowViewModel> CreateForGridValue(string field, bool numeric, bool ascending) =>
        Comparer<EntryRowViewModel>.Create((a, b) =>
            Compare(a.GridValues[field], b.GridValues[field], numeric, ascending));

    private static int Compare(string av, string bv, bool numeric, bool ascending)
    {
        if (numeric)
        {
            bool aNum = TryGetNumber(av, out double aVal);
            bool bNum = TryGetNumber(bv, out double bVal);
            if (aNum && bNum)
            {
                int result = aVal.CompareTo(bVal);
                return ascending ? result : -result;
            }

            // Non-numeric (including empty) sorts after numeric values.
            if (aNum != bNum)
            {
                return aNum ? (ascending ? -1 : 1) : (ascending ? 1 : -1);
            }
        }

        int text = string.Compare(av, bv, StringComparison.OrdinalIgnoreCase);
        if (text == 0) text = string.CompareOrdinal(av, bv);
        return ascending ? text : -text;
    }

    /// <summary>Reads a number, or the points spent from a budget such as "9/50 pts".</summary>
    private static bool TryGetNumber(string text, out double value)
    {
        int slash = text.IndexOf('/');
        var number = slash > 0 && text.Contains(" pts", StringComparison.Ordinal) ? text.AsSpan(0, slash) : text;
        return double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    private static string GetText(EntryRowViewModel row, string propertyName) =>
        typeof(EntryRowViewModel).GetProperty(propertyName)?.GetValue(row) as string ?? string.Empty;
}
