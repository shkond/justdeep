using Game.Core.Automation;
using Game.Core.Immortality;
using Game.Core.Save;

namespace Game.Core.States;

/// <summary>
/// Base mode — player is resting at base, recovering HP over time.
/// </summary>
public class InBaseMode : IGameMode
{
    internal bool LoggedStandby { get; set; }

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
        LoggedStandby = false;
        session.CurrentEnemy = null;
        session.RoomsExplored = 0;
        engine.SettleExpeditionLoot();
        engine.ApplyBaseAutomationRules();
        IsFullyRecovered = session.Party.IsFullyHealed;
        session.AddToLog(IsFullyRecovered
            ? "拠点に到着。遠征の準備が整っている。"
            : "拠点に到着。休息を開始する。");
    }

    public void ExecuteAction(GameSession session, GameEngine engine)
    {
        RecoveryTimer += ActionInterval;
        engine.ApplyBaseAutomationRules();

        if (session.Party.NeedsRecovery)
        {
            LoggedStandby = false;
            foreach (var player in session.Party.Members)
            {
                if (player.CurrentHp >= player.TotalMaxHp) continue;
                int baseHeal = Math.Max(1, player.TotalMaxHp / 20) + session.Facilities.RecoveryHpBonusPerTick;
                baseHeal = ImmortalityRules.ApplyRecoveryPenalty(player, baseHeal);
                int healAmount = Math.Max(1, baseHeal - player.CursedRecoveryPenalty);
                player.Heal(healAmount);
                session.AddToLog($"休息中… {player.Name} HP {healAmount} 回復（HP: {player.CurrentHp}/{player.TotalMaxHp}）");
            }
        }
        else
        {
            bool justRecovered = !IsFullyRecovered;
            IsFullyRecovered = true;

            int ownedPotions = engine.GetAvailableBaseItemCount(AutomationRuleEvaluator.HealingPotionId);
            var decision = AutomationRuleEvaluator.EvaluateAutoReexpedition(
                session,
                engine.Automation,
                ownedPotions);

            if (decision.ShouldLaunch)
            {
                LoggedStandby = false;
                session.AddToLog(justRecovered
                    ? "HP全回復。再遠征を自動開始する。"
                    : "拠点準備完了。再遠征を自動開始する。");
                engine.LaunchExpedition();
            }
            else if (decision.WaitingForRestock)
            {
                if (!LoggedStandby)
                {
                    LoggedStandby = true;
                    session.AddToLog($"HP全回復。ポーション補充未完了（{decision.OwnedPotions}/{decision.RequiredPotions}）のため自動再遠征を待機中。");
                }
            }
            else if (justRecovered && !LoggedStandby)
            {
                LoggedStandby = true;
                session.AddToLog("HP全回復。出撃待機中。");
            }
        }
    }

    public void Exit(GameSession session, GameEngine engine) { }

    public ModeStateData ToSaveData() => new InBaseModeData
    {
        ActionTimer = ActionTimer,
        RecoveryTimer = RecoveryTimer,
        IsFullyRecovered = IsFullyRecovered,
        LoggedStandby = LoggedStandby
    };
}
