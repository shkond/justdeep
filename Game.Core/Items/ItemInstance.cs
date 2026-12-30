namespace Game.Core.Items;

/// <summary>
/// A runtime instance of an item — the "thing" that a player holds.
/// Points to an <see cref="ItemDefinition"/> by ID and tracks per-instance
/// mutable state (quantity, and future extensions like quality/durability).
/// </summary>
public class ItemInstance
{
    public Guid InstanceId { get; }
    public string DefinitionId { get; }
    public int Quantity { get; set; }
    public int UpgradeLevel { get; set; }
    public ItemQuality Quality { get; set; }
    public EquipmentBonusData SpecializationBonus { get; set; }
    public CursedRingData? CursedRing { get; set; }

    public bool IsCursedRing => CursedRing is not null;
    public bool IsCurseBound => CursedRing?.IsCurseBound == true;
    public bool HasSpecialization => SpecializationBonus.HasAnyBonus;

    // ── Future extensions ──
    // public int? Durability { get; set; }
    // public List<RandomModifier> Modifiers { get; set; }

    public ItemInstance(
        string definitionId,
        int quantity = 1,
        int upgradeLevel = 0,
        CursedRingData? cursedRing = null,
        Guid? instanceId = null,
        ItemQuality quality = ItemQuality.Normal,
        EquipmentBonusData specializationBonus = default)
    {
        InstanceId = instanceId ?? Guid.NewGuid();
        DefinitionId = definitionId;
        Quantity = quantity;
        UpgradeLevel = upgradeLevel;
        Quality = quality;
        SpecializationBonus = specializationBonus;
        CursedRing = cursedRing;
    }

    public ItemInstance CloneSingle()
        => new(
            DefinitionId,
            quantity: 1,
            upgradeLevel: UpgradeLevel,
            cursedRing: CursedRing,
            instanceId: Quantity == 1 ? InstanceId : Guid.NewGuid(),
            quality: Quality,
            specializationBonus: SpecializationBonus);

    public string GetDisplayName(ItemDefinition? definition)
    {
        if (CursedRing is not null)
        {
            var genSuffix = CursedRing.Generation > 1 ? $" (第{CursedRing.Generation}代)" : "";
            return $"{CursedRing.PredecessorName}の呪いの指輪{genSuffix}";
        }

        var baseName = definition?.Name ?? DefinitionId;
        var qualifiedName = ItemQualityHelper.FormatName(baseName, Quality);
        var upgradedName = UpgradeLevel > 0 ? $"{qualifiedName} +{UpgradeLevel}" : qualifiedName;
        return SpecializationBonus.HasAnyBonus
            ? $"{upgradedName} {SpecializationBonus.FormatCompactLabel()}"
            : upgradedName;
    }
}
