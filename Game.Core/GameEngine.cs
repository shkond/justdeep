using Game.Core.Items;
using Game.Core.Save;
using Game.Core.States;

namespace Game.Core;

/// <summary>
/// Game engine — owns progression logic, RNG, and mode transitions.
/// Replaces the old GameManager class.
/// </summary>
public class GameEngine
{
    private readonly ISaveStorage? _saveStorage;

    public GameSession Session { get; private set; }
    public IGameMode CurrentMode { get; private set; }
    public List<IGameComponent> Components { get; } = [];
    public XoshiroRng Rng { get; private set; }
    public ulong RunSeed { get; private set; }
    public ItemRegistry ItemRegistry { get; private set; }
    public AutomationStateData Automation { get; private set; } = new();

    public event Action? GameSaved;

    public GameEngine(ISaveStorage? saveStorage = null)
    {
        _saveStorage = saveStorage;
        // Initialized to a stub session in MainMenu state
        Session = new GameSession(new Party([new Player("冒険者")]));
        Rng = new XoshiroRng(0);
        ItemRegistry = ItemRegistry.CreateDefault();
        CurrentMode = new InDungeonMode(); // Placeholder, not entered yet
    }

    // ══════════════════════════════════════════════
    //  Public API
    // ══════════════════════════════════════════════

    /// <summary>
    /// Start a new game run. Optionally specify a seed for reproducibility.
    /// </summary>
    public void StartNewGame(IEnumerable<string> playerNames, ulong? seed = null)
    {
        var names = playerNames
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Select(n => n.Trim())
            .ToList();

        if (names.Count == 0)
        {
            throw new ArgumentException("At least one player name is required.", nameof(playerNames));
        }

        RunSeed = seed ?? (ulong)DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        Rng = new XoshiroRng(RunSeed);
        ItemRegistry = ItemRegistry.CreateDefault();

        var party = new Party(names.Select(name => new Player(name)));

        Session = new GameSession(party)
        {
            CurrentStateId = GameState.InDungeon
        };

        Session.AddToLog($"{party.Members[0].Name}の冒険が始まった！");
        Session.AddToLog($"ダンジョン 第{Session.CurrentFloor}階に入った。");

        var startMode = new InDungeonMode();
        CurrentMode = startMode;
        startMode.Enter(Session, this);
    }

    /// <summary>
    /// Main loop entry point. Called every frame (~60fps).
    /// Accumulates dt and fires mode actions when interval is reached.
    /// </summary>
    public void Tick(double dt)
    {
        // Don't tick in terminal/menu states
        var stateId = CurrentMode.ModeId;
        if (Session.CurrentStateId == GameState.MainMenu
            || Session.CurrentStateId == GameState.GameOver
            || Session.CurrentStateId == GameState.Victory)
        {
            return;
        }

        // Tick parallel components
        foreach (var component in Components)
        {
            if (component.IsActive)
                component.Tick(dt, Session, this);
        }

        // Tick the current exclusive mode
        CurrentMode.ActionTimer += dt;
        if (CurrentMode.ActionTimer >= CurrentMode.ActionInterval)
        {
            CurrentMode.ActionTimer -= CurrentMode.ActionInterval;
            CurrentMode.ExecuteAction(Session, this);
        }
    }

    /// <summary>
    /// Transition to a new exclusive mode.
    /// </summary>
    public void TransitionTo(IGameMode newMode)
    {
        CurrentMode.Exit(Session, this);
        CurrentMode = newMode;
        Session.CurrentStateId = newMode.ModeId;
        newMode.Enter(Session, this);

        if (newMode.ModeId == GameState.InBase)
        {
            TryAutoSave();
        }
    }

    /// <summary>
    /// Evaluate whether the party should retreat based on current automation settings.
    /// </summary>
    public bool ShouldRetreat()
    {
        if (!Automation.AutoReturnEnabled)
            return false;

        double threshold = Math.Clamp(Automation.RetreatHpThreshold, 0.0, 1.0);
        return Session.Party.ShouldRetreatAt(threshold);
    }

    public void SetRetreatHpThreshold(double threshold)
    {
        Automation.RetreatHpThreshold = Math.Clamp(threshold, 0.0, 1.0);
    }

    public void SetAutoReturnEnabled(bool enabled)
    {
        Automation.AutoReturnEnabled = enabled;
    }

    public void SetAutoReexpeditionEnabled(bool enabled)
    {
        Automation.AutoReexpeditionEnabled = enabled;
    }

    public void UpdateAutomation(
        double retreatHpThreshold,
        bool autoReturnEnabled,
        bool autoReexpeditionEnabled = true)
    {
        Automation.RetreatHpThreshold = Math.Clamp(retreatHpThreshold, 0.0, 1.0);
        Automation.AutoReturnEnabled = autoReturnEnabled;
        Automation.AutoReexpeditionEnabled = autoReexpeditionEnabled;
    }

    /// <summary>
    /// Use a potion (player action, available in any active state).
    /// </summary>
    public void UsePotion(Guid playerId)
    {
        var player = Session.Party.FindById(playerId);
        if (player is null)
        {
            Session.AddToLog("対象の冒険者が見つかりません。ポーション使用に失敗した。");
            return;
        }

        int potionCost = 30;
        if (player.SpendGold(potionCost))
        {
            int healAmount = 50;
            player.Heal(healAmount);
            Session.AddToLog($"{player.Name}はポーションを使用！ HP {healAmount} 回復！（-{potionCost} ゴールド）");
        }
        else
        {
            Session.AddToLog($"{player.Name}のゴールドが足りません！");
        }
    }

    /// <summary>
    /// Launch a new expedition from base. Only valid in InBase state.
    /// </summary>
    public void LaunchExpedition()
    {
        if (Session.CurrentStateId != GameState.InBase) return;
        Session.RoomsExplored = 0;
        Session.AddToLog($"第{Session.CurrentFloor}階への遠征を開始！");
        TransitionTo(new InDungeonMode());
    }

    // ══════════════════════════════════════════════
    //  Save / Load (DTO conversion + optional ISaveStorage)
    // ══════════════════════════════════════════════

    /// <summary>Whether save data exists in the configured storage.</summary>
    public bool HasSaveData() => _saveStorage?.Exists() ?? false;

    /// <summary>Persist current game state to the configured storage.</summary>
    public bool SaveGame()
    {
        if (_saveStorage is null)
            return false;

        _saveStorage.Save(CreateSaveData());
        GameSaved?.Invoke();
        return true;
    }

    /// <summary>Load game state from the configured storage.</summary>
    public bool LoadGame()
    {
        if (_saveStorage is null)
            return false;

        var data = _saveStorage.Load();
        if (data is null)
            return false;

        LoadSaveData(data);
        return true;
    }

    private void TryAutoSave()
    {
        if (_saveStorage is null)
            return;

        try
        {
            SaveGame();
            Session.AddToLog("拠点到着時にオートセーブしました。");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Session.AddToLog($"オートセーブに失敗しました: {ex.Message}");
        }
    }

    /// <summary>
    /// Create a full save snapshot.
    /// </summary>
    public GameSaveData CreateSaveData()
    {
        return new GameSaveData
        {
            SaveFormatVersion = 2,
            RunSeed = RunSeed,
            RngState = Rng.GetState(),
            SessionState = Session.ToSnapshot(),
            ModeState = CurrentMode.ToSaveData(),
            ComponentStates = Components
                .Select(c => c.ToSaveData())
                .ToList(),
            AutomationState = new AutomationStateData
            {
                RetreatHpThreshold = Math.Clamp(Automation.RetreatHpThreshold, 0.0, 1.0),
                AutoReturnEnabled = Automation.AutoReturnEnabled,
                AutoReexpeditionEnabled = Automation.AutoReexpeditionEnabled,
                TaskQueue = new List<string>(Automation.TaskQueue)
            }
        };
    }

    /// <summary>
    /// Restore engine state from save data.
    /// </summary>
    public void LoadSaveData(GameSaveData data)
    {
        ArgumentNullException.ThrowIfNull(data);

        RunSeed = data.RunSeed;
        Rng = XoshiroRng.FromState(data.RngState);
        Session = GameSession.FromSnapshot(data.SessionState);

        var automation = data.AutomationState ?? new AutomationStateData();
        Automation = new AutomationStateData
        {
            RetreatHpThreshold = Math.Clamp(automation.RetreatHpThreshold, 0.0, 1.0),
            AutoReturnEnabled = automation.AutoReturnEnabled,
            AutoReexpeditionEnabled = automation.AutoReexpeditionEnabled,
            TaskQueue = new List<string>(automation.TaskQueue ?? [])
        };

        // Restore mode from polymorphic DTO
        CurrentMode = data.ModeState switch
        {
            InCombatModeData combat => RestoreCombatMode(combat),
            ReturningModeData returning => RestoreReturningMode(returning),
            InBaseModeData inBase => RestoreInBaseMode(inBase),
            InDungeonModeData dungeon => RestoreInDungeonMode(dungeon),
            _ => RestoreInDungeonMode(new InDungeonModeData())
        };

        Session.CurrentStateId = CurrentMode.ModeId;
    }

    // ── Restore helpers ──

    private static InDungeonMode RestoreInDungeonMode(InDungeonModeData data)
    {
        return new InDungeonMode { ActionTimer = data.ActionTimer };
    }

    private InCombatMode RestoreCombatMode(InCombatModeData data)
    {
        Enemy? enemy = data.CurrentEnemy is not null
            ? Enemy.FromSaveData(data.CurrentEnemy)
            : null;
        Session.CurrentEnemy = enemy;

        return new InCombatMode(enemy)
        {
            ActionTimer = data.ActionTimer,
            TurnCount = data.TurnCount
        };
    }

    private static ReturningMode RestoreReturningMode(ReturningModeData data)
    {
        return new ReturningMode(data.RemainingTime)
        {
            ActionTimer = data.ActionTimer
        };
    }

    private InBaseMode RestoreInBaseMode(InBaseModeData data)
    {
        return new InBaseMode
        {
            ActionTimer = data.ActionTimer,
            RecoveryTimer = data.RecoveryTimer,
            IsFullyRecovered = Session.Party.IsFullyHealed
        };
    }
}
