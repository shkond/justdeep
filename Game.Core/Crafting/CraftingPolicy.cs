namespace Game.Core.Crafting;

/// <summary>
/// Player-selected crafting policy controlling cost, quality shift, variance, material priority, and specialization.
/// </summary>
public enum CraftingPolicy
{
    Standard = 0,
    Careful = 1,
    Hasty = 2,
    Specialized = 3,
}

public record CraftingPolicySpec(
    CraftingPolicy Policy,
    string DisplayName,
    string Description,
    double GoldMultiplier,
    int MinGoldSurcharge,
    int QualityBonus,
    int VarianceMin,
    int VarianceMax,
    int ProficiencyXp,
    bool PreferHighQualityMaterials);

public static class CraftingPolicyHelper
{
    private static readonly IReadOnlyDictionary<CraftingPolicy, CraftingPolicySpec> Specs =
        new Dictionary<CraftingPolicy, CraftingPolicySpec>
        {
            [CraftingPolicy.Standard] = new(
                CraftingPolicy.Standard,
                "標準",
                "標準コスト・安定品質。高品質素材を優先使用。",
                GoldMultiplier: 1.0,
                MinGoldSurcharge: 0,
                QualityBonus: 0,
                VarianceMin: -8,
                VarianceMax: 8,
                ProficiencyXp: 3,
                PreferHighQualityMaterials: true),
            [CraftingPolicy.Careful] = new(
                CraftingPolicy.Careful,
                "丁寧",
                "費用増(1.5倍/最低+5G)・品質+15・振れ幅小。高品質素材を優先使用。",
                GoldMultiplier: 1.5,
                MinGoldSurcharge: 5,
                QualityBonus: 15,
                VarianceMin: -3,
                VarianceMax: 10,
                ProficiencyXp: 4,
                PreferHighQualityMaterials: true),
            [CraftingPolicy.Hasty] = new(
                CraftingPolicy.Hasty,
                "急ぎ",
                "費用減(0.7倍)・品質-12・消耗品は+1個。低品質素材を優先使用。",
                GoldMultiplier: 0.7,
                MinGoldSurcharge: 0,
                QualityBonus: -12,
                VarianceMin: -12,
                VarianceMax: 6,
                ProficiencyXp: 2,
                PreferHighQualityMaterials: false),
            [CraftingPolicy.Specialized] = new(
                CraftingPolicy.Specialized,
                "特化",
                "費用増(1.25倍)・品質+5・振れ幅大・対象に応じた特化効果を付与。",
                GoldMultiplier: 1.25,
                MinGoldSurcharge: 0,
                QualityBonus: 5,
                VarianceMin: -14,
                VarianceMax: 20,
                ProficiencyXp: 4,
                PreferHighQualityMaterials: true),
        };

    public static CraftingPolicy Normalize(CraftingPolicy policy)
        => Enum.IsDefined(policy) ? policy : CraftingPolicy.Standard;

    public static CraftingPolicySpec GetSpec(CraftingPolicy policy)
        => Specs[Normalize(policy)];

    public static string GetDisplayName(CraftingPolicy policy)
        => GetSpec(policy).DisplayName;

    public static int GetEffectiveGoldCost(int baseGoldCost, CraftingPolicy policy)
    {
        if (baseGoldCost <= 0) return 0;

        var normalized = Normalize(policy);
        var spec = Specs[normalized];
        return normalized switch
        {
            CraftingPolicy.Careful => Math.Max(
                baseGoldCost + spec.MinGoldSurcharge,
                (int)Math.Ceiling(baseGoldCost * spec.GoldMultiplier - 1e-9)),
            CraftingPolicy.Hasty => Math.Max(0, (int)Math.Floor(baseGoldCost * spec.GoldMultiplier + 1e-9)),
            CraftingPolicy.Specialized => (int)Math.Ceiling(baseGoldCost * spec.GoldMultiplier - 1e-9),
            _ => baseGoldCost,
        };
    }
}
