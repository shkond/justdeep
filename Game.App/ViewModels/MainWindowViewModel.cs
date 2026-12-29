using System;
using System.Diagnostics;
using Avalonia.Threading;
using Game.Core;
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
        var basePanel = new BasePanelViewModel(_store, this);
        var gameLog = new GameLogPanelViewModel(_store, this);

        Shell.AddPanel(playerInfo, "Nav");
        Shell.AddPanel(mainMenu, "Workspace");
        Shell.AddPanel(expedition, "Workspace");
        Shell.AddPanel(combat, "Workspace");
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
