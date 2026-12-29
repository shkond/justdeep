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
    public GameSession Session { get; private set; }
    public IGameMode CurrentMode { get; private set; }
    public List<IGameComponent> Components { get; } = [];
    public XoshiroRng Rng { get; private set; }
    public ulong RunSeed { get; private set; }
    public ItemRegistry ItemRegistry { get; private set; }

    public GameEngine()
    {
        // Initialized to a stub session in MainMenu state
        Session = new GameSession(new Party([new Player("冒険者")]));
        Rng = new XoshiroRng(0);
        ItemRegistry = ItemRegistry.CreateDefault();
        CurrentMode = new InDungeonMode(); // Placeholder, not entered yet
    }

    // ══════════════════════════════════════════════
    //  Public API
    // ══════════════════════════════════════════════

    public const double InventoryRetreatThreshold = 0.9;

    /// <summary>
    /// Start a new game run. Optionally specify a seed for reproducibility.
    /// </summary>
    public void StartNewGame(IEnumerable<string> playerNames, ulong? seed = null, bool startInBase = false)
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

        if (startInBase)
        {
            Session = new GameSession(party)
            {
                CurrentStateId = GameState.InBase,
                ExpeditionCount = 0
            };

            Session.AddToLog($"{party.Members[0].Name}の冒険が始まった！");
            Session.AddToLog("拠点で遠征の準備を整えよう。");

            var startMode = new InBaseMode();
            CurrentMode = startMode;
            startMode.Enter(Session, this);
        }
        else
        {
            Session = new GameSession(party)
            {
                CurrentStateId = GameState.InDungeon,
                ExpeditionCount = 1
            };

            Session.AddToLog($"{party.Members[0].Name}の冒険が始まった！");
            Session.AddToLog($"ダンジョン 第{Session.CurrentFloor}階に入った。");

            var startMode = new InDungeonMode();
            CurrentMode = startMode;
            startMode.Enter(Session, this);
        }
    }

    /// <summary>
    /// Main loop entry point. Called every frame (~60fps).
    /// Accumulates dt and fires mode actions when interval is reached.
    /// </summary>
    public void Tick(double dt)
    {
        if (dt <= 0 || double.IsNaN(dt)) return;

        // Don't tick in terminal/menu states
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
    /// Returns the reason the party should automatically retreat, or null if continuing is safe.
    /// </summary>
    public string? GetAutoRetreatReason(bool includeInventoryCheck = true)
    {
        if (Session.Party.ShouldRetreat)
            return "HP危険";

        if (includeInventoryCheck && Session.Party.IsInventoryFull(ItemRegistry, InventoryRetreatThreshold))
            return "インベントリ満杯";

        return null;
    }

    /// <summary>
    /// Manually trigger a retreat to base from dungeon exploration or combat.
    /// </summary>
    public bool RequestRetreat()
    {
        if (Session.CurrentStateId is not (GameState.InDungeon or GameState.InCombat))
            return false;

        if (Session.CurrentStateId == GameState.InCombat)
        {
            Session.CurrentEnemy = null;
            Session.AddToLog("手動撤退を指示！ 戦闘を離脱して帰還を開始する！");
        }
        else
        {
            Session.AddToLog("手動撤退を指示！ 探索を切り上げて帰還を開始する！");
        }

        TransitionTo(new ReturningMode(Session.CurrentFloor));
        return true;
    }

    /// <summary>
    /// Move all carried party items and shared loot into the base stash.
    /// Returns the total quantity of items moved.
    /// </summary>
    public int SettleExpeditionLoot()
    {
        var stash = Session.GetSharedInventory(InventoryKind.Stash);
        var movedByItem = new Dictionary<string, int>();
        int totalMoved = 0;

        void MoveAllFrom(InventoryContainer source)
        {
            var grouped = source.Entries
                .GroupBy(e => e.DefinitionId)
                .Select(g => (DefinitionId: g.Key, Quantity: g.Sum(e => e.Quantity)))
                .ToList();

            foreach (var (defId, qty) in grouped)
            {
                if (qty <= 0) continue;

                var result = InventoryService.MoveItem(source, stash, defId, qty, ItemRegistry);
                if (result.Success)
                {
                    movedByItem[defId] = movedByItem.GetValueOrDefault(defId) + qty;
                    totalMoved += qty;
                }
            }
        }

        foreach (var member in Session.Party.Members)
        {
            MoveAllFrom(member.PersonalInventory);
        }

        if (Session.SharedInventories.TryGetValue(InventoryKind.Loot, out var lootContainer))
        {
            MoveAllFrom(lootContainer);
        }

        if (totalMoved > 0)
        {
            var details = string.Join("、", movedByItem.Select(kv =>
                $"{ItemRegistry.Get(kv.Key)?.Name ?? kv.Key} x{kv.Value}"));
            Session.LastSettlementSummary = details;
            Session.AddToLog($"戦利品を倉庫へ精算した: {details}");
        }
        else
        {
            Session.LastSettlementSummary = "";
        }

        return totalMoved;
    }

    /// <summary>
    /// Launch a new expedition from base. Only valid in InBase state.
    /// </summary>
    public void LaunchExpedition()
    {
        if (Session.CurrentStateId != GameState.InBase) return;
        Session.RoomsExplored = 0;
        Session.CurrentEnemy = null;
        Session.ExpeditionCount++;
        Session.AddToLog($"第{Session.CurrentFloor}階への遠征（第{Session.ExpeditionCount}回）を開始！");
        TransitionTo(new InDungeonMode());
    }

    // ══════════════════════════════════════════════
    //  Save / Load (DTO conversion only — no I/O)
    // ══════════════════════════════════════════════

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
            AutomationState = new AutomationStateData()  // Stub
        };
    }

    /// <summary>
    /// Restore engine state from save data.
    /// </summary>
    public void LoadSaveData(GameSaveData data)
    {
        RunSeed = data.RunSeed;
        Rng = XoshiroRng.FromState(data.RngState);
        Session = GameSession.FromSnapshot(data.SessionState);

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
        var mode = new InCombatMode
        {
            ActionTimer = data.ActionTimer,
            TurnCount = data.TurnCount
        };

        if (data.CurrentEnemy != null)
        {
            Session.CurrentEnemy = Enemy.FromSaveData(data.CurrentEnemy);
        }

        return mode;
    }

    private static ReturningMode RestoreReturningMode(ReturningModeData data)
    {
        return new ReturningMode(data.RemainingTime)
        {
            ActionTimer = data.ActionTimer
        };
    }

    private static InBaseMode RestoreInBaseMode(InBaseModeData data)
    {
        return new InBaseMode
        {
            ActionTimer = data.ActionTimer,
            RecoveryTimer = data.RecoveryTimer
        };
    }
}
