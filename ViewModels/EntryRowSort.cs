using System;
using System.Collections.Generic;
using System.Globalization;

namespace JediEdit.ViewModels;

/// <summary>
/// Row sorting for the entry grid (B2 fix): numeric columns compare as numbers
/// ("1000" &gt; "200"), non-numeric/empty values sink below numeric ones, and
/// string comparison is ordinal (culture-independent). Lives outside the view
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
            nameof(EntryRowViewModel.PowerEstimate)
        };

    public static Comparer<EntryRowViewModel> Create(string propertyName, bool ascending) =>
        Comparer<EntryRowViewModel>.Create((a, b) =>
        {
            string av = GetText(a, propertyName);
            string bv = GetText(b, propertyName);
            if (NumericColumns.Contains(propertyName))
            {
                bool aNum = double.TryParse(av, NumberStyles.Float, CultureInfo.InvariantCulture, out double aVal);
                bool bNum = double.TryParse(bv, NumberStyles.Float, CultureInfo.InvariantCulture, out double bVal);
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

            int ordinal = string.CompareOrdinal(av, bv);
            return ascending ? ordinal : -ordinal;
        });

    private static string GetText(EntryRowViewModel row, string propertyName) =>
        typeof(EntryRowViewModel).GetProperty(propertyName)?.GetValue(row) as string ?? string.Empty;
}
