namespace Game.Core.Items;

/// <summary>
/// Per-instance flat stat bonuses granted by specialized crafting or enhancement.
/// </summary>
public readonly record struct EquipmentBonusData(
    int AttackBonus = 0,
    int DefenseBonus = 0,
    int HpBonus = 0)
{
    public static EquipmentBonusData None => default;

    public bool HasAnyBonus => AttackBonus != 0 || DefenseBonus != 0 || HpBonus != 0;

    public EquipmentBonusData Add(int attack = 0, int defense = 0, int hp = 0)
        => new(AttackBonus + attack, DefenseBonus + defense, HpBonus + hp);

    public EquipmentBonusData Add(EquipmentBonusData other)
        => new(AttackBonus + other.AttackBonus, DefenseBonus + other.DefenseBonus, HpBonus + other.HpBonus);

    public string FormatCompactLabel()
    {
        if (!HasAnyBonus) return "";
        var parts = new List<string>(3);
        if (AttackBonus != 0) parts.Add($"攻{(AttackBonus > 0 ? "+" : "")}{AttackBonus}");
        if (DefenseBonus != 0) parts.Add($"防{(DefenseBonus > 0 ? "+" : "")}{DefenseBonus}");
        if (HpBonus != 0) parts.Add($"HP{(HpBonus > 0 ? "+" : "")}{HpBonus}");
        return $"[{string.Join("/", parts)}]";
    }
}
