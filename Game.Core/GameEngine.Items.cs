using Game.Core.Items;
using Game.Core.States;

namespace Game.Core;

public partial class GameEngine
{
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

        return CompleteEquip(player, instance, def);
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

        return CompleteEquip(player, instance, def);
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
        if (CurrentMode is ShoppingMode shoppingMode)
        {
            shoppingMode.SyncSnapshot(Session);
        }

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

    private bool CompleteEquip(Player player, ItemInstance instance, ItemDefinition def)
    {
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
}
