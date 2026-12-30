using Game.Core.Base;
using Game.Core.Items;

namespace Game.Core.Crafting;

/// <summary>
/// Balance constants for crafting/enhancement policies, quality rolls, and specialization bonuses.
/// Centralized here for easy tuning.
/// </summary>
public static class CraftingBalance
{
    // ── Gold cost multipliers ──
    public const double StandardCostMultiplier = 1.0;
    public const double CarefulCostMultiplier = 1.5;
    public const double RushCostMultiplier = 0.5;
    public const double SpecializedCostMultiplier = 1.3;

    // ── Facility bonus scaling ──
    public const int ArmoryUpgradeChancePerLevel = 6;

    // ── Crafting quality shift chances (percent, base at Armory Lv.0) ──
    public const int StandardUpgrade1Chance = 10;
    public const int StandardDowngrade1Chance = 10;
    public const int StandardArmoryDowngradeReductionPerLevel = 2;

    public const int CarefulUpgrade2Chance = 10;
    public const int CarefulArmoryUpgrade2PerLevel = 3;
    public const int CarefulUpgrade1Chance = 45;
    public const int CarefulArmoryUpgrade1PerLevel = 5;

    public const int RushArmoryUpgrade1PerLevel = 2;
    public const int RushDowngrade2Chance = 15;
    public const int RushArmoryDowngrade2ReductionPerLevel = 3;
    public const int RushDowngrade1Chance = 45;
    public const int RushArmoryDowngrade1ReductionPerLevel = 4;
    public const int RushMinDowngrade1Chance = 15;

    public const int SpecializedUpgrade1Chance = 15;
    public const int SpecializedArmoryUpgrade1PerLevel = 5;
    public const int SpecializedDowngrade1Chance = 5;
    public const int SpecializedArmoryDowngradeReductionPerLevel = 1;

    // ── Enhancement quality shift chances (percent) ──
    public const int CarefulEnhanceQualityUpBaseChance = 35;
    public const int EnhanceArmoryBonusPerLevel = 5;
    public const int CarefulEnhanceHighOreBonusPerTier = 10;
    public const int MaxEnhanceQualityChangeChance = 90;

    public const int RushEnhanceQualityDownBaseChance = 45;
    public const int RushEnhanceArmoryReductionPerLevel = 5;
    public const int MinRushEnhanceQualityDownChance = 10;

    // ── Specialization bonuses ──
    public const int BaseCraftSpecializedAttack = 2;
    public const int BaseCraftSpecializedDefense = 2;
    public const int BaseCraftSpecializedHp = 10;
    public const int CraftSpecializedHpPerQualityTier = 5;

    public const int EnhanceSpecializedAttackBonus = 1;
    public const int EnhanceSpecializedDefenseBonus = 1;
    public const int EnhanceSpecializedHpBonus = 5;
}

/// <summary>
/// Deterministic calculations for crafting/enhancement gold costs, quality inheritance, and specialization bonuses.
/// </summary>
public static class CraftingCalculator
{
    public static double GetCostMultiplier(CraftingPolicy policy) => policy switch
    {
        CraftingPolicy.Standard => CraftingBalance.StandardCostMultiplier,
        CraftingPolicy.Careful => CraftingBalance.CarefulCostMultiplier,
        CraftingPolicy.Rush => CraftingBalance.RushCostMultiplier,
        CraftingPolicy.Specialized => CraftingBalance.SpecializedCostMultiplier,
        _ => CraftingBalance.StandardCostMultiplier
    };

    public static int GetGoldCost(int baseGoldCost, CraftingPolicy policy)
    {
        if (baseGoldCost <= 0) return 0;
        return Math.Max(1, (int)Math.Round(baseGoldCost * GetCostMultiplier(policy), MidpointRounding.AwayFromZero));
    }

    /// <summary>
    /// Rolls crafted output quality from consumed material qualities, crafting policy, and Armory level.
    /// Rule:
    /// 1. Base tier is computed from the arithmetic mean of consumed material quality tiers (0..4; defaults to Normal=1 if empty).
    ///    Fractional remainder is probabilistically rounded up using <paramref name="rng"/>.
    /// 2. Policy and Armory level determine tier shift delta (Careful never degrades below the base tier).
    /// 3. Final quality is clamped to [Poor, Legendary].
    /// </summary>
    public static ItemQuality RollCraftedQuality(
        IReadOnlyList<ItemQuality> consumedMaterialQualities,
        CraftingPolicy policy,
        int armoryLevel,
        XoshiroRng rng)
    {
        ArgumentNullException.ThrowIfNull(rng);

        int clampedLevel = Math.Clamp(armoryLevel, 0, BaseFacilities.MaxLevel);
        double avgTier = consumedMaterialQualities is { Count: > 0 }
            ? consumedMaterialQualities.Average(q => (double)(int)q)
            : (double)(int)ItemQuality.Normal;

        int baseTier = (int)Math.Floor(avgTier);
        int remainderPercent = (int)Math.Round((avgTier - baseTier) * 100.0, MidpointRounding.AwayFromZero);
        if (remainderPercent > 0 && rng.Next(100) < remainderPercent)
        {
            baseTier++;
        }

        int roll = rng.Next(100);
        int delta = policy switch
        {
            CraftingPolicy.Careful => RollCarefulDelta(roll, clampedLevel),
            CraftingPolicy.Rush => RollRushDelta(roll, clampedLevel),
            CraftingPolicy.Specialized => RollSpecializedDelta(roll, clampedLevel),
            _ => RollStandardDelta(roll, clampedLevel)
        };

        return (ItemQuality)Math.Clamp(baseTier + delta, (int)ItemQuality.Poor, (int)ItemQuality.Legendary);
    }

    public static EquipmentBonusData ComputeCraftSpecializationBonus(
        CraftingPolicy policy,
        CraftingSpecialization requestedSpec,
        EquipmentSlot slot,
        ItemQuality outputQuality)
    {
        if (policy != CraftingPolicy.Specialized)
            return EquipmentBonusData.None;

        var target = CraftingPolicyHelper.ResolveSpecialization(requestedSpec, slot);
        int tierOffset = (int)outputQuality - (int)ItemQuality.Normal;

        return target switch
        {
            CraftingSpecialization.Attack => new EquipmentBonusData(
                AttackBonus: Math.Max(1, CraftingBalance.BaseCraftSpecializedAttack + tierOffset)),
            CraftingSpecialization.Defense => new EquipmentBonusData(
                DefenseBonus: Math.Max(1, CraftingBalance.BaseCraftSpecializedDefense + tierOffset)),
            _ => new EquipmentBonusData(
                HpBonus: Math.Max(5, CraftingBalance.BaseCraftSpecializedHp + tierOffset * CraftingBalance.CraftSpecializedHpPerQualityTier))
        };
    }

    /// <summary>
    /// Rolls quality change during equipment enhancement.
    /// Standard and Specialized policies leave quality unchanged without consuming RNG.
    /// </summary>
    public static ItemQuality RollEnhancedQuality(
        ItemQuality currentQuality,
        IReadOnlyList<ItemQuality> consumedOreQualities,
        CraftingPolicy policy,
        int armoryLevel,
        XoshiroRng rng)
    {
        ArgumentNullException.ThrowIfNull(rng);

        int clampedLevel = Math.Clamp(armoryLevel, 0, BaseFacilities.MaxLevel);

        switch (policy)
        {
            case CraftingPolicy.Careful:
            {
                if (currentQuality >= ItemQuality.Legendary)
                    return currentQuality;

                double avgOreTier = consumedOreQualities is { Count: > 0 }
                    ? consumedOreQualities.Average(q => (double)(int)q)
                    : (double)(int)ItemQuality.Normal;

                int oreBonus = Math.Max(0, (int)Math.Round(avgOreTier, MidpointRounding.AwayFromZero) - (int)ItemQuality.Normal)
                               * CraftingBalance.CarefulEnhanceHighOreBonusPerTier;

                int chance = Math.Min(
                    CraftingBalance.MaxEnhanceQualityChangeChance,
                    CraftingBalance.CarefulEnhanceQualityUpBaseChance
                    + clampedLevel * CraftingBalance.EnhanceArmoryBonusPerLevel
                    + oreBonus);

                return rng.Next(100) < chance
                    ? (ItemQuality)((int)currentQuality + 1)
                    : currentQuality;
            }
            case CraftingPolicy.Rush:
            {
                if (currentQuality <= ItemQuality.Poor)
                    return currentQuality;

                int chance = Math.Max(
                    CraftingBalance.MinRushEnhanceQualityDownChance,
                    CraftingBalance.RushEnhanceQualityDownBaseChance
                    - clampedLevel * CraftingBalance.RushEnhanceArmoryReductionPerLevel);

                return rng.Next(100) < chance
                    ? (ItemQuality)((int)currentQuality - 1)
                    : currentQuality;
            }
            default:
                return currentQuality;
        }
    }

    public static EquipmentBonusData ComputeEnhanceSpecializationBonus(
        CraftingPolicy policy,
        CraftingSpecialization requestedSpec,
        EquipmentSlot slot)
    {
        if (policy != CraftingPolicy.Specialized)
            return EquipmentBonusData.None;

        var target = CraftingPolicyHelper.ResolveSpecialization(requestedSpec, slot);
        return target switch
        {
            CraftingSpecialization.Attack => new EquipmentBonusData(AttackBonus: CraftingBalance.EnhanceSpecializedAttackBonus),
            CraftingSpecialization.Defense => new EquipmentBonusData(DefenseBonus: CraftingBalance.EnhanceSpecializedDefenseBonus),
            _ => new EquipmentBonusData(HpBonus: CraftingBalance.EnhanceSpecializedHpBonus)
        };
    }

    private static int RollCarefulDelta(int roll, int armoryLevel)
    {
        int upgrade2 = CraftingBalance.CarefulUpgrade2Chance + armoryLevel * CraftingBalance.CarefulArmoryUpgrade2PerLevel;
        int upgrade1 = CraftingBalance.CarefulUpgrade1Chance + armoryLevel * CraftingBalance.CarefulArmoryUpgrade1PerLevel;

        if (roll < upgrade2) return 2;
        if (roll < upgrade2 + upgrade1) return 1;
        return 0;
    }

    private static int RollRushDelta(int roll, int armoryLevel)
    {
        int upgrade1 = armoryLevel * CraftingBalance.RushArmoryUpgrade1PerLevel;
        int down2 = Math.Max(0, CraftingBalance.RushDowngrade2Chance - armoryLevel * CraftingBalance.RushArmoryDowngrade2ReductionPerLevel);
        int down1 = Math.Max(
            CraftingBalance.RushMinDowngrade1Chance,
            CraftingBalance.RushDowngrade1Chance - armoryLevel * CraftingBalance.RushArmoryDowngrade1ReductionPerLevel);

        if (roll < upgrade1) return 1;
        if (roll < upgrade1 + down2) return -2;
        if (roll < upgrade1 + down2 + down1) return -1;
        return 0;
    }

    private static int RollSpecializedDelta(int roll, int armoryLevel)
    {
        int upgrade1 = CraftingBalance.SpecializedUpgrade1Chance + armoryLevel * CraftingBalance.SpecializedArmoryUpgrade1PerLevel;
        int down1 = Math.Max(0, CraftingBalance.SpecializedDowngrade1Chance - armoryLevel * CraftingBalance.SpecializedArmoryDowngradeReductionPerLevel);

        if (roll < upgrade1) return 1;
        if (roll < upgrade1 + down1) return -1;
        return 0;
    }

    private static int RollStandardDelta(int roll, int armoryLevel)
    {
        int upgrade1 = CraftingBalance.StandardUpgrade1Chance + armoryLevel * CraftingBalance.ArmoryUpgradeChancePerLevel;
        int down1 = Math.Max(0, CraftingBalance.StandardDowngrade1Chance - armoryLevel * CraftingBalance.StandardArmoryDowngradeReductionPerLevel);

        if (roll < upgrade1) return 1;
        if (roll < upgrade1 + down1) return -1;
        return 0;
    }
}
