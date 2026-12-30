using Game.Core.Dungeon;
using Game.Core.Items;

namespace Game.Core.Automation;

/// <summary>
/// Priority order for automatic retreat evaluation (lower value = higher priority).
/// </summary>
public enum RetreatRulePriority
{
    HpCritical = 1,
    TargetFloorReached = 2,
    InventoryFull = 3
}

/// <summary>
/// Result of evaluating automatic retreat rules.
/// </summary>
public readonly record struct RetreatDecision(RetreatRulePriority Priority, string Reason);

/// <summary>
/// Result of evaluating whether to automatically relaunch from base.
/// </summary>
public readonly record struct AutoReexpeditionDecision(
    bool ShouldLaunch,
    bool WaitingForRestock,
    int OwnedPotions,
    int RequiredPotions);

/// <summary>
/// Deterministic evaluator for expedition and base automation rules.
/// Never consumes <see cref="XoshiroRng"/> so seed reproducibility is preserved.
///
/// <para>Expedition rule priority (high to low):
/// 1. Auto potion use (<see cref="TryApplyAutoPotions"/>)
/// 2. Loot quality filtering (<see cref="ShouldRejectLoot"/>, <see cref="DiscardFilteredCarriedMaterials"/>)
/// 3. Auto retreat (<see cref="EvaluateRetreat"/>): HpCritical &gt; TargetFloorReached &gt; InventoryFull
/// </para>
///
/// <para>Base rule priority (high to low):
/// 1. Auto sell low-quality stash items (<see cref="ExecuteAutoSell"/>)
/// 2. Auto restock and load healing potions (<see cref="ExecuteAutoRestockPotions"/>)
/// 3. Auto select checkpoint start floor (<see cref="ApplyAutoSelectStartFloor"/>)
/// 4. Auto re-expedition check (<see cref="EvaluateAutoReexpedition"/>)
/// </para>
/// </summary>
public static class AutomationRuleEvaluator
{
    public const string HealingPotionId = "healing_potion";
    public const double SellPriceBaseRatio = 0.5;
    private const double CarryPotionSafetyMargin = 0.05;

    // ══════════════════════════════════════════════
    //  Expedition rules
    // ══════════════════════════════════════════════

    /// <summary>
    /// Priority 1 (Expedition): Use up to one healing potion per alive party member whose HP
    /// ratio is at or below <see cref="AutomationSettings.AutoPotionHpThreshold"/>.
    /// Lowest HP-ratio members are healed first, drawing from the member's bag then teammates' bags.
    /// </summary>
    public static int TryApplyAutoPotions(
        GameSession session,
        AutomationSettings settings,
        ItemRegistry registry)
    {
        if (!settings.AutoPotionEnabled)
            return 0;

        var potionDef = registry.Get(HealingPotionId);
        var effect = potionDef?.ConsumableData?.Effect;
        if (potionDef is null || effect is null)
            return 0;

        double threshold = Math.Clamp(settings.AutoPotionHpThreshold, 0.0, 1.0);
        if (threshold <= 0.0)
            return 0;

        var candidates = session.Party.Members
            .Select((member, index) => (Member: member, Index: index))
            .Where(x => x.Member.IsAlive
                        && x.Member.TotalMaxHp > 0
                        && x.Member.CurrentHp < x.Member.TotalMaxHp
                        && (double)x.Member.CurrentHp / x.Member.TotalMaxHp <= threshold + 1e-9)
            .OrderBy(x => (double)x.Member.CurrentHp / x.Member.TotalMaxHp)
            .ThenBy(x => x.Index)
            .ToList();

        int usedCount = 0;
        foreach (var (member, _) in candidates)
        {
            if (!effect.CanApply(member))
                continue;

            var source = FindPartyPotionSource(session.Party, member);
            if (source is null)
                break;

            if (!InventoryService.TryTakeOneInstance(source, HealingPotionId, out _))
                continue;

            int hpBefore = member.CurrentHp;
            effect.Apply(member);
            int healed = member.CurrentHp - hpBefore;
            usedCount++;
            session.AddToLog($"自動回復: {member.Name}は{potionDef.Name}を使用した！（HP +{healed}, {member.CurrentHp}/{member.TotalMaxHp}）");
        }

        return usedCount;
    }

    /// <summary>
    /// Priority 2 (Expedition): Determine whether a dropped material should be skipped
    /// by the loot quality filter. Only filters <see cref="ItemCategory.Material"/>;
    /// consumables, equipment, and cursed rings are never rejected.
    /// </summary>
    public static bool ShouldRejectLoot(
        ItemDefinition? definition,
        ItemQuality quality,
        AutomationSettings settings)
    {
        if (!settings.LootQualityFilterEnabled || definition is null)
            return false;

        if (definition.Category != ItemCategory.Material)
            return false;

        ItemQuality minQuality = Enum.IsDefined(settings.MinimumLootQuality)
            ? settings.MinimumLootQuality
            : ItemQuality.Normal;
        return quality < minQuality;
    }

    /// <summary>
    /// Priority 2 (Expedition): Drop carried material stacks that fall below
    /// <see cref="AutomationSettings.MinimumLootQuality"/> so they do not trigger inventory-full retreat.
    /// </summary>
    public static int DiscardFilteredCarriedMaterials(
        GameSession session,
        AutomationSettings settings,
        ItemRegistry registry)
    {
        if (!settings.LootQualityFilterEnabled)
            return 0;

        ItemQuality minQuality = Enum.IsDefined(settings.MinimumLootQuality)
            ? settings.MinimumLootQuality
            : ItemQuality.Normal;

        var discardedByName = new Dictionary<string, int>();
        int totalDiscarded = 0;

        foreach (var member in session.Party.Members)
        {
            var entries = member.PersonalInventory.Entries;
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                var entry = entries[i];
                if (entry.Quantity <= 0)
                    continue;

                var def = registry.Get(entry.DefinitionId);
                if (def is null || def.Category != ItemCategory.Material)
                    continue;

                if (entry.Item.Quality >= minQuality)
                    continue;

                string displayName = entry.Item.GetDisplayName(def);
                discardedByName[displayName] = discardedByName.GetValueOrDefault(displayName) + entry.Quantity;
                totalDiscarded += entry.Quantity;
                entries.RemoveAt(i);
            }
        }

        if (totalDiscarded > 0)
        {
            var details = string.Join("、", discardedByName.Select(kv => $"{kv.Key} x{kv.Value}"));
            session.AddToLog($"品質フィルタにより所持中の {details} を捨てた。");
        }

        return totalDiscarded;
    }

    /// <summary>
    /// Helper for collecting loot while respecting <see cref="ShouldRejectLoot"/>.
    /// Returns true if the party actually attempted to pick up the item and it overflowed.
    /// </summary>
    public static bool CollectLootWithFilter(
        GameSession session,
        AutomationSettings settings,
        ItemRegistry registry,
        string definitionId,
        int quantity,
        ItemQuality quality,
        out int added,
        out bool rejectedByFilter)
    {
        var def = registry.Get(definitionId);
        if (ShouldRejectLoot(def, quality, settings))
        {
            added = 0;
            rejectedByFilter = true;
            return false;
        }

        rejectedByFilter = false;
        added = session.Party.AddLoot(definitionId, quantity, registry, quality);
        return added < quantity;
    }

    /// <summary>
    /// Evaluates whether the party should retreat due to low HP only.
    /// </summary>
    public static bool ShouldRetreatByHp(GameSession session, AutomationSettings settings)
    {
        if (!settings.AutoReturnEnabled)
            return false;

        double threshold = Math.Clamp(settings.RetreatHpThreshold, 0.0, 1.0);
        return session.Party.ShouldRetreatAt(threshold);
    }

    /// <summary>
    /// Priority 3 (Expedition): Evaluate retreat rules in explicit priority order:
    /// HpCritical (1) &gt; TargetFloorReached (2) &gt; InventoryFull (3).
    /// </summary>
    public static RetreatDecision? EvaluateRetreat(
        GameSession session,
        AutomationSettings settings,
        ItemRegistry registry,
        bool includeInventoryCheck = true,
        bool includeTargetFloorCheck = true)
    {
        if (ShouldRetreatByHp(session, settings))
        {
            return new RetreatDecision(RetreatRulePriority.HpCritical, "HP危険");
        }

        if (includeTargetFloorCheck && settings.TargetFloorRetreatEnabled)
        {
            int targetFloor = Math.Max(1, settings.TargetFloor);
            if (session.CurrentFloor >= targetFloor)
            {
                return new RetreatDecision(
                    RetreatRulePriority.TargetFloorReached,
                    $"目標階層（第{targetFloor}階）到達");
            }
        }

        if (includeInventoryCheck && session.Party.IsInventoryFull(registry, GameEngine.InventoryRetreatThreshold))
        {
            return new RetreatDecision(RetreatRulePriority.InventoryFull, "インベントリ満杯");
        }

        return null;
    }

    // ══════════════════════════════════════════════
    //  Base rules (idempotent, executed in priority order)
    // ══════════════════════════════════════════════

    /// <summary>
    /// Execute base preparation rules in priority order:
    /// 1. Auto sell (generates gold first)
    /// 2. Auto restock potions (uses available gold and loads party bags safely)
    /// 3. Auto select checkpoint start floor (aligned with TargetFloor when enabled)
    /// </summary>
    public static void ExecuteBasePreparation(
        GameSession session,
        AutomationSettings settings,
        ItemRegistry registry)
    {
        ExecuteAutoSell(session, settings, registry);
        ExecuteAutoRestockPotions(session, settings, registry);
        ApplyAutoSelectStartFloor(session, settings);
    }

    /// <summary>
    /// Calculate the auto-sell unit price for an item definition and quality.
    /// </summary>
    public static int GetUnitSellPrice(ItemDefinition definition, ItemQuality quality)
    {
        if (definition.BasePrice <= 0)
            return 0;

        double raw = definition.BasePrice * SellPriceBaseRatio * ItemQualityHelper.GetStatMultiplier(quality);
        return Math.Max(1, (int)Math.Round(raw, MidpointRounding.AwayFromZero));
    }

    /// <summary>
    /// Priority 1 (Base): Sell unenhanced, non-specialized materials and equipment in Stash
    /// whose quality is at or below <see cref="AutomationSettings.AutoSellMaxQuality"/>.
    /// Consumables, cursed rings, upgraded equipment, and specialized equipment are protected.
    /// </summary>
    public static int ExecuteAutoSell(
        GameSession session,
        AutomationSettings settings,
        ItemRegistry registry)
    {
        if (!settings.AutoSellEnabled)
            return 0;

        var stash = session.GetSharedInventory(InventoryKind.Stash);
        ItemQuality maxQuality = Enum.IsDefined(settings.AutoSellMaxQuality)
            ? settings.AutoSellMaxQuality
            : ItemQuality.Poor;

        var soldByName = new Dictionary<string, int>();
        int totalGoldEarned = 0;

        for (int i = stash.Entries.Count - 1; i >= 0; i--)
        {
            var entry = stash.Entries[i];
            if (entry.Quantity <= 0)
                continue;

            var def = registry.Get(entry.DefinitionId);
            if (def is null || def.BasePrice <= 0)
                continue;

            if (!ItemQualityHelper.SupportsQuality(def))
                continue;

            if (entry.Item.IsCursedRing || entry.Item.UpgradeLevel != 0 || entry.Item.HasSpecialization)
                continue;

            if (entry.Item.Quality > maxQuality)
                continue;

            int unitPrice = GetUnitSellPrice(def, entry.Item.Quality);
            if (unitPrice <= 0)
                continue;

            int earned = unitPrice * entry.Quantity;
            totalGoldEarned += earned;
            string displayName = entry.Item.GetDisplayName(def);
            soldByName[displayName] = soldByName.GetValueOrDefault(displayName) + entry.Quantity;
            stash.Entries.RemoveAt(i);
        }

        if (totalGoldEarned > 0)
        {
            session.Party.DistributeGold(totalGoldEarned);
            var details = string.Join("、", soldByName.Select(kv => $"{kv.Key} x{kv.Value}"));
            session.AddToLog($"自動売却: {details} を売却した。（+{totalGoldEarned} G）");
        }

        return totalGoldEarned;
    }

    /// <summary>
    /// Priority 2 (Base): Purchase healing potions up to <see cref="AutomationSettings.AutoRestockPotionCount"/>
    /// across stash + party, then load them into party bags up to a safe weight cap so expeditions do not
    /// immediately trigger inventory-full retreat.
    /// </summary>
    public static int ExecuteAutoRestockPotions(
        GameSession session,
        AutomationSettings settings,
        ItemRegistry registry)
    {
        if (!settings.AutoRestockPotionEnabled)
            return 0;

        int target = Math.Clamp(settings.AutoRestockPotionCount, 0, AutomationSettings.MaxRestockPotionCount);
        if (target <= 0)
            return 0;

        var potionDef = registry.Get(HealingPotionId);
        if (potionDef is null || potionDef.BasePrice <= 0)
            return 0;

        var stash = session.GetSharedInventory(InventoryKind.Stash);
        int owned = InventoryService.CountItem(stash, HealingPotionId)
            + session.Party.Members.Sum(m => InventoryService.CountItem(m.PersonalInventory, HealingPotionId));

        int purchased = 0;
        if (owned < target)
        {
            int shortage = target - owned;
            int affordable = session.Party.TotalGold / potionDef.BasePrice;
            int toBuy = Math.Min(shortage, affordable);

            if (toBuy > 0)
            {
                int totalCost = toBuy * potionDef.BasePrice;
                if (session.Party.SpendGold(totalCost))
                {
                    var addResult = InventoryService.AddItem(stash, HealingPotionId, toBuy, registry);
                    if (addResult.Success)
                    {
                        purchased = toBuy;
                        session.AddToLog($"自動補充: {potionDef.Name} x{toBuy} を購入した。（-{totalCost} G）");
                    }
                    else
                    {
                        session.Party.DistributeGold(totalCost);
                    }
                }
            }
        }

        LoadPotionsForExpedition(session, target, potionDef, registry);
        return purchased;
    }

    /// <summary>
    /// Priority 3 (Base): Automatically select a checkpoint start floor from unlocked floors.
    /// When <see cref="AutomationSettings.TargetFloorRetreatEnabled"/> is also enabled, picks the
    /// highest unlocked checkpoint strictly below <see cref="AutomationSettings.TargetFloor"/>
    /// (falling back to floor 1) to avoid immediate 0-room retreat loops.
    /// </summary>
    public static int ApplyAutoSelectStartFloor(GameSession session, AutomationSettings settings)
    {
        if (!settings.AutoSelectStartFloorEnabled)
            return session.SelectedStartFloor;

        var unlocked = DungeonProgression.GetUnlockedStartFloors(session.DeepestFloorReached);
        int recommended;
        if (settings.TargetFloorRetreatEnabled)
        {
            int targetFloor = Math.Max(1, settings.TargetFloor);
            recommended = unlocked
                .Where(f => f < targetFloor)
                .DefaultIfEmpty(1)
                .Max();
        }
        else
        {
            recommended = unlocked[^1];
        }

        if (session.SelectedStartFloor != recommended)
        {
            session.SelectedStartFloor = recommended;
            session.AddToLog($"自動設定: 出発階層を第{recommended}階に更新した。");
        }

        return recommended;
    }

    /// <summary>
    /// Priority 4 (Base): Evaluate whether the party should automatically relaunch an expedition.
    /// </summary>
    public static AutoReexpeditionDecision EvaluateAutoReexpedition(
        GameSession session,
        AutomationSettings settings,
        int ownedBasePotions)
    {
        int requiredPotions = settings.RequirePotionRestockForReexpedition
            ? Math.Clamp(settings.AutoRestockPotionCount, 0, AutomationSettings.MaxRestockPotionCount)
            : 0;

        if (session.ExpeditionCount <= 0
            || !session.AutoRelaunchInBase
            || !settings.AutoReexpeditionEnabled
            || !session.Party.IsFullyHealed)
        {
            return new AutoReexpeditionDecision(false, false, ownedBasePotions, requiredPotions);
        }

        if (settings.RequirePotionRestockForReexpedition && requiredPotions > 0 && ownedBasePotions < requiredPotions)
        {
            return new AutoReexpeditionDecision(false, true, ownedBasePotions, requiredPotions);
        }

        return new AutoReexpeditionDecision(true, false, ownedBasePotions, requiredPotions);
    }

    // ── Private helpers ──

    private static InventoryContainer? FindPartyPotionSource(Party party, Player target)
    {
        if (InventoryService.CountItem(target.PersonalInventory, HealingPotionId) > 0)
            return target.PersonalInventory;

        foreach (var member in party.Members)
        {
            if (member.Id == target.Id)
                continue;

            if (InventoryService.CountItem(member.PersonalInventory, HealingPotionId) > 0)
                return member.PersonalInventory;
        }

        return null;
    }

    private static void LoadPotionsForExpedition(
        GameSession session,
        int targetCount,
        ItemDefinition potionDef,
        ItemRegistry registry)
    {
        var stash = session.GetSharedInventory(InventoryKind.Stash);
        int carried = session.Party.Members.Sum(m => InventoryService.CountItem(m.PersonalInventory, HealingPotionId));
        int stashAvailable = InventoryService.CountItem(stash, HealingPotionId);
        int needed = Math.Min(targetCount - carried, stashAvailable);
        if (needed <= 0)
            return;

        double totalCapacity = session.Party.GetTotalCarryCapacity();
        double safeWeightLimit = totalCapacity > 0
            ? totalCapacity * Math.Max(0.0, GameEngine.InventoryRetreatThreshold - CarryPotionSafetyMargin)
            : double.MaxValue;
        double currentPartyWeight = session.Party.GetTotalCarriedWeight(registry);

        foreach (var member in session.Party.Members)
        {
            while (needed > 0)
            {
                if (currentPartyWeight + potionDef.UnitWeight > safeWeightLimit + 1e-9)
                    return;

                if (!InventoryService.CanAdd(member.PersonalInventory, HealingPotionId, 1, registry))
                    break;

                var moved = InventoryService.MoveItem(stash, member.PersonalInventory, HealingPotionId, 1, registry);
                if (!moved.Success)
                    return;

                currentPartyWeight += potionDef.UnitWeight;
                needed--;
            }

            if (needed <= 0)
                return;
        }
    }
}
