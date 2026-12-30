namespace Game.Core.Items;

public enum InheritanceOrigin
{
    Death,
    Retirement
}

/// <summary>
/// Per-instance inheritance and curse data stored on a cursed ring <see cref="ItemInstance"/>.
/// </summary>
public record CursedRingData(
    string PredecessorName,
    int PredecessorLevel,
    int PredecessorProficiency,
    AdventurerTrait InheritedTrait,
    InheritanceOrigin Origin,
    int Generation,
    int AttackBonus,
    int DefenseBonus,
    int MaxHpBonus,
    int ProficiencyBonus,
    int ExpGainBonusPercent,
    int BaseRecoveryPenalty,
    int CombatCurseRecoil,
    int CurseRemovalCost,
    bool IsCurseBound = true)
{
    public string FormatOriginLabel() => Origin == InheritanceOrigin.Death ? "戦死" : "引退";

    public string FormatShortEffects()
        => $"ATK+{AttackBonus} DEF+{DefenseBonus} HP+{MaxHpBonus} 熟練+{ProficiencyBonus} EXP+{ExpGainBonusPercent}%";

    public string FormatDetailedEffects()
        => $"前任:{PredecessorName}(Lv.{PredecessorLevel}/熟練{PredecessorProficiency}/{FormatOriginLabel()}/第{Generation}代) | " +
           $"{FormatShortEffects()} | " +
           $"特性:{AdventurerTraitHelper.GetDisplayName(InheritedTrait)} | " +
           $"呪い:攻撃HP-{CombatCurseRecoil}/回復-{BaseRecoveryPenalty}/解呪{CurseRemovalCost}G";
}

/// <summary>
/// Deterministically creates cursed ring instances from deceased or retired adventurers.
/// </summary>
public static class CursedRingFactory
{
    public static ItemInstance CreateFrom(Player predecessor, InheritanceOrigin origin)
    {
        ArgumentNullException.ThrowIfNull(predecessor);

        double rate = origin == InheritanceOrigin.Death ? 0.30 : 0.25;
        var trait = predecessor.Trait != AdventurerTrait.None
            ? predecessor.Trait
            : AdventurerTraitHelper.GetDefaultTrait(predecessor.Name);
        int generation = (predecessor.EquippedCursedRing?.Generation ?? 0) + 1;

        int atkBonus = Math.Max(1, (int)Math.Floor(predecessor.Attack * rate))
                       + (trait == AdventurerTrait.Vanguard ? 2 + predecessor.Level / 3 : 0);
        int defBonus = Math.Max(1, (int)Math.Floor(predecessor.Defense * rate))
                       + (trait == AdventurerTrait.Guardian ? 2 + predecessor.Level / 3 : 0);
        int hpBonus = Math.Max(5, (int)Math.Floor(predecessor.MaxHp * (rate * 0.5)))
                      + (trait == AdventurerTrait.Vitality ? 15 + predecessor.Level * 2 : 0);
        int profBonus = Math.Max(1, (int)Math.Floor(predecessor.CombatProficiency * rate) + (predecessor.Level / 2));
        int expBonusPercent = 5 + Math.Min(25, predecessor.CombatProficiency) + (trait == AdventurerTrait.Seeker ? 15 : 0);

        int baseRecoveryPenalty = origin == InheritanceOrigin.Death ? 2 : 1;
        int combatCurseRecoil = origin == InheritanceOrigin.Death ? 2 : 1;
        int curseRemovalCost = (origin == InheritanceOrigin.Death ? 50 : 30) + predecessor.Level * 10;

        var data = new CursedRingData(
            PredecessorName: predecessor.Name,
            PredecessorLevel: predecessor.Level,
            PredecessorProficiency: predecessor.CombatProficiency,
            InheritedTrait: trait,
            Origin: origin,
            Generation: generation,
            AttackBonus: atkBonus,
            DefenseBonus: defBonus,
            MaxHpBonus: hpBonus,
            ProficiencyBonus: profBonus,
            ExpGainBonusPercent: expBonusPercent,
            BaseRecoveryPenalty: baseRecoveryPenalty,
            CombatCurseRecoil: combatCurseRecoil,
            CurseRemovalCost: curseRemovalCost,
            IsCurseBound: true);

        return new ItemInstance(ItemRegistry.CursedRingDefinitionId, quantity: 1, upgradeLevel: 0, cursedRing: data);
    }
}
