using Game.Core.Adventurers;
using Game.Core.Base;
using Game.Core.Crafting;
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
    public AutomationStateData Automation { get; private set; } = new();

    public event Action? GameSaved;

    public GameEngine(ISaveStorage? saveStorage = null)
    {
        _saveStorage = saveStorage;
        // Initialized to a stub session in MainMenu state
        Session = new GameSession(new Party([new Player("冒険者")]));
        Rng = new XoshiroRng(0);
        ItemRegistry = ItemRegistry.CreateDefault();
        CraftingRegistry = CraftingRegistry.CreateDefault();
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

        var members = names.Select(name =>
        {
            var stats = AdventurerStatsFactory.Generate(Rng);
            var traits = TraitFactory.GenerateTraits(Rng);
            return new Player(name, stats, traits: traits);
        }).ToList();
        var party = new Party(members);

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
    {
        if (!Automation.AutoReturnEnabled)
            return false;

        double threshold = Math.Clamp(Automation.RetreatHpThreshold, 0.0, 1.0);
        return Session.Party.ShouldRetreatAt(threshold);
    }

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
            AwardHealingProficiency(player, healed);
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

        if (source is null || !InventoryService.TryTakeOneInstance(source, definitionId, out var consumedItem) || consumedItem is null)
        {
            Session.AddToLog($"{def.Name}を所持していません。");
            return false;
        }

        int hpBefore = player.CurrentHp;
        effect.Apply(player, consumedItem);
        int healed = player.CurrentHp - hpBefore;
        var formattedName = ItemQualityHelper.FormatItemName(def.Name, consumedItem);
        Session.AddToLog($"{player.Name}は{formattedName}を使用した！（HP +{healed}）");
        AwardHealingProficiency(player, healed);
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

        var formattedName = ItemQualityHelper.FormatItemName(def.Name, instance);
        Session.AddToLog($"{player.Name}は{formattedName}を装備した。");
        return true;
    }

    /// <summary>
    /// Unequip an item from the given slot and store it in stash (in base) or personal inventory.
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

        var removed = player.Unequip(slot);
        if (removed is null) return false;

        ReturnUnequippedItem(player, removed);
        var def = ItemRegistry.Get(removed.DefinitionId);
        var formattedName = ItemQualityHelper.FormatItemName(def?.Name ?? removed.DefinitionId, removed);
        Session.AddToLog($"{player.Name}は{formattedName}を外した。");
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
        if (Session.Party.ShouldRetreat)
        {
            Session.AddToLog("HP危険！ 撤退を開始する！");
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

    /// <summary>Outcome of the most recent successful crafting operation.</summary>
    public CraftingOutcome? LastCraftingOutcome { get; private set; }

    /// <summary>The adventurer who will be chosen by default for base crafting.</summary>
    public Player? GetActiveBaseCrafter() => ResolveBaseCrafter(null);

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
    /// Craft an item using a registered recipe (backward-compatible overload).
    /// </summary>
    public bool CraftItem(string recipeId, Guid? crafterPlayerId)
        => CraftItem(recipeId, CraftingPolicy.Standard, crafterPlayerId);

    /// <summary>
    /// Craft an item using a registered recipe and crafting policy. Valid only in InBase state.
    /// </summary>
    public bool CraftItem(string recipeId, CraftingPolicy policy = CraftingPolicy.Standard, Guid? crafterPlayerId = null)
        => TryCraftItem(recipeId, policy, crafterPlayerId, out _);

    /// <summary>
    /// Craft an item using a registered recipe and crafting policy, returning the detailed outcome.
    /// </summary>
    public bool TryCraftItem(
        string recipeId,
        CraftingPolicy policy,
        Guid? crafterPlayerId,
        out CraftingOutcome? outcome)
    {
        outcome = null;
        if (Session.CurrentStateId != GameState.InBase)
        {
            return false;
        }

        var recipe = CraftingRegistry.Get(recipeId);
        if (recipe is null)
        {
            Session.AddToLog("レシピが見つかりません。");
            return false;
        }

        var normalizedPolicy = CraftingPolicyHelper.Normalize(policy);
        var policySpec = CraftingPolicyHelper.GetSpec(normalizedPolicy);
        int effectiveGoldCost = CraftingPolicyHelper.GetEffectiveGoldCost(recipe.GoldCost, normalizedPolicy);

        foreach (var ingredient in recipe.Ingredients)
        {
            if (GetAvailableBaseItemCount(ingredient.DefinitionId) < ingredient.Quantity)
            {
                var ingDef = ItemRegistry.Get(ingredient.DefinitionId);
                Session.AddToLog($"素材が足りません: {ingDef?.Name ?? ingredient.DefinitionId} x{ingredient.Quantity}");
                return false;
            }
        }

        if (Session.Party.TotalGold < effectiveGoldCost)
        {
            Session.AddToLog($"ゴールドが足りません！（必要: {effectiveGoldCost}）");
            return false;
        }

        var outputDef = ItemRegistry.Get(recipe.OutputDefinitionId);
        if (outputDef is null)
        {
            Session.AddToLog("生成対象のアイテム定義が見つかりません。");
            return false;
        }

        var crafter = ResolveBaseCrafter(crafterPlayerId);
        if (crafterPlayerId.HasValue && crafter is null)
        {
            Session.AddToLog("加工担当の冒険者が見つかりません。");
            return false;
        }

        var consumedQualities = new List<ItemQuality>();
        bool usesOre = false;
        foreach (var ingredient in recipe.Ingredients)
        {
            var ingDef = ItemRegistry.Get(ingredient.DefinitionId);
            if (ingDef is not null && ingDef.Tags.Contains("ore"))
            {
                usesOre = true;
            }

            consumedQualities.AddRange(
                ConsumeBaseItemsWithQuality(ingredient.DefinitionId, ingredient.Quantity, policySpec.PreferHighQualityMaterials));
        }

        if (effectiveGoldCost > 0)
        {
            Session.Party.SpendGold(effectiveGoldCost);
        }

        outcome = CraftingCalculator.Evaluate(
            recipe,
            outputDef,
            normalizedPolicy,
            crafter,
            consumedQualities,
            usesOre,
            Rng);
        LastCraftingOutcome = outcome;

        var stash = Session.GetSharedInventory(InventoryKind.Stash);
        if (outputDef.Category == ItemCategory.Equipment)
        {
            var craftedInstance = new ItemInstance(
                recipe.OutputDefinitionId,
                outcome.OutputQuantity,
                outcome.BonusUpgradeLevel,
                outcome.OutputQuality,
                outcome.Specialization);
            InventoryService.AddInstance(stash, craftedInstance, ItemRegistry);
        }
        else
        {
            InventoryService.AddItem(
                stash,
                recipe.OutputDefinitionId,
                outcome.OutputQuantity,
                ItemRegistry,
                outcome.OutputQuality,
                outcome.Specialization);
        }

        var outputLabel = ItemQualityHelper.FormatItemName(
            outputDef.Name,
            outcome.OutputQuality,
            outcome.BonusUpgradeLevel,
            outcome.Specialization);
        Session.AddToLog(
            $"加工成功！ [{policySpec.DisplayName}] {outputLabel} x{outcome.OutputQuantity} を作成した。（品質スコア:{outcome.FinalQualityScore} / 担当:{outcome.CrafterName} / -{effectiveGoldCost}G）");

        if (crafter is not null)
        {
            AwardCraftingProficiency(crafter, policySpec.ProficiencyXp);
        }

        return true;
    }

    /// <summary>
    /// Returns the reason the party should automatically retreat, or null if continuing is safe.
    /// </summary>
    public string? GetAutoRetreatReason(bool includeInventoryCheck = true)
    {
        if (ShouldRetreat())
            return "HP危険";

        if (includeInventoryCheck && Session.Party.IsInventoryFull(ItemRegistry, InventoryRetreatThreshold))
            return "インベントリ満杯";

        return null;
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

    /// <summary>
    /// Enhance an equipped item on a party or reserve member. Valid only in InBase state.
    /// </summary>
    public bool EnhanceEquippedItem(Guid playerId, EquipmentSlot slot)
    {
        if (Session.CurrentStateId != GameState.InBase)
        {
            return false;
        }

        var player = FindEditablePlayer(playerId);
        if (player is null || !player.Equipment.TryGetValue(slot, out var item) || item is null)
        {
            Session.AddToLog("強化対象の装備が見つかりません。");
            return false;
        }

        var def = ItemRegistry.Get(item.DefinitionId);
        if (def is null || def.Category != ItemCategory.Equipment)
        {
            return false;
        }

        return TryEnhanceInstance(item, $"{player.Name}の{def.Name}");
    }

    /// <summary>
    /// Enhance an equipment item stored in Stash. Valid only in InBase state.
    /// </summary>
    public bool EnhanceStashEquipment(string definitionId)
    {
        if (Session.CurrentStateId != GameState.InBase)
        {
            return false;
        }

        var def = ItemRegistry.Get(definitionId);
        if (def is null || def.Category != ItemCategory.Equipment)
        {
            return false;
        }

        var stash = Session.GetSharedInventory(InventoryKind.Stash);
        var entry = stash.Entries
            .Where(e => e.DefinitionId == definitionId && e.Quantity > 0)
            .OrderByDescending(e => e.Item.UpgradeLevel)
            .ThenByDescending(e => (int)ItemQualityHelper.Normalize(e.Item.Quality))
            .FirstOrDefault();

        if (entry is null)
        {
            Session.AddToLog("倉庫に強化対象の装備がありません。");
            return false;
        }

        if (entry.Quantity > 1)
        {
            int oreCost = 1 + entry.Item.UpgradeLevel;
            int goldCost = 30 * (1 + entry.Item.UpgradeLevel);
            if (!CanPayEnhancement(oreCost, goldCost))
            {
                return false;
            }

            ConsumeBaseItems(BaseFacilities.UpgradeMaterialId, oreCost);
            Session.Party.SpendGold(goldCost);

            entry.Quantity -= 1;
            var upgraded = new ItemInstance(
                entry.DefinitionId,
                1,
                entry.Item.UpgradeLevel + 1,
                entry.Item.Quality,
                entry.Item.Specialization);
            stash.Entries.Add(new InventoryEntry(upgraded));
            Session.AddToLog($"倉庫の{def.Name}を +{upgraded.UpgradeLevel} に強化した！（-{oreCost} 鉄鉱石, -{goldCost} G）");
            var crafter = ResolveBaseCrafter(null);
            if (crafter is not null)
            {
                AwardCraftingProficiency(crafter, 3);
            }
            return true;
        }

        return TryEnhanceInstance(entry.Item, $"倉庫の{def.Name}");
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

        var stats = AdventurerStatsFactory.Generate(Rng);
        var traits = TraitFactory.GenerateTraits(Rng);
        var recruit = new Player(trimmedName, stats, traits: traits) { Gold = 0 };
        Session.ReserveMembers.Add(recruit);
        var topRole = recruit.Aptitude.TopRoles(1).First();
        var traitText = traits.Count > 0
            ? string.Join(" / ", traits.Select(TraitFactory.GetDisplayName))
            : "なし";
        Session.AddToLog($"新たな冒険者 {trimmedName} を雇用した！（おすすめ役職: {RoleAptitude.GetDisplayName(topRole)} / 特性: {traitText} / -{HireMemberGoldCost} ゴールド）");
        return true;
    }

    /// <summary>
    /// Assign or clear an adventurer's role. Valid only in InBase state.
    /// </summary>
    public bool AssignRole(Guid playerId, AdventurerRole? role)
    {
        if (Session.CurrentStateId != GameState.InBase)
        {
            return false;
        }

        var player = FindEditablePlayer(playerId);
        if (player is null)
        {
            Session.AddToLog("対象の冒険者が見つかりません。");
            return false;
        }

        if (role.HasValue && !Enum.IsDefined(role.Value))
        {
            return false;
        }

        if (player.AssignedRole == role)
        {
            return true;
        }

        player.AssignedRole = role;
        if (role.HasValue)
        {
            Session.AddToLog($"{player.Name}の役職を「{RoleAptitude.GetDisplayName(role.Value)}」（適性:{player.Aptitude.GetScore(role.Value)}）に任命した。");
        }
        else
        {
            Session.AddToLog($"{player.Name}の役職を解除した。");
        }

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
            var grouped = source.Entries
                .GroupBy(e => e.DefinitionId)
                .Select(g => (DefinitionId: g.Key, Quantity: g.Sum(e => e.Quantity)))
                .ToList();

            foreach (var (defId, qty) in grouped)
            {
                if (qty <= 0) continue;

                var result = InventoryService.MoveItem(source, stash, defId, qty, ItemRegistry);
                if (result.Success)
                {
                    movedByItem[defId] = movedByItem.GetValueOrDefault(defId) + qty;
                    totalMoved += qty;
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
                $"{ItemRegistry.Get(kv.Key)?.Name ?? kv.Key} x{kv.Value}"));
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
    /// Launch a new expedition from base. Only valid in InBase state.
    /// </summary>
    public void LaunchExpedition()
    {
        if (Session.CurrentStateId != GameState.InBase) return;
        Session.RoomsExplored = 0;
        Session.CurrentEnemy = null;
        Session.ExpeditionCount++;
        Session.AddToLog($"第{Session.CurrentFloor}階への遠征（第{Session.ExpeditionCount}回）を開始！");
        TransitionTo(new InDungeonMode());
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
            AutomationState = new AutomationStateData
            {
                RetreatHpThreshold = Math.Clamp(Automation.RetreatHpThreshold, 0.0, 1.0),
                AutoReturnEnabled = Automation.AutoReturnEnabled,
                AutoReexpeditionEnabled = Automation.AutoReexpeditionEnabled,
                TaskQueue = new List<string>(Automation.TaskQueue)
            }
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

        var automation = data.AutomationState ?? new AutomationStateData();
        Automation = new AutomationStateData
        {
            RetreatHpThreshold = Math.Clamp(automation.RetreatHpThreshold, 0.0, 1.0),
            AutoReturnEnabled = automation.AutoReturnEnabled,
            AutoReexpeditionEnabled = automation.AutoReexpeditionEnabled,
            TaskQueue = new List<string>(automation.TaskQueue ?? [])
        };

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

    private void ConsumeBaseItems(string definitionId, int quantity)
    {
        int remaining = quantity;
        if (remaining <= 0) return;

        var stash = Session.GetSharedInventory(InventoryKind.Stash);
        int fromStash = Math.Min(remaining, InventoryService.CountItem(stash, definitionId));
        if (fromStash > 0)
        {
            InventoryService.RemoveItem(stash, definitionId, fromStash);
            remaining -= fromStash;
        }

        foreach (var member in Session.Party.Members)
        {
            if (remaining <= 0) break;
            int fromMember = Math.Min(remaining, InventoryService.CountItem(member.PersonalInventory, definitionId));
            if (fromMember > 0)
            {
                InventoryService.RemoveItem(member.PersonalInventory, definitionId, fromMember);
                remaining -= fromMember;
            }
        }
    }

    private List<ItemQuality> ConsumeBaseItemsWithQuality(string definitionId, int quantity, bool preferHighQuality)
    {
        var consumed = new List<ItemQuality>();
        int remaining = quantity;
        if (remaining <= 0) return consumed;

        var stash = Session.GetSharedInventory(InventoryKind.Stash);
        int fromStash = Math.Min(remaining, InventoryService.CountItem(stash, definitionId));
        if (fromStash > 0 && InventoryService.TryRemoveItemsWithQuality(stash, definitionId, fromStash, preferHighQuality, out var stashQualities))
        {
            consumed.AddRange(stashQualities);
            remaining -= fromStash;
        }

        foreach (var member in Session.Party.Members)
        {
            if (remaining <= 0) break;
            int fromMember = Math.Min(remaining, InventoryService.CountItem(member.PersonalInventory, definitionId));
            if (fromMember > 0 && InventoryService.TryRemoveItemsWithQuality(member.PersonalInventory, definitionId, fromMember, preferHighQuality, out var memberQualities))
            {
                consumed.AddRange(memberQualities);
                remaining -= fromMember;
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

    private bool TryEnhanceInstance(ItemInstance item, string label)
    {
        int oreCost = 1 + item.UpgradeLevel;
        int goldCost = 30 * (1 + item.UpgradeLevel);

        if (!CanPayEnhancement(oreCost, goldCost))
        {
            return false;
        }

        ConsumeBaseItems(BaseFacilities.UpgradeMaterialId, oreCost);
        Session.Party.SpendGold(goldCost);
        item.UpgradeLevel++;
        Session.AddToLog($"{label}を +{item.UpgradeLevel} に強化した！（-{oreCost} 鉄鉱石, -{goldCost} G）");
        var crafter = ResolveBaseCrafter(null);
        if (crafter is not null)
        {
            AwardCraftingProficiency(crafter, 3);
        }
        return true;
    }

    private Player? ResolveBaseCrafter(Guid? crafterPlayerId)
    {
        if (crafterPlayerId.HasValue)
        {
            return FindEditablePlayer(crafterPlayerId.Value);
        }

        return Session.Party.Members
            .Concat(Session.ReserveMembers)
            .OrderBy(p => p.AssignedRole == AdventurerRole.Crafter ? 0 : 1)
            .ThenByDescending(p => p.GetCraftingBonus())
            .ThenByDescending(p => p.EffectiveAptitude.GetScore(AdventurerRole.Crafter))
            .FirstOrDefault();
    }

    private void AwardCraftingProficiency(Player crafter, int amount)
    {
        int levelUps = crafter.Proficiency.AddXp(ProficiencyKind.ItemCrafting, amount);
        if (levelUps > 0)
        {
            Session.AddToLog($"{crafter.Name}の熟練度「{ProficiencyRecord.GetDisplayName(ProficiencyKind.ItemCrafting)}」が Lv.{crafter.Proficiency.GetLevel(ProficiencyKind.ItemCrafting)} に上昇！");
        }
    }

    private void AwardHealingProficiency(Player player, int healedAmount)
    {
        int xp = healedAmount / 10;
        if (xp <= 0)
        {
            return;
        }

        int levelUps = player.Proficiency.AddXp(ProficiencyKind.HealingProvided, xp);
        if (levelUps > 0)
        {
            Session.AddToLog($"{player.Name}の熟練度「{ProficiencyRecord.GetDisplayName(ProficiencyKind.HealingProvided)}」が Lv.{player.Proficiency.GetLevel(ProficiencyKind.HealingProvided)} に上昇！");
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
