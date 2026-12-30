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
    int RequiredLevel = 1)
{
    public int GetEffectiveAttackBonus(int upgradeLevel, ItemQuality quality = ItemQuality.Normal)
        => ApplyQualityMultiplier(
            AttackBonus + (AttackBonus > 0 || Slot == EquipmentSlot.Weapon ? upgradeLevel * 2 : 0),
            quality);

    public int GetEffectiveDefenseBonus(int upgradeLevel, ItemQuality quality = ItemQuality.Normal)
        => ApplyQualityMultiplier(
            DefenseBonus + (DefenseBonus > 0 || Slot == EquipmentSlot.Armor ? upgradeLevel * 2 : 0),
            quality);

    public int GetEffectiveHpBonus(int upgradeLevel, ItemQuality quality = ItemQuality.Normal)
        => ApplyQualityMultiplier(
            HpBonus + (HpBonus > 0 || (Slot == EquipmentSlot.Accessory && AttackBonus == 0 && DefenseBonus == 0) ? upgradeLevel * 10 : 0),
            quality);

    private static int ApplyQualityMultiplier(int value, ItemQuality quality)
    {
        if (value <= 0 || quality == ItemQuality.Normal)
            return value;

        double scaled = value * ItemQualityHelper.GetStatMultiplier(quality);
        if (quality < ItemQuality.Normal)
            return Math.Max(1, (int)Math.Floor(scaled));

        return Math.Max(value + 1, (int)Math.Round(scaled, MidpointRounding.AwayFromZero));
    }
}
