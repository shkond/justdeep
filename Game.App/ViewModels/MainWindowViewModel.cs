using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using Avalonia.Threading;
using Game.Core;
using Game.Core.Base;
using Game.Core.Items;
using Game.Core.Save;
using Game.Core.States;
using Game.App.Panels;
using Game.App.Services;

namespace Game.App.ViewModels;

public partial class MainWindowViewModel : ViewModelBase, IGameCommands
{
    private static readonly string[] StubPartyNames = ["Adventurer1"];

    private readonly ISaveStorage? _saveStorage;
    private readonly GameEngine _engine;
    private readonly DispatcherTimer _tickTimer;
    private readonly Stopwatch _stopwatch;
    private readonly UiStateStore _store;
    private bool _hasSaveData;

    /// <summary>The UI Shell that manages panel layout.</summary>
    public UiShellViewModel Shell { get; }

    public MainWindowViewModel()
        : this(CreateDefaultSaveStorage())
    {
    }

    public MainWindowViewModel(ISaveStorage? saveStorage)
    {
        _saveStorage = saveStorage;
        _engine = new GameEngine(_saveStorage);
        _engine.GameSaved += OnEngineGameSaved;
        _hasSaveData = _saveStorage?.Exists() ?? false;

        _store = new UiStateStore();
        Shell = new UiShellViewModel();

        // Create panels — all subscribe to the store
        var mainMenu = new MainMenuPanelViewModel(_store, this);
        var playerInfo = new PlayerInfoPanelViewModel(_store, this);
        var expedition = new ExpeditionPanelViewModel(_store, this);
        var automation = new AutomationPanelViewModel(_store, this);
        var combat = new CombatPanelViewModel(_store, this);
        var shop = new ShopPanelViewModel(_store, this);
        var basePanel = new BasePanelViewModel(_store, this);
        var gameLog = new GameLogPanelViewModel(_store, this);

        Shell.AddPanel(playerInfo, "Nav");
        Shell.AddPanel(automation, "Nav");
        Shell.AddPanel(mainMenu, "Workspace");
        Shell.AddPanel(expedition, "Workspace");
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

        SyncUiState();
    }

    private static ISaveStorage CreateDefaultSaveStorage()
    {
        var savePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "JustDeep",
            "save.json");
        return new JsonFileSaveStorage(savePath);
    }

    private void OnEngineGameSaved()
    {
        _hasSaveData = true;
    }

    // ══════════════════════════════════════════════
    //  IGameCommands implementation
    // ══════════════════════════════════════════════

    public void StartGame()
    {
        _engine.StartNewGame(StubPartyNames, startInBase: true);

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

    public void SetStartFloor(int floor)
    {
        _engine.SetStartFloor(floor);
        SyncUiState();
    }

    public void Retreat()
    {
        _engine.RequestRetreat();
        SyncUiState();
    }

    public void EquipItem(Guid playerId, string definitionId)
    {
        _engine.EquipItem(playerId, definitionId);
        SyncUiState();
    }

    public void EquipItemInstance(Guid playerId, Guid instanceId)
    {
        _engine.EquipItemInstance(playerId, instanceId);
        SyncUiState();
    }

    public void UnequipItem(Guid playerId, EquipmentSlot slot)
    {
        _engine.UnequipItem(playerId, slot);
        SyncUiState();
    }

    public void PurifyCursedRing(Guid playerId)
    {
        _engine.PurifyCursedRing(playerId);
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

    public void SetCraftingPolicy(
        Game.Core.Crafting.CraftingPolicy policy,
        Game.Core.Crafting.CraftingSpecialization specialization = Game.Core.Crafting.CraftingSpecialization.Auto)
    {
        _engine.SetCraftingPolicy(policy, specialization);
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

    public void RetireAdventurer(Guid playerId)
    {
        _engine.RetireAdventurer(playerId);
        SyncUiState();
    }

    public void PerformImmortalityRitual(Guid playerId)
    {
        _engine.PerformImmortalityRitual(playerId);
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

    public void SaveGame()
    {
        if (_engine.Session.CurrentStateId is GameState.MainMenu or GameState.GameOver)
            return;

        try
        {
            if (_engine.SaveGame())
            {
                _hasSaveData = true;
                _engine.Session.AddToLog("セーブしました。");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _engine.Session.AddToLog($"セーブに失敗しました: {ex.Message}");
        }

        SyncUiState();
    }

    public void LoadGame()
    {
        try
        {
            if (_engine.LoadGame())
            {
                _hasSaveData = true;
                _engine.Session.AddToLog("セーブデータをロードしました。");

                if (_engine.Session.CurrentStateId is not (GameState.MainMenu or GameState.GameOver or GameState.Victory))
                {
                    _stopwatch.Restart();
                    _tickTimer.Start();
                }
                else
                {
                    _tickTimer.Stop();
                    _stopwatch.Stop();
                }
            }
            else
            {
                _hasSaveData = false;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or ArgumentException)
        {
            _engine.Session.AddToLog($"セーブデータの読み込みに失敗しました: {ex.Message}");
        }

        SyncUiState();
    }

    public void SetRetreatHpThreshold(double threshold)
    {
        _engine.SetRetreatHpThreshold(threshold);
        SyncUiState();
    }

    public void SetAutoReturnEnabled(bool enabled)
    {
        _engine.SetAutoReturnEnabled(enabled);
        SyncUiState();
    }

    public void SetAutoReexpeditionEnabled(bool enabled)
    {
        _engine.SetAutoReexpeditionEnabled(enabled);
        SyncUiState();
    }

    public void SetTargetFloorRetreat(bool enabled, int? targetFloor = null)
    {
        _engine.SetTargetFloorRetreat(enabled, targetFloor);
        SyncUiState();
    }

    public void SetAutoPotion(bool enabled, double? hpThreshold = null)
    {
        _engine.SetAutoPotion(enabled, hpThreshold);
        SyncUiState();
    }

    public void SetLootQualityFilter(bool enabled, ItemQuality? minimumQuality = null)
    {
        _engine.SetLootQualityFilter(enabled, minimumQuality);
        SyncUiState();
    }

    public void SetAutoLeaveShopEnabled(bool enabled)
    {
        _engine.SetAutoLeaveShopEnabled(enabled);
        SyncUiState();
    }

    public void SetAutoSell(bool enabled, ItemQuality? maxQuality = null)
    {
        _engine.SetAutoSell(enabled, maxQuality);
        SyncUiState();
    }

    public void SetAutoRestockPotion(bool enabled, int? targetCount = null)
    {
        _engine.SetAutoRestockPotion(enabled, targetCount);
        SyncUiState();
    }

    public void SetRequirePotionRestockForReexpedition(bool enabled)
    {
        _engine.SetRequirePotionRestockForReexpedition(enabled);
        SyncUiState();
    }

    public void SetAutoSelectStartFloorEnabled(bool enabled)
    {
        _engine.SetAutoSelectStartFloorEnabled(enabled);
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
    /// Project the current GameEngine into UiState and push to store.
    /// The store's record-equality check ensures subscribers are only
    /// notified when something actually changed (no manual diff fields needed).
    /// </summary>
    private void SyncUiState()
    {
        _store.Update(UiStateProjection.FromEngine(_engine, _hasSaveData));
    }
}
