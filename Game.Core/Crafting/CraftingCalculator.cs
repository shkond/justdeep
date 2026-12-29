using Game.Core.Adventurers;
using Game.Core.Items;

namespace Game.Core.Crafting;

/// <summary>
/// Result summary produced when evaluating a crafting attempt.
/// </summary>
public record CraftingOutcome(
    string RecipeId,
    string OutputDefinitionId,
    int OutputQuantity,
    int GoldSpent,
    CraftingPolicy Policy,
    double AverageMaterialScore,
    int FinalQualityScore,
    ItemQuality OutputQuality,
    int BonusUpgradeLevel,
    CraftingSpecialization Specialization,
    string CrafterName);

/// <summary>
/// Computes crafting quality, specialization, bonus upgrade tier, and output quantity
/// from material qualities, crafting policy, crafter capabilities, and RNG.
/// </summary>
public static class CraftingCalculator
{
    public static CraftingSpecialization GetSpecializationFor(ItemDefinition outputDef)
    {
        ArgumentNullException.ThrowIfNull(outputDef);

        if (outputDef.Category == ItemCategory.Equipment && outputDef.EquipmentData is not null)
        {
            return outputDef.EquipmentData.Slot switch
            {
                EquipmentSlot.Weapon => CraftingSpecialization.Attack,
                EquipmentSlot.Armor or EquipmentSlot.Shield => CraftingSpecialization.Defense,
                EquipmentSlot.Legs => CraftingSpecialization.Mobility,
                EquipmentSlot.Accessory => CraftingSpecialization.Vitality,
                _ => CraftingSpecialization.None,
            };
        }

        if (outputDef.Category == ItemCategory.Consumable)
        {
            return CraftingSpecialization.Potency;
        }

        return CraftingSpecialization.None;
    }

    public static CraftingOutcome Evaluate(
        CraftingRecipe recipe,
        ItemDefinition outputDef,
        CraftingPolicy policy,
        Player? crafter,
        IReadOnlyList<ItemQuality> consumedMaterialQualities,
        bool usesOre,
        XoshiroRng rng)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        ArgumentNullException.ThrowIfNull(outputDef);
        ArgumentNullException.ThrowIfNull(consumedMaterialQualities);
        ArgumentNullException.ThrowIfNull(rng);

        var normalizedPolicy = CraftingPolicyHelper.Normalize(policy);
        var spec = CraftingPolicyHelper.GetSpec(normalizedPolicy);
        int goldSpent = CraftingPolicyHelper.GetEffectiveGoldCost(recipe.GoldCost, normalizedPolicy);

        double materialAvgScore = consumedMaterialQualities.Count > 0
            ? consumedMaterialQualities.Average(q => (double)ItemQualityHelper.GetBaseScore(q))
            : 50.0;

        double crafterModifier = 0.0;
        if (crafter is not null)
        {
            double aptitudeScore = (crafter.EffectiveAptitude.GetScore(AdventurerRole.Crafter) - 30) * 0.6;
            double roleBonus = crafter.AssignedRole == AdventurerRole.Crafter ? 4.0 : 0.0;
            double skillScore = crafter.GetCraftingBonus() * 50.0;
            double oreBonus = usesOre && crafter.HasTrait(TraitType.OreKnowledge) ? 5.0 : 0.0;
            crafterModifier = aptitudeScore + roleBonus + skillScore + oreBonus;
        }

        int variance = rng.Next(spec.VarianceMin, spec.VarianceMax + 1);
        int finalScore = Math.Clamp(
            (int)Math.Round(materialAvgScore + crafterModifier + spec.QualityBonus + variance, MidpointRounding.AwayFromZero),
            0,
            100);

        var outputQuality = ItemQualityHelper.FromScore(finalScore);
        int bonusTier = RollBonusTier(crafter?.GetCraftingBonus() ?? 0.0, rng);
        var specialization = normalizedPolicy == CraftingPolicy.Specialized
            ? GetSpecializationFor(outputDef)
            : CraftingSpecialization.None;

        int outputQuantity;
        int bonusUpgradeLevel;
        if (outputDef.Category == ItemCategory.Equipment)
        {
            outputQuantity = recipe.OutputQuantity;
            bonusUpgradeLevel = bonusTier;
        }
        else
        {
            int hastyExtra = normalizedPolicy == CraftingPolicy.Hasty && outputDef.Category == ItemCategory.Consumable
                ? 1
                : 0;
            outputQuantity = recipe.OutputQuantity + bonusTier + hastyExtra;
            bonusUpgradeLevel = 0;
        }

        return new CraftingOutcome(
            RecipeId: recipe.Id,
            OutputDefinitionId: recipe.OutputDefinitionId,
            OutputQuantity: outputQuantity,
            GoldSpent: goldSpent,
            Policy: normalizedPolicy,
            AverageMaterialScore: materialAvgScore,
            FinalQualityScore: finalScore,
            OutputQuality: outputQuality,
            BonusUpgradeLevel: bonusUpgradeLevel,
            Specialization: specialization,
            CrafterName: crafter?.Name ?? "拠点");
    }

    private static int RollBonusTier(double bonus, XoshiroRng rng)
    {
        if (bonus <= 0)
        {
            return 0;
        }

        int guaranteed = (int)Math.Floor(bonus + 1e-9);
        double frac = Math.Max(0.0, bonus - guaranteed);
        bool proc = frac > 1e-9 && rng.Next(1000) < (int)Math.Round(frac * 1000);
        return guaranteed + (proc ? 1 : 0);
    }
}
