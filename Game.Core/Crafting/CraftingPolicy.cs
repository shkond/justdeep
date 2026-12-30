using Game.Core.Items;

namespace Game.Core.Crafting;

/// <summary>
/// Crafting and enhancement policy controlling cost, quality shift, and specialization bonuses.
/// </summary>
public enum CraftingPolicy
{
    Standard = 0,
    Careful = 1,
    Rush = 2,
    Specialized = 3
}

/// <summary>
/// Target stat for <see cref="CraftingPolicy.Specialized"/> crafting and enhancement.
/// </summary>
public enum CraftingSpecialization
{
    Auto = 0,
    Attack = 1,
    Defense = 2,
    Hp = 3
}

/// <summary>
/// Formatting and slot-resolution helpers for <see cref="CraftingPolicy"/> and <see cref="CraftingSpecialization"/>.
/// </summary>
public static class CraftingPolicyHelper
{
    public static string GetPolicyDisplayName(CraftingPolicy policy) => policy switch
    {
        CraftingPolicy.Standard => "通常",
        CraftingPolicy.Careful => "丁寧",
        CraftingPolicy.Rush => "急ぎ",
        CraftingPolicy.Specialized => "特化",
        _ => "通常"
    };

    public static string GetSpecializationDisplayName(CraftingSpecialization spec) => spec switch
    {
        CraftingSpecialization.Auto => "自動",
        CraftingSpecialization.Attack => "攻撃",
        CraftingSpecialization.Defense => "防御",
        CraftingSpecialization.Hp => "HP",
        _ => "自動"
    };

    public static string FormatPolicyLabel(
        CraftingPolicy policy,
        CraftingSpecialization spec = CraftingSpecialization.Auto,
        bool includeSpec = true)
    {
        var baseName = GetPolicyDisplayName(policy);
        if (policy != CraftingPolicy.Specialized || !includeSpec || spec == CraftingSpecialization.Auto)
            return baseName;

        return $"{baseName}({GetSpecializationDisplayName(spec)})";
    }

    public static CraftingSpecialization ResolveSpecialization(
        CraftingSpecialization requested,
        EquipmentSlot slot)
    {
        if (requested != CraftingSpecialization.Auto && Enum.IsDefined(requested))
            return requested;

        return slot switch
        {
            EquipmentSlot.Weapon => CraftingSpecialization.Attack,
            EquipmentSlot.Armor => CraftingSpecialization.Defense,
            _ => CraftingSpecialization.Hp
        };
    }
}
