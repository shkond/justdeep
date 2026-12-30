using Game.Core.Base;
using Game.Core.Crafting;
using Game.Core.Dungeon;
using Game.Core.Items;
using Game.Core.Save;
using Game.Core.Shop;

namespace Game.Core;

/// <summary>
/// Pure domain data aggregate — the "save target."
/// Contains no logic beyond snapshot/restore and log helper.
/// Does NOT hold RNG or seed (those belong to GameEngine).
/// </summary>
public class GameSession
{
    public Party Party { get; set; }

    public int CurrentFloor { get; set; }
    public int DeepestFloorReached { get; set; } = 1;
    public int SelectedStartFloor { get; set; } = 1;
    public int RoomsExplored { get; set; }
    public int ExpeditionCount { get; set; }
    public string LastSettlementSummary { get; set; } = "";
    public Enemy? CurrentEnemy { get; set; }
    public List<string> GameLog { get; set; } = [];
    public GameState CurrentStateId { get; set; }

    // ── Shop / Base state ──
    public List<ShopStockItem> CurrentShopStock { get; set; } = [];
    public List<Player> ReserveMembers { get; set; } = [];
    public BaseFacilities Facilities { get; set; } = new();
    public bool AutoRelaunchInBase { get; set; } = true;
    public CraftingPolicy SelectedCraftingPolicy { get; set; } = CraftingPolicy.Standard;
    public CraftingSpecialization SelectedCraftingSpecialization { get; set; } = CraftingSpecialization.Auto;

    // ── Inventory containers ──
    /// <summary>
    /// All inventory containers keyed by kind.
    /// Populated at construction with Player and Stash containers.
    /// Loot containers are added/removed as needed during gameplay.
    /// </summary>
    public Dictionary<InventoryKind, InventoryContainer> SharedInventories { get; set; } = [];

    public GameSession(Party party)
    {
        Party = party;
        CurrentFloor = 1;
        DeepestFloorReached = 1;
        SelectedStartFloor = 1;
        RoomsExplored = 0;
        CurrentStateId = GameState.MainMenu;

        // Default shared containers
        SharedInventories[InventoryKind.Stash] =
            InventoryContainer.Create(InventoryKind.Stash); // unlimited
    }

    public bool RecordFloorReached(int floor)
    {
        int normalized = Math.Max(1, floor);
        if (normalized > DeepestFloorReached)
        {
            DeepestFloorReached = normalized;
            return true;
        }

        return false;
    }

    public InventoryContainer GetSharedInventory(InventoryKind kind)
    {
        if (!IsSharedKind(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind,
                "Only shared inventory kinds are allowed.");
        }

        if (!SharedInventories.TryGetValue(kind, out var container))
        {
            throw new KeyNotFoundException($"Shared inventory '{kind}' was not found.");
        }

        return container;
    }

    public void AddToLog(string message)
    {
        GameLog.Add(message);
    }

    /// <summary>Convert to a flat DTO for serialization.</summary>
    public SessionStateData ToSnapshot()
    {
        int deepest = Math.Max(1, Math.Max(DeepestFloorReached, CurrentFloor));
        int selectedStart = DungeonProgression.NormalizeStartFloor(SelectedStartFloor, deepest);

        var data = new SessionStateData
        {
            Players = Party.Members.Select(ToPlayerData).ToList(),
            ReservePlayers = ReserveMembers.Select(ToPlayerData).ToList(),
            CurrentFloor = CurrentFloor,
            DeepestFloorReached = deepest,
            SelectedStartFloor = selectedStart,
            RoomsExplored = RoomsExplored,
            ExpeditionCount = ExpeditionCount,
            LastSettlementSummary = LastSettlementSummary,
            GameLog = new List<string>(GameLog),
            FacilityLevels = new Dictionary<FacilityType, int>(Facilities.Levels),
            AutoRelaunchInBase = AutoRelaunchInBase,
            SelectedCraftingPolicy = SelectedCraftingPolicy,
            SelectedCraftingSpecialization = SelectedCraftingSpecialization,
        };

        // Serialize shared inventories only
        foreach (var (kind, container) in SharedInventories)
        {
            if (!IsSharedKind(kind))
            {
                throw new InvalidOperationException(
                    $"Non-shared inventory kind '{kind}' cannot be serialized as shared inventory.");
            }

            data.SharedInventories.Add(ToContainerData(container));
        }

        return data;
    }

    /// <summary>Restore a GameSession from a DTO snapshot.</summary>
    public static GameSession FromSnapshot(SessionStateData data, ItemRegistry? registry = null)
    {
        if (data.Players.Count == 0)
        {
            throw new InvalidOperationException("Invalid session snapshot: no players found.");
        }

        var itemRegistry = registry ?? ItemRegistry.CreateDefault();
        var members = data.Players.Select(p => FromPlayerData(p, itemRegistry)).ToList();

        int currentFloor = Math.Max(1, data.CurrentFloor);
        int deepestFloor = Math.Max(currentFloor, data.DeepestFloorReached ?? 1);
        int selectedStartFloor = DungeonProgression.NormalizeStartFloor(data.SelectedStartFloor ?? 1, deepestFloor);

        var session = new GameSession(new Party(members))
        {
            CurrentFloor = currentFloor,
            DeepestFloorReached = deepestFloor,
            SelectedStartFloor = selectedStartFloor,
            RoomsExplored = data.RoomsExplored,
            ExpeditionCount = data.ExpeditionCount,
            LastSettlementSummary = data.LastSettlementSummary ?? "",
            GameLog = new List<string>(data.GameLog),
            ReserveMembers = data.ReservePlayers
                .Select(p => FromPlayerData(p, itemRegistry))
                .ToList(),
            AutoRelaunchInBase = data.AutoRelaunchInBase,
            SelectedCraftingPolicy = NormalizeCraftingPolicy(data.SelectedCraftingPolicy),
            SelectedCraftingSpecialization = NormalizeCraftingSpecialization(data.SelectedCraftingSpecialization),
        };

        if (data.FacilityLevels is not null)
        {
            foreach (var (facilityType, level) in data.FacilityLevels)
            {
                session.Facilities.SetLevel(facilityType, level);
            }
        }

        // Restore shared inventories (replace the defaults created by the constructor)
        if (data.SharedInventories.Count > 0)
        {
            session.SharedInventories.Clear();
            foreach (var containerData in data.SharedInventories)
            {
                if (!IsSharedKind(containerData.Kind))
                {
                    throw new InvalidOperationException(
                        $"Invalid shared inventory kind '{containerData.Kind}' in session snapshot.");
                }

                session.SharedInventories[containerData.Kind] = FromContainerData(containerData);
            }
        }

        return session;
    }

    private static bool IsSharedKind(InventoryKind kind)
        => kind is InventoryKind.Stash or InventoryKind.Loot;

    private static PlayerData ToPlayerData(Player player)
    {
        var playerData = new PlayerData
        {
            Id = player.Id.ToString(),
            Name = player.Name,
            Level = player.Level,
            MaxHp = player.MaxHp,
            CurrentHp = player.CurrentHp,
            Attack = player.Attack,
            Defense = player.Defense,
            Experience = player.Experience,
            Gold = player.Gold,
            CombatProficiency = player.CombatProficiency,
            Trait = player.Trait,
            CarryCapacity = player.CarryCapacity,
            IsImmortal = player.IsImmortal,
            ImmortalReviveAvailable = player.ImmortalReviveAvailable,
            PersonalInventory = ToContainerData(player.PersonalInventory),
        };

        foreach (var (slot, item) in player.Equipment)
        {
            if (item is null) continue;
            playerData.EquippedItems.Add(new EquippedItemData
            {
                Slot = slot,
                InstanceId = item.InstanceId,
                DefinitionId = item.DefinitionId,
                UpgradeLevel = item.UpgradeLevel,
                Quality = item.Quality,
                SpecializationBonus = ToSpecializationBonusSaveData(item.SpecializationBonus),
                CursedRing = ToCursedRingSaveData(item.CursedRing),
            });
        }

        return playerData;
    }

    private static Player FromPlayerData(PlayerData p, ItemRegistry registry)
    {
        var id = Guid.TryParse(p.Id, out var parsedId) ? parsedId : Guid.NewGuid();
        var player = new Player(id, p.Name)
        {
            Level = p.Level,
            MaxHp = p.MaxHp,
            CurrentHp = p.CurrentHp,
            Attack = p.Attack,
            Defense = p.Defense,
            Experience = p.Experience,
            Gold = p.Gold,
            CombatProficiency = p.CombatProficiency,
            CarryCapacity = p.CarryCapacity,
            IsImmortal = p.IsImmortal,
            ImmortalReviveAvailable = p.IsImmortal && (p.ImmortalReviveAvailable ?? true),
        };

        if (p.Trait != AdventurerTrait.None)
        {
            player.Trait = p.Trait;
        }

        // Resilience for broken/incomplete saves:
        // if personal inventory is missing, create a safe empty one.
        if (p.PersonalInventory is null)
        {
            player.PersonalInventory = InventoryContainer.Create(
                InventoryKind.Personal, player.CarryCapacity);
        }
        else
        {
            if (p.PersonalInventory.Kind != InventoryKind.Personal)
            {
                throw new InvalidOperationException(
                    $"Invalid personal inventory kind '{p.PersonalInventory.Kind}' for player '{p.Name}'.");
            }

            player.PersonalInventory = FromContainerData(p.PersonalInventory);
        }

        if (p.EquippedItems is not null)
        {
            foreach (var equipped in p.EquippedItems)
            {
                if (string.IsNullOrWhiteSpace(equipped.DefinitionId)) continue;
                var instance = new ItemInstance(
                    equipped.DefinitionId,
                    1,
                    equipped.UpgradeLevel,
                    FromCursedRingSaveData(equipped.CursedRing),
                    equipped.InstanceId,
                    NormalizeQuality(equipped.Quality),
                    FromSpecializationBonusSaveData(equipped.SpecializationBonus));
                player.Equip(instance, registry);
            }
        }

        if (player.CurrentHp > player.TotalMaxHp)
        {
            player.CurrentHp = player.TotalMaxHp;
        }

        return player;
    }

    private static InventoryContainerData ToContainerData(InventoryContainer container)
    {
        var containerData = new InventoryContainerData
        {
            Kind = container.Kind,
            MaxWeight = container.Rules.MaxWeight,
        };

        foreach (var entry in container.Entries)
        {
            containerData.Entries.Add(new InventoryEntryData
            {
                InstanceId = entry.Item.InstanceId,
                DefinitionId = entry.DefinitionId,
                Quantity = entry.Quantity,
                UpgradeLevel = entry.Item.UpgradeLevel,
                Quality = entry.Item.Quality,
                SpecializationBonus = ToSpecializationBonusSaveData(entry.Item.SpecializationBonus),
                CursedRing = ToCursedRingSaveData(entry.Item.CursedRing),
            });
        }

        return containerData;
    }

    private static InventoryContainer FromContainerData(InventoryContainerData containerData)
    {
        var container = InventoryContainer.Create(containerData.Kind, containerData.MaxWeight);
        foreach (var entryData in containerData.Entries)
        {
            container.Entries.Add(new InventoryEntry(
                new ItemInstance(
                    entryData.DefinitionId,
                    entryData.Quantity,
                    entryData.UpgradeLevel,
                    FromCursedRingSaveData(entryData.CursedRing),
                    entryData.InstanceId,
                    NormalizeQuality(entryData.Quality),
                    FromSpecializationBonusSaveData(entryData.SpecializationBonus))));
        }

        return container;
    }

    private static ItemQuality NormalizeQuality(ItemQuality? quality)
        => quality is { } q && Enum.IsDefined(q) ? q : ItemQuality.Normal;

    private static CraftingPolicy NormalizeCraftingPolicy(CraftingPolicy? policy)
        => policy is { } p && Enum.IsDefined(p) ? p : CraftingPolicy.Standard;

    private static CraftingSpecialization NormalizeCraftingSpecialization(CraftingSpecialization? spec)
        => spec is { } s && Enum.IsDefined(s) ? s : CraftingSpecialization.Auto;

    private static SpecializationBonusSaveData? ToSpecializationBonusSaveData(EquipmentBonusData bonus)
    {
        if (!bonus.HasAnyBonus) return null;
        return new SpecializationBonusSaveData
        {
            AttackBonus = bonus.AttackBonus,
            DefenseBonus = bonus.DefenseBonus,
            HpBonus = bonus.HpBonus,
        };
    }

    private static EquipmentBonusData FromSpecializationBonusSaveData(SpecializationBonusSaveData? data)
        => data is null
            ? EquipmentBonusData.None
            : new EquipmentBonusData(data.AttackBonus, data.DefenseBonus, data.HpBonus);

    private static CursedRingSaveData? ToCursedRingSaveData(CursedRingData? data)
    {
        if (data is null) return null;

        return new CursedRingSaveData
        {
            PredecessorName = data.PredecessorName,
            PredecessorLevel = data.PredecessorLevel,
            PredecessorProficiency = data.PredecessorProficiency,
            InheritedTrait = data.InheritedTrait,
            Origin = data.Origin,
            Generation = data.Generation,
            AttackBonus = data.AttackBonus,
            DefenseBonus = data.DefenseBonus,
            MaxHpBonus = data.MaxHpBonus,
            ProficiencyBonus = data.ProficiencyBonus,
            ExpGainBonusPercent = data.ExpGainBonusPercent,
            BaseRecoveryPenalty = data.BaseRecoveryPenalty,
            CombatCurseRecoil = data.CombatCurseRecoil,
            CurseRemovalCost = data.CurseRemovalCost,
            IsCurseBound = data.IsCurseBound,
        };
    }

    private static CursedRingData? FromCursedRingSaveData(CursedRingSaveData? data)
    {
        if (data is null) return null;

        return new CursedRingData(
            PredecessorName: data.PredecessorName,
            PredecessorLevel: data.PredecessorLevel,
            PredecessorProficiency: data.PredecessorProficiency,
            InheritedTrait: data.InheritedTrait,
            Origin: data.Origin,
            Generation: data.Generation,
            AttackBonus: data.AttackBonus,
            DefenseBonus: data.DefenseBonus,
            MaxHpBonus: data.MaxHpBonus,
            ProficiencyBonus: data.ProficiencyBonus,
            ExpGainBonusPercent: data.ExpGainBonusPercent,
            BaseRecoveryPenalty: data.BaseRecoveryPenalty,
            CombatCurseRecoil: data.CombatCurseRecoil,
            CurseRemovalCost: data.CurseRemovalCost,
            IsCurseBound: data.IsCurseBound);
    }
}
