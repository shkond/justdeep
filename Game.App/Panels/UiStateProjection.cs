using System;
using System.Collections.Generic;
using System.Linq;
using Game.Core;
using Game.Core.Adventurers;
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
            .Select(p => ProjectPlayer(p, registry))
            .ToArray();

        var reservePlayers = s.ReserveMembers
            .Select(p => ProjectPlayer(p, registry))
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
                if (recipe.GoldCost > 0)
                {
                    costParts.Add($"{recipe.GoldCost}G");
                }

                return new CraftingRecipeSnapshot(
                    RecipeId: recipe.Id,
                    Name: recipe.Name,
                    OutputName: $"{outputDef?.Name ?? recipe.OutputDefinitionId}x{recipe.OutputQuantity}",
                    CostSummary: string.Join(", ", costParts),
                    CanCraft: hasIngredients && totalGold >= recipe.GoldCost);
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
            HasSaveData: hasSaveData
        );
    }

    private static PlayerSnapshot ProjectPlayer(Player p, ItemRegistry registry)
    {
        var weaponItem = p.Equipment[EquipmentSlot.Weapon];
        var armorItem = p.Equipment[EquipmentSlot.Armor];
        var accessoryItem = p.Equipment[EquipmentSlot.Accessory];

        var rankedRoles = p.Aptitude.Ranked()
            .Select(r => new RoleAptitudeSnapshot(r.Role, RoleAptitude.GetDisplayName(r.Role), r.Score))
            .ToArray();
        var topSummary = string.Join(" / ", rankedRoles.Take(3).Select(r => $"{r.DisplayName}({r.Score})"));

        var traits = p.Traits
            .Select(t =>
            {
                var trait = TraitFactory.Create(t);
                return new TraitSnapshot(trait.Type, trait.DisplayName, trait.Description);
            })
            .ToArray();
        var traitsSummary = traits.Length == 0
            ? "なし"
            : string.Join(" / ", traits.Select(t => t.DisplayName));

        ProficiencyKind[] primaryProficiencies =
        [
            ProficiencyKind.MeleeCombat,
            ProficiencyKind.ItemCrafting,
            ProficiencyKind.Carrying,
            ProficiencyKind.HealingProvided,
        ];
        var proficiencyKinds = primaryProficiencies
            .Concat(p.Proficiency.GetNonZeroEntries().Select(e => e.Kind))
            .Distinct()
            .ToArray();
        var proficiencies = proficiencyKinds
            .Select(kind => new ProficiencySnapshot(
                kind,
                ProficiencyRecord.GetDisplayName(kind),
                p.Proficiency.GetLevel(kind),
                p.Proficiency.GetXp(kind),
                ProficiencyRecord.XpPerLevel))
            .ToArray();
        var proficienciesSummary = string.Join(
            " / ",
            proficiencies.Select(pr => $"{pr.DisplayName} Lv.{pr.Level}({pr.Xp}/{pr.XpPerLevel})"));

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
            Stats: new AdventurerStatsSnapshot(
                p.Stats.STR,
                p.Stats.DEX,
                p.Stats.INT,
                p.Stats.SEN,
                p.Stats.END,
                p.Stats.WIL),
            CarryCapacity: p.CarryCapacity,
            AssignedRole: p.AssignedRole,
            AssignedRoleName: RoleAptitude.GetDisplayName(p.AssignedRole),
            RecommendedRolesSummary: topSummary,
            RoleAptitudes: rankedRoles,
            Traits: traits,
            TraitsSummary: traitsSummary,
            Proficiencies: proficiencies,
            ProficienciesSummary: proficienciesSummary);
    }

    private static string? FormatEquippedName(ItemInstance? item, ItemRegistry registry)
    {
        if (item is null) return null;
        var name = registry.Get(item.DefinitionId)?.Name ?? item.DefinitionId;
        return item.UpgradeLevel > 0 ? $"{name} +{item.UpgradeLevel}" : name;
    }

    private static InventoryItemSnapshot[] ProjectAvailableItems(GameSession session, ItemRegistry registry)
    {
        var totals = new Dictionary<string, int>(StringComparer.Ordinal);
        var maxUpgrades = new Dictionary<string, int>(StringComparer.Ordinal);

        void Collect(InventoryContainer container)
        {
            foreach (var entry in container.Entries)
            {
                if (entry.Quantity <= 0) continue;
                totals[entry.DefinitionId] = totals.GetValueOrDefault(entry.DefinitionId) + entry.Quantity;
                var prevMax = maxUpgrades.GetValueOrDefault(entry.DefinitionId, -1);
                if (entry.Item.UpgradeLevel > prevMax)
                {
                    maxUpgrades[entry.DefinitionId] = entry.Item.UpgradeLevel;
                }
            }
        }

        Collect(session.GetSharedInventory(InventoryKind.Stash));
        foreach (var member in session.Party.Members)
        {
            Collect(member.PersonalInventory);
        }

        return totals
            .OrderBy(kv => registry.Get(kv.Key)?.Category ?? ItemCategory.Material)
            .ThenBy(kv => kv.Key, StringComparer.Ordinal)
            .Select(kv =>
            {
                var def = registry.Get(kv.Key);
                return new InventoryItemSnapshot(
                    DefinitionId: kv.Key,
                    Name: def?.Name ?? kv.Key,
                    Category: def?.Category ?? ItemCategory.Material,
                    Quantity: kv.Value,
                    UpgradeLevel: Math.Max(0, maxUpgrades.GetValueOrDefault(kv.Key, 0)),
                    Slot: def?.EquipmentData?.Slot);
            })
            .ToArray();
    }

    private static string FormatEntriesSummary(IEnumerable<InventoryEntry> entries, ItemRegistry registry)
    {
        var grouped = entries
            .GroupBy(e => e.DefinitionId)
            .Select(g => (DefinitionId: g.Key, Quantity: g.Sum(x => x.Quantity)))
            .Where(x => x.Quantity > 0)
            .ToList();

        if (grouped.Count == 0) return "";

        return string.Join("、", grouped.Select(x =>
            $"{registry.Get(x.DefinitionId)?.Name ?? x.DefinitionId} x{x.Quantity}"));
    }
}
