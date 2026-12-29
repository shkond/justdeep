using System;
using System.Collections.Generic;
using Game.Core;
using Game.Core.Base;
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
    int WeaponUpgradeLevel = 0
);

public record InventoryItemSnapshot(
    string DefinitionId,
    string Name,
    ItemCategory Category,
    int Quantity,
    int UpgradeLevel = 0,
    EquipmentSlot? Slot = null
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
    bool AutoRelaunchInBase = true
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
        AutoRelaunchInBase: true
    );
}
