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
    public int GetEffectiveAttackBonus(int upgradeLevel)
        => AttackBonus + (AttackBonus > 0 || Slot == EquipmentSlot.Weapon ? upgradeLevel * 2 : 0);

    public int GetEffectiveDefenseBonus(int upgradeLevel)
        => DefenseBonus + (DefenseBonus > 0 || Slot == EquipmentSlot.Armor ? upgradeLevel * 2 : 0);

    public int GetEffectiveHpBonus(int upgradeLevel)
        => HpBonus + (HpBonus > 0 || (Slot == EquipmentSlot.Accessory && AttackBonus == 0 && DefenseBonus == 0) ? upgradeLevel * 10 : 0);
}
