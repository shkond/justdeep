using Game.Core.Automation;
using Game.Core.Items;

namespace Game.Core.Dungeon;

/// <summary>
/// Rolls and resolves non-combat dungeon event rooms.
/// </summary>
public static class DungeonEventResolver
{
    public static DungeonEventType RollEventType(int currentFloor, XoshiroRng rng)
    {
        ArgumentNullException.ThrowIfNull(rng);
        _ = currentFloor;

        int roll = rng.Next(100);
        if (roll < 30)
            return DungeonEventType.HealingSpring;
        if (roll < 60)
            return DungeonEventType.Trap;
        return DungeonEventType.MiningPoint;
    }

    /// <summary>
    /// Resolve a dungeon event room. Returns true if loot overflowed the party's inventory.
    /// </summary>
    public static bool ResolveEvent(DungeonEventType eventType, GameSession session, GameEngine engine)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(engine);

        return eventType switch
        {
            DungeonEventType.HealingSpring => ResolveHealingSpring(session),
            DungeonEventType.Trap => ResolveTrap(session, engine),
            DungeonEventType.MiningPoint => ResolveMiningPoint(session, engine),
            _ => false
        };
    }

    private static bool ResolveHealingSpring(GameSession session)
    {
        int totalHealed = 0;
        foreach (var member in session.Party.AliveMembers)
        {
            int amount = Math.Max(10, (int)Math.Round(member.TotalMaxHp * 0.30)) + session.CurrentFloor * 2;
            int before = member.CurrentHp;
            member.Heal(amount);
            totalHealed += member.CurrentHp - before;
        }

        if (totalHealed > 0)
        {
            session.AddToLog($"癒やしの泉を発見！ パーティのHPが合計 {totalHealed} 回復した！");
        }
        else
        {
            session.AddToLog("癒やしの泉を発見！ しかしパーティのHPはすでに満タンだった。");
        }

        return false;
    }

    private static bool ResolveTrap(GameSession session, GameEngine engine)
    {
        var details = new List<string>();
        foreach (var member in session.Party.AliveMembers)
        {
            int trapPower = 8 + session.CurrentFloor * 3 + engine.Rng.Next(0, 5);
            int mitigated = Math.Max(1, trapPower - member.TotalDefense / 2);
            int applied = member.CurrentHp > 1 ? Math.Min(mitigated, member.CurrentHp - 1) : 0;
            if (applied > 0)
            {
                member.CurrentHp -= applied;
                details.Add($"{member.Name} -{applied}HP");
            }
        }

        if (details.Count > 0)
        {
            session.AddToLog($"罠が作動した！ {string.Join("、", details)}");
        }
        else
        {
            session.AddToLog("罠が作動したが、辛うじて持ちこたえた！");
        }

        return false;
    }

    private static bool ResolveMiningPoint(GameSession session, GameEngine engine)
    {
        const string materialId = "iron_ore";
        int qty = engine.Rng.Next(2, 5) + session.CurrentFloor / 3 + session.Facilities.ExplorationMaterialBonus;
        var def = engine.ItemRegistry.Get(materialId);
        var quality = ItemQualityHelper.SupportsQuality(def)
            ? ItemQualityHelper.RollQuality(session.CurrentFloor + 1, engine.Rng)
            : ItemQuality.Normal;

        bool overflowed = AutomationRuleEvaluator.CollectLootWithFilter(
            session,
            engine.Automation,
            engine.ItemRegistry,
            materialId,
            qty,
            quality,
            out int added,
            out bool rejectedByFilter);
        string itemName = ItemQualityHelper.FormatName(def?.Name ?? materialId, quality);

        if (rejectedByFilter)
        {
            session.AddToLog($"素材採掘ポイントを発見！ 品質フィルタにより {itemName} x{qty} を採掘しなかった。");
            return false;
        }

        if (added == 0)
        {
            session.AddToLog($"素材採掘ポイントを発見！ {itemName} x{qty} は持ちきれなかった！");
        }
        else if (added < qty)
        {
            session.AddToLog($"素材採掘ポイントを発見！ {itemName} x{added} を採掘！（一部持ちきれず）");
        }
        else
        {
            session.AddToLog($"素材採掘ポイントを発見！ {itemName} x{added} を採掘した！");
        }

        return overflowed;
    }
}
