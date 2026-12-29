using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Game.Core;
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
        var automation = new AutomationPanelViewModel(_store, this);
        var combat = new CombatPanelViewModel(_store, this);
        var basePanel = new BasePanelViewModel(_store, this);
        var gameLog = new GameLogPanelViewModel(_store, this);

        Shell.AddPanel(playerInfo, "Nav");
        Shell.AddPanel(automation, "Nav");
        Shell.AddPanel(mainMenu, "Workspace");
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
        _engine.StartNewGame(StubPartyNames);

        _stopwatch.Restart();
        _tickTimer.Start();

        SyncUiState();
    }

    public void UsePotion(Guid playerId)
    {
        _engine.UsePotion(playerId);
        // State change will be picked up on next tick via SyncUiState
    }

    public void LaunchExpedition()
    {
        _engine.LaunchExpedition();
        // State change will be picked up on next tick via SyncUiState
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
        var players = s.Party.Members
            .Select(p => new PlayerSnapshot(
                PlayerId: p.Id,
                Name: p.Name,
                Level: p.Level,
                CurrentHp: p.CurrentHp,
                MaxHp: p.MaxHp,
                Attack: p.Attack,
                Defense: p.Defense,
                Experience: p.Experience,
                Gold: p.Gold))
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
            GameLog: s.GameLog,
            RetreatHpThreshold: _engine.Automation.RetreatHpThreshold,
            AutoReturnEnabled: _engine.Automation.AutoReturnEnabled,
            AutoReexpeditionEnabled: _engine.Automation.AutoReexpeditionEnabled,
            HasSaveData: _hasSaveData
        ));
    }
}
