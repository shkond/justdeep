using System.Text.Json;
using Game.Core;
using Game.Core.Items;
using Game.Core.Save;
using Game.Core.States;
using Xunit;

namespace Game.Core.Tests;

public class Phase3Step1Tests
{
    private static GameEngine CreateEngineAtBase(ulong seed = 42, int gold = 500)
    {
        var engine = new GameEngine();
        engine.StartNewGame(["Hero"], seed, startInBase: true);
        engine.Session.AutoRelaunchInBase = false;
        engine.Session.Party.Members[0].Gold = gold;
        return engine;
    }

    // ══════════════════════════════════════════════
    //  (a) Determinism & floor-scaled quality rolls
    // ══════════════════════════════════════════════

    [Fact]
    public void RollQuality_SameSeed_ProducesIdenticalSequence()
    {
        var rng1 = new XoshiroRng(20260301);
        var rng2 = new XoshiroRng(20260301);

        var seq1 = Enumerable.Range(0, 50)
            .Select(i => ItemQualityHelper.RollQuality(currentFloor: (i % 10) + 1, rng1, isBoss: i % 5 == 0))
            .ToList();
        var seq2 = Enumerable.Range(0, 50)
            .Select(i => ItemQualityHelper.RollQuality(currentFloor: (i % 10) + 1, rng2, isBoss: i % 5 == 0))
            .ToList();

        Assert.Equal(seq1, seq2);
    }

    [Fact]
    public void DungeonAndCombatLoot_SameSeed_ReproducesIdenticalQualitiesAndLogs()
    {
        static List<(string DefId, ItemQuality Quality, int Qty)> RunExpedition(ulong seed)
        {
            var engine = new GameEngine();
            engine.StartNewGame(["Hero"], seed);

            for (int i = 0; i < 40; i++)
            {
                engine.Tick(1.0);
                if (engine.Session.CurrentStateId == GameState.Shopping)
                    engine.LeaveShop();
                if (engine.Session.CurrentStateId is GameState.Returning or GameState.InBase or GameState.GameOver)
                    break;
            }

            return engine.Session.Party.Members[0].PersonalInventory.Entries
                .Concat(engine.Session.GetSharedInventory(InventoryKind.Stash).Entries)
                .Select(e => (e.DefinitionId, e.Item.Quality, e.Quantity))
                .ToList();
        }

        var run1 = RunExpedition(42);
        var run2 = RunExpedition(42);

        Assert.NotEmpty(run1);
        Assert.Equal(run1, run2);

        // Also confirm full GameLog identity across two engines with the same seed
        var engineA = new GameEngine();
        engineA.StartNewGame(["Hero"], seed: 42);
        var engineB = new GameEngine();
        engineB.StartNewGame(["Hero"], seed: 42);

        for (int i = 0; i < 40; i++)
        {
            engineA.Tick(1.0);
            engineB.Tick(1.0);
            if (engineA.Session.CurrentStateId == GameState.Shopping)
                engineA.LeaveShop();
            if (engineB.Session.CurrentStateId == GameState.Shopping)
                engineB.LeaveShop();
            if (engineA.Session.CurrentStateId is GameState.Returning or GameState.InBase or GameState.GameOver)
                break;
        }

        Assert.Equal(engineA.Session.GameLog, engineB.Session.GameLog);
    }

    [Fact]
    public void RollQuality_DeeperFloorsAndBosses_ProduceHigherAverageQuality()
    {
        const int sampleSize = 5000;

        static double AverageQuality(int floor, bool isBoss, ulong seed)
        {
            var rng = new XoshiroRng(seed);
            double sum = 0;
            for (int i = 0; i < sampleSize; i++)
            {
                sum += (int)ItemQualityHelper.RollQuality(floor, rng, isBoss);
            }
            return sum / sampleSize;
        }

        double floor1 = AverageQuality(1, isBoss: false, seed: 11);
        double floor5 = AverageQuality(5, isBoss: false, seed: 11);
        double floor10 = AverageQuality(10, isBoss: false, seed: 11);
        double floor15 = AverageQuality(15, isBoss: false, seed: 11);

        Assert.True(floor1 < floor5, $"Expected floor1 ({floor1:F3}) < floor5 ({floor5:F3}).");
        Assert.True(floor5 < floor10, $"Expected floor5 ({floor5:F3}) < floor10 ({floor10:F3}).");
        Assert.True(floor10 < floor15, $"Expected floor10 ({floor10:F3}) < floor15 ({floor15:F3}).");

        double normalDrop = AverageQuality(3, isBoss: false, seed: 99);
        double bossDrop = AverageQuality(3, isBoss: true, seed: 99);
        Assert.True(normalDrop < bossDrop, $"Expected normal ({normalDrop:F3}) < boss ({bossDrop:F3}).");
    }

    [Fact]
    public void CombatLoot_AssignsQualityToMaterialAndEquipment_WhilePotionsStayNormal()
    {
        // Verify material/equipment drops get non-normal qualities on deep floors and potions stay Normal
        var seenOreQualities = new HashSet<ItemQuality>();
        var seenSwordQualities = new HashSet<ItemQuality>();
        var seenPotionQualities = new HashSet<ItemQuality>();

        for (ulong seed = 1; seed <= 80; seed++)
        {
            var engine = new GameEngine();
            engine.StartNewGame(["Hero"], seed);
            var hero = engine.Session.Party.Members[0];
            hero.Attack = 200;
            hero.MaxHp = 500;
            hero.CurrentHp = 500;
            engine.Session.CurrentFloor = 10;
            engine.Session.RoomsExplored = seed % 2 == 0 ? 5 : 1; // alternate boss and normal enemies
            engine.Session.CurrentEnemy = new Enemy("サンドバッグ", 1, 1, 0, 10, 10);
            engine.TransitionTo(new InCombatMode());

            engine.Tick(1.0);

            foreach (var entry in hero.PersonalInventory.Entries)
            {
                if (entry.DefinitionId == "iron_ore")
                    seenOreQualities.Add(entry.Item.Quality);
                else if (entry.DefinitionId == "iron_sword")
                    seenSwordQualities.Add(entry.Item.Quality);
                else if (entry.DefinitionId == "healing_potion")
                    seenPotionQualities.Add(entry.Item.Quality);
            }
        }

        Assert.True(seenOreQualities.Count >= 2, "Expected multiple ore qualities at floor 10.");
        Assert.True(seenSwordQualities.Count >= 2, "Expected multiple sword qualities from bosses at floor 10.");
        Assert.NotEmpty(seenPotionQualities);
        Assert.All(seenPotionQualities, q => Assert.Equal(ItemQuality.Normal, q));
    }

    // ══════════════════════════════════════════════
    //  (b) Separate stacks, weight, move, settlement
    // ══════════════════════════════════════════════

    [Fact]
    public void InventoryService_DifferentQualities_UseSeparateStacks_AndMergeMatchingQuality()
    {
        var registry = ItemRegistry.CreateDefault();
        var container = InventoryContainer.Create(InventoryKind.Stash);

        Assert.True(InventoryService.AddItem(container, "iron_ore", 3, registry, ItemQuality.Normal).Success);
        Assert.True(InventoryService.AddItem(container, "iron_ore", 2, registry, ItemQuality.Fine).Success);
        Assert.True(InventoryService.AddItem(container, "iron_ore", 4, registry, ItemQuality.Normal).Success);
        Assert.True(InventoryService.AddItem(container, "iron_ore", 1, registry, ItemQuality.Poor).Success);

        Assert.Equal(3, container.Entries.Count);
        Assert.Equal(10, InventoryService.CountItem(container, "iron_ore"));
        Assert.Equal(7, InventoryService.CountItem(container, "iron_ore", ItemQuality.Normal));
        Assert.Equal(2, InventoryService.CountItem(container, "iron_ore", ItemQuality.Fine));
        Assert.Equal(1, InventoryService.CountItem(container, "iron_ore", ItemQuality.Poor));
        Assert.Equal(20.0, InventoryService.ComputeWeight(container, registry)); // 10 * 2.0
    }

    [Fact]
    public void InventoryService_MoveItem_PreservesQualityAndEnforcesWeightAtomically()
    {
        var registry = ItemRegistry.CreateDefault();
        var source = InventoryContainer.Create(InventoryKind.Loot);
        var destination = InventoryContainer.Create(InventoryKind.Personal, maxWeight: 10.0);

        InventoryService.AddItem(source, "iron_ore", 2, registry, ItemQuality.Poor);
        InventoryService.AddItem(source, "iron_ore", 3, registry, ItemQuality.Rare);

        // Exceeds destination weight limit (6 * 2.0 > 10.0? Move 5 = 10.0 ok, try 6 fails)
        var failResult = InventoryService.MoveItem(source, destination, "iron_ore", 6, registry);
        Assert.False(failResult.Success);
        Assert.Equal(5, InventoryService.CountItem(source, "iron_ore"));
        Assert.Empty(destination.Entries);

        // Quality-specific move of Rare x2
        var rareMove = InventoryService.MoveItem(source, destination, "iron_ore", 2, registry, ItemQuality.Rare);
        Assert.True(rareMove.Success);
        Assert.Equal(2, InventoryService.CountItem(destination, "iron_ore", ItemQuality.Rare));
        Assert.Equal(1, InventoryService.CountItem(source, "iron_ore", ItemQuality.Rare));
        Assert.Equal(2, InventoryService.CountItem(source, "iron_ore", ItemQuality.Poor));

        // Unfiltered move of remaining 3 preserves both Poor and Rare separately
        var restMove = InventoryService.MoveItem(source, destination, "iron_ore", 3, registry);
        Assert.True(restMove.Success);
        Assert.Empty(source.Entries);
        Assert.Equal(3, InventoryService.CountItem(destination, "iron_ore", ItemQuality.Rare));
        Assert.Equal(2, InventoryService.CountItem(destination, "iron_ore", ItemQuality.Poor));
        Assert.Equal(2, destination.Entries.Count);
        Assert.Equal(10.0, InventoryService.ComputeWeight(destination, registry));
    }

    [Fact]
    public void InventoryService_MoveItem_ExceedingWeightLimit_LeavesBothContainersUnchanged()
    {
        var registry = ItemRegistry.CreateDefault();
        var source = InventoryContainer.Create(InventoryKind.Stash);
        var destination = InventoryContainer.Create(InventoryKind.Personal, maxWeight: 5.0);

        InventoryService.AddItem(source, "iron_ore", 3, registry, ItemQuality.Legendary); // weight 6.0 > 5.0
        var result = InventoryService.MoveItem(source, destination, "iron_ore", 3, registry, ItemQuality.Legendary);

        Assert.False(result.Success);
        Assert.Single(source.Entries);
        Assert.Equal(3, InventoryService.CountItem(source, "iron_ore", ItemQuality.Legendary));
        Assert.Empty(destination.Entries);
    }

    [Fact]
    public void SettleExpeditionLoot_PreservesSeparateQualityStacksAndFormatsSummary()
    {
        var engine = CreateEngineAtBase();
        var hero = engine.Session.Party.Members[0];

        InventoryService.AddItem(hero.PersonalInventory, "iron_ore", 2, engine.ItemRegistry, ItemQuality.Normal);
        InventoryService.AddItem(hero.PersonalInventory, "iron_ore", 3, engine.ItemRegistry, ItemQuality.Fine);
        InventoryService.AddItem(hero.PersonalInventory, "iron_sword", 1, engine.ItemRegistry, ItemQuality.Rare);

        int moved = engine.SettleExpeditionLoot();

        Assert.Equal(6, moved);
        Assert.Empty(hero.PersonalInventory.Entries);

        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);
        Assert.Equal(3, stash.Entries.Count);
        Assert.Equal(2, InventoryService.CountItem(stash, "iron_ore", ItemQuality.Normal));
        Assert.Equal(3, InventoryService.CountItem(stash, "iron_ore", ItemQuality.Fine));
        Assert.Equal(1, InventoryService.CountItem(stash, "iron_sword", ItemQuality.Rare));

        Assert.Contains("鉄鉱石 x2", engine.Session.LastSettlementSummary);
        Assert.Contains("上質な鉄鉱石 x3", engine.Session.LastSettlementSummary);
        Assert.Contains("希少な鉄の剣 x1", engine.Session.LastSettlementSummary);
    }

    [Fact]
    public void DisplayNames_AndEquipmentStatScaling_ReflectQuality()
    {
        var registry = ItemRegistry.CreateDefault();
        var oreDef = registry.Get("iron_ore")!;
        var swordDef = registry.Get("iron_sword")!;

        Assert.Equal("粗悪な鉄鉱石", new ItemInstance("iron_ore", 1, quality: ItemQuality.Poor).GetDisplayName(oreDef));
        Assert.Equal("鉄鉱石", new ItemInstance("iron_ore", 1, quality: ItemQuality.Normal).GetDisplayName(oreDef));
        Assert.Equal("上質な鉄鉱石", new ItemInstance("iron_ore", 1, quality: ItemQuality.Fine).GetDisplayName(oreDef));
        Assert.Equal("希少な鉄の剣", new ItemInstance("iron_sword", 1, quality: ItemQuality.Rare).GetDisplayName(swordDef));
        Assert.Equal("伝説の鉄の剣 +2", new ItemInstance("iron_sword", 1, upgradeLevel: 2, quality: ItemQuality.Legendary).GetDisplayName(swordDef));

        // Cursed ring ignores quality prefix
        var veteran = new Player("Old") { Level = 2, Attack = 12, Defense = 6, MaxHp = 120 };
        var ring = CursedRingFactory.CreateFrom(veteran, InheritanceOrigin.Retirement);
        ring.Quality = ItemQuality.Legendary;
        Assert.Equal("Oldの呪いの指輪", ring.GetDisplayName(registry.Get(ItemRegistry.CursedRingDefinitionId)));

        // Equipment stat scaling: Poor < Normal < Fine < Rare < Legendary
        var swordData = swordDef.EquipmentData!;
        int poor = swordData.GetEffectiveAttackBonus(0, ItemQuality.Poor);
        int normal = swordData.GetEffectiveAttackBonus(0, ItemQuality.Normal);
        int fine = swordData.GetEffectiveAttackBonus(0, ItemQuality.Fine);
        int rare = swordData.GetEffectiveAttackBonus(0, ItemQuality.Rare);
        int legendary = swordData.GetEffectiveAttackBonus(0, ItemQuality.Legendary);

        Assert.True(poor < normal && normal < fine && fine < rare && rare < legendary,
            $"Expected strictly ascending bonuses, got {poor}, {normal}, {fine}, {rare}, {legendary}.");

        // Player TotalAttack reflects equipped weapon quality
        var hero = new Player("Hero");
        hero.Equip(new ItemInstance("iron_sword", quality: ItemQuality.Rare), registry);
        Assert.Equal(hero.Attack + rare, hero.TotalAttack);
    }

    // ══════════════════════════════════════════════
    //  (c) Save/Load round-trip preserves quality
    // ══════════════════════════════════════════════

    [Fact]
    public void SaveAndLoad_JsonRoundTrip_PreservesQualityAcrossInventoryStashAndEquipped()
    {
        var engine = CreateEngineAtBase(seed: 2026);
        var hero = engine.Session.Party.Members[0];

        InventoryService.AddItem(hero.PersonalInventory, "iron_ore", 2, engine.ItemRegistry, ItemQuality.Poor);
        InventoryService.AddItem(hero.PersonalInventory, "iron_ore", 4, engine.ItemRegistry, ItemQuality.Legendary);

        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);
        InventoryService.AddItem(stash, "iron_ore", 3, engine.ItemRegistry, ItemQuality.Fine);
        InventoryService.AddItem(stash, "iron_sword", 1, engine.ItemRegistry, ItemQuality.Rare);

        var equippedSword = new ItemInstance("iron_sword", 1, upgradeLevel: 1, quality: ItemQuality.Legendary);
        hero.Equip(equippedSword, engine.ItemRegistry);
        int expectedTotalAttack = hero.TotalAttack;

        string json = JsonSerializer.Serialize(engine.CreateSaveData());
        var loadedData = JsonSerializer.Deserialize<GameSaveData>(json)!;

        var restored = new GameEngine();
        restored.LoadSaveData(loadedData);

        var restoredHero = restored.Session.Party.Members[0];
        Assert.Equal(2, InventoryService.CountItem(restoredHero.PersonalInventory, "iron_ore", ItemQuality.Poor));
        Assert.Equal(4, InventoryService.CountItem(restoredHero.PersonalInventory, "iron_ore", ItemQuality.Legendary));

        var restoredStash = restored.Session.GetSharedInventory(InventoryKind.Stash);
        Assert.Equal(3, InventoryService.CountItem(restoredStash, "iron_ore", ItemQuality.Fine));
        Assert.Equal(1, InventoryService.CountItem(restoredStash, "iron_sword", ItemQuality.Rare));

        var restoredWeapon = restoredHero.Equipment[EquipmentSlot.Weapon];
        Assert.NotNull(restoredWeapon);
        Assert.Equal(ItemQuality.Legendary, restoredWeapon!.Quality);
        Assert.Equal(1, restoredWeapon.UpgradeLevel);
        Assert.Equal(expectedTotalAttack, restoredHero.TotalAttack);
    }

    // ══════════════════════════════════════════════
    //  (d) Legacy save without Quality loads as Normal
    // ══════════════════════════════════════════════

    [Fact]
    public void LoadSaveData_LegacyJsonWithoutQuality_Null_OrInvalid_DefaultsToNormal()
    {
        const string legacyJson = """
        {
          "SaveFormatVersion": 1,
          "RunSeed": 42,
          "RngState": [1, 2, 3, 4],
          "SessionState": {
            "Players": [
              {
                "Id": "00000000-0000-0000-0000-000000000001",
                "Name": "LegacyHero",
                "Level": 1,
                "MaxHp": 100,
                "CurrentHp": 100,
                "Attack": 10,
                "Defense": 5,
                "Experience": 0,
                "Gold": 50,
                "CarryCapacity": 50,
                "PersonalInventory": {
                  "Kind": 0,
                  "MaxWeight": 50,
                  "Entries": [
                    { "DefinitionId": "iron_ore", "Quantity": 3 },
                    { "DefinitionId": "iron_ore", "Quantity": 2, "Quality": null },
                    { "DefinitionId": "iron_ore", "Quantity": 1, "Quality": 999 }
                  ]
                },
                "EquippedItems": [
                  { "Slot": 0, "DefinitionId": "iron_sword", "UpgradeLevel": 0 }
                ]
              }
            ],
            "ReservePlayers": [],
            "CurrentFloor": 1,
            "RoomsExplored": 0,
            "ExpeditionCount": 0,
            "GameLog": [],
            "SharedInventories": [
              {
                "Kind": 1,
                "MaxWeight": 0,
                "Entries": [
                  { "DefinitionId": "iron_sword", "Quantity": 1 }
                ]
              }
            ]
          },
          "ModeState": {
            "$mode": "InBase",
            "ActionTimer": 0,
            "RecoveryTimer": 0
          },
          "ComponentStates": [],
          "AutomationState": {
            "RetreatHpThreshold": 0.3,
            "AutoReturnEnabled": true,
            "AutoReexpeditionEnabled": true,
            "TaskQueue": []
          }
        }
        """;

        var saveData = JsonSerializer.Deserialize<GameSaveData>(legacyJson);
        Assert.NotNull(saveData);

        var engine = new GameEngine();
        engine.LoadSaveData(saveData!);

        var hero = engine.Session.Party.Members[0];
        Assert.All(hero.PersonalInventory.Entries, e => Assert.Equal(ItemQuality.Normal, e.Item.Quality));
        Assert.Equal(6, InventoryService.CountItem(hero.PersonalInventory, "iron_ore", ItemQuality.Normal));

        var weapon = hero.Equipment[EquipmentSlot.Weapon];
        Assert.NotNull(weapon);
        Assert.Equal(ItemQuality.Normal, weapon!.Quality);
        Assert.Equal(hero.Attack + 5, hero.TotalAttack);

        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);
        Assert.Single(stash.Entries);
        Assert.Equal(ItemQuality.Normal, stash.Entries[0].Item.Quality);
    }
}
