namespace Game.Core.Items;

/// <summary>
/// A runtime instance of an item — the "thing" that a player holds.
/// Points to an <see cref="ItemDefinition"/> by ID and tracks per-instance
/// mutable state (quantity, and future extensions like quality/durability).
/// </summary>
public class ItemInstance
{
    public string DefinitionId { get; }
    public int Quantity { get; set; }
    public int UpgradeLevel { get; set; }
    public ItemQuality Quality { get; set; }
    public CraftingSpecialization Specialization { get; set; }

    // ── Future extensions ──
    // public int? Durability { get; set; }
    // public List<RandomModifier> Modifiers { get; set; }

    public ItemInstance(
        string definitionId,
        int quantity = 1,
        int upgradeLevel = 0,
        ItemQuality quality = ItemQuality.Normal,
        CraftingSpecialization specialization = CraftingSpecialization.None)
    {
        DefinitionId = definitionId;
        Quantity = quantity;
        UpgradeLevel = upgradeLevel;
        Quality = ItemQualityHelper.Normalize(quality);
        Specialization = ItemQualityHelper.Normalize(specialization);
    }

    public bool CanStackWith(ItemInstance other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return DefinitionId == other.DefinitionId
               && UpgradeLevel == other.UpgradeLevel
               && Quality == other.Quality
               && Specialization == other.Specialization;
    }
}
