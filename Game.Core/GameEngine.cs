using Game.Core.Automation;
using Game.Core.Base;
using Game.Core.Crafting;
using Game.Core.Dungeon;
using Game.Core.Immortality;
using Game.Core.Items;
using Game.Core.Save;
using Game.Core.Shop;
using Game.Core.States;

namespace Game.Core;

/// <summary>
/// Game engine — owns progression logic, RNG, and mode transitions.
/// Replaces the old GameManager class.
/// </summary>
public class GameEngine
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

    /// <summary>
    /// Evaluate whether the party should retreat based on current automation settings.
    /// </summary>
    public bool ShouldRetreat()
        => AutomationRuleEvaluator.ShouldRetreatByHp(Session, Automation);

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

    // ══════════════════════════════════════════════
    //  Items & Equipment
    // ══════════════════════════════════════════════

    /// <summary>
    /// Use a healing potion. Consumes from inventory (or stash in base) when owned;
    /// otherwise falls back to purchasing via ItemRegistry definition price.
    /// </summary>
    public void UsePotion(Guid playerId)
    {
        const string potionId = "healing_potion";
        var player = FindEditablePlayer(playerId);
        if (player is null)
        {
            Session.AddToLog("対象の冒険者が見つかりません。ポーション使用に失敗した。");
            return;
        }

        var hasInPersonal = InventoryService.CountItem(player.PersonalInventory, potionId) > 0;
        var hasInStash = Session.CurrentStateId == GameState.InBase
            && InventoryService.CountItem(Session.GetSharedInventory(InventoryKind.Stash), potionId) > 0;

        if (hasInPersonal || hasInStash)
        {
            UseConsumable(playerId, potionId);
            return;
        }

        var def = ItemRegistry.Get(potionId);
        if (def?.ConsumableData?.Effect is null)
        {
            Session.AddToLog("回復ポーションの定義が見つかりません。");
            return;
        }

        var effect = def.ConsumableData.Effect;
        if (!effect.CanApply(player))
        {
            Session.AddToLog($"{player.Name}は現在ポーションを使用できない。");
            return;
        }

        int potionCost = def.BasePrice;
        if (player.SpendGold(potionCost))
        {
            int hpBefore = player.CurrentHp;
            effect.Apply(player);
            int healed = player.CurrentHp - hpBefore;
            Session.AddToLog($"{player.Name}は{def.Name}を購入して使用！ HP {healed} 回復！（-{potionCost} ゴールド）");
        }
        else
        {
            Session.AddToLog($"{player.Name}のゴールドが足りません！");
        }
    }

    /// <summary>
    /// Use a consumable item from personal inventory (or stash when at base).
    /// </summary>
    public bool UseConsumable(Guid playerId, string definitionId)
    {
        var player = FindEditablePlayer(playerId);
        if (player is null)
        {
            Session.AddToLog("対象の冒険者が見つかりません。");
            return false;
        }

        var def = ItemRegistry.Get(definitionId);
        if (def is null || def.Category != ItemCategory.Consumable || def.ConsumableData?.Effect is null)
        {
            Session.AddToLog($"アイテム '{definitionId}' は使用できない。");
            return false;
        }

        var effect = def.ConsumableData.Effect;
        if (!effect.CanApply(player))
        {
            Session.AddToLog($"{player.Name}には今{def.Name}を使用できない。");
            return false;
        }

        InventoryContainer? source = null;
        if (InventoryService.CountItem(player.PersonalInventory, definitionId) > 0)
        {
            source = player.PersonalInventory;
        }
        else if (Session.CurrentStateId == GameState.InBase
            && InventoryService.CountItem(Session.GetSharedInventory(InventoryKind.Stash), definitionId) > 0)
        {
            source = Session.GetSharedInventory(InventoryKind.Stash);
        }

        if (source is null || !InventoryService.TryTakeOneInstance(source, definitionId, out _))
        {
            Session.AddToLog($"{def.Name}を所持していません。");
            return false;
        }

        int hpBefore = player.CurrentHp;
        effect.Apply(player);
        int healed = player.CurrentHp - hpBefore;
        Session.AddToLog($"{player.Name}は{def.Name}を使用した！（HP +{healed}）");
        return true;
    }

    /// <summary>
    /// Equip an item from personal inventory (or stash when at base).
    /// Any previously equipped item is returned to stash (in base) or personal inventory.
    /// </summary>
    public bool EquipItem(Guid playerId, string definitionId)
    {
        var player = FindEditablePlayer(playerId);
        if (player is null)
        {
            Session.AddToLog("対象の冒険者が見つかりません。");
            return false;
        }

        var def = ItemRegistry.Get(definitionId);
        if (def is null || !player.CanEquip(def))
        {
            Session.AddToLog($"{player.Name}は '{definitionId}' を装備できない。");
            return false;
        }

        var slot = def.EquipmentData!.Slot;
        if (player.IsSlotCurseBound(slot) && player.Equipment[slot] is { } boundItem)
        {
            var boundName = boundItem.GetDisplayName(ItemRegistry.Get(boundItem.DefinitionId));
            Session.AddToLog($"{player.Name}の『{boundName}』は呪いで固着しており付け替えできない！（拠点で解呪費用 {boundItem.CursedRing!.CurseRemovalCost}G が必要）");
            return false;
        }

        InventoryContainer? source = null;
        if (InventoryService.CountItem(player.PersonalInventory, definitionId) > 0)
        {
            source = player.PersonalInventory;
        }
        else if (Session.CurrentStateId == GameState.InBase
            && InventoryService.CountItem(Session.GetSharedInventory(InventoryKind.Stash), definitionId) > 0)
        {
            source = Session.GetSharedInventory(InventoryKind.Stash);
        }

        if (source is null || !InventoryService.TryTakeOneInstance(source, definitionId, out var instance) || instance is null)
        {
            Session.AddToLog($"{def.Name}を所持していません。");
            return false;
        }

        var previous = player.Equip(instance, ItemRegistry);
        if (previous is not null)
        {
            ReturnUnequippedItem(player, previous);
        }

        var displayName = instance.GetDisplayName(def);
        Session.AddToLog($"{player.Name}は{displayName}を装備した。");
        if (instance.IsCursedRing)
        {
            Session.AddToLog($"継承効果: {instance.CursedRing!.FormatShortEffects()}（呪いにより固着）");
        }
        return true;
    }

    /// <summary>
    /// Equip a specific item instance by its unique <see cref="ItemInstance.InstanceId"/>
    /// from personal inventory (or stash when at base).
    /// </summary>
    public bool EquipItemInstance(Guid playerId, Guid instanceId)
    {
        var player = FindEditablePlayer(playerId);
        if (player is null)
        {
            Session.AddToLog("対象の冒険者が見つかりません。");
            return false;
        }

        InventoryContainer? source = null;
        ItemInstance? target = InventoryService.FindInstanceById(player.PersonalInventory, instanceId);
        if (target is not null)
        {
            source = player.PersonalInventory;
        }
        else if (Session.CurrentStateId == GameState.InBase)
        {
            var stash = Session.GetSharedInventory(InventoryKind.Stash);
            target = InventoryService.FindInstanceById(stash, instanceId);
            if (target is not null)
            {
                source = stash;
            }
        }

        if (source is null || target is null)
        {
            Session.AddToLog("対象の装備が見つかりません。");
            return false;
        }

        var def = ItemRegistry.Get(target.DefinitionId);
        if (def is null || !player.CanEquip(def))
        {
            Session.AddToLog($"{player.Name}は '{target.GetDisplayName(def)}' を装備できない。");
            return false;
        }

        var slot = def.EquipmentData!.Slot;
        if (player.IsSlotCurseBound(slot) && player.Equipment[slot] is { } boundItem)
        {
            var boundName = boundItem.GetDisplayName(ItemRegistry.Get(boundItem.DefinitionId));
            Session.AddToLog($"{player.Name}の『{boundName}』は呪いで固着しており付け替えできない！（拠点で解呪費用 {boundItem.CursedRing!.CurseRemovalCost}G が必要）");
            return false;
        }

        if (!InventoryService.TryTakeInstanceById(source, instanceId, out var instance) || instance is null)
        {
            Session.AddToLog("対象の装備が見つかりません。");
            return false;
        }

        var previous = player.Equip(instance, ItemRegistry);
        if (previous is not null)
        {
            ReturnUnequippedItem(player, previous);
        }

        var displayName = instance.GetDisplayName(def);
        Session.AddToLog($"{player.Name}は{displayName}を装備した。");
        if (instance.IsCursedRing)
        {
            Session.AddToLog($"継承効果: {instance.CursedRing!.FormatShortEffects()}（呪いにより固着）");
        }
        return true;
    }

    /// <summary>
    /// Unequip an item from the given slot and store it in stash (in base) or personal inventory.
    /// Curse-bound items cannot be unequipped without purification at base.
    /// </summary>
    public bool UnequipItem(Guid playerId, EquipmentSlot slot)
    {
        var player = FindEditablePlayer(playerId);
        if (player is null)
        {
            Session.AddToLog("対象の冒険者が見つかりません。");
            return false;
        }

        if (!player.Equipment.TryGetValue(slot, out var current) || current is null)
        {
            return false;
        }

        if (current.IsCurseBound)
        {
            var boundName = current.GetDisplayName(ItemRegistry.Get(current.DefinitionId));
            Session.AddToLog($"{player.Name}の『{boundName}』は呪いで固着しており外せない！（拠点で解呪費用 {current.CursedRing!.CurseRemovalCost}G が必要）");
            return false;
        }

        var removed = player.Unequip(slot);
        if (removed is null) return false;

        ReturnUnequippedItem(player, removed);
        var def = ItemRegistry.Get(removed.DefinitionId);
        Session.AddToLog($"{player.Name}は{removed.GetDisplayName(def)}を外した。");
        return true;
    }

    /// <summary>
    /// Purify and remove a curse-bound ring equipped on a player. Valid only in InBase state.
    /// </summary>
    public bool PurifyCursedRing(Guid playerId)
    {
        if (Session.CurrentStateId != GameState.InBase)
        {
            Session.AddToLog("呪いの指輪の解呪は拠点でのみ行える。");
            return false;
        }

        var player = FindEditablePlayer(playerId);
        if (player is null)
        {
            Session.AddToLog("対象の冒険者が見つかりません。");
            return false;
        }

        if (!player.Equipment.TryGetValue(EquipmentSlot.Accessory, out var ring)
            || ring is null
            || !ring.IsCurseBound
            || ring.CursedRing is null)
        {
            Session.AddToLog("解呪対象の呪いの指輪を装備していません。");
            return false;
        }

        if (player.IsImmortal)
        {
            Session.AddToLog($"{player.Name}の指輪は魂と融合しているため解呪できません。");
            return false;
        }

        int cost = ring.CursedRing.CurseRemovalCost;
        if (!Session.Party.SpendGold(cost))
        {
            Session.AddToLog($"解呪費用が足りません！（必要: {cost} ゴールド）");
            return false;
        }

        var removed = player.Unequip(EquipmentSlot.Accessory, force: true);
        if (removed is null) return false;

        ReturnUnequippedItem(player, removed);
        var displayName = removed.GetDisplayName(ItemRegistry.Get(removed.DefinitionId));
        Session.AddToLog($"{player.Name}の『{displayName}』を解呪して外した！（-{cost} ゴールド）");
        return true;
    }

    // ══════════════════════════════════════════════
    //  Shop
    // ══════════════════════════════════════════════

    /// <summary>
    /// Purchase items from the currently open dungeon shop.
    /// </summary>
    public bool BuyShopItem(string definitionId, int quantity = 1, Guid? buyerPlayerId = null)
    {
        if (Session.CurrentStateId != GameState.Shopping || quantity <= 0)
        {
            return false;
        }

        var stockItem = Session.CurrentShopStock.FirstOrDefault(s => s.DefinitionId == definitionId);
        if (stockItem is null || stockItem.Stock < quantity)
        {
            Session.AddToLog("その商品は在庫が足りません。");
            return false;
        }

        var def = ItemRegistry.Get(definitionId);
        if (def is null)
        {
            Session.AddToLog("不明なアイテムです。");
            return false;
        }

        var buyer = (buyerPlayerId.HasValue ? Session.Party.FindById(buyerPlayerId.Value) : null)
            ?? Session.Party.Members[0];

        if (!InventoryService.CanAdd(buyer.PersonalInventory, definitionId, quantity, ItemRegistry))
        {
            Session.AddToLog($"{buyer.Name}の所持重量が上限を超えます。");
            return false;
        }

        int totalPrice = stockItem.Price * quantity;
        bool paid = buyer.Gold >= totalPrice
            ? buyer.SpendGold(totalPrice)
            : Session.Party.SpendGold(totalPrice);

        if (!paid)
        {
            Session.AddToLog($"ゴールドが足りません！（必要: {totalPrice}）");
            return false;
        }

        var addResult = InventoryService.AddItem(buyer.PersonalInventory, definitionId, quantity, ItemRegistry);
        if (!addResult.Success)
        {
            buyer.AddGold(totalPrice);
            Session.AddToLog($"購入に失敗した: {addResult.FailureReason}");
            return false;
        }

        stockItem.Stock -= quantity;
        Session.AddToLog($"{buyer.Name}は{def.Name}x{quantity}を購入した！（-{totalPrice} ゴールド）");
        return true;
    }

    /// <summary>
    /// Leave the shop and return to dungeon exploration (or retreat if HP is critical).
    /// </summary>
    public void LeaveShop()
    {
        if (Session.CurrentStateId != GameState.Shopping) return;

        Session.AddToLog("ショップを出た。");
        var retreatReason = GetAutoRetreatReason();
        if (retreatReason is not null)
        {
            Session.AddToLog($"{retreatReason}！ 撤退を開始する！");
            TransitionTo(ReturningMode.CreateForSession(Session));
        }
        else
        {
            TransitionTo(new InDungeonMode());
        }
    }

    // ══════════════════════════════════════════════
    //  Base: Crafting & Enhancement
    // ══════════════════════════════════════════════

    /// <summary>
    /// Total quantity of an item accessible from base (stash + party inventories).
    /// </summary>
    public int GetAvailableBaseItemCount(string definitionId)
    {
        var stashCount = InventoryService.CountItem(Session.GetSharedInventory(InventoryKind.Stash), definitionId);
        var partyCount = Session.Party.Members.Sum(m => InventoryService.CountItem(m.PersonalInventory, definitionId));
        return stashCount + partyCount;
    }

    /// <summary>
    /// Configure the active crafting/enhancement policy and specialization target for the session.
    /// </summary>
    public void SetCraftingPolicy(
        CraftingPolicy policy,
        CraftingSpecialization specialization = CraftingSpecialization.Auto)
    {
        if (!Enum.IsDefined(policy)) policy = CraftingPolicy.Standard;
        if (!Enum.IsDefined(specialization)) specialization = CraftingSpecialization.Auto;
        Session.SelectedCraftingPolicy = policy;
        Session.SelectedCraftingSpecialization = specialization;
    }

    /// <summary>
    /// Calculate gold cost for a crafting recipe under the given (or active) policy.
    /// </summary>
    public int GetCraftingGoldCost(CraftingRecipe recipe, CraftingPolicy? policy = null)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        return CraftingCalculator.GetGoldCost(recipe.GoldCost, policy ?? Session.SelectedCraftingPolicy);
    }

    /// <summary>
    /// Calculate gold cost for enhancing an item at the given upgrade level under the given (or active) policy.
    /// </summary>
    public int GetEnhancementGoldCost(int currentUpgradeLevel, CraftingPolicy? policy = null)
        => CraftingCalculator.GetGoldCost(30 * (1 + currentUpgradeLevel), policy ?? Session.SelectedCraftingPolicy);

    /// <summary>
    /// Craft an item using a registered recipe and the active crafting policy. Valid only in InBase state.
    /// </summary>
    public bool CraftItem(string recipeId)
        => CraftItem(recipeId, Session.SelectedCraftingPolicy, Session.SelectedCraftingSpecialization);

    /// <summary>
    /// Craft an item using a registered recipe with an explicit crafting policy and specialization target. Valid only in InBase state.
    /// </summary>
    public bool CraftItem(
        string recipeId,
        CraftingPolicy policy,
        CraftingSpecialization specialization = CraftingSpecialization.Auto)
    {
        if (Session.CurrentStateId != GameState.InBase)
        {
            return false;
        }

        if (!Enum.IsDefined(policy)) policy = CraftingPolicy.Standard;
        if (!Enum.IsDefined(specialization)) specialization = CraftingSpecialization.Auto;

        var recipe = CraftingRegistry.Get(recipeId);
        if (recipe is null)
        {
            Session.AddToLog("レシピが見つかりません。");
            return false;
        }

        foreach (var ingredient in recipe.Ingredients)
        {
            if (GetAvailableBaseItemCount(ingredient.DefinitionId) < ingredient.Quantity)
            {
                var ingDef = ItemRegistry.Get(ingredient.DefinitionId);
                Session.AddToLog($"素材が足りません: {ingDef?.Name ?? ingredient.DefinitionId} x{ingredient.Quantity}");
                return false;
            }
        }

        int goldCost = CraftingCalculator.GetGoldCost(recipe.GoldCost, policy);
        if (Session.Party.TotalGold < goldCost)
        {
            Session.AddToLog($"ゴールドが足りません！（必要: {goldCost}）");
            return false;
        }

        var outputDef = ItemRegistry.Get(recipe.OutputDefinitionId);
        if (outputDef is null)
        {
            Session.AddToLog("生成対象のアイテム定義が見つかりません。");
            return false;
        }

        var consumedQualities = new List<ItemQuality>();
        foreach (var ingredient in recipe.Ingredients)
        {
            consumedQualities.AddRange(ConsumeBaseItemsWithQuality(ingredient.DefinitionId, ingredient.Quantity, policy));
        }

        if (goldCost > 0)
        {
            Session.Party.SpendGold(goldCost);
        }

        int armoryLevel = Session.Facilities.GetLevel(FacilityType.Armory);
        ItemQuality outputQuality = ItemQualityHelper.SupportsQuality(outputDef)
            ? CraftingCalculator.RollCraftedQuality(consumedQualities, policy, armoryLevel, Rng)
            : ItemQuality.Normal;

        EquipmentBonusData specBonus = EquipmentBonusData.None;
        CraftingSpecialization resolvedSpec = CraftingSpecialization.Auto;
        if (outputDef.Category == ItemCategory.Equipment
            && outputDef.EquipmentData is not null
            && outputDef.Id != ItemRegistry.CursedRingDefinitionId)
        {
            specBonus = CraftingCalculator.ComputeCraftSpecializationBonus(
                policy, specialization, outputDef.EquipmentData.Slot, outputQuality);
            resolvedSpec = CraftingPolicyHelper.ResolveSpecialization(specialization, outputDef.EquipmentData.Slot);
        }

        var stash = Session.GetSharedInventory(InventoryKind.Stash);
        if (outputDef.Category == ItemCategory.Equipment || specBonus.HasAnyBonus)
        {
            for (int i = 0; i < recipe.OutputQuantity; i++)
            {
                var instance = new ItemInstance(
                    recipe.OutputDefinitionId,
                    quantity: 1,
                    upgradeLevel: 0,
                    quality: outputQuality,
                    specializationBonus: specBonus);
                InventoryService.AddInstance(stash, instance, ItemRegistry);
            }
        }
        else
        {
            InventoryService.AddItem(
                stash,
                recipe.OutputDefinitionId,
                recipe.OutputQuantity,
                ItemRegistry,
                outputQuality);
        }

        var displaySample = new ItemInstance(
            recipe.OutputDefinitionId,
            quantity: 1,
            quality: outputQuality,
            specializationBonus: specBonus);
        var craftedDisplayName = displaySample.GetDisplayName(outputDef);
        var policyLabel = policy == CraftingPolicy.Specialized && specBonus.HasAnyBonus
            ? CraftingPolicyHelper.FormatPolicyLabel(policy, resolvedSpec)
            : CraftingPolicyHelper.GetPolicyDisplayName(policy);
        var qualityLabel = ItemQualityHelper.GetDisplayLabel(outputQuality);

        Session.AddToLog(
            $"加工成功！ [方針:{policyLabel} / 品質:{qualityLabel}] {craftedDisplayName}x{recipe.OutputQuantity} を作成した。（-{goldCost} G）");
        return true;
    }

    /// <summary>
    /// Returns the reason the party should automatically retreat, or null if continuing is safe.
    /// </summary>
    public string? GetAutoRetreatReason(bool includeInventoryCheck = true)
        => AutomationRuleEvaluator.EvaluateRetreat(
            Session,
            Automation,
            ItemRegistry,
            includeInventoryCheck)?.Reason;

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

    /// <summary>
    /// Enhance an equipped item on a party or reserve member using the active policy. Valid only in InBase state.
    /// </summary>
    public bool EnhanceEquippedItem(Guid playerId, EquipmentSlot slot)
        => EnhanceEquippedItem(playerId, slot, Session.SelectedCraftingPolicy, Session.SelectedCraftingSpecialization);

    /// <summary>
    /// Enhance an equipped item on a party or reserve member with an explicit policy. Valid only in InBase state.
    /// </summary>
    public bool EnhanceEquippedItem(
        Guid playerId,
        EquipmentSlot slot,
        CraftingPolicy policy,
        CraftingSpecialization specialization = CraftingSpecialization.Auto)
    {
        if (Session.CurrentStateId != GameState.InBase)
        {
            return false;
        }

        if (!Enum.IsDefined(policy)) policy = CraftingPolicy.Standard;
        if (!Enum.IsDefined(specialization)) specialization = CraftingSpecialization.Auto;

        var player = FindEditablePlayer(playerId);
        if (player is null || !player.Equipment.TryGetValue(slot, out var item) || item is null)
        {
            Session.AddToLog("強化対象の装備が見つかりません。");
            return false;
        }

        var def = ItemRegistry.Get(item.DefinitionId);
        if (def is null || def.Category != ItemCategory.Equipment || def.EquipmentData is null)
        {
            return false;
        }

        return TryEnhanceInstance(item, def.EquipmentData.Slot, $"{player.Name}の", def.Name, policy, specialization);
    }

    /// <summary>
    /// Enhance an equipment item stored in Stash using the active policy. Valid only in InBase state.
    /// </summary>
    public bool EnhanceStashEquipment(string definitionId)
        => EnhanceStashEquipment(definitionId, Session.SelectedCraftingPolicy, Session.SelectedCraftingSpecialization);

    /// <summary>
    /// Enhance an equipment item stored in Stash with an explicit policy. Valid only in InBase state.
    /// </summary>
    public bool EnhanceStashEquipment(
        string definitionId,
        CraftingPolicy policy,
        CraftingSpecialization specialization = CraftingSpecialization.Auto)
    {
        if (Session.CurrentStateId != GameState.InBase)
        {
            return false;
        }

        if (!Enum.IsDefined(policy)) policy = CraftingPolicy.Standard;
        if (!Enum.IsDefined(specialization)) specialization = CraftingSpecialization.Auto;

        var def = ItemRegistry.Get(definitionId);
        if (def is null || def.Category != ItemCategory.Equipment || def.EquipmentData is null)
        {
            return false;
        }

        var stash = Session.GetSharedInventory(InventoryKind.Stash);
        var entry = stash.Entries
            .Where(e => e.DefinitionId == definitionId && e.Quantity > 0)
            .OrderByDescending(e => e.Item.UpgradeLevel)
            .ThenByDescending(e => e.Item.Quality)
            .FirstOrDefault();

        if (entry is null)
        {
            Session.AddToLog("倉庫に強化対象の装備がありません。");
            return false;
        }

        if (entry.Item.IsCursedRing)
        {
            Session.AddToLog("呪いの指輪は鍛冶強化できない。");
            return false;
        }

        if (entry.Quantity > 1)
        {
            int oreCost = 1 + entry.Item.UpgradeLevel;
            int goldCost = CraftingCalculator.GetGoldCost(30 * (1 + entry.Item.UpgradeLevel), policy);
            if (!CanPayEnhancement(oreCost, goldCost))
            {
                return false;
            }

            var splitItem = new ItemInstance(
                entry.DefinitionId,
                1,
                entry.Item.UpgradeLevel,
                quality: entry.Item.Quality,
                specializationBonus: entry.Item.SpecializationBonus);
            if (!TryEnhanceInstance(splitItem, def.EquipmentData.Slot, "倉庫の", def.Name, policy, specialization))
            {
                return false;
            }

            entry.Quantity -= 1;
            stash.Entries.Add(new InventoryEntry(splitItem));
            return true;
        }

        return TryEnhanceInstance(entry.Item, def.EquipmentData.Slot, "倉庫の", def.Name, policy, specialization);
    }

    // ══════════════════════════════════════════════
    //  Base: Hiring & Party Formation
    // ══════════════════════════════════════════════

    /// <summary>
    /// Hire a new adventurer into ReserveMembers. Valid only in InBase state.
    /// </summary>
    public bool HireMember(string name)
    {
        if (Session.CurrentStateId != GameState.InBase)
        {
            return false;
        }

        var trimmedName = name?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(trimmedName))
        {
            Session.AddToLog("雇用する冒険者の名前を入力してください。");
            return false;
        }

        if (!Session.Party.SpendGold(HireMemberGoldCost))
        {
            Session.AddToLog($"雇用費が足りません！（必要: {HireMemberGoldCost} ゴールド）");
            return false;
        }

        var recruit = new Player(trimmedName) { Gold = 0 };
        Session.ReserveMembers.Add(recruit);
        Session.AddToLog($"新たな冒険者 {trimmedName} を雇用した！（-{HireMemberGoldCost} ゴールド）");
        return true;
    }

    /// <summary>
    /// Move a reserve adventurer into the active expedition party. Valid only in InBase state.
    /// </summary>
    public bool AddToParty(Guid reservePlayerId)
    {
        if (Session.CurrentStateId != GameState.InBase)
        {
            return false;
        }

        var index = Session.ReserveMembers.FindIndex(p => p.Id == reservePlayerId);
        if (index < 0)
        {
            return false;
        }

        var member = Session.ReserveMembers[index];
        if (!Session.Party.AddMember(member))
        {
            Session.AddToLog($"パーティ上限（{Party.MaxMembers}人）に達しているため編成できません。");
            return false;
        }

        Session.ReserveMembers.RemoveAt(index);
        Session.AddToLog($"{member.Name}を遠征パーティに編入した。");
        return true;
    }

    /// <summary>
    /// Move an active party member back to ReserveMembers. Valid only in InBase state.
    /// </summary>
    public bool RemoveFromParty(Guid partyPlayerId)
    {
        if (Session.CurrentStateId != GameState.InBase)
        {
            return false;
        }

        if (!Session.Party.RemoveMember(partyPlayerId, out var removed) || removed is null)
        {
            Session.AddToLog("パーティを0人にすることはできません。");
            return false;
        }

        Session.ReserveMembers.Add(removed);
        Session.AddToLog($"{removed.Name}を待機メンバーへ移した。");
        return true;
    }

    /// <summary>
    /// Swap an active party member with a reserve member. Valid only in InBase state.
    /// </summary>
    public bool SwapPartyMember(Guid partyPlayerId, Guid reservePlayerId)
    {
        if (Session.CurrentStateId != GameState.InBase)
        {
            return false;
        }

        var reserveIndex = Session.ReserveMembers.FindIndex(p => p.Id == reservePlayerId);
        if (reserveIndex < 0)
        {
            return false;
        }

        var incoming = Session.ReserveMembers[reserveIndex];
        if (!Session.Party.SwapMember(partyPlayerId, incoming, out var outgoing) || outgoing is null)
        {
            return false;
        }

        Session.ReserveMembers[reserveIndex] = outgoing;
        Session.AddToLog($"{outgoing.Name}と{incoming.Name}を交代した。");
        return true;
    }

    /// <summary>
    /// Retire an adventurer at base, salvaging equipment/inventory and storing a cursed ring in Stash.
    /// </summary>
    public bool RetireAdventurer(Guid playerId)
        => RetireAdventurer(playerId, out _);

    /// <summary>
    /// Retire an adventurer at base and output the generated cursed ring instance.
    /// </summary>
    public bool RetireAdventurer(Guid playerId, out ItemInstance? createdRing)
    {
        createdRing = null;
        if (Session.CurrentStateId != GameState.InBase)
        {
            Session.AddToLog("冒険者の引退は拠点でのみ行えます。");
            return false;
        }

        var inParty = Session.Party.FindById(playerId) is not null;
        var player = inParty
            ? Session.Party.FindById(playerId)
            : Session.ReserveMembers.FirstOrDefault(p => p.Id == playerId);

        if (player is null)
        {
            Session.AddToLog("対象の冒険者が見つかりません。");
            return false;
        }

        if (player.IsImmortal)
        {
            Session.AddToLog($"{player.Name}は不死者のため引退できません。");
            return false;
        }

        if (inParty && Session.Party.Members.Count == 1 && Session.ReserveMembers.Count == 0)
        {
            Session.AddToLog("他に冒険者がいないため引退できません。先に新しい冒険者を雇用してください。");
            return false;
        }

        createdRing = CursedRingFactory.CreateFrom(player, InheritanceOrigin.Retirement);
        SalvagePlayerItemsToStash(player);

        if (!inParty)
        {
            Session.ReserveMembers.Remove(player);
            if (player.Gold > 0)
            {
                Session.Party.Members[0].AddGold(player.Gold);
                player.Gold = 0;
            }
        }
        else if (Session.Party.Members.Count > 1)
        {
            Session.Party.RemoveMember(player.Id, out _);
        }
        else
        {
            var successor = Session.ReserveMembers.FirstOrDefault(r => r.IsAlive)
                            ?? Session.ReserveMembers[0];
            Session.ReserveMembers.Remove(successor);
            Session.Party.SwapMember(player.Id, successor, out _);
            Session.AddToLog($"{successor.Name}が後継者として遠征パーティを引き継いだ。");
        }

        var stash = Session.GetSharedInventory(InventoryKind.Stash);
        InventoryService.AddInstance(stash, createdRing, ItemRegistry);

        var ringName = createdRing.GetDisplayName(ItemRegistry.Get(createdRing.DefinitionId));
        Session.AddToLog($"{player.Name}は引退し、『{ringName}』が倉庫に納められた。（{createdRing.CursedRing!.FormatShortEffects()}）");
        return true;
    }

    /// <summary>
    /// Handles an adventurer falling in combat: generates a cursed ring in Stash,
    /// salvages items when applicable, and either continues, promotes a reserve member, or ends the run.
    /// Returns true if the game transitioned to GameOver.
    /// </summary>
    internal bool HandleAdventurerDeathInCombat(Player fallen)
    {
        var stash = Session.GetSharedInventory(InventoryKind.Stash);
        if (fallen.IsImmortal)
        {
            // Soul annihilation: the soul is already fused with its ring, so no new ring is created.
            // The fused ring (generation preserved) and other gear return to the stash so the lineage continues.
            SalvagePlayerItemsToStash(fallen);
            Session.AddToLog($"不死者 {fallen.Name}の魂は消滅した…融合していた指輪と装備は倉庫へ還った。");
        }
        else
        {
            var createdRing = CursedRingFactory.CreateFrom(fallen, InheritanceOrigin.Death);
            InventoryService.AddInstance(stash, createdRing, ItemRegistry);

            var ringName = createdRing.GetDisplayName(ItemRegistry.Get(createdRing.DefinitionId));
            Session.AddToLog($"{fallen.Name}は戦死した…『{ringName}』が倉庫へ届けられた。（{createdRing.CursedRing!.FormatShortEffects()}）");
        }

        if (!Session.Party.AllDown)
        {
            SalvagePlayerItemsToStash(fallen);
            Session.Party.RemoveMember(fallen.Id, out _);
            return false;
        }

        var successor = Session.ReserveMembers.FirstOrDefault(r => r.IsAlive);
        if (successor is not null)
        {
            foreach (var member in Session.Party.Members.ToList())
            {
                SalvagePlayerItemsToStash(member);
            }

            Session.ReserveMembers.Remove(successor);
            var otherDead = Session.Party.Members.Where(m => m.Id != fallen.Id).Select(m => m.Id).ToList();
            Session.Party.SwapMember(fallen.Id, successor, out _);
            foreach (var deadId in otherDead)
            {
                Session.Party.RemoveMember(deadId, out _);
            }

            Session.AddToLog($"遠征パーティは全滅したが、待機メンバー {successor.Name} が遺志を継いで拠点から再起する！");
            TransitionTo(new InBaseMode());
            return false;
        }

        Session.CurrentStateId = GameState.GameOver;
        Session.AddToLog("パーティは力尽きた...");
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

    // ══════════════════════════════════════════════
    //  Immortality (Phase 3 Step 5)
    // ══════════════════════════════════════════════

    /// <summary>
    /// Evaluate immortality requirements and ritual affordability for a party or reserve member.
    /// Returns null when the adventurer is not found. Does not consume RNG.
    /// </summary>
    public ImmortalityEvaluation? GetImmortalityEvaluation(Guid playerId)
    {
        var player = Session.Party.FindById(playerId)
                     ?? Session.ReserveMembers.FirstOrDefault(p => p.Id == playerId);
        return player is null ? null : EvaluateImmortality(player);
    }

    /// <summary>
    /// Evaluate immortality requirements and ritual affordability for the given adventurer.
    /// </summary>
    public ImmortalityEvaluation EvaluateImmortality(Player player)
        => ImmortalityRules.Evaluate(
            player,
            Session.DeepestFloorReached,
            Session.Party.TotalGold,
            GetAvailableBaseItemCount(ImmortalityRules.RitualMaterialId));

    /// <summary>
    /// Perform the immortality ritual at base, consuming gold and materials.
    /// Fails without side effects when not in base, requirements are unmet, or cost cannot be paid.
    /// </summary>
    public bool PerformImmortalityRitual(Guid playerId)
    {
        if (Session.CurrentStateId != GameState.InBase)
        {
            Session.AddToLog("不死化の儀式は拠点でのみ行えます。");
            return false;
        }

        var player = Session.Party.FindById(playerId)
                     ?? Session.ReserveMembers.FirstOrDefault(p => p.Id == playerId);
        if (player is null)
        {
            Session.AddToLog("対象の冒険者が見つかりません。");
            return false;
        }

        var evaluation = EvaluateImmortality(player);
        if (evaluation.IsAlreadyImmortal)
        {
            Session.AddToLog($"{player.Name}は既に不死者です。");
            return false;
        }

        if (!evaluation.ConditionsMet)
        {
            Session.AddToLog($"{player.Name}は不死化の条件を満たしていません。（{evaluation.FormatSummary()}）");
            return false;
        }

        if (!evaluation.CanAffordMaterial)
        {
            Session.AddToLog($"儀式の素材が足りません！（必要: 鉄鉱石 x{ImmortalityRules.RitualMaterialCost}）");
            return false;
        }

        if (!evaluation.CanAffordGold)
        {
            Session.AddToLog($"儀式のゴールドが足りません！（必要: {ImmortalityRules.RitualGoldCost} ゴールド）");
            return false;
        }

        ConsumeBaseItems(ImmortalityRules.RitualMaterialId, ImmortalityRules.RitualMaterialCost);
        Session.Party.SpendGold(ImmortalityRules.RitualGoldCost);

        player.IsImmortal = true;
        player.ImmortalReviveAvailable = true;

        var ring = player.EquippedCursedRing;
        string ringText = ring is null ? "" : $"第{ring.Generation}代『{ring.PredecessorName}』の指輪と魂が融合し、";
        Session.AddToLog($"不死化の儀式が成功！ {ringText}{player.Name}は不死者となった。（-{ImmortalityRules.FormatCost()}）");
        Session.AddToLog("【不死者】不滅の加護（1遠征1回の復帰）を得た代わりに、引退・解呪が不可となり休息回復量が半減する。");
        return true;
    }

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

    // ── Private helpers ──

    private Player? FindEditablePlayer(Guid playerId)
    {
        var active = Session.Party.FindById(playerId);
        if (active is not null) return active;

        return Session.CurrentStateId == GameState.InBase
            ? Session.ReserveMembers.FirstOrDefault(p => p.Id == playerId)
            : null;
    }

    private void ReturnUnequippedItem(Player player, ItemInstance item)
    {
        var stash = Session.GetSharedInventory(InventoryKind.Stash);
        if (Session.CurrentStateId == GameState.InBase)
        {
            InventoryService.AddInstance(stash, item, ItemRegistry);
            return;
        }

        var result = InventoryService.AddInstance(player.PersonalInventory, item, ItemRegistry);
        if (!result.Success)
        {
            InventoryService.AddInstance(stash, item, ItemRegistry);
        }
    }

    private static readonly ItemQuality[] HighQualityFirst =
    [
        ItemQuality.Legendary,
        ItemQuality.Rare,
        ItemQuality.Fine,
        ItemQuality.Normal,
        ItemQuality.Poor
    ];

    private static readonly ItemQuality[] LowQualityFirst =
    [
        ItemQuality.Poor,
        ItemQuality.Normal,
        ItemQuality.Fine,
        ItemQuality.Rare,
        ItemQuality.Legendary
    ];

    private void ConsumeBaseItems(string definitionId, int quantity)
        => ConsumeBaseItemsWithQuality(definitionId, quantity, CraftingPolicy.Rush);

    private List<ItemQuality> ConsumeBaseItemsWithQuality(string definitionId, int quantity, CraftingPolicy policy)
    {
        var consumed = new List<ItemQuality>(Math.Max(0, quantity));
        int remaining = quantity;
        if (remaining <= 0) return consumed;

        var qualityOrder = policy == CraftingPolicy.Rush ? LowQualityFirst : HighQualityFirst;
        var containers = new List<InventoryContainer>(1 + Session.Party.Members.Count)
        {
            Session.GetSharedInventory(InventoryKind.Stash)
        };
        foreach (var member in Session.Party.Members)
        {
            containers.Add(member.PersonalInventory);
        }

        foreach (var quality in qualityOrder)
        {
            if (remaining <= 0) break;

            foreach (var container in containers)
            {
                if (remaining <= 0) break;
                int available = InventoryService.CountItem(container, definitionId, quality);
                if (available <= 0) continue;

                int toRemove = Math.Min(remaining, available);
                InventoryService.RemoveItem(container, definitionId, toRemove, quality);
                for (int i = 0; i < toRemove; i++)
                {
                    consumed.Add(quality);
                }
                remaining -= toRemove;
            }
        }

        return consumed;
    }

    private bool CanPayEnhancement(int oreCost, int goldCost)
    {
        if (GetAvailableBaseItemCount(BaseFacilities.UpgradeMaterialId) < oreCost)
        {
            Session.AddToLog($"強化素材が足りません！（必要: 鉄鉱石 x{oreCost}）");
            return false;
        }

        if (Session.Party.TotalGold < goldCost)
        {
            Session.AddToLog($"強化費用が足りません！（必要: {goldCost} ゴールド）");
            return false;
        }

        return true;
    }

    private bool TryEnhanceInstance(
        ItemInstance item,
        EquipmentSlot slot,
        string ownerPrefix,
        string baseItemName,
        CraftingPolicy policy,
        CraftingSpecialization specialization)
    {
        if (item.IsCursedRing)
        {
            Session.AddToLog("呪いの指輪は鍛冶強化できない。");
            return false;
        }

        int oreCost = 1 + item.UpgradeLevel;
        int goldCost = CraftingCalculator.GetGoldCost(30 * (1 + item.UpgradeLevel), policy);

        if (!CanPayEnhancement(oreCost, goldCost))
        {
            return false;
        }

        var consumedOres = ConsumeBaseItemsWithQuality(BaseFacilities.UpgradeMaterialId, oreCost, policy);
        Session.Party.SpendGold(goldCost);

        var beforeQuality = item.Quality;
        item.UpgradeLevel++;
        int armoryLevel = Session.Facilities.GetLevel(FacilityType.Armory);
        item.Quality = CraftingCalculator.RollEnhancedQuality(beforeQuality, consumedOres, policy, armoryLevel, Rng);

        var addedSpec = CraftingCalculator.ComputeEnhanceSpecializationBonus(policy, specialization, slot);
        if (addedSpec.HasAnyBonus)
        {
            item.SpecializationBonus = item.SpecializationBonus.Add(addedSpec);
        }

        var resolvedSpec = CraftingPolicyHelper.ResolveSpecialization(specialization, slot);
        var policyLabel = policy == CraftingPolicy.Specialized && addedSpec.HasAnyBonus
            ? CraftingPolicyHelper.FormatPolicyLabel(policy, resolvedSpec)
            : CraftingPolicyHelper.GetPolicyDisplayName(policy);
        var qualityChange = beforeQuality == item.Quality
            ? $"品質:{ItemQualityHelper.GetDisplayLabel(item.Quality)}"
            : $"品質:{ItemQualityHelper.GetDisplayLabel(beforeQuality)}→{ItemQualityHelper.GetDisplayLabel(item.Quality)}";
        var specSuffix = addedSpec.HasAnyBonus ? $" / 特化:{addedSpec.FormatCompactLabel()}" : "";
        var qualifiedBeforeName = ItemQualityHelper.FormatName(baseItemName, item.Quality);

        Session.AddToLog(
            $"{ownerPrefix}{qualifiedBeforeName}を +{item.UpgradeLevel} に強化した！ [方針:{policyLabel} / {qualityChange}{specSuffix}]（-{oreCost} 鉄鉱石, -{goldCost} G）");
        return true;
    }

    private void SalvagePlayerItemsToStash(Player player)
    {
        var stash = Session.GetSharedInventory(InventoryKind.Stash);

        foreach (var slot in Enum.GetValues<EquipmentSlot>())
        {
            var removed = player.Unequip(slot, force: true);
            if (removed is not null)
            {
                InventoryService.AddInstance(stash, removed, ItemRegistry);
            }
        }

        var entriesCopy = player.PersonalInventory.Entries.ToList();
        foreach (var entry in entriesCopy)
        {
            if (entry.Quantity <= 0) continue;

            var result = InventoryService.AddInstance(stash, entry.Item, ItemRegistry);
            if (result.Success)
            {
                player.PersonalInventory.Entries.Remove(entry);
            }
        }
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

        return new ShoppingMode { ActionTimer = data.ActionTimer };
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
            IsFullyRecovered = Session.Party.IsFullyHealed
        };
    }
}
