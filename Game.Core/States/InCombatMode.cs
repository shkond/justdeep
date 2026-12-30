using Game.Core.Automation;
using Game.Core.Items;
using Game.Core.Save;

namespace Game.Core.States;

/// <summary>
/// Combat mode — player and enemy exchange attacks each action tick.
/// </summary>
public class InCombatMode : IGameMode
{
    public GameState ModeId => GameState.InCombat;
    public double ActionInterval => 1.0;
    public double ActionTimer { get; set; }

    /// <summary>Number of combat turns elapsed.</summary>
    public int TurnCount { get; set; }

    /// <summary>Local reference to the current enemy for ToSaveData().</summary>
    private Enemy? _enemy;

    public InCombatMode(Enemy? enemy = null)
    {
        _enemy = enemy;
    }

    public void Enter(GameSession session, GameEngine engine)
    {
        ActionTimer = 0;
        TurnCount = 0;
        _enemy = session.CurrentEnemy;
    }

    public void ExecuteAction(GameSession session, GameEngine engine)
    {
        if (session.CurrentEnemy == null)
            return;

        TurnCount++;
        _enemy = session.CurrentEnemy;
        var enemy = session.CurrentEnemy;
        var combatants = session.Party.GetCombatants();

        if (combatants.Count == 0)
        {
            session.CurrentStateId = GameState.GameOver;
            session.AddToLog("パーティは全滅した...");
            session.CurrentEnemy = null;
            _enemy = null;
            return;
        }

        // Priority 1 (Expedition): use auto-potions before attacking if already below threshold
        AutomationRuleEvaluator.TryApplyAutoPotions(session, engine.Automation, engine.ItemRegistry);

        // Party attacks
        foreach (var combatant in combatants)
        {
            int effectiveAttack = combatant.TotalAttack + combatant.ProficiencyAttackBonus + session.Facilities.CombatAttackBonus;
            int damage = Math.Max(1, effectiveAttack - enemy.Defense);
            damage += engine.Rng.Next(-2, 3);
            damage = Math.Max(1, damage);

            enemy.TakeDamage(damage);
            session.AddToLog($"{combatant.Name}の攻撃！ {enemy.Name}に{damage}ダメージ！");

            if (combatant.CursedCombatRecoil > 0 && combatant.CurrentHp > 1)
            {
                int recoil = Math.Min(combatant.CursedCombatRecoil, combatant.CurrentHp - 1);
                combatant.CurrentHp -= recoil;
                session.AddToLog($"呪いの指輪が{combatant.Name}の精気を蝕む…（HP -{recoil}）");
            }

            if (!enemy.IsAlive)
            {
                HandleEnemyDefeated(session, engine);
                return;
            }
        }

        var incomingTarget = session.Party.SelectIncomingTarget(engine.Rng);

        // Enemy counterattack
        int effectiveDefense = incomingTarget.TotalDefense + session.Facilities.CombatDefenseBonus;
        int enemyDamage = Math.Max(1, enemy.Attack - effectiveDefense);
        enemyDamage += engine.Rng.Next(-2, 3);
        enemyDamage = Math.Max(1, enemyDamage);

        incomingTarget.TakeDamage(Math.Max(1, enemyDamage - session.Facilities.CombatDefenseBonus));
        session.AddToLog($"{enemy.Name}の攻撃！ {incomingTarget.Name}に{enemyDamage}ダメージ！");

        if (!incomingTarget.IsAlive && incomingTarget.TryImmortalRevive())
        {
            session.AddToLog($"不滅の加護が発動！ {incomingTarget.Name}は死の淵から蘇った！（HP: {incomingTarget.CurrentHp}/{incomingTarget.TotalMaxHp}・この遠征では加護消費）");
        }

        if (!incomingTarget.IsAlive)
        {
            bool gameOver = engine.HandleAdventurerDeathInCombat(incomingTarget);
            if (gameOver || session.CurrentStateId != GameState.InCombat)
            {
                session.CurrentEnemy = null;
                _enemy = null;
                return;
            }
        }

        if (session.Party.AllDown)
        {
            session.CurrentStateId = GameState.GameOver;
            session.AddToLog("パーティは力尽きた...");
            session.CurrentEnemy = null;
            _enemy = null;
            return;
        }

        // Priority 1 (Expedition): recover with potion before checking HP retreat
        AutomationRuleEvaluator.TryApplyAutoPotions(session, engine.Automation, engine.ItemRegistry);

        if (engine.ShouldRetreat())
        {
            session.AddToLog("HP危険！ 戦闘を離脱して撤退を開始する！");
            session.CurrentEnemy = null;
            _enemy = null;
            engine.TransitionTo(ReturningMode.CreateForSession(session));
        }
    }

    public void Exit(GameSession session, GameEngine engine)
    {
        _enemy = null;
    }

    public ModeStateData ToSaveData() => new InCombatModeData
    {
        ActionTimer = ActionTimer,
        TurnCount = TurnCount,
        CurrentEnemy = _enemy?.ToSaveData()
    };

    // ── Private ──

    private void HandleEnemyDefeated(GameSession session, GameEngine engine)
    {
        var enemy = session.CurrentEnemy!;
        bool isBoss = session.RoomsExplored > 0 && session.RoomsExplored % 5 == 0;

        session.AddToLog($"{enemy.Name}を倒した！");
        session.Party.DistributeExperience(enemy.ExpReward);
        session.Party.DistributeGold(enemy.GoldReward);
        session.Party.ForEachAlive(m => m.GainProficiency(isBoss ? 3 : 1));
        session.AddToLog($"経験値 {enemy.ExpReward} と ゴールド {enemy.GoldReward} を獲得！");

        string dropId;
        int dropQty;
        if (isBoss)
        {
            dropId = "iron_sword";
            dropQty = 1;
        }
        else
        {
            dropId = engine.Rng.Next(100) < 75 ? "iron_ore" : "healing_potion";
            dropQty = engine.Rng.Next(1, 3);
        }

        var dropDef = engine.ItemRegistry.Get(dropId);
        var dropQuality = ItemQualityHelper.SupportsQuality(dropDef)
            ? ItemQualityHelper.RollQuality(session.CurrentFloor, engine.Rng, isBoss)
            : ItemQuality.Normal;

        bool lootOverflowed = AutomationRuleEvaluator.CollectLootWithFilter(
            session,
            engine.Automation,
            engine.ItemRegistry,
            dropId,
            dropQty,
            dropQuality,
            out int added,
            out bool rejectedByFilter);
        string dropName = ItemQualityHelper.FormatName(dropDef?.Name ?? dropId, dropQuality);
        if (rejectedByFilter)
        {
            session.AddToLog($"品質フィルタにより戦利品 {dropName} x{dropQty} を拾わなかった。");
        }
        else if (added > 0 && lootOverflowed)
        {
            session.AddToLog($"戦利品を獲得: {dropName} x{added}（一部持ちきれず）");
        }
        else if (added > 0)
        {
            session.AddToLog($"戦利品を獲得: {dropName} x{added}");
        }
        else if (lootOverflowed)
        {
            session.AddToLog($"戦利品 {dropName} x{dropQty} は持ちきれなかった！");
        }

        if (isBoss) // Boss defeated
        {
            // Victory 状態は現状維持とし、深層進行はエンドレス（階層上限なし）で継続する方針。
            session.CurrentFloor++;
            session.RoomsExplored = 0;
            bool isNewRecord = session.RecordFloorReached(session.CurrentFloor);
            session.AddToLog($"ダンジョン 第{session.CurrentFloor}階に進んだ！");
            if (isNewRecord)
            {
                session.AddToLog($"最深到達階層を更新！ 第{session.DeepestFloorReached}階に到達！");
                if (Dungeon.DungeonProgression.IsCheckpointFloor(session.CurrentFloor))
                {
                    session.AddToLog($"新たな出発階層【第{session.CurrentFloor}階】が解放された！");
                }
            }
        }

        session.CurrentEnemy = null;
        _enemy = null;

        // Recover with auto-potion and drop filtered materials before retreat evaluation
        AutomationRuleEvaluator.TryApplyAutoPotions(session, engine.Automation, engine.ItemRegistry);
        AutomationRuleEvaluator.DiscardFilteredCarriedMaterials(session, engine.Automation, engine.ItemRegistry);

        // Retreat if HP is critical, target floor reached, or inventory is full after victory
        var retreatReason = engine.GetAutoRetreatReason() ?? (lootOverflowed ? "インベントリ満杯" : null);
        if (retreatReason is not null)
        {
            session.AddToLog($"{retreatReason}！ 撤退を開始する！");
            engine.TransitionTo(ReturningMode.CreateForSession(session));
        }
        else
        {
            engine.TransitionTo(new InDungeonMode());
        }
    }
}
