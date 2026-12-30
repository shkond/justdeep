using Game.Core.Automation;
using Game.Core.Save;
using Game.Core.Shop;
using Game.Core.States;

namespace Game.Core;

public partial class GameEngine
{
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
        if (CurrentMode is ShoppingMode shoppingMode)
        {
            shoppingMode.SyncSnapshot(Session);
        }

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
            AutomationState = Automation.ToSaveData()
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
        Session = GameSession.FromSnapshot(data.SessionState, ItemRegistry);

        Automation = AutomationSettings.FromSaveData(data.AutomationState);

        // Restore mode from polymorphic DTO
        CurrentMode = data.ModeState switch
        {
            InCombatModeData combat => RestoreCombatMode(combat),
            ShoppingModeData shopping => RestoreShoppingMode(shopping),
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

    private ShoppingMode RestoreShoppingMode(ShoppingModeData data)
    {
        Session.CurrentShopStock = data.Stock
            .Select(s => new ShopStockItem(s.DefinitionId, s.Price, s.Stock))
            .ToList();

        return new ShoppingMode(Session.CurrentShopStock) { ActionTimer = data.ActionTimer };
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
            IsFullyRecovered = data.IsFullyRecovered ?? Session.Party.IsFullyHealed,
            LoggedStandby = data.LoggedStandby
        };
    }
}
