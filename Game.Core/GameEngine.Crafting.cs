using Game.Core.Base;
using Game.Core.Crafting;
using Game.Core.Items;

namespace Game.Core;

public partial class GameEngine
{
    // ══════════════════════════════════════════════
    //  Base: Crafting & Enhancement
    // ══════════════════════════════════════════════

    /// <summary>
    /// Total quantity of an item accessible from base (stash + party inventories).
    /// </summary>
    public int GetAvailableBaseItemCount(string definitionId)
    {
        var stashCount = InventoryService.CountItem(Session.GetSharedInventory(InventoryKind.Stash), definitionId);
        var partyCount = Session.Party.Members.Sum(m => InventoryService.CountItem(m.PersonalInventory, definitionId));
        return stashCount + partyCount;
    }

    /// <summary>
    /// Configure the active crafting/enhancement policy and specialization target for the session.
    /// </summary>
    public void SetCraftingPolicy(
        CraftingPolicy policy,
        CraftingSpecialization specialization = CraftingSpecialization.Auto)
    {
        if (!Enum.IsDefined(policy)) policy = CraftingPolicy.Standard;
        if (!Enum.IsDefined(specialization)) specialization = CraftingSpecialization.Auto;
        Session.SelectedCraftingPolicy = policy;
        Session.SelectedCraftingSpecialization = specialization;
    }

    /// <summary>
    /// Calculate gold cost for a crafting recipe under the given (or active) policy.
    /// </summary>
    public int GetCraftingGoldCost(CraftingRecipe recipe, CraftingPolicy? policy = null)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        return CraftingCalculator.GetGoldCost(recipe.GoldCost, policy ?? Session.SelectedCraftingPolicy);
    }

    /// <summary>
    /// Calculate gold cost for enhancing an item at the given upgrade level under the given (or active) policy.
    /// </summary>
    public int GetEnhancementGoldCost(int currentUpgradeLevel, CraftingPolicy? policy = null)
        => CraftingCalculator.GetGoldCost(30 * (1 + currentUpgradeLevel), policy ?? Session.SelectedCraftingPolicy);

    /// <summary>
    /// Craft an item using a registered recipe and the active crafting policy. Valid only in InBase state.
    /// </summary>
    public bool CraftItem(string recipeId)
        => CraftItem(recipeId, Session.SelectedCraftingPolicy, Session.SelectedCraftingSpecialization);

    /// <summary>
    /// Craft an item using a registered recipe with an explicit crafting policy and specialization target. Valid only in InBase state.
    /// </summary>
    public bool CraftItem(
        string recipeId,
        CraftingPolicy policy,
        CraftingSpecialization specialization = CraftingSpecialization.Auto)
    {
        if (Session.CurrentStateId != GameState.InBase)
        {
            return false;
        }

        if (!Enum.IsDefined(policy)) policy = CraftingPolicy.Standard;
        if (!Enum.IsDefined(specialization)) specialization = CraftingSpecialization.Auto;

        var recipe = CraftingRegistry.Get(recipeId);
        if (recipe is null)
        {
            Session.AddToLog("レシピが見つかりません。");
            return false;
        }

        foreach (var ingredient in recipe.Ingredients)
        {
            if (GetAvailableBaseItemCount(ingredient.DefinitionId) < ingredient.Quantity)
            {
                var ingDef = ItemRegistry.Get(ingredient.DefinitionId);
                Session.AddToLog($"素材が足りません: {ingDef?.Name ?? ingredient.DefinitionId} x{ingredient.Quantity}");
                return false;
            }
        }

        int goldCost = CraftingCalculator.GetGoldCost(recipe.GoldCost, policy);
        if (Session.Party.TotalGold < goldCost)
        {
            Session.AddToLog($"ゴールドが足りません！（必要: {goldCost}）");
            return false;
        }

        var outputDef = ItemRegistry.Get(recipe.OutputDefinitionId);
        if (outputDef is null)
        {
            Session.AddToLog("生成対象のアイテム定義が見つかりません。");
            return false;
        }

        var consumedQualities = new List<ItemQuality>();
        foreach (var ingredient in recipe.Ingredients)
        {
            consumedQualities.AddRange(ConsumeBaseItemsWithQuality(ingredient.DefinitionId, ingredient.Quantity, policy));
        }

        if (goldCost > 0)
        {
            Session.Party.SpendGold(goldCost);
        }

        int armoryLevel = Session.Facilities.GetLevel(FacilityType.Armory);
        ItemQuality outputQuality = ItemQualityHelper.SupportsQuality(outputDef)
            ? CraftingCalculator.RollCraftedQuality(consumedQualities, policy, armoryLevel, Rng)
            : ItemQuality.Normal;

        EquipmentBonusData specBonus = EquipmentBonusData.None;
        CraftingSpecialization resolvedSpec = CraftingSpecialization.Auto;
        if (outputDef.Category == ItemCategory.Equipment
            && outputDef.EquipmentData is not null
            && outputDef.Id != ItemRegistry.CursedRingDefinitionId)
        {
            specBonus = CraftingCalculator.ComputeCraftSpecializationBonus(
                policy, specialization, outputDef.EquipmentData.Slot, outputQuality);
            resolvedSpec = CraftingPolicyHelper.ResolveSpecialization(specialization, outputDef.EquipmentData.Slot);
        }

        var stash = Session.GetSharedInventory(InventoryKind.Stash);
        if (outputDef.Category == ItemCategory.Equipment || specBonus.HasAnyBonus)
        {
            for (int i = 0; i < recipe.OutputQuantity; i++)
            {
                var instance = new ItemInstance(
                    recipe.OutputDefinitionId,
                    quantity: 1,
                    upgradeLevel: 0,
                    quality: outputQuality,
                    specializationBonus: specBonus);
                InventoryService.AddInstance(stash, instance, ItemRegistry);
            }
        }
        else
        {
            InventoryService.AddItem(
                stash,
                recipe.OutputDefinitionId,
                recipe.OutputQuantity,
                ItemRegistry,
                outputQuality);
        }

        var displaySample = new ItemInstance(
            recipe.OutputDefinitionId,
            quantity: 1,
            quality: outputQuality,
            specializationBonus: specBonus);
        var craftedDisplayName = displaySample.GetDisplayName(outputDef);
        var policyLabel = policy == CraftingPolicy.Specialized && specBonus.HasAnyBonus
            ? CraftingPolicyHelper.FormatPolicyLabel(policy, resolvedSpec)
            : CraftingPolicyHelper.GetPolicyDisplayName(policy);
        var qualityLabel = ItemQualityHelper.GetDisplayLabel(outputQuality);

        Session.AddToLog(
            $"加工成功！ [方針:{policyLabel} / 品質:{qualityLabel}] {craftedDisplayName}x{recipe.OutputQuantity} を作成した。（-{goldCost} G）");
        return true;
    }

    /// <summary>
    /// Enhance an equipped item on a party or reserve member using the active policy. Valid only in InBase state.
    /// </summary>
    public bool EnhanceEquippedItem(Guid playerId, EquipmentSlot slot)
        => EnhanceEquippedItem(playerId, slot, Session.SelectedCraftingPolicy, Session.SelectedCraftingSpecialization);

    /// <summary>
    /// Enhance an equipped item on a party or reserve member with an explicit policy. Valid only in InBase state.
    /// </summary>
    public bool EnhanceEquippedItem(
        Guid playerId,
        EquipmentSlot slot,
        CraftingPolicy policy,
        CraftingSpecialization specialization = CraftingSpecialization.Auto)
    {
        if (Session.CurrentStateId != GameState.InBase)
        {
            return false;
        }

        if (!Enum.IsDefined(policy)) policy = CraftingPolicy.Standard;
        if (!Enum.IsDefined(specialization)) specialization = CraftingSpecialization.Auto;

        var player = FindEditablePlayer(playerId);
        if (player is null || !player.Equipment.TryGetValue(slot, out var item) || item is null)
        {
            Session.AddToLog("強化対象の装備が見つかりません。");
            return false;
        }

        var def = ItemRegistry.Get(item.DefinitionId);
        if (def is null || def.Category != ItemCategory.Equipment || def.EquipmentData is null)
        {
            return false;
        }

        return TryEnhanceInstance(item, def.EquipmentData.Slot, $"{player.Name}の", def.Name, policy, specialization);
    }

    /// <summary>
    /// Enhance an equipment item stored in Stash using the active policy. Valid only in InBase state.
    /// </summary>
    public bool EnhanceStashEquipment(string definitionId)
        => EnhanceStashEquipment(definitionId, Session.SelectedCraftingPolicy, Session.SelectedCraftingSpecialization);

    /// <summary>
    /// Enhance an equipment item stored in Stash with an explicit policy. Valid only in InBase state.
    /// </summary>
    public bool EnhanceStashEquipment(
        string definitionId,
        CraftingPolicy policy,
        CraftingSpecialization specialization = CraftingSpecialization.Auto)
    {
        if (Session.CurrentStateId != GameState.InBase)
        {
            return false;
        }

        if (!Enum.IsDefined(policy)) policy = CraftingPolicy.Standard;
        if (!Enum.IsDefined(specialization)) specialization = CraftingSpecialization.Auto;

        var def = ItemRegistry.Get(definitionId);
        if (def is null || def.Category != ItemCategory.Equipment || def.EquipmentData is null)
        {
            return false;
        }

        var stash = Session.GetSharedInventory(InventoryKind.Stash);
        var entry = stash.Entries
            .Where(e => e.DefinitionId == definitionId && e.Quantity > 0)
            .OrderByDescending(e => e.Item.UpgradeLevel)
            .ThenByDescending(e => e.Item.Quality)
            .FirstOrDefault();

        if (entry is null)
        {
            Session.AddToLog("倉庫に強化対象の装備がありません。");
            return false;
        }

        if (entry.Item.IsCursedRing)
        {
            Session.AddToLog("呪いの指輪は鍛冶強化できない。");
            return false;
        }

        if (entry.Quantity > 1)
        {
            int oreCost = 1 + entry.Item.UpgradeLevel;
            int goldCost = CraftingCalculator.GetGoldCost(30 * (1 + entry.Item.UpgradeLevel), policy);
            if (!CanPayEnhancement(oreCost, goldCost))
            {
                return false;
            }

            var splitItem = new ItemInstance(
                entry.DefinitionId,
                1,
                entry.Item.UpgradeLevel,
                quality: entry.Item.Quality,
                specializationBonus: entry.Item.SpecializationBonus);
            if (!TryEnhanceInstance(splitItem, def.EquipmentData.Slot, "倉庫の", def.Name, policy, specialization))
            {
                return false;
            }

            entry.Quantity -= 1;
            stash.Entries.Add(new InventoryEntry(splitItem));
            return true;
        }

        return TryEnhanceInstance(entry.Item, def.EquipmentData.Slot, "倉庫の", def.Name, policy, specialization);
    }

    // ── Private helpers ──

    private static readonly ItemQuality[] HighQualityFirst =
    [
        ItemQuality.Legendary,
        ItemQuality.Rare,
        ItemQuality.Fine,
        ItemQuality.Normal,
        ItemQuality.Poor
    ];

    private static readonly ItemQuality[] LowQualityFirst =
    [
        ItemQuality.Poor,
        ItemQuality.Normal,
        ItemQuality.Fine,
        ItemQuality.Rare,
        ItemQuality.Legendary
    ];

    private void ConsumeBaseItems(string definitionId, int quantity)
        => ConsumeBaseItemsWithQuality(definitionId, quantity, CraftingPolicy.Rush);

    private List<ItemQuality> ConsumeBaseItemsWithQuality(string definitionId, int quantity, CraftingPolicy policy)
    {
        var consumed = new List<ItemQuality>(Math.Max(0, quantity));
        int remaining = quantity;
        if (remaining <= 0) return consumed;

        var qualityOrder = policy == CraftingPolicy.Rush ? LowQualityFirst : HighQualityFirst;
        var containers = new List<InventoryContainer>(1 + Session.Party.Members.Count)
        {
            Session.GetSharedInventory(InventoryKind.Stash)
        };
        foreach (var member in Session.Party.Members)
        {
            containers.Add(member.PersonalInventory);
        }

        foreach (var quality in qualityOrder)
        {
            if (remaining <= 0) break;

            foreach (var container in containers)
            {
                if (remaining <= 0) break;
                int available = InventoryService.CountItem(container, definitionId, quality);
                if (available <= 0) continue;

                int toRemove = Math.Min(remaining, available);
                InventoryService.RemoveItem(container, definitionId, toRemove, quality);
                for (int i = 0; i < toRemove; i++)
                {
                    consumed.Add(quality);
                }
                remaining -= toRemove;
            }
        }

        return consumed;
    }

    private bool CanPayEnhancement(int oreCost, int goldCost)
    {
        if (GetAvailableBaseItemCount(BaseFacilities.UpgradeMaterialId) < oreCost)
        {
            Session.AddToLog($"強化素材が足りません！（必要: 鉄鉱石 x{oreCost}）");
            return false;
        }

        if (Session.Party.TotalGold < goldCost)
        {
            Session.AddToLog($"強化費用が足りません！（必要: {goldCost} ゴールド）");
            return false;
        }

        return true;
    }

    private bool TryEnhanceInstance(
        ItemInstance item,
        EquipmentSlot slot,
        string ownerPrefix,
        string baseItemName,
        CraftingPolicy policy,
        CraftingSpecialization specialization)
    {
        if (item.IsCursedRing)
        {
            Session.AddToLog("呪いの指輪は鍛冶強化できない。");
            return false;
        }

        int oreCost = 1 + item.UpgradeLevel;
        int goldCost = CraftingCalculator.GetGoldCost(30 * (1 + item.UpgradeLevel), policy);

        if (!CanPayEnhancement(oreCost, goldCost))
        {
            return false;
        }

        var consumedOres = ConsumeBaseItemsWithQuality(BaseFacilities.UpgradeMaterialId, oreCost, policy);
        Session.Party.SpendGold(goldCost);

        var beforeQuality = item.Quality;
        item.UpgradeLevel++;
        int armoryLevel = Session.Facilities.GetLevel(FacilityType.Armory);
        item.Quality = CraftingCalculator.RollEnhancedQuality(beforeQuality, consumedOres, policy, armoryLevel, Rng);

        var addedSpec = CraftingCalculator.ComputeEnhanceSpecializationBonus(policy, specialization, slot);
        if (addedSpec.HasAnyBonus)
        {
            item.SpecializationBonus = item.SpecializationBonus.Add(addedSpec);
        }

        var resolvedSpec = CraftingPolicyHelper.ResolveSpecialization(specialization, slot);
        var policyLabel = policy == CraftingPolicy.Specialized && addedSpec.HasAnyBonus
            ? CraftingPolicyHelper.FormatPolicyLabel(policy, resolvedSpec)
            : CraftingPolicyHelper.GetPolicyDisplayName(policy);
        var qualityChange = beforeQuality == item.Quality
            ? $"品質:{ItemQualityHelper.GetDisplayLabel(item.Quality)}"
            : $"品質:{ItemQualityHelper.GetDisplayLabel(beforeQuality)}→{ItemQualityHelper.GetDisplayLabel(item.Quality)}";
        var specSuffix = addedSpec.HasAnyBonus ? $" / 特化:{addedSpec.FormatCompactLabel()}" : "";
        var qualifiedBeforeName = ItemQualityHelper.FormatName(baseItemName, item.Quality);

        Session.AddToLog(
            $"{ownerPrefix}{qualifiedBeforeName}を +{item.UpgradeLevel} に強化した！ [方針:{policyLabel} / {qualityChange}{specSuffix}]（-{oreCost} 鉄鉱石, -{goldCost} G）");
        return true;
    }
}
