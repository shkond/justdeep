using Game.Core.Adventurers;
using Game.Core.Adventurers.Traits;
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

        // Party attacks
        foreach (var combatant in combatants)
        {
            int effectiveAttack = combatant.TotalAttack + session.Facilities.CombatAttackBonus;
            int damage = Math.Max(1, effectiveAttack - enemy.Defense);
            damage += engine.Rng.Next(-2, 3);
            damage = Math.Max(1, damage);

            double meleeMultiplier = combatant.GetMeleeDamageMultiplier();
            if (meleeMultiplier > 1.0)
            {
                damage = Math.Max(1, (int)Math.Ceiling(damage * meleeMultiplier - 1e-9));
            }

            enemy.TakeDamage(damage);
            session.AddToLog($"{combatant.Name}の攻撃！ {enemy.Name}に{damage}ダメージ！");

            int meleeLevelUps = combatant.Proficiency.AddXp(ProficiencyKind.MeleeCombat, 1);
            if (meleeLevelUps > 0)
            {
                session.AddToLog($"{combatant.Name}の熟練度「{ProficiencyRecord.GetDisplayName(ProficiencyKind.MeleeCombat)}」が Lv.{combatant.Proficiency.GetLevel(ProficiencyKind.MeleeCombat)} に上昇！");
            }

            if (!enemy.IsAlive)
            {
                HandleEnemyDefeated(session, engine, combatant);
                return;
            }
        }

        var incomingTarget = session.Party.SelectIncomingTarget(engine.Rng);

        // Enemy counterattack
        int effectiveDefense = incomingTarget.TotalDefense + session.Facilities.CombatDefenseBonus;
        int enemyDamage = Math.Max(1, enemy.Attack - effectiveDefense);
        enemyDamage += engine.Rng.Next(-2, 3);
        enemyDamage = Math.Max(1, enemyDamage);

        int targetHpBefore = incomingTarget.CurrentHp;
        incomingTarget.TakeDamage(Math.Max(1, enemyDamage - session.Facilities.CombatDefenseBonus));
        int loggedDamage = targetHpBefore > 0 ? targetHpBefore - incomingTarget.CurrentHp : enemyDamage;
        session.AddToLog($"{enemy.Name}の攻撃！ {incomingTarget.Name}に{loggedDamage}ダメージ！");

        if (session.Party.AllDown)
        {
            session.CurrentStateId = GameState.GameOver;
            session.AddToLog("パーティは力尽きた...");
            session.CurrentEnemy = null;
            _enemy = null;
        }
        else if (engine.ShouldRetreat())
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

    private void HandleEnemyDefeated(GameSession session, GameEngine engine, Player killer)
    {
        var enemy = session.CurrentEnemy!;
        bool isBoss = session.RoomsExplored > 0 && session.RoomsExplored % 5 == 0;

        session.AddToLog($"{enemy.Name}を倒した！");

        if (killer.IsAlive && killer.HasTrait(TraitType.Bloodlust))
        {
            int hpBefore = killer.CurrentHp;
            killer.Heal(BloodlustTrait.HealOnKill);
            int healed = killer.CurrentHp - hpBefore;
            if (healed > 0)
            {
                session.AddToLog($"{killer.Name}の特性「{TraitFactory.GetDisplayName(TraitType.Bloodlust)}」が発動！ HP {healed} 回復！");
            }
        }

        session.Party.DistributeExperience(enemy.ExpReward);
        session.Party.DistributeGold(enemy.GoldReward);
        session.AddToLog($"経験値 {enemy.ExpReward} と ゴールド {enemy.GoldReward} を獲得！");

        string dropId;
        int dropQty;
        if (isBoss)
        {
            string[] bossDrops = ["iron_sword", "leather_armor", "iron_shield", "swift_boots", "artisan_charm"];
            dropId = bossDrops[engine.Rng.Next(bossDrops.Length)];
            dropQty = 1;
        }
        else
        {
            dropId = engine.Rng.Next(100) < 75 ? "iron_ore" : "healing_potion";
            dropQty = engine.Rng.Next(1, 3);
        }

        var dropDef = engine.ItemRegistry.Get(dropId);
        int oreBonus = dropDef is not null
                       && dropDef.Tags.Contains("ore")
                       && session.Party.AliveMembers.Any(m => m.HasTrait(TraitType.OreKnowledge))
            ? 6
            : 0;
        var dropQuality = Game.Core.Items.ItemQualityHelper.RollDropQuality(
            engine.Rng,
            session.CurrentFloor,
            isBossOrTreasure: isBoss,
            extraBonusShift: oreBonus);

        int added = session.Party.AddLoot(dropId, dropQty, engine.ItemRegistry, dropQuality);
        bool lootOverflowed = added < dropQty;
        string dropName = Game.Core.Items.ItemQualityHelper.FormatItemName(dropDef?.Name ?? dropId, dropQuality);
        if (added > 0 && lootOverflowed)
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
            session.CurrentFloor++;
            session.RoomsExplored = 0;
            session.AddToLog($"ダンジョン 第{session.CurrentFloor}階に進んだ！");
        }

        session.CurrentEnemy = null;
        _enemy = null;

        // Retreat if HP is critical or inventory is full after victory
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
