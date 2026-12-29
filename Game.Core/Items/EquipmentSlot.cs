namespace Game.Core.Items;

/// <summary>
/// Slots where equipment can be worn.
/// </summary>
public enum EquipmentSlot
{
    Weapon = 0,
    Armor = 1,
    Accessory = 2,
    Shield = 3,
    Legs = 4,
}

/// <summary>
/// Display ordering and localized labels for <see cref="EquipmentSlot"/>.
/// </summary>
public static class EquipmentSlotHelper
{
    public static IReadOnlyList<EquipmentSlot> DisplayOrder { get; } =
    [
        EquipmentSlot.Weapon,
        EquipmentSlot.Armor,
        EquipmentSlot.Shield,
        EquipmentSlot.Legs,
        EquipmentSlot.Accessory,
    ];

    public static string GetDisplayName(EquipmentSlot slot) => slot switch
    {
        EquipmentSlot.Weapon => "武器",
        EquipmentSlot.Armor => "防具",
        EquipmentSlot.Shield => "盾",
        EquipmentSlot.Legs => "足",
        EquipmentSlot.Accessory => "装飾品",
        _ => slot.ToString(),
    };
}
