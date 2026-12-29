namespace Game.Core.Items;

/// <summary>
/// Equipment-specific definition data (immutable).
/// Attached to an <see cref="ItemDefinition"/> when Category == Equipment.
/// </summary>
public record EquipmentData(
    EquipmentSlot Slot,
    int AttackBonus = 0,
    int DefenseBonus = 0,
    int HpBonus = 0,
    int RequiredLevel = 1,
    int StrBonus = 0,
    int DexBonus = 0,
    int IntBonus = 0,
    int SenBonus = 0,
    int EndBonus = 0,
    int WilBonus = 0)
{
    public int GetEffectiveAttackBonus(int upgradeLevel)
        => GetEffectiveAttackBonus(upgradeLevel, ItemQuality.Normal, CraftingSpecialization.None);

    public int GetEffectiveAttackBonus(
        int upgradeLevel,
        ItemQuality quality,
        CraftingSpecialization spec = CraftingSpecialization.None)
    {
        int raw = AttackBonus + (AttackBonus > 0 || Slot == EquipmentSlot.Weapon ? upgradeLevel * 2 : 0);
        return ScaleCombatBonus(raw, quality) + (spec == CraftingSpecialization.Attack ? 2 : 0);
    }

    public int GetEffectiveDefenseBonus(int upgradeLevel)
        => GetEffectiveDefenseBonus(upgradeLevel, ItemQuality.Normal, CraftingSpecialization.None);

    public int GetEffectiveDefenseBonus(
        int upgradeLevel,
        ItemQuality quality,
        CraftingSpecialization spec = CraftingSpecialization.None)
    {
        int raw = DefenseBonus + (DefenseBonus > 0 || Slot is EquipmentSlot.Armor or EquipmentSlot.Shield ? upgradeLevel * 2 : 0);
        return ScaleCombatBonus(raw, quality) + (spec == CraftingSpecialization.Defense ? 2 : 0);
    }

    public int GetEffectiveHpBonus(int upgradeLevel)
        => GetEffectiveHpBonus(upgradeLevel, ItemQuality.Normal, CraftingSpecialization.None);

    public int GetEffectiveHpBonus(
        int upgradeLevel,
        ItemQuality quality,
        CraftingSpecialization spec = CraftingSpecialization.None)
    {
        int raw = HpBonus + (HpBonus > 0 || (Slot == EquipmentSlot.Accessory && AttackBonus == 0 && DefenseBonus == 0) ? upgradeLevel * 10 : 0);
        return ScaleHpBonus(raw, quality) + (spec == CraftingSpecialization.Vitality ? 15 : 0);
    }

    public int GetEffectiveStrBonus(ItemQuality quality, CraftingSpecialization spec = CraftingSpecialization.None)
        => ScaleCoreStatBonus(StrBonus, quality);

    public int GetEffectiveDexBonus(ItemQuality quality, CraftingSpecialization spec = CraftingSpecialization.None)
        => ScaleCoreStatBonus(DexBonus, quality) + (spec == CraftingSpecialization.Mobility ? 1 : 0);

    public int GetEffectiveIntBonus(ItemQuality quality, CraftingSpecialization spec = CraftingSpecialization.None)
        => ScaleCoreStatBonus(IntBonus, quality);

    public int GetEffectiveSenBonus(ItemQuality quality, CraftingSpecialization spec = CraftingSpecialization.None)
        => ScaleCoreStatBonus(SenBonus, quality) + (spec == CraftingSpecialization.Mobility ? 1 : 0);

    public int GetEffectiveEndBonus(ItemQuality quality, CraftingSpecialization spec = CraftingSpecialization.None)
        => ScaleCoreStatBonus(EndBonus, quality);

    public int GetEffectiveWilBonus(ItemQuality quality, CraftingSpecialization spec = CraftingSpecialization.None)
        => ScaleCoreStatBonus(WilBonus, quality) + (spec == CraftingSpecialization.Vitality ? 1 : 0);

    private static int ScaleCombatBonus(int raw, ItemQuality quality)
    {
        if (raw <= 0) return raw;
        return ItemQualityHelper.Normalize(quality) switch
        {
            ItemQuality.Poor => Math.Max(1, (int)Math.Floor(raw * 0.85)),
            ItemQuality.Normal => raw,
            ItemQuality.Fine => Math.Max(raw + 1, (int)Math.Round(raw * 1.15, MidpointRounding.AwayFromZero)),
            ItemQuality.Superior => Math.Max(raw + 2, (int)Math.Round(raw * 1.30, MidpointRounding.AwayFromZero)),
            ItemQuality.Masterwork => Math.Max(raw + 3, (int)Math.Round(raw * 1.50, MidpointRounding.AwayFromZero)),
            _ => raw,
        };
    }

    private static int ScaleHpBonus(int raw, ItemQuality quality)
    {
        if (raw <= 0) return raw;
        return ItemQualityHelper.Normalize(quality) switch
        {
            ItemQuality.Poor => Math.Max(1, (int)Math.Floor(raw * 0.85)),
            ItemQuality.Normal => raw,
            ItemQuality.Fine => Math.Max(raw + 3, (int)Math.Round(raw * 1.15, MidpointRounding.AwayFromZero)),
            ItemQuality.Superior => Math.Max(raw + 6, (int)Math.Round(raw * 1.30, MidpointRounding.AwayFromZero)),
            ItemQuality.Masterwork => Math.Max(raw + 10, (int)Math.Round(raw * 1.50, MidpointRounding.AwayFromZero)),
            _ => raw,
        };
    }

    private static int ScaleCoreStatBonus(int raw, ItemQuality quality)
    {
        if (raw <= 0) return raw;
        return ItemQualityHelper.Normalize(quality) switch
        {
            ItemQuality.Poor => Math.Max(1, (int)Math.Floor(raw * 0.85)),
            ItemQuality.Normal => raw,
            ItemQuality.Fine => (int)Math.Round(raw * 1.15, MidpointRounding.AwayFromZero),
            ItemQuality.Superior => Math.Max(raw + 1, (int)Math.Round(raw * 1.30, MidpointRounding.AwayFromZero)),
            ItemQuality.Masterwork => Math.Max(raw + 1, (int)Math.Round(raw * 1.50, MidpointRounding.AwayFromZero)),
            _ => raw,
        };
    }
}
