using Game.Core.Crafting;

namespace Game.Core.Base;

/// <summary>
/// Tracks base facility upgrade levels and computes permanent bonuses.
/// </summary>
public class BaseFacilities
{
    public const int MaxLevel = 5;
    public const string UpgradeMaterialId = "iron_ore";

    private readonly Dictionary<FacilityType, int> _levels = new()
    {
        [FacilityType.Infirmary] = 0,
        [FacilityType.ScoutGuild] = 0,
        [FacilityType.Armory] = 0,
    };

    public IReadOnlyDictionary<FacilityType, int> Levels => _levels;

    public int GetLevel(FacilityType type) => _levels.GetValueOrDefault(type);

    public void SetLevel(FacilityType type, int level)
    {
        _levels[type] = Math.Clamp(level, 0, MaxLevel);
    }

    public bool CanUpgrade(FacilityType type) => GetLevel(type) < MaxLevel;

    public int GetUpgradeGoldCost(FacilityType type) => 50 * (GetLevel(type) + 1);

    public int GetUpgradeMaterialCost(FacilityType type) => 2 * (GetLevel(type) + 1);

    // ── Permanent bonuses ──

    public int RecoveryHpBonusPerTick => GetLevel(FacilityType.Infirmary) * 5;

    public int ExplorationGoldBonus => GetLevel(FacilityType.ScoutGuild) * 15;

    public int ExplorationMaterialBonus => GetLevel(FacilityType.ScoutGuild);

    public double ReturnTimeMultiplier => Math.Max(0.5, 1.0 - GetLevel(FacilityType.ScoutGuild) * 0.1);

    public int CombatAttackBonus => GetLevel(FacilityType.Armory) * 2;

    public int CombatDefenseBonus => GetLevel(FacilityType.Armory) * 1;

    public int CraftingQualityBonusPercent => GetLevel(FacilityType.Armory) * CraftingBalance.ArmoryUpgradeChancePerLevel;

    public static string GetDisplayName(FacilityType type) => type switch
    {
        FacilityType.Infirmary => "医務室",
        FacilityType.ScoutGuild => "斥候ギルド",
        FacilityType.Armory => "鍛錬場",
        _ => type.ToString()
    };

    public string GetEffectDescription(FacilityType type) => type switch
    {
        FacilityType.Infirmary => $"拠点回復 +{RecoveryHpBonusPerTick}/tick",
        FacilityType.ScoutGuild => $"宝箱G +{ExplorationGoldBonus} / 鉱石 +{ExplorationMaterialBonus} / 帰還速度 {Math.Round((1.0 - ReturnTimeMultiplier) * 100)}%",
        FacilityType.Armory => $"攻撃 +{CombatAttackBonus} / 防御 +{CombatDefenseBonus} / 加工品質 +{CraftingQualityBonusPercent}%",
        _ => string.Empty
    };
}
