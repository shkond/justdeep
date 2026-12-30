using System;
using System.Collections.Generic;
using System.Linq;
using Game.Core;
using Game.Core.Base;
using Game.Core.Crafting;
using Game.Core.Items;

namespace Game.App.Panels;

/// <summary>
/// UI-focused immutable player snapshot.
/// Keeps UI decoupled from Core domain types.
/// </summary>
public record PlayerSnapshot(
    Guid PlayerId,
    string Name,
    int Level,
    int CurrentHp,
    int MaxHp,
    int Attack,
    int Defense,
    int Experience,
    int Gold,
    string? EquippedWeapon = null,
    string? EquippedArmor = null,
    string? EquippedAccessory = null,
    int WeaponUpgradeLevel = 0,
    int CombatProficiency = 0,
    string TraitName = "",
    string? EquippedAccessoryDetails = null,
    bool IsAccessoryCurseBound = false,
    int AccessoryCurseRemovalCost = 0,
    // Phase 3 Step 5: immortality
    bool IsImmortal = false,
    bool ImmortalReviveAvailable = false,
    string ImmortalityStatusText = "",
    bool CanPerformImmortalityRitual = false
);

public record InventoryItemSnapshot(
    string DefinitionId,
    string Name,
    ItemCategory Category,
    int Quantity,
    int UpgradeLevel = 0,
    EquipmentSlot? Slot = null,
    Guid? InstanceId = null,
    bool IsCursedRing = false,
    string? InheritanceSummary = null,
    ItemQuality Quality = ItemQuality.Normal,
    EquipmentBonusData SpecializationBonus = default
);

public record ShopItemSnapshot(
    string DefinitionId,
    string Name,
    string Description,
    int Price,
    int Stock,
    bool CanBuy
);

public record CraftingRecipeSnapshot(
    string RecipeId,
    string Name,
    string OutputName,
    string CostSummary,
    bool CanCraft
);

public record FacilitySnapshot(
    FacilityType FacilityType,
    string Name,
    int Level,
    int MaxLevel,
    string EffectSummary,
    string UpgradeCostSummary,
    bool CanUpgrade
);

/// <summary>
/// Immutable snapshot of all UI-relevant state, projected from GameSession.
/// Record equality enables automatic diff detection in UiStateStore.
/// </summary>
public record UiState(
    GameState Mode,
    // Players (party order)
    IReadOnlyList<PlayerSnapshot> Players,
    // Dungeon
    int CurrentFloor,
    int RoomsExplored,
    // Enemy (scalar — avoids UI dependency on Game.Core.Enemy)
    string? EnemyName,
    int? EnemyCurrentHp,
    int? EnemyMaxHp,
    int? EnemyAttack,
    int? EnemyDefense,
    // Log
    IReadOnlyList<string> GameLog,
    // Step 2 & 3 extensions
    IReadOnlyList<PlayerSnapshot>? ReservePlayers = null,
    IReadOnlyList<InventoryItemSnapshot>? AvailableItems = null,
    IReadOnlyList<ShopItemSnapshot>? ShopItems = null,
    IReadOnlyList<CraftingRecipeSnapshot>? CraftingRecipes = null,
    IReadOnlyList<FacilitySnapshot>? Facilities = null,
    int PartyTotalGold = 0,
    int PotionCount = 0,
    int IronOreCount = 0,
    bool AutoRelaunchInBase = true,
    // Phase 0 expedition / return / loot fields
    double ReturnRemainingTime = 0,
    int ExpeditionCount = 0,
    double PartyCarriedWeight = 0,
    double PartyCarryCapacity = 0,
    string CarriedItemsSummary = "",
    string StashSummary = "",
    string LastSettlementSummary = "",
    // Automation
    double RetreatHpThreshold = 0.3,
    bool AutoReturnEnabled = true,
    bool AutoReexpeditionEnabled = true,
    // Save state
    bool HasSaveData = false,
    // Crafting policy
    CraftingPolicy SelectedCraftingPolicy = CraftingPolicy.Standard,
    CraftingSpecialization SelectedCraftingSpecialization = CraftingSpecialization.Auto,
    // Deep progression / start floor selection
    int DeepestFloorReached = 1,
    int SelectedStartFloor = 1,
    IReadOnlyList<int>? UnlockedStartFloors = null,
    // Phase 3 Step 4: Extended automation rules
    bool TargetFloorRetreatEnabled = false,
    int TargetFloor = 5,
    bool AutoPotionEnabled = false,
    double AutoPotionHpThreshold = 0.5,
    bool LootQualityFilterEnabled = false,
    ItemQuality MinimumLootQuality = ItemQuality.Normal,
    bool AutoLeaveShopEnabled = false,
    bool AutoSellEnabled = false,
    ItemQuality AutoSellMaxQuality = ItemQuality.Poor,
    bool AutoRestockPotionEnabled = false,
    int AutoRestockPotionCount = 3,
    bool RequirePotionRestockForReexpedition = false,
    bool AutoSelectStartFloorEnabled = false
)
{
    /// <summary>Sensible default state for MainMenu before game start.</summary>
    public static UiState Initial { get; } = new(
        Mode: GameState.MainMenu,
        Players: Array.Empty<PlayerSnapshot>(),
        CurrentFloor: 1,
        RoomsExplored: 0,
        EnemyName: null,
        EnemyCurrentHp: null,
        EnemyMaxHp: null,
        EnemyAttack: null,
        EnemyDefense: null,
        GameLog: Array.Empty<string>(),
        ReservePlayers: Array.Empty<PlayerSnapshot>(),
        AvailableItems: Array.Empty<InventoryItemSnapshot>(),
        ShopItems: Array.Empty<ShopItemSnapshot>(),
        CraftingRecipes: Array.Empty<CraftingRecipeSnapshot>(),
        Facilities: Array.Empty<FacilitySnapshot>(),
        PartyTotalGold: 0,
        PotionCount: 0,
        IronOreCount: 0,
        AutoRelaunchInBase: true,
        UnlockedStartFloors: new[] { 1 }
    );

    public virtual bool Equals(UiState? other)
    {
        if (ReferenceEquals(this, other)) return true;
        if (other is null || EqualityContract != other.EqualityContract) return false;

        return Mode == other.Mode
               && CurrentFloor == other.CurrentFloor
               && RoomsExplored == other.RoomsExplored
               && EnemyName == other.EnemyName
               && EnemyCurrentHp == other.EnemyCurrentHp
               && EnemyMaxHp == other.EnemyMaxHp
               && EnemyAttack == other.EnemyAttack
               && EnemyDefense == other.EnemyDefense
               && PartyTotalGold == other.PartyTotalGold
               && PotionCount == other.PotionCount
               && IronOreCount == other.IronOreCount
               && AutoRelaunchInBase == other.AutoRelaunchInBase
               && ReturnRemainingTime.Equals(other.ReturnRemainingTime)
               && ExpeditionCount == other.ExpeditionCount
               && PartyCarriedWeight.Equals(other.PartyCarriedWeight)
               && PartyCarryCapacity.Equals(other.PartyCarryCapacity)
               && CarriedItemsSummary == other.CarriedItemsSummary
               && StashSummary == other.StashSummary
               && LastSettlementSummary == other.LastSettlementSummary
               && RetreatHpThreshold.Equals(other.RetreatHpThreshold)
               && AutoReturnEnabled == other.AutoReturnEnabled
               && AutoReexpeditionEnabled == other.AutoReexpeditionEnabled
               && HasSaveData == other.HasSaveData
               && SelectedCraftingPolicy == other.SelectedCraftingPolicy
               && SelectedCraftingSpecialization == other.SelectedCraftingSpecialization
               && DeepestFloorReached == other.DeepestFloorReached
               && SelectedStartFloor == other.SelectedStartFloor
               && TargetFloorRetreatEnabled == other.TargetFloorRetreatEnabled
               && TargetFloor == other.TargetFloor
               && AutoPotionEnabled == other.AutoPotionEnabled
               && AutoPotionHpThreshold.Equals(other.AutoPotionHpThreshold)
               && LootQualityFilterEnabled == other.LootQualityFilterEnabled
               && MinimumLootQuality == other.MinimumLootQuality
               && AutoLeaveShopEnabled == other.AutoLeaveShopEnabled
               && AutoSellEnabled == other.AutoSellEnabled
               && AutoSellMaxQuality == other.AutoSellMaxQuality
               && AutoRestockPotionEnabled == other.AutoRestockPotionEnabled
               && AutoRestockPotionCount == other.AutoRestockPotionCount
               && RequirePotionRestockForReexpedition == other.RequirePotionRestockForReexpedition
               && AutoSelectStartFloorEnabled == other.AutoSelectStartFloorEnabled
               && NullableSequenceEqual(UnlockedStartFloors, other.UnlockedStartFloors)
               && Players.SequenceEqual(other.Players)
               && GameLog.SequenceEqual(other.GameLog)
               && NullableSequenceEqual(ReservePlayers, other.ReservePlayers)
               && NullableSequenceEqual(AvailableItems, other.AvailableItems)
               && NullableSequenceEqual(ShopItems, other.ShopItems)
               && NullableSequenceEqual(CraftingRecipes, other.CraftingRecipes)
               && NullableSequenceEqual(Facilities, other.Facilities);
    }

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(EqualityContract);
        hash.Add(Mode);
        hash.Add(CurrentFloor);
        hash.Add(RoomsExplored);
        hash.Add(EnemyName);
        hash.Add(EnemyCurrentHp);
        hash.Add(EnemyMaxHp);
        hash.Add(EnemyAttack);
        hash.Add(EnemyDefense);
        hash.Add(PartyTotalGold);
        hash.Add(PotionCount);
        hash.Add(IronOreCount);
        hash.Add(AutoRelaunchInBase);
        hash.Add(ReturnRemainingTime);
        hash.Add(ExpeditionCount);
        hash.Add(PartyCarriedWeight);
        hash.Add(PartyCarryCapacity);
        hash.Add(CarriedItemsSummary);
        hash.Add(StashSummary);
        hash.Add(LastSettlementSummary);
        hash.Add(RetreatHpThreshold);
        hash.Add(AutoReturnEnabled);
        hash.Add(AutoReexpeditionEnabled);
        hash.Add(HasSaveData);
        hash.Add(SelectedCraftingPolicy);
        hash.Add(SelectedCraftingSpecialization);
        hash.Add(DeepestFloorReached);
        hash.Add(SelectedStartFloor);
        hash.Add(TargetFloorRetreatEnabled);
        hash.Add(TargetFloor);
        hash.Add(AutoPotionEnabled);
        hash.Add(AutoPotionHpThreshold);
        hash.Add(LootQualityFilterEnabled);
        hash.Add(MinimumLootQuality);
        hash.Add(AutoLeaveShopEnabled);
        hash.Add(AutoSellEnabled);
        hash.Add(AutoSellMaxQuality);
        hash.Add(AutoRestockPotionEnabled);
        hash.Add(AutoRestockPotionCount);
        hash.Add(RequirePotionRestockForReexpedition);
        hash.Add(AutoSelectStartFloorEnabled);

        AddSequenceHash(ref hash, UnlockedStartFloors);

        foreach (var player in Players)
        {
            hash.Add(player);
        }

        foreach (var log in GameLog)
        {
            hash.Add(log);
        }

        AddSequenceHash(ref hash, ReservePlayers);
        AddSequenceHash(ref hash, AvailableItems);
        AddSequenceHash(ref hash, ShopItems);
        AddSequenceHash(ref hash, CraftingRecipes);
        AddSequenceHash(ref hash, Facilities);

        return hash.ToHashCode();
    }

    private static bool NullableSequenceEqual<T>(IReadOnlyList<T>? a, IReadOnlyList<T>? b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a is null || b is null) return false;
        return a.SequenceEqual(b);
    }

    private static void AddSequenceHash<T>(ref HashCode hash, IReadOnlyList<T>? list)
    {
        if (list is null) return;
        foreach (var item in list)
        {
            hash.Add(item);
        }
    }
}
