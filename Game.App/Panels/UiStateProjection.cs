using System;
using System.Collections.Generic;
using System.Linq;
using Game.Core;
using Game.Core.Base;
using Game.Core.Items;
using Game.Core.States;

namespace Game.App.Panels;

/// <summary>
/// Projects a live GameEngine into an immutable UiState snapshot.
/// Copies collections so UiStateStore equality checks detect changes accurately.
/// </summary>
public static class UiStateProjection
{
    public static UiState FromEngine(GameEngine engine, bool hasSaveData = false)
    {
        var s = engine.Session;
        var e = s.CurrentEnemy;
        var registry = engine.ItemRegistry;
        var totalGold = s.Party.TotalGold;

        var players = s.Party.Members
            .Select(p => ProjectPlayer(p, engine))
            .ToArray();

        var reservePlayers = s.ReserveMembers
            .Select(p => ProjectPlayer(p, engine))
            .ToArray();

        var availableItems = ProjectAvailableItems(s, registry);

        var leader = s.Party.Members[0];
        var shopItems = s.CurrentShopStock
            .Select(item =>
            {
                var def = registry.Get(item.DefinitionId);
                var canBuy = item.Stock > 0
                    && totalGold >= item.Price
                    && InventoryService.CanAdd(leader.PersonalInventory, item.DefinitionId, 1, registry);
                return new ShopItemSnapshot(
                    DefinitionId: item.DefinitionId,
                    Name: def?.Name ?? item.DefinitionId,
                    Description: def?.Description ?? "",
                    Price: item.Price,
                    Stock: item.Stock,
                    CanBuy: canBuy);
            })
            .ToArray();

        var craftingRecipes = engine.CraftingRegistry.GetAll()
            .Select(recipe =>
            {
                var outputDef = registry.Get(recipe.OutputDefinitionId);
                var hasIngredients = recipe.Ingredients.All(
                    ing => engine.GetAvailableBaseItemCount(ing.DefinitionId) >= ing.Quantity);
                var costParts = recipe.Ingredients
                    .Select(ing => $"{registry.Get(ing.DefinitionId)?.Name ?? ing.DefinitionId}x{ing.Quantity}")
                    .ToList();
                int adjustedGoldCost = engine.GetCraftingGoldCost(recipe);
                if (adjustedGoldCost > 0)
                {
                    costParts.Add($"{adjustedGoldCost}G");
                }

                return new CraftingRecipeSnapshot(
                    RecipeId: recipe.Id,
                    Name: recipe.Name,
                    OutputName: $"{outputDef?.Name ?? recipe.OutputDefinitionId}x{recipe.OutputQuantity}",
                    CostSummary: string.Join(", ", costParts),
                    CanCraft: hasIngredients && totalGold >= adjustedGoldCost);
            })
            .ToArray();

        var ironOreCount = engine.GetAvailableBaseItemCount(BaseFacilities.UpgradeMaterialId);
        var potionCount = engine.GetAvailableBaseItemCount("healing_potion");

        var facilities = Enum.GetValues<FacilityType>()
            .Select(type =>
            {
                var level = s.Facilities.GetLevel(type);
                var canLevelUp = s.Facilities.CanUpgrade(type);
                var goldCost = s.Facilities.GetUpgradeGoldCost(type);
                var matCost = s.Facilities.GetUpgradeMaterialCost(type);
                return new FacilitySnapshot(
                    FacilityType: type,
                    Name: BaseFacilities.GetDisplayName(type),
                    Level: level,
                    MaxLevel: BaseFacilities.MaxLevel,
                    EffectSummary: s.Facilities.GetEffectDescription(type),
                    UpgradeCostSummary: canLevelUp ? $"鉄鉱石x{matCost}, {goldCost}G" : "MAX",
                    CanUpgrade: canLevelUp && ironOreCount >= matCost && totalGold >= goldCost);
            })
            .ToArray();

        double returnRemainingTime = engine.CurrentMode is ReturningMode returning
            ? returning.RemainingTime
            : 0;

        var carriedEntries = s.Party.Members.SelectMany(m => m.PersonalInventory.Entries);
        var carriedItemsSummary = FormatEntriesSummary(carriedEntries, registry);

        var stashSummary = s.SharedInventories.TryGetValue(InventoryKind.Stash, out var stash)
            ? FormatEntriesSummary(stash.Entries, registry)
            : "";

        return new UiState(
            Mode: s.CurrentStateId,
            Players: players,
            CurrentFloor: s.CurrentFloor,
            RoomsExplored: s.RoomsExplored,
            EnemyName: e?.Name,
            EnemyCurrentHp: e?.CurrentHp,
            EnemyMaxHp: e?.MaxHp,
            EnemyAttack: e?.Attack,
            EnemyDefense: e?.Defense,
            GameLog: s.GameLog.ToArray(),
            ReservePlayers: reservePlayers,
            AvailableItems: availableItems,
            ShopItems: shopItems,
            CraftingRecipes: craftingRecipes,
            Facilities: facilities,
            PartyTotalGold: totalGold,
            PotionCount: potionCount,
            IronOreCount: ironOreCount,
            AutoRelaunchInBase: s.AutoRelaunchInBase,
            ReturnRemainingTime: returnRemainingTime,
            ExpeditionCount: s.ExpeditionCount,
            PartyCarriedWeight: s.Party.GetTotalCarriedWeight(registry),
            PartyCarryCapacity: s.Party.GetTotalCarryCapacity(),
            CarriedItemsSummary: carriedItemsSummary,
            StashSummary: stashSummary,
            LastSettlementSummary: s.LastSettlementSummary,
            RetreatHpThreshold: engine.Automation.RetreatHpThreshold,
            AutoReturnEnabled: engine.Automation.AutoReturnEnabled,
            AutoReexpeditionEnabled: engine.Automation.AutoReexpeditionEnabled,
            HasSaveData: hasSaveData,
            SelectedCraftingPolicy: s.SelectedCraftingPolicy,
            SelectedCraftingSpecialization: s.SelectedCraftingSpecialization,
            DeepestFloorReached: s.DeepestFloorReached,
            SelectedStartFloor: s.SelectedStartFloor,
            UnlockedStartFloors: engine.GetUnlockedStartFloors().ToArray(),
            TargetFloorRetreatEnabled: engine.Automation.TargetFloorRetreatEnabled,
            TargetFloor: engine.Automation.TargetFloor,
            AutoPotionEnabled: engine.Automation.AutoPotionEnabled,
            AutoPotionHpThreshold: engine.Automation.AutoPotionHpThreshold,
            LootQualityFilterEnabled: engine.Automation.LootQualityFilterEnabled,
            MinimumLootQuality: engine.Automation.MinimumLootQuality,
            AutoLeaveShopEnabled: engine.Automation.AutoLeaveShopEnabled,
            AutoSellEnabled: engine.Automation.AutoSellEnabled,
            AutoSellMaxQuality: engine.Automation.AutoSellMaxQuality,
            AutoRestockPotionEnabled: engine.Automation.AutoRestockPotionEnabled,
            AutoRestockPotionCount: engine.Automation.AutoRestockPotionCount,
            RequirePotionRestockForReexpedition: engine.Automation.RequirePotionRestockForReexpedition,
            AutoSelectStartFloorEnabled: engine.Automation.AutoSelectStartFloorEnabled
        );
    }

    private static PlayerSnapshot ProjectPlayer(Player p, GameEngine engine)
    {
        var registry = engine.ItemRegistry;
        var immortality = engine.EvaluateImmortality(p);
        var weaponItem = p.Equipment[EquipmentSlot.Weapon];
        var armorItem = p.Equipment[EquipmentSlot.Armor];
        var accessoryItem = p.Equipment[EquipmentSlot.Accessory];

        return new PlayerSnapshot(
            PlayerId: p.Id,
            Name: p.Name,
            Level: p.Level,
            CurrentHp: p.CurrentHp,
            MaxHp: p.TotalMaxHp,
            Attack: p.TotalAttack,
            Defense: p.TotalDefense,
            Experience: p.Experience,
            Gold: p.Gold,
            EquippedWeapon: FormatEquippedName(weaponItem, registry),
            EquippedArmor: FormatEquippedName(armorItem, registry),
            EquippedAccessory: FormatEquippedName(accessoryItem, registry),
            WeaponUpgradeLevel: weaponItem?.UpgradeLevel ?? 0,
            CombatProficiency: p.EffectiveProficiency,
            TraitName: AdventurerTraitHelper.GetDisplayName(p.Trait),
            EquippedAccessoryDetails: accessoryItem?.CursedRing?.FormatDetailedEffects(),
            IsAccessoryCurseBound: accessoryItem?.IsCurseBound == true,
            AccessoryCurseRemovalCost: accessoryItem?.CursedRing?.CurseRemovalCost ?? 0,
            IsImmortal: p.IsImmortal,
            ImmortalReviveAvailable: p.ImmortalReviveAvailable,
            ImmortalityStatusText: immortality.FormatSummary(),
            CanPerformImmortalityRitual: engine.Session.CurrentStateId == GameState.InBase && immortality.CanPerformRitual);
    }

    private static string? FormatEquippedName(ItemInstance? item, ItemRegistry registry)
    {
        if (item is null) return null;
        return item.GetDisplayName(registry.Get(item.DefinitionId));
    }

    private static InventoryItemSnapshot[] ProjectAvailableItems(GameSession session, ItemRegistry registry)
    {
        var groups = new Dictionary<(string DefinitionId, ItemQuality Quality, EquipmentBonusData Specialization), (int Quantity, int MaxUpgrade, Guid? EquipmentInstanceId)>();
        var cursedRings = new List<InventoryItemSnapshot>();

        void Collect(InventoryContainer container)
        {
            foreach (var entry in container.Entries)
            {
                if (entry.Quantity <= 0) continue;

                if (entry.Item.IsCursedRing)
                {
                    var def = registry.Get(entry.DefinitionId);
                    cursedRings.Add(new InventoryItemSnapshot(
                        DefinitionId: entry.DefinitionId,
                        Name: entry.Item.GetDisplayName(def),
                        Category: def?.Category ?? ItemCategory.Equipment,
                        Quantity: entry.Quantity,
                        UpgradeLevel: entry.Item.UpgradeLevel,
                        Slot: EquipmentSlot.Accessory,
                        InstanceId: entry.Item.InstanceId,
                        IsCursedRing: true,
                        InheritanceSummary: entry.Item.CursedRing!.FormatDetailedEffects(),
                        Quality: entry.Item.Quality));
                    continue;
                }

                var entryDef = registry.Get(entry.DefinitionId);
                bool isEquipment = entryDef?.Category == ItemCategory.Equipment;
                var key = (entry.DefinitionId, entry.Item.Quality, entry.Item.SpecializationBonus);

                if (groups.TryGetValue(key, out var existing))
                {
                    int maxUpgrade = Math.Max(existing.MaxUpgrade, entry.Item.UpgradeLevel);
                    Guid? instanceId = existing.EquipmentInstanceId;
                    if (isEquipment && entry.Item.UpgradeLevel > existing.MaxUpgrade)
                    {
                        instanceId = entry.Item.InstanceId;
                    }
                    else if (isEquipment && instanceId is null)
                    {
                        instanceId = entry.Item.InstanceId;
                    }

                    groups[key] = (existing.Quantity + entry.Quantity, maxUpgrade, instanceId);
                }
                else
                {
                    groups[key] = (
                        entry.Quantity,
                        entry.Item.UpgradeLevel,
                        isEquipment ? entry.Item.InstanceId : null);
                }
            }
        }

        Collect(session.GetSharedInventory(InventoryKind.Stash));
        foreach (var member in session.Party.Members)
        {
            Collect(member.PersonalInventory);
        }

        var standardItems = groups
            .OrderBy(kv => registry.Get(kv.Key.DefinitionId)?.Category ?? ItemCategory.Material)
            .ThenBy(kv => kv.Key.DefinitionId, StringComparer.Ordinal)
            .ThenByDescending(kv => kv.Key.Quality)
            .ThenByDescending(kv => kv.Key.Specialization.AttackBonus + kv.Key.Specialization.DefenseBonus + kv.Key.Specialization.HpBonus)
            .Select(kv =>
            {
                var (defId, quality, spec) = kv.Key;
                var (quantity, maxUpgrade, instanceId) = kv.Value;
                var def = registry.Get(defId);
                return new InventoryItemSnapshot(
                    DefinitionId: defId,
                    Name: ItemQualityHelper.FormatName(def?.Name ?? defId, quality),
                    Category: def?.Category ?? ItemCategory.Material,
                    Quantity: quantity,
                    UpgradeLevel: Math.Max(0, maxUpgrade),
                    Slot: def?.EquipmentData?.Slot,
                    InstanceId: instanceId,
                    Quality: quality,
                    SpecializationBonus: spec);
            });

        return standardItems.Concat(cursedRings).ToArray();
    }

    private static string FormatEntriesSummary(IEnumerable<InventoryEntry> entries, ItemRegistry registry)
    {
        var grouped = entries
            .GroupBy(e => e.Item.GetDisplayName(registry.Get(e.DefinitionId)))
            .Select(g => (DisplayName: g.Key, Quantity: g.Sum(x => x.Quantity)))
            .Where(x => x.Quantity > 0)
            .ToList();

        if (grouped.Count == 0) return "";

        return string.Join("、", grouped.Select(x =>
            $"{x.DisplayName} x{x.Quantity}"));
    }
}
