using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Avalonia.Threading;
using Game.Core;
using Game.Core.Base;
using Game.Core.Items;
using Game.App.Panels;

namespace Game.App.ViewModels;

public partial class MainWindowViewModel : ViewModelBase, IGameCommands
{
    private static readonly string[] StubPartyNames = ["Adventurer1"];

    private readonly GameEngine _engine;
    private readonly DispatcherTimer _tickTimer;
    private readonly Stopwatch _stopwatch;
    private readonly UiStateStore _store;

    /// <summary>The UI Shell that manages panel layout.</summary>
    public UiShellViewModel Shell { get; }

    public MainWindowViewModel()
    {
        _engine = new GameEngine();
        _store = new UiStateStore();
        Shell = new UiShellViewModel();

        // Create panels — all subscribe to the store
        var mainMenu = new MainMenuPanelViewModel(_store, this);
        var playerInfo = new PlayerInfoPanelViewModel(_store, this);
        var combat = new CombatPanelViewModel(_store, this);
        var shop = new ShopPanelViewModel(_store, this);
        var basePanel = new BasePanelViewModel(_store, this);
        var gameLog = new GameLogPanelViewModel(_store, this);

        Shell.AddPanel(playerInfo, "Nav");
        Shell.AddPanel(mainMenu, "Workspace");
        Shell.AddPanel(combat, "Workspace");
        Shell.AddPanel(shop, "Workspace");
        Shell.AddPanel(basePanel, "Workspace");
        Shell.AddPanel(gameLog, "Bottom");

        _stopwatch = new Stopwatch();

        // ~60fps timer (16ms interval)
        _tickTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(16)
        };
        _tickTimer.Tick += OnTick;
    }

    // ══════════════════════════════════════════════
    //  IGameCommands implementation
    // ══════════════════════════════════════════════

    public void StartGame()
    {
        _engine.StartNewGame(StubPartyNames);

        _stopwatch.Restart();
        _tickTimer.Start();

        SyncUiState();
    }

    public void UsePotion(Guid playerId)
    {
        _engine.UsePotion(playerId);
        SyncUiState();
    }

    public void LaunchExpedition()
    {
        _engine.LaunchExpedition();
        SyncUiState();
    }

    public void EquipItem(Guid playerId, string definitionId)
    {
        _engine.EquipItem(playerId, definitionId);
        SyncUiState();
    }

    public void UnequipItem(Guid playerId, EquipmentSlot slot)
    {
        _engine.UnequipItem(playerId, slot);
        SyncUiState();
    }

    public void BuyShopItem(string definitionId, int quantity = 1)
    {
        _engine.BuyShopItem(definitionId, quantity);
        SyncUiState();
    }

    public void LeaveShop()
    {
        _engine.LeaveShop();
        SyncUiState();
    }

    public void CraftItem(string recipeId)
    {
        _engine.CraftItem(recipeId);
        SyncUiState();
    }

    public void EnhanceEquippedItem(Guid playerId, EquipmentSlot slot)
    {
        _engine.EnhanceEquippedItem(playerId, slot);
        SyncUiState();
    }

    public void HireMember(string name)
    {
        _engine.HireMember(name);
        SyncUiState();
    }

    public void AddToParty(Guid reservePlayerId)
    {
        _engine.AddToParty(reservePlayerId);
        SyncUiState();
    }

    public void RemoveFromParty(Guid partyPlayerId)
    {
        _engine.RemoveFromParty(partyPlayerId);
        SyncUiState();
    }

    public void SwapPartyMember(Guid partyPlayerId, Guid reservePlayerId)
    {
        _engine.SwapPartyMember(partyPlayerId, reservePlayerId);
        SyncUiState();
    }

    public void UpgradeFacility(FacilityType facilityType)
    {
        _engine.UpgradeFacility(facilityType);
        SyncUiState();
    }

    public void SetAutoRelaunchInBase(bool enabled)
    {
        _engine.SetAutoRelaunchInBase(enabled);
        SyncUiState();
    }

    // ══════════════════════════════════════════════
    //  Tick loop — sync state to store
    // ══════════════════════════════════════════════

    private void OnTick(object? sender, EventArgs e)
    {
        double dt = _stopwatch.Elapsed.TotalSeconds;
        _stopwatch.Restart();

        _engine.Tick(dt);

        SyncUiState();

        // Handle terminal states
        if (_engine.Session.CurrentStateId == GameState.GameOver)
        {
            _tickTimer.Stop();
            _stopwatch.Stop();
        }
    }

    /// <summary>
    /// Project the current GameSession into UiState and push to store.
    /// The store's record-equality check ensures subscribers are only
    /// notified when something actually changed (no manual diff fields needed).
    /// </summary>
    private void SyncUiState()
    {
        var s = _engine.Session;
        var e = s.CurrentEnemy;
        var registry = _engine.ItemRegistry;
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

        var craftingRecipes = _engine.CraftingRegistry.GetAll()
            .Select(recipe =>
            {
                var outputDef = registry.Get(recipe.OutputDefinitionId);
                var hasIngredients = recipe.Ingredients.All(
                    ing => _engine.GetAvailableBaseItemCount(ing.DefinitionId) >= ing.Quantity);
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

        var ironOreCount = _engine.GetAvailableBaseItemCount(BaseFacilities.UpgradeMaterialId);
        var potionCount = _engine.GetAvailableBaseItemCount("healing_potion");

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

        _store.Update(new UiState(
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
            AutoRelaunchInBase: s.AutoRelaunchInBase
        ));
    }

    private static PlayerSnapshot ProjectPlayer(Player p, ItemRegistry registry)
    {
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
            WeaponUpgradeLevel: weaponItem?.UpgradeLevel ?? 0);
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
}
