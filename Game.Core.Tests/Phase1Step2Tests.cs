using Game.Core;
using Game.Core.Adventurers;
using Game.Core.Items;
using Game.Core.States;
using Xunit;

namespace Game.Core.Tests;

public class Phase1Step2Tests
{
    private static GameEngine CreateEngineAtBase(ulong seed = 42)
    {
        var engine = new GameEngine();
        engine.StartNewGame(["Hero"], seed);
        engine.TransitionTo(new InBaseMode());
        return engine;
    }

    // ══════════════════════════════════════════════
    //  Equipment stat changes & combat impact
    // ══════════════════════════════════════════════

    [Fact]
    public void EquipItem_AndUnequipItem_UpdatesStatsAndInventory()
    {
        var engine = CreateEngineAtBase();
        var hero = engine.Session.Party.Members[0];
        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);
        InventoryService.AddItem(stash, "iron_sword", 1, engine.ItemRegistry);

        int baseAtk = hero.TotalAttack;

        bool equipped = engine.EquipItem(hero.Id, "iron_sword");
        Assert.True(equipped);
        Assert.Equal(baseAtk + 5, hero.TotalAttack);
        Assert.Equal(0, InventoryService.CountItem(stash, "iron_sword"));
        Assert.NotNull(hero.Equipment[EquipmentSlot.Weapon]);

        bool unequipped = engine.UnequipItem(hero.Id, EquipmentSlot.Weapon);
        Assert.True(unequipped);
        Assert.Equal(baseAtk, hero.TotalAttack);
        Assert.Equal(1, InventoryService.CountItem(stash, "iron_sword"));
        Assert.Null(hero.Equipment[EquipmentSlot.Weapon]);
    }

    [Fact]
    public void EquipItem_ReplacesExistingEquipment_AndReturnsPreviousToStash()
    {
        var engine = CreateEngineAtBase();
        engine.ItemRegistry.Register(new ItemDefinition(
            id: "steel_sword",
            name: "鋼の剣",
            description: "より強い剣。",
            category: ItemCategory.Equipment,
            equipmentData: new EquipmentData(EquipmentSlot.Weapon, AttackBonus: 12)));

        var hero = engine.Session.Party.Members[0];
        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);
        InventoryService.AddItem(stash, "iron_sword", 1, engine.ItemRegistry);
        InventoryService.AddItem(stash, "steel_sword", 1, engine.ItemRegistry);

        int baseAtk = hero.Attack;
        Assert.True(engine.EquipItem(hero.Id, "iron_sword"));
        Assert.Equal(baseAtk + 5, hero.TotalAttack);

        Assert.True(engine.EquipItem(hero.Id, "steel_sword"));
        Assert.Equal(baseAtk + 12, hero.TotalAttack);
        Assert.Equal(1, InventoryService.CountItem(stash, "iron_sword"));
        Assert.Equal(0, InventoryService.CountItem(stash, "steel_sword"));
    }

    [Fact]
    public void EquipItem_WithHpBonus_ClampsCurrentHpOnUnequip()
    {
        var engine = CreateEngineAtBase();
        engine.ItemRegistry.Register(new ItemDefinition(
            id: "vital_ring",
            name: "生命の指輪",
            description: "最大HPが増える指輪。",
            category: ItemCategory.Equipment,
            equipmentData: new EquipmentData(EquipmentSlot.Accessory, HpBonus: 30)));

        var hero = engine.Session.Party.Members[0];
        InventoryService.AddItem(hero.PersonalInventory, "vital_ring", 1, engine.ItemRegistry);

        int baseMaxHp = hero.MaxHp;
        Assert.True(engine.EquipItem(hero.Id, "vital_ring"));
        Assert.Equal(baseMaxHp + 30, hero.TotalMaxHp);

        hero.CurrentHp = hero.TotalMaxHp;
        Assert.True(engine.UnequipItem(hero.Id, EquipmentSlot.Accessory));
        Assert.Equal(baseMaxHp, hero.TotalMaxHp);
        Assert.Equal(baseMaxHp, hero.CurrentHp);
    }

    [Fact]
    public void Combat_UsesEquipmentAttackAndDefenseBonuses()
    {
        var baseEngine = new GameEngine();
        baseEngine.StartNewGame(["Hero"], seed: 100);
        baseEngine.Session.CurrentEnemy = new Enemy("サンドバッグ", 200, 25, 0, 10, 10);
        baseEngine.TransitionTo(new InCombatMode());

        var equippedEngine = new GameEngine();
        equippedEngine.StartNewGame(["Hero"], seed: 100);
        equippedEngine.ItemRegistry.Register(new ItemDefinition(
            id: "iron_armor",
            name: "鉄の鎧",
            description: "防御力が上がる鎧。",
            category: ItemCategory.Equipment,
            equipmentData: new EquipmentData(EquipmentSlot.Armor, DefenseBonus: 5)));
        var equippedHero = equippedEngine.Session.Party.Members[0];
        InventoryService.AddItem(equippedHero.PersonalInventory, "iron_sword", 1, equippedEngine.ItemRegistry);
        InventoryService.AddItem(equippedHero.PersonalInventory, "iron_armor", 1, equippedEngine.ItemRegistry);
        Assert.True(equippedEngine.EquipItem(equippedHero.Id, "iron_sword"));
        Assert.True(equippedEngine.EquipItem(equippedHero.Id, "iron_armor"));
        equippedEngine.Session.CurrentEnemy = new Enemy("サンドバッグ", 200, 25, 0, 10, 10);
        equippedEngine.TransitionTo(new InCombatMode());

        baseEngine.Tick(1.0);
        equippedEngine.Tick(1.0);

        int baseDamageDealt = 200 - baseEngine.Session.CurrentEnemy!.CurrentHp;
        int equippedDamageDealt = 200 - equippedEngine.Session.CurrentEnemy!.CurrentHp;
        Assert.True(equippedDamageDealt > baseDamageDealt,
            $"Expected equipped attack damage ({equippedDamageDealt}) > base ({baseDamageDealt}).");

        int baseHpLost = baseEngine.Session.Party.Members[0].MaxHp - baseEngine.Session.Party.Members[0].CurrentHp;
        int equippedHpLost = equippedHero.MaxHp - equippedHero.CurrentHp;
        Assert.True(equippedHpLost < baseHpLost,
            $"Expected equipped HP loss ({equippedHpLost}) < base ({baseHpLost}).");
    }

    // ══════════════════════════════════════════════
    //  Consumable potion healing
    // ══════════════════════════════════════════════

    [Fact]
    public void UsePotion_WithOwnedPotionInPersonalInventory_ConsumesItemWithoutSpendingGold()
    {
        var engine = new GameEngine();
        engine.StartNewGame(["Hero"], seed: 42);
        var hero = new Player("Hero", AdventurerStats.Default);
        engine.Session.Party = new Party([hero]);
        hero.CurrentHp = 40;
        int goldBefore = hero.Gold;
        InventoryService.AddItem(hero.PersonalInventory, "healing_potion", 2, engine.ItemRegistry);

        engine.UsePotion(hero.Id);

        Assert.Equal(90, hero.CurrentHp);
        Assert.Equal(goldBefore, hero.Gold);
        Assert.Equal(1, InventoryService.CountItem(hero.PersonalInventory, "healing_potion"));
    }

    [Fact]
    public void UsePotion_AtBase_CanConsumeFromStash()
    {
        var engine = CreateEngineAtBase();
        var hero = new Player("Hero", AdventurerStats.Default);
        engine.Session.Party = new Party([hero]);
        hero.CurrentHp = 35;
        int goldBefore = hero.Gold;
        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);
        InventoryService.AddItem(stash, "healing_potion", 1, engine.ItemRegistry);

        engine.UsePotion(hero.Id);

        Assert.Equal(85, hero.CurrentHp);
        Assert.Equal(goldBefore, hero.Gold);
        Assert.Equal(0, InventoryService.CountItem(stash, "healing_potion"));
    }

    [Fact]
    public void UseConsumable_WhenFullHpOrDead_DoesNotConsume()
    {
        var engine = CreateEngineAtBase();
        var hero = engine.Session.Party.Members[0];
        InventoryService.AddItem(hero.PersonalInventory, "healing_potion", 2, engine.ItemRegistry);

        Assert.False(engine.UseConsumable(hero.Id, "healing_potion"));
        Assert.Equal(2, InventoryService.CountItem(hero.PersonalInventory, "healing_potion"));

        hero.CurrentHp = 0;
        Assert.False(engine.UseConsumable(hero.Id, "healing_potion"));
        Assert.Equal(2, InventoryService.CountItem(hero.PersonalInventory, "healing_potion"));
    }

    [Fact]
    public void UseConsumable_CustomRegistryHealEffect_UsesDefinitionAmount()
    {
        var engine = CreateEngineAtBase();
        engine.ItemRegistry.Register(new ItemDefinition(
            id: "hi_potion",
            name: "ハイポーション",
            description: "HPを80回復する。",
            category: ItemCategory.Consumable,
            maxStack: 5,
            unitWeight: 0.5,
            basePrice: 60,
            consumableData: new ConsumableData(new HealEffect(80))));

        var hero = new Player("Hero", AdventurerStats.Default);
        engine.Session.Party = new Party([hero]);
        hero.CurrentHp = 10;
        InventoryService.AddItem(hero.PersonalInventory, "hi_potion", 1, engine.ItemRegistry);

        Assert.True(engine.UseConsumable(hero.Id, "hi_potion"));
        Assert.Equal(90, hero.CurrentHp);
        Assert.Equal(0, InventoryService.CountItem(hero.PersonalInventory, "hi_potion"));
    }

    // ══════════════════════════════════════════════
    //  Shop room & ShoppingMode transitions
    // ══════════════════════════════════════════════

    [Fact]
    public void InDungeon_RollingShopRoom_TransitionsToShoppingMode()
    {
        // Search for a seed whose first Next(100) roll is in [70, 85) => DungeonRoom.Shop
        // Advance past initial party stat generation to match StartNewGame(["Hero"], seed: s)
        ulong? shopSeed = null;
        for (ulong s = 1; s < 500; s++)
        {
            var probe = new XoshiroRng(s);
            AdventurerStatsFactory.Generate(probe);
            TraitFactory.GenerateTraits(probe);
            int roll = probe.Next(100);
            if (roll >= 70 && roll < 85)
            {
                shopSeed = s;
                break;
            }
        }

        Assert.NotNull(shopSeed);

        var engine = new GameEngine();
        engine.StartNewGame(["Hero"], shopSeed.Value);
        engine.Tick(1.0);

        Assert.Equal(GameState.Shopping, engine.Session.CurrentStateId);
        Assert.IsType<ShoppingMode>(engine.CurrentMode);
        Assert.NotEmpty(engine.Session.CurrentShopStock);

        // Ticking in Shopping mode pauses room exploration
        int roomsBefore = engine.Session.RoomsExplored;
        engine.Tick(5.0);
        Assert.Equal(roomsBefore, engine.Session.RoomsExplored);
        Assert.Equal(GameState.Shopping, engine.Session.CurrentStateId);
    }

    [Fact]
    public void Shop_BuyItem_DeductsGoldAndStock_AndAddsToInventory()
    {
        var engine = new GameEngine();
        engine.StartNewGame(["Hero"], seed: 42);
        var hero = engine.Session.Party.Members[0];
        hero.Gold = 100;

        engine.TransitionTo(new ShoppingMode());
        var potionStockBefore = engine.Session.CurrentShopStock
            .First(s => s.DefinitionId == "healing_potion").Stock;

        bool bought = engine.BuyShopItem("healing_potion", 2);

        Assert.True(bought);
        Assert.Equal(40, hero.Gold); // 100 - 30*2
        Assert.Equal(2, InventoryService.CountItem(hero.PersonalInventory, "healing_potion"));
        Assert.Equal(potionStockBefore - 2,
            engine.Session.CurrentShopStock.First(s => s.DefinitionId == "healing_potion").Stock);
    }

    [Fact]
    public void Shop_BuyItem_FailsOnInsufficientGoldStockOrWeight()
    {
        var engine = new GameEngine();
        engine.StartNewGame(["Hero"], seed: 42);
        var hero = engine.Session.Party.Members[0];
        hero.Gold = 20;

        engine.TransitionTo(new ShoppingMode());

        // Insufficient gold
        Assert.False(engine.BuyShopItem("healing_potion", 1));
        Assert.Equal(20, hero.Gold);
        Assert.Equal(0, InventoryService.CountItem(hero.PersonalInventory, "healing_potion"));

        // Insufficient stock
        hero.Gold = 500;
        Assert.False(engine.BuyShopItem("iron_sword", 2));
        Assert.Equal(500, hero.Gold);

        // Weight exceeded
        hero.PersonalInventory = InventoryContainer.Create(InventoryKind.Personal, 1.0);
        Assert.False(engine.BuyShopItem("iron_sword", 1));
        Assert.Equal(500, hero.Gold);
    }

    [Fact]
    public void Shop_LeaveShop_TransitionsToDungeonOrReturning()
    {
        var engine = new GameEngine();
        engine.StartNewGame(["Hero"], seed: 42);
        engine.TransitionTo(new ShoppingMode());

        engine.LeaveShop();
        Assert.Equal(GameState.InDungeon, engine.Session.CurrentStateId);
        Assert.IsType<InDungeonMode>(engine.CurrentMode);
        Assert.Empty(engine.Session.CurrentShopStock);

        // Low HP retreats instead of returning to exploration
        engine.Session.Party.Members[0].CurrentHp = 20;
        engine.TransitionTo(new ShoppingMode());
        engine.LeaveShop();

        Assert.Equal(GameState.Returning, engine.Session.CurrentStateId);
        Assert.IsType<ReturningMode>(engine.CurrentMode);
    }
}
