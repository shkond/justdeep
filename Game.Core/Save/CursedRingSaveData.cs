using Game.Core.Items;

namespace Game.Core.Save;

/// <summary>
/// Serialization DTO for <see cref="CursedRingData"/>.
/// </summary>
public class CursedRingSaveData
{
    public string PredecessorName { get; set; } = "";
    public int PredecessorLevel { get; set; }
    public int PredecessorProficiency { get; set; }
    public AdventurerTrait InheritedTrait { get; set; }
    public InheritanceOrigin Origin { get; set; }
    public int Generation { get; set; }
    public int AttackBonus { get; set; }
    public int DefenseBonus { get; set; }
    public int MaxHpBonus { get; set; }
    public int ProficiencyBonus { get; set; }
    public int ExpGainBonusPercent { get; set; }
    public int BaseRecoveryPenalty { get; set; }
    public int CombatCurseRecoil { get; set; }
    public int CurseRemovalCost { get; set; }
    public bool IsCurseBound { get; set; } = true;
}
