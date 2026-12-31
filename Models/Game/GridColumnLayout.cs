using System;
using System.Collections.Generic;
using System.Linq;

namespace JediEdit.Models.Game;

public sealed class GridColumnLayout
{
    public List<string> Order { get; set; } = [];
    public HashSet<string> Hidden { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    internal GridColumnLayout Resolve(IEnumerable<string> defaults)
    {
        var order = (Order ?? []).Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var hidden = new HashSet<string>(Hidden ?? [], StringComparer.OrdinalIgnoreCase);
        hidden.RemoveWhere(string.IsNullOrWhiteSpace);
        hidden.Remove("name");

        // Keep slots for absent template fields. Insert new fields by their
        // position among available columns, ignoring those absent slots.
        var available = defaults.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var ids = available.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var stored = order.ToHashSet(StringComparer.OrdinalIgnoreCase);
        int slot = 0;
        foreach (string id in available)
        {
            while (slot < order.Count && !ids.Contains(order[slot])) slot++;
            if (!stored.Contains(id)) order.Insert(slot, id);
            slot++;
        }

        return new GridColumnLayout { Order = order, Hidden = hidden };
    }

    // Header drags only reorder visible columns. Hidden and unavailable
    // columns retain their slots until they return.
    internal void Reorder(IReadOnlyList<string> columns)
    {
        var moved = columns.ToHashSet(StringComparer.OrdinalIgnoreCase);
        int next = 0;
        for (int i = 0; i < Order.Count; i++)
        {
            if (moved.Contains(Order[i])) Order[i] = columns[next++];
        }
    }
}
