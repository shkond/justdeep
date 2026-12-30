namespace Game.Core.Items;

/// <summary>
/// A single slot in an <see cref="InventoryContainer"/>.
/// Wraps an <see cref="ItemInstance"/> to provide inventory-specific context
/// while reusing the core item runtime model.
/// </summary>
public class InventoryEntry
{
    /// <summary>The underlying item instance.</summary>
    public ItemInstance Item { get; }

    // ── Convenience accessors ──

    /// <summary>Definition ID of the held item.</summary>
    public string DefinitionId => Item.DefinitionId;

    /// <summary>Current quantity in this slot.</summary>
    public int Quantity
    {
        get => Item.Quantity;
        set => Item.Quantity = value;
    }

    /// <summary>Quality tier of the held item.</summary>
    public ItemQuality Quality
    {
        get => Item.Quality;
        set => Item.Quality = value;
    }

    public InventoryEntry(ItemInstance item)
    {
        Item = item;
    }

    /// <summary>Shorthand factory.</summary>
    public static InventoryEntry Of(
        string definitionId,
        int quantity = 1,
        ItemQuality quality = ItemQuality.Normal)
        => new(new ItemInstance(definitionId, quantity, quality: quality));
}
