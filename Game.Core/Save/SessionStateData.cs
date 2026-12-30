using Game.Core.Base;
using Game.Core.Crafting;
using Game.Core.Items;

namespace Game.Core.Save;

/// <summary>
/// Flat session data: player stats, inventory, location, and log.
/// No mode-specific fields — those live in ModeStateData.
/// </summary>
public class SessionStateData
{
    public List<PlayerData> Players { get; set; } = [];
    public List<PlayerData> ReservePlayers { get; set; } = [];

    public int CurrentFloor { get; set; }
    public int? DeepestFloorReached { get; set; }
    public int? SelectedStartFloor { get; set; }
    public int RoomsExplored { get; set; }
    public int ExpeditionCount { get; set; }
    public string LastSettlementSummary { get; set; } = "";
    public List<string> GameLog { get; set; } = [];

    // ── Shared inventories only (Stash / Loot) ──
    public List<InventoryContainerData> SharedInventories { get; set; } = [];

    // ── Base progression ──
    public Dictionary<FacilityType, int> FacilityLevels { get; set; } = [];
    public bool AutoRelaunchInBase { get; set; } = true;
    public CraftingPolicy? SelectedCraftingPolicy { get; set; }
    public CraftingSpecialization? SelectedCraftingSpecialization { get; set; }
}

/// <summary>
/// Serialization DTO for a single <see cref="InventoryContainer"/>.
/// </summary>
public class InventoryContainerData
{
    public InventoryKind Kind { get; set; }
    public double MaxWeight { get; set; }
    public List<InventoryEntryData> Entries { get; set; } = [];
}

/// <summary>
/// Serialization DTO for a single <see cref="InventoryEntry"/>.
/// </summary>
public class InventoryEntryData
{
    public Guid? InstanceId { get; set; }
    public string DefinitionId { get; set; } = "";
    public int Quantity { get; set; }
    public int UpgradeLevel { get; set; }
    public ItemQuality? Quality { get; set; }
    public SpecializationBonusSaveData? SpecializationBonus { get; set; }
    public CursedRingSaveData? CursedRing { get; set; }
}
