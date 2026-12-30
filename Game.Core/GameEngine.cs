using Game.Core.Automation;
using Game.Core.Base;
using Game.Core.Crafting;
using Game.Core.Dungeon;
using Game.Core.Items;
using Game.Core.Save;
using Game.Core.States;

namespace Game.Core;

/// <summary>
/// Game engine — owns progression logic, RNG, and mode transitions.
/// Replaces the old GameManager class.
/// </summary>
public partial class GameEngine
{
    public const int HireMemberGoldCost = 50;
    private readonly ISaveStorage? _saveStorage;

    public GameSession Session { get; private set; }
    public IGameMode CurrentMode { get; private set; }
    public List<IGameComponent> Components { get; } = [];
    public XoshiroRng Rng { get; private set; }
    public ulong RunSeed { get; private set; }
    public ItemRegistry ItemRegistry { get; private set; }
    public CraftingRegistry CraftingRegistry { get; private set; }
    public EnemyTableRegistry EnemyTableRegistry { get; private set; }
    public AutomationSettings Automation { get; private set; } = new();

    public event Action? GameSaved;

    public GameEngine(ISaveStorage? saveStorage = null)
    {
        _saveStorage = saveStorage;
        // Initialized to a stub session in MainMenu state
        Session = new GameSession(new Party([new Player("冒険者")]));
        Rng = new XoshiroRng(0);
        ItemRegistry = ItemRegistry.CreateDefault();
        CraftingRegistry = CraftingRegistry.CreateDefault();
        EnemyTableRegistry = EnemyTableRegistry.CreateDefault();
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
        CraftingRegistry = CraftingRegistry.CreateDefault();
        EnemyTableRegistry = EnemyTableRegistry.CreateDefault();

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

        if (newMode.ModeId == GameState.InBase)
        {
            TryAutoSave();
        }
    }

    // ══════════════════════════════════════════════
    //  Automation Configuration & Retreat Control
    // ══════════════════════════════════════════════

    /// <summary>
    /// Evaluate whether the party should retreat based on current automation settings.
    /// </summary>
    public bool ShouldRetreat()
        => AutomationRuleEvaluator.ShouldRetreatByHp(Session, Automation);

    /// <summary>
    /// Returns the reason the party should automatically retreat, or null if continuing is safe.
    /// </summary>
    public string? GetAutoRetreatReason(bool includeInventoryCheck = true)
        => AutomationRuleEvaluator.EvaluateRetreat(
            Session,
            Automation,
            ItemRegistry,
            includeInventoryCheck)?.Reason;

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

    public void SetTargetFloorRetreat(bool enabled, int? targetFloor = null)
    {
        Automation.TargetFloorRetreatEnabled = enabled;
        if (targetFloor.HasValue)
        {
            Automation.TargetFloor = Math.Clamp(targetFloor.Value, 1, AutomationSettings.MaxTargetFloor);
        }
    }

    public void SetAutoPotion(bool enabled, double? hpThreshold = null)
    {
        Automation.AutoPotionEnabled = enabled;
        if (hpThreshold.HasValue)
        {
            Automation.AutoPotionHpThreshold = Math.Clamp(hpThreshold.Value, 0.0, 1.0);
        }
    }

    public void SetLootQualityFilter(bool enabled, ItemQuality? minimumQuality = null)
    {
        Automation.LootQualityFilterEnabled = enabled;
        if (minimumQuality.HasValue && Enum.IsDefined(minimumQuality.Value))
        {
            Automation.MinimumLootQuality = minimumQuality.Value;
        }
    }

    public void SetAutoLeaveShopEnabled(bool enabled)
    {
        Automation.AutoLeaveShopEnabled = enabled;
    }

    public void SetAutoSell(bool enabled, ItemQuality? maxQuality = null)
    {
        Automation.AutoSellEnabled = enabled;
        if (maxQuality.HasValue && Enum.IsDefined(maxQuality.Value))
        {
            Automation.AutoSellMaxQuality = maxQuality.Value;
        }
    }

    public void SetAutoRestockPotion(bool enabled, int? targetCount = null)
    {
        Automation.AutoRestockPotionEnabled = enabled;
        if (targetCount.HasValue)
        {
            Automation.AutoRestockPotionCount = Math.Clamp(targetCount.Value, 0, AutomationSettings.MaxRestockPotionCount);
        }
    }

    public void SetRequirePotionRestockForReexpedition(bool enabled)
    {
        Automation.RequirePotionRestockForReexpedition = enabled;
    }

    public void SetAutoSelectStartFloorEnabled(bool enabled)
    {
        Automation.AutoSelectStartFloorEnabled = enabled;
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

        TransitionTo(ReturningMode.CreateForSession(Session));
        return true;
    }

    // ══════════════════════════════════════════════
    //  Base: Facilities & Expedition Control
    // ══════════════════════════════════════════════

    /// <summary>
    /// Upgrade a base facility for permanent bonuses. Valid only in InBase state.
    /// </summary>
    public bool UpgradeFacility(FacilityType facilityType)
    {
        if (Session.CurrentStateId != GameState.InBase)
        {
            return false;
        }

        if (!Session.Facilities.CanUpgrade(facilityType))
        {
            Session.AddToLog($"{BaseFacilities.GetDisplayName(facilityType)}は最大レベルです。");
            return false;
        }

        int goldCost = Session.Facilities.GetUpgradeGoldCost(facilityType);
        int materialCost = Session.Facilities.GetUpgradeMaterialCost(facilityType);

        if (GetAvailableBaseItemCount(BaseFacilities.UpgradeMaterialId) < materialCost)
        {
            Session.AddToLog($"施設強化の素材が足りません！（必要: 鉄鉱石 x{materialCost}）");
            return false;
        }

        if (Session.Party.TotalGold < goldCost)
        {
            Session.AddToLog($"施設強化のゴールドが足りません！（必要: {goldCost}）");
            return false;
        }

        ConsumeBaseItems(BaseFacilities.UpgradeMaterialId, materialCost);
        Session.Party.SpendGold(goldCost);

        int nextLevel = Session.Facilities.GetLevel(facilityType) + 1;
        Session.Facilities.SetLevel(facilityType, nextLevel);
        Session.AddToLog($"{BaseFacilities.GetDisplayName(facilityType)}を Lv.{nextLevel} に強化した！（-{materialCost} 鉄鉱石, -{goldCost} G）");
        return true;
    }

    /// <summary>
    /// Toggle whether the party automatically relaunches an expedition after full recovery at base.
    /// </summary>
    public void SetAutoRelaunchInBase(bool enabled)
    {
        Session.AutoRelaunchInBase = enabled;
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
            foreach (var entry in source.Entries.ToList())
            {
                if (entry.Quantity <= 0) continue;

                var def = ItemRegistry.Get(entry.DefinitionId);
                var result = InventoryService.AddInstance(stash, entry.Item, ItemRegistry);
                if (result.Success)
                {
                    var key = entry.Item.GetDisplayName(def);
                    movedByItem[key] = movedByItem.GetValueOrDefault(key) + entry.Quantity;
                    totalMoved += entry.Quantity;
                    source.Entries.Remove(entry);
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
                $"{kv.Key} x{kv.Value}"));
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
    /// Returns checkpoint floors unlocked based on DeepestFloorReached (e.g., 1, 6, 11...).
    /// </summary>
    public IReadOnlyList<int> GetUnlockedStartFloors()
        => DungeonProgression.GetUnlockedStartFloors(Session.DeepestFloorReached);

    /// <summary>
    /// Select the starting floor checkpoint for upcoming expeditions.
    /// </summary>
    public bool SetStartFloor(int floor)
    {
        if (!DungeonProgression.IsValidStartFloor(floor, Session.DeepestFloorReached))
        {
            Session.AddToLog($"第{floor}階はまだ出発階層として選択できません。");
            return false;
        }

        if (Session.SelectedStartFloor == floor)
        {
            return true;
        }

        Session.SelectedStartFloor = floor;
        Session.AddToLog($"出発階層を第{floor}階に設定した。");
        return true;
    }

    /// <summary>
    /// Execute base preparation automation rules (auto sell, auto restock, auto start floor).
    /// Safe to call repeatedly while in base.
    /// </summary>
    public void ApplyBaseAutomationRules()
    {
        if (Session.CurrentStateId != GameState.InBase)
            return;

        AutomationRuleEvaluator.ExecuteBasePreparation(Session, Automation, ItemRegistry);
    }

    /// <summary>
    /// Launch a new expedition from base. Only valid in InBase state.
    /// </summary>
    public void LaunchExpedition()
    {
        if (Session.CurrentStateId != GameState.InBase) return;
        ApplyBaseAutomationRules();
        int startFloor = DungeonProgression.NormalizeStartFloor(Session.SelectedStartFloor, Session.DeepestFloorReached);
        Session.SelectedStartFloor = startFloor;
        Session.CurrentFloor = startFloor;
        Session.RecordFloorReached(startFloor);
        Session.RoomsExplored = 0;
        Session.CurrentEnemy = null;
        Session.ExpeditionCount++;
        foreach (var member in Session.Party.Members)
        {
            if (member.IsImmortal)
            {
                member.ImmortalReviveAvailable = true;
            }
        }
        Session.AddToLog($"第{Session.CurrentFloor}階への遠征（第{Session.ExpeditionCount}回）を開始！");
        TransitionTo(new InDungeonMode());
    }
}
