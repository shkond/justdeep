using System;
using System.Diagnostics;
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
        var expedition = new ExpeditionPanelViewModel(_store, this);
        var combat = new CombatPanelViewModel(_store, this);
        var shop = new ShopPanelViewModel(_store, this);
        var basePanel = new BasePanelViewModel(_store, this);
        var gameLog = new GameLogPanelViewModel(_store, this);

        Shell.AddPanel(playerInfo, "Nav");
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
    /// Project the current GameEngine into UiState and push to store.
    /// The store's record-equality check ensures subscribers are only
    /// notified when something actually changed (no manual diff fields needed).
    /// </summary>
    private void SyncUiState()
    {
        _store.Update(UiStateProjection.FromEngine(_engine));
    }
}
