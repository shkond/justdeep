using System;
using System.Collections.Generic;
using System.Linq;
using Game.Core;
using Game.Core.Adventurers;
using Game.Core.Base;
using Game.Core.Items;

namespace Game.App.Panels;

public record AdventurerStatsSnapshot(
    int STR,
    int DEX,
    int INT,
    int SEN,
    int END,
    int WIL)
{
    public static AdventurerStatsSnapshot Default { get; } = new(5, 5, 5, 5, 5, 5);
}

public record RoleAptitudeSnapshot(
    AdventurerRole Role,
    string DisplayName,
    int Score);

public record TraitSnapshot(
    TraitType Type,
    string DisplayName,
    string Description);

public record ProficiencySnapshot(
    ProficiencyKind Kind,
    string DisplayName,
    int Level,
    int Xp,
    int XpPerLevel);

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
    AdventurerStatsSnapshot? Stats = null,
    double CarryCapacity = 35.0,
    AdventurerRole? AssignedRole = null,
    string AssignedRoleName = "未任命",
    string RecommendedRolesSummary = "",
    IReadOnlyList<RoleAptitudeSnapshot>? RoleAptitudes = null,
    IReadOnlyList<TraitSnapshot>? Traits = null,
    string TraitsSummary = "",
    IReadOnlyList<ProficiencySnapshot>? Proficiencies = null,
    string ProficienciesSummary = "",
    string? EquippedShield = null,
    string? EquippedLegs = null,
    AdventurerStatsSnapshot? EffectiveStats = null
)
{
    public virtual bool Equals(PlayerSnapshot? other)
    {
        if (ReferenceEquals(this, other)) return true;
        if (other is null || EqualityContract != other.EqualityContract) return false;

        return PlayerId == other.PlayerId
               && Name == other.Name
               && Level == other.Level
               && CurrentHp == other.CurrentHp
               && MaxHp == other.MaxHp
               && Attack == other.Attack
               && Defense == other.Defense
               && Experience == other.Experience
               && Gold == other.Gold
               && EquippedWeapon == other.EquippedWeapon
               && EquippedArmor == other.EquippedArmor
               && EquippedShield == other.EquippedShield
               && EquippedLegs == other.EquippedLegs
               && EquippedAccessory == other.EquippedAccessory
               && WeaponUpgradeLevel == other.WeaponUpgradeLevel
               && EqualityComparer<AdventurerStatsSnapshot?>.Default.Equals(Stats, other.Stats)
               && EqualityComparer<AdventurerStatsSnapshot?>.Default.Equals(EffectiveStats, other.EffectiveStats)
               && CarryCapacity.Equals(other.CarryCapacity)
               && AssignedRole == other.AssignedRole
               && AssignedRoleName == other.AssignedRoleName
               && RecommendedRolesSummary == other.RecommendedRolesSummary
               && NullableSequenceEqual(RoleAptitudes, other.RoleAptitudes)
               && NullableSequenceEqual(Traits, other.Traits)
               && TraitsSummary == other.TraitsSummary
               && NullableSequenceEqual(Proficiencies, other.Proficiencies)
               && ProficienciesSummary == other.ProficienciesSummary;
    }

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(EqualityContract);
        hash.Add(PlayerId);
        hash.Add(Name);
        hash.Add(Level);
        hash.Add(CurrentHp);
        hash.Add(MaxHp);
        hash.Add(Attack);
        hash.Add(Defense);
        hash.Add(Experience);
        hash.Add(Gold);
        hash.Add(EquippedWeapon);
        hash.Add(EquippedArmor);
        hash.Add(EquippedShield);
        hash.Add(EquippedLegs);
        hash.Add(EquippedAccessory);
        hash.Add(WeaponUpgradeLevel);
        hash.Add(Stats);
        hash.Add(EffectiveStats);
        hash.Add(CarryCapacity);
        hash.Add(AssignedRole);
        hash.Add(AssignedRoleName);
        hash.Add(RecommendedRolesSummary);

        if (RoleAptitudes is not null)
        {
            foreach (var aptitude in RoleAptitudes)
            {
                hash.Add(aptitude);
            }
        }

        if (Traits is not null)
        {
            foreach (var trait in Traits)
            {
                hash.Add(trait);
            }
        }

        hash.Add(TraitsSummary);

        if (Proficiencies is not null)
        {
            foreach (var proficiency in Proficiencies)
            {
                hash.Add(proficiency);
            }
        }

        hash.Add(ProficienciesSummary);

        return hash.ToHashCode();
    }

    private static bool NullableSequenceEqual<T>(IReadOnlyList<T>? a, IReadOnlyList<T>? b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a is null || b is null) return false;
        return a.SequenceEqual(b);
    }
}

public record InventoryItemSnapshot(
    string DefinitionId,
    string Name,
    ItemCategory Category,
    int Quantity,
    int UpgradeLevel = 0,
    EquipmentSlot? Slot = null,
    ItemQuality Quality = ItemQuality.Normal,
    CraftingSpecialization Specialization = CraftingSpecialization.None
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
    bool CanCraft,
    int BaseGoldCost = 0,
    string IngredientsSummary = "",
    bool HasIngredients = true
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
    // Crafting UI summaries
    string ActiveCrafterSummary = "",
    string MaterialQualitySummary = ""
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
               && ActiveCrafterSummary == other.ActiveCrafterSummary
               && MaterialQualitySummary == other.MaterialQualitySummary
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
        hash.Add(ActiveCrafterSummary);
        hash.Add(MaterialQualitySummary);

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
