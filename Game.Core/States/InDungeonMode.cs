using Game.Core.Automation;
using Game.Core.Dungeon;
using Game.Core.Items;
using Game.Core.Save;

namespace Game.Core.States;

/// <summary>
/// Dungeon exploration mode — player automatically explores rooms.
/// </summary>
public class InDungeonMode : IGameMode
{
    public GameState ModeId => GameState.InDungeon;
    public double ActionInterval => 1.0;
    public double ActionTimer { get; set; }

    public void Enter(GameSession session, GameEngine engine)
    {
        ActionTimer = 0;
    }

    public void ExecuteAction(GameSession session, GameEngine engine)
    {
        AutomationRuleEvaluator.TryApplyAutoPotions(session, engine.Automation, engine.ItemRegistry);
        AutomationRuleEvaluator.DiscardFilteredCarriedMaterials(session, engine.Automation, engine.ItemRegistry);

        var preRetreat = engine.GetAutoRetreatReason();
        if (preRetreat is not null)
        {
            session.AddToLog($"{preRetreat}！ 撤退を開始する！");
            engine.TransitionTo(ReturningMode.CreateForSession(session));
            return;
        }

        session.RoomsExplored++;

        // Boss every 5 rooms
        if (session.RoomsExplored % 5 == 0)
        {
            HandleRoom(DungeonRoom.Boss, session, engine);
            return;
        }

        int roll = engine.Rng.Next(100);
        DungeonRoom room;
        if (roll < 50)
            room = DungeonRoom.Enemy;
        else if (roll < 70)
            room = DungeonRoom.Treasure;
        else if (roll < 85)
            room = DungeonRoom.Shop;
        else if (roll < 97)
            room = DungeonRoom.Event;
        else
            room = DungeonRoom.Empty;

        bool lootOverflowed = HandleRoom(room, session, engine);

        // After room event, check retreat condition (only if we haven't already
        // transitioned to combat/shopping — those modes handle their own transitions)
        if (engine.CurrentMode == this)
        {
            AutomationRuleEvaluator.TryApplyAutoPotions(session, engine.Automation, engine.ItemRegistry);
            AutomationRuleEvaluator.DiscardFilteredCarriedMaterials(session, engine.Automation, engine.ItemRegistry);

            var postRetreat = engine.GetAutoRetreatReason() ?? (lootOverflowed ? "インベントリ満杯" : null);
            if (postRetreat is not null)
            {
                session.AddToLog($"{postRetreat}！ 撤退を開始する！");
                engine.TransitionTo(ReturningMode.CreateForSession(session));
            }
        }
    }

    public void Exit(GameSession session, GameEngine engine) { }

    public ModeStateData ToSaveData() => new InDungeonModeData
    {
        ActionTimer = ActionTimer
    };

    // ── Private ──

    private bool HandleRoom(DungeonRoom room, GameSession session, GameEngine engine)
    {
        switch (room)
        {
            case DungeonRoom.Enemy:
                EnterCombat(false, session, engine);
                return false;
            case DungeonRoom.Boss:
                EnterCombat(true, session, engine);
                return false;
            case DungeonRoom.Treasure:
                return OpenTreasure(session, engine);
            case DungeonRoom.Shop:
                session.AddToLog("ショップを見つけた！");
                engine.TransitionTo(new ShoppingMode());
                return false;
            case DungeonRoom.Event:
                var eventType = DungeonEventResolver.RollEventType(session.CurrentFloor, engine.Rng);
                return DungeonEventResolver.ResolveEvent(eventType, session, engine);
            case DungeonRoom.Empty:
                session.AddToLog("空の部屋だ。");
                return false;
            default:
                return false;
        }
    }

    private void EnterCombat(bool isBoss, GameSession session, GameEngine engine)
    {
        Enemy enemy = isBoss
            ? engine.EnemyTableRegistry.CreateBoss(session.CurrentFloor, engine.Rng)
            : engine.EnemyTableRegistry.CreateRegularEnemy(session.CurrentFloor, engine.Rng);

        if (isBoss)
        {
            session.AddToLog($"ボス【{enemy.Name}】が現れた！");
        }
        else
        {
            session.AddToLog($"【{enemy.Name}】が現れた！");
        }

        session.CurrentEnemy = enemy;
        engine.TransitionTo(new InCombatMode());
    }

    private bool OpenTreasure(GameSession session, GameEngine engine)
    {
        int goldFound = engine.Rng.Next(20, 50) + session.CurrentFloor * 10 + session.Facilities.ExplorationGoldBonus;
        session.Party.DistributeGold(goldFound);

        int lootRoll = engine.Rng.Next(100);
        string itemId;
        int qty;
        if (lootRoll < 60)
        {
            itemId = "iron_ore";
            qty = engine.Rng.Next(2, 5) + session.Facilities.ExplorationMaterialBonus;
        }
        else if (lootRoll < 85)
        {
            itemId = "healing_potion";
            qty = engine.Rng.Next(1, 3);
        }
        else
        {
            itemId = "iron_sword";
            qty = 1;
        }

        var def = engine.ItemRegistry.Get(itemId);
        var quality = ItemQualityHelper.SupportsQuality(def)
            ? ItemQualityHelper.RollQuality(session.CurrentFloor, engine.Rng)
            : ItemQuality.Normal;

        bool overflowed = AutomationRuleEvaluator.CollectLootWithFilter(
            session,
            engine.Automation,
            engine.ItemRegistry,
            itemId,
            qty,
            quality,
            out int added,
            out bool rejectedByFilter);
        string itemName = ItemQualityHelper.FormatName(def?.Name ?? itemId, quality);

        if (rejectedByFilter)
        {
            session.AddToLog($"宝箱を発見！ ゴールド {goldFound} を獲得！（品質フィルタにより {itemName} x{qty} を拾わなかった）");
            return false;
        }

        if (added == 0)
        {
            session.AddToLog($"宝箱を発見！ ゴールド {goldFound} を獲得！（{itemName} x{qty} は持ちきれなかった）");
        }
        else if (added < qty)
        {
            session.AddToLog($"宝箱を発見！ ゴールド {goldFound} と {itemName} x{added} を獲得！（一部持ちきれず）");
        }
        else
        {
            session.AddToLog($"宝箱を発見！ ゴールド {goldFound} と {itemName} x{added} を獲得！");
        }

        return overflowed;
    }
}
