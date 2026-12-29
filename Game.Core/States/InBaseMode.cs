using Game.Core.Save;

namespace Game.Core.States;

/// <summary>
/// Base mode — player is resting at base, recovering HP over time.
/// </summary>
public class InBaseMode : IGameMode
{
    public GameState ModeId => GameState.InBase;
    public double ActionInterval => 0.5;  // 0.5s tick for smooth recovery
    public double ActionTimer { get; set; }

    /// <summary>Accumulated recovery time at base.</summary>
    public double RecoveryTimer { get; set; }

    /// <summary>Whether HP has fully recovered.</summary>
    public bool IsFullyRecovered { get; set; }

    public void Enter(GameSession session, GameEngine engine)
    {
        ActionTimer = 0;
        RecoveryTimer = 0;
        session.CurrentEnemy = null;
        session.RoomsExplored = 0;
        engine.SettleExpeditionLoot();
        IsFullyRecovered = session.Party.IsFullyHealed;
        session.AddToLog(IsFullyRecovered
            ? "拠点に到着。遠征の準備が整っている。"
            : "拠点に到着。休息を開始する。");
    }

    public void ExecuteAction(GameSession session, GameEngine engine)
    {
        RecoveryTimer += ActionInterval;

        if (session.Party.NeedsRecovery)
        {
            foreach (var player in session.Party.Members)
            {
                if (player.CurrentHp >= player.MaxHp) continue;
                int healAmount = Math.Max(1, player.MaxHp / 20);
                player.Heal(healAmount);
                session.AddToLog($"休息中… {player.Name} HP {healAmount} 回復（HP: {player.CurrentHp}/{player.MaxHp}）");
            }
        }
        else if (!IsFullyRecovered)
        {
            IsFullyRecovered = true;
            session.AddToLog("HP全回復。再遠征を自動開始する。");
            engine.LaunchExpedition();
        }
    }

    public void Exit(GameSession session, GameEngine engine) { }

    public ModeStateData ToSaveData() => new InBaseModeData
    {
        ActionTimer = ActionTimer,
        RecoveryTimer = RecoveryTimer
    };
}
