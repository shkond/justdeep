using System.Text.Json;
using Game.Core;
using Game.Core.Base;
using Game.Core.Crafting;
using Game.Core.Items;
using Game.Core.Save;
using Xunit;

namespace Game.Core.Tests;

public class Phase3Step2Tests
{
    private static GameEngine CreateEngineAtBase(
        ulong seed = 20261230UL,
        int gold = 1000,
        int armoryLevel = 0)
    {
        var engine = new GameEngine();
        engine.StartNewGame(["Hero"], seed: seed, startInBase: true);
        engine.Session.AutoRelaunchInBase = false;
        engine.Session.Party.Members[0].Gold = gold;
        engine.Session.Facilities.SetLevel(FacilityType.Armory, armoryLevel);
        return engine;
    }

    private static void AddOre(GameEngine engine, ItemQuality quality, int quantity)
    {
        InventoryService.AddItem(
            engine.Session.GetSharedInventory(InventoryKind.Stash),
            "iron_ore",
            quantity,
            engine.ItemRegistry,
            quality);
    }

    // ══════════════════════════════════════════════
    //  (a) Policy gold cost differences
    // ══════════════════════════════════════════════

    [Theory]
    [InlineData(CraftingPolicy.Rush, 10)]
    [InlineData(CraftingPolicy.Standard, 20)]
    [InlineData(CraftingPolicy.Specialized, 26)]
    [InlineData(CraftingPolicy.Careful, 30)]
    public void CraftItem_PolicyChangesGoldCost(CraftingPolicy policy, int expectedCost)
    {
        var engine = CreateEngineAtBase(gold: 100);
        AddOre(engine, ItemQuality.Normal, 3);

        Assert.True(engine.CraftItem("craft_iron_sword", policy));
        Assert.Equal(100 - expectedCost, engine.Session.Party.TotalGold);
        Assert.Equal(0, engine.GetAvailableBaseItemCount("iron_ore"));
    }

    [Fact]
    public void CraftItem_CarefulWithInsufficientGold_FailsAtomically()
    {
        var engine = CreateEngineAtBase(gold: 25); // Enough for Standard (20G), not Careful (30G)
        AddOre(engine, ItemQuality.Fine, 3);

        Assert.False(engine.CraftItem("craft_iron_sword", CraftingPolicy.Careful));
        Assert.Equal(25, engine.Session.Party.TotalGold);
        Assert.Equal(3, InventoryService.CountItem(engine.Session.GetSharedInventory(InventoryKind.Stash), "iron_ore", ItemQuality.Fine));
        Assert.Equal(0, InventoryService.CountItem(engine.Session.GetSharedInventory(InventoryKind.Stash), "iron_sword"));
    }

    [Theory]
    [InlineData(CraftingPolicy.Rush, 15)]
    [InlineData(CraftingPolicy.Standard, 30)]
    [InlineData(CraftingPolicy.Specialized, 39)]
    [InlineData(CraftingPolicy.Careful, 45)]
    public void EnhanceEquippedAndStash_PolicyChangesGoldCost(CraftingPolicy policy, int expectedCost)
    {
        // Equipped
        var equippedEngine = CreateEngineAtBase(gold: 100);
        AddOre(equippedEngine, ItemQuality.Normal, 1);
        var hero = equippedEngine.Session.Party.Members[0];
        var sword = new ItemInstance("iron_sword", 1, quality: ItemQuality.Normal);
        hero.Equip(sword, equippedEngine.ItemRegistry);

        Assert.True(equippedEngine.EnhanceEquippedItem(hero.Id, EquipmentSlot.Weapon, policy));
        Assert.Equal(100 - expectedCost, equippedEngine.Session.Party.TotalGold);
        Assert.Equal(1, sword.UpgradeLevel);

        // Stash
        var stashEngine = CreateEngineAtBase(gold: 100);
        AddOre(stashEngine, ItemQuality.Normal, 1);
        var stash = stashEngine.Session.GetSharedInventory(InventoryKind.Stash);
        InventoryService.AddInstance(stash, new ItemInstance("iron_sword", 1, quality: ItemQuality.Normal), stashEngine.ItemRegistry);

        Assert.True(stashEngine.EnhanceStashEquipment("iron_sword", policy));
        Assert.Equal(100 - expectedCost, stashEngine.Session.Party.TotalGold);
        Assert.Equal(1, stash.Entries.Single(e => e.DefinitionId == "iron_sword").Item.UpgradeLevel);
    }

    // ══════════════════════════════════════════════
    //  (b) Quality expectation & determinism (fixed seed)
    // ══════════════════════════════════════════════

    [Fact]
    public void CraftItem_QualityExpectation_IncreasesWithMaterialQualityPolicyAndArmory_AndIsSeedDeterministic()
    {
        const ulong fixedSeed = 20261230UL;
        const int trials = 80;

        static List<ItemQuality> RunTrials(ulong seed, ItemQuality oreQuality, CraftingPolicy policy, int armoryLevel, int count)
        {
            var engine = CreateEngineAtBase(seed: seed, gold: 100000, armoryLevel: armoryLevel);
            AddOre(engine, oreQuality, count * 3);
            var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);

            var results = new List<ItemQuality>(count);
            for (int i = 0; i < count; i++)
            {
                int beforeSwordCount = stash.Entries.Count(e => e.DefinitionId == "iron_sword");
                Assert.True(engine.CraftItem("craft_iron_sword", policy));
                Assert.Equal(beforeSwordCount + 1, stash.Entries.Count(e => e.DefinitionId == "iron_sword"));
                results.Add(stash.Entries.Last(e => e.DefinitionId == "iron_sword").Item.Quality);
            }
            return results;
        }

        var rushLow = RunTrials(fixedSeed, ItemQuality.Normal, CraftingPolicy.Rush, armoryLevel: 0, trials);
        var standardNormal = RunTrials(fixedSeed, ItemQuality.Normal, CraftingPolicy.Standard, armoryLevel: 0, trials);
        var carefulFine = RunTrials(fixedSeed, ItemQuality.Fine, CraftingPolicy.Careful, armoryLevel: 0, trials);
        var carefulFineArmoryMax = RunTrials(fixedSeed, ItemQuality.Fine, CraftingPolicy.Careful, armoryLevel: BaseFacilities.MaxLevel, trials);

        // Determinism check with identical seed
        var carefulFineRepeat = RunTrials(fixedSeed, ItemQuality.Fine, CraftingPolicy.Careful, armoryLevel: 0, trials);
        Assert.Equal(carefulFine, carefulFineRepeat);

        // Careful with Fine ore never drops below Fine
        Assert.All(carefulFine, q => Assert.True(q >= ItemQuality.Fine));
        Assert.All(carefulFineArmoryMax, q => Assert.True(q >= ItemQuality.Fine));

        double avgRush = rushLow.Average(q => (double)(int)q);
        double avgStandard = standardNormal.Average(q => (double)(int)q);
        double avgCarefulFine = carefulFine.Average(q => (double)(int)q);
        double avgCarefulFineArmory = carefulFineArmoryMax.Average(q => (double)(int)q);

        Assert.True(avgRush < avgStandard, $"Expected Rush ({avgRush:F2}) < Standard ({avgStandard:F2})");
        Assert.True(avgStandard < avgCarefulFine, $"Expected Standard ({avgStandard:F2}) < Careful+Fine ({avgCarefulFine:F2})");
        Assert.True(avgCarefulFine < avgCarefulFineArmory, $"Expected Careful+Fine ({avgCarefulFine:F2}) < Careful+Fine+Armory5 ({avgCarefulFineArmory:F2})");
    }

    [Fact]
    public void EnhanceEquippedItem_CarefulImprovesQuality_RushDegradesQuality_UnderFixedSeed()
    {
        const ulong fixedSeed = 20261230UL;
        const int trials = 60;

        int carefulUpgrades = 0;
        var carefulEngine = CreateEngineAtBase(seed: fixedSeed, gold: 100000, armoryLevel: 2);
        var carefulHero = carefulEngine.Session.Party.Members[0];
        AddOre(carefulEngine, ItemQuality.Fine, trials);
        for (int i = 0; i < trials; i++)
        {
            var sword = new ItemInstance("iron_sword", 1, quality: ItemQuality.Normal);
            carefulHero.Equip(sword, carefulEngine.ItemRegistry);
            Assert.True(carefulEngine.EnhanceEquippedItem(carefulHero.Id, EquipmentSlot.Weapon, CraftingPolicy.Careful));
            Assert.True(sword.Quality >= ItemQuality.Normal);
            if (sword.Quality > ItemQuality.Normal) carefulUpgrades++;
        }

        int rushDowngrades = 0;
        var rushEngine = CreateEngineAtBase(seed: fixedSeed, gold: 100000, armoryLevel: 0);
        var rushHero = rushEngine.Session.Party.Members[0];
        AddOre(rushEngine, ItemQuality.Normal, trials);
        for (int i = 0; i < trials; i++)
        {
            var sword = new ItemInstance("iron_sword", 1, quality: ItemQuality.Normal);
            rushHero.Equip(sword, rushEngine.ItemRegistry);
            Assert.True(rushEngine.EnhanceEquippedItem(rushHero.Id, EquipmentSlot.Weapon, CraftingPolicy.Rush));
            Assert.True(sword.Quality <= ItemQuality.Normal);
            if (sword.Quality < ItemQuality.Normal) rushDowngrades++;
        }

        Assert.True(carefulUpgrades > 0, "Expected at least one Careful enhancement quality upgrade.");
        Assert.True(rushDowngrades > 0, "Expected at least one Rush enhancement quality downgrade.");
    }

    [Fact]
    public void ConsumeBaseItems_RushUsesLowestQualityFirst_CarefulUsesHighestQualityFirst()
    {
        var rushEngine = CreateEngineAtBase(gold: 500);
        AddOre(rushEngine, ItemQuality.Poor, 2);
        AddOre(rushEngine, ItemQuality.Rare, 2);
        Assert.True(rushEngine.CraftItem("craft_iron_sword", CraftingPolicy.Rush));
        var rushStash = rushEngine.Session.GetSharedInventory(InventoryKind.Stash);
        Assert.Equal(0, InventoryService.CountItem(rushStash, "iron_ore", ItemQuality.Poor));
        Assert.Equal(1, InventoryService.CountItem(rushStash, "iron_ore", ItemQuality.Rare));

        var carefulEngine = CreateEngineAtBase(gold: 500);
        AddOre(carefulEngine, ItemQuality.Poor, 2);
        AddOre(carefulEngine, ItemQuality.Rare, 2);
        Assert.True(carefulEngine.CraftItem("craft_iron_sword", CraftingPolicy.Careful));
        var carefulStash = carefulEngine.Session.GetSharedInventory(InventoryKind.Stash);
        Assert.Equal(0, InventoryService.CountItem(carefulStash, "iron_ore", ItemQuality.Rare));
        Assert.Equal(1, InventoryService.CountItem(carefulStash, "iron_ore", ItemQuality.Poor));
    }

    [Fact]
    public void CraftItem_HealingPotion_StaysNormalQualityAndStacks()
    {
        var engine = CreateEngineAtBase(gold: 500, armoryLevel: 5);
        AddOre(engine, ItemQuality.Legendary, 5);
        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);

        Assert.True(engine.CraftItem("craft_healing_potion", CraftingPolicy.Careful));
        Assert.True(engine.CraftItem("craft_healing_potion", CraftingPolicy.Specialized, CraftingSpecialization.Attack));

        var potionEntries = stash.Entries.Where(e => e.DefinitionId == "healing_potion").ToList();
        Assert.Single(potionEntries);
        Assert.Equal(2, potionEntries[0].Quantity);
        Assert.Equal(ItemQuality.Normal, potionEntries[0].Item.Quality);
        Assert.False(potionEntries[0].Item.HasSpecialization);
    }

    // ══════════════════════════════════════════════
    //  (c) Specialization bonus reflected in stats and logs
    // ══════════════════════════════════════════════

    [Theory]
    [InlineData(CraftingSpecialization.Auto)]
    [InlineData(CraftingSpecialization.Attack)]
    [InlineData(CraftingSpecialization.Defense)]
    [InlineData(CraftingSpecialization.Hp)]
    public void CraftItem_Specialized_AppliesStatBonusAndLogsResult(CraftingSpecialization spec)
    {
        var engine = CreateEngineAtBase(gold: 500);
        AddOre(engine, ItemQuality.Fine, 3);
        var hero = engine.Session.Party.Members[0];
        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);
        var swordDef = engine.ItemRegistry.Get("iron_sword")!;

        int baseAtk = hero.Attack;
        int baseDef = hero.Defense;
        int baseMaxHp = hero.MaxHp;

        Assert.True(engine.CraftItem("craft_iron_sword", CraftingPolicy.Specialized, spec));
        string craftLog = engine.Session.GameLog[^1];
        var crafted = stash.Entries.Single(e => e.DefinitionId == "iron_sword").Item;
        Assert.True(crafted.HasSpecialization);

        var resolved = CraftingPolicyHelper.ResolveSpecialization(spec, EquipmentSlot.Weapon);
        var expectedSpec = CraftingCalculator.ComputeCraftSpecializationBonus(
            CraftingPolicy.Specialized, spec, EquipmentSlot.Weapon, crafted.Quality);
        Assert.Equal(expectedSpec, crafted.SpecializationBonus);

        Assert.True(engine.EquipItemInstance(hero.Id, crafted.InstanceId));
        int qualityAtk = swordDef.EquipmentData!.GetEffectiveAttackBonus(crafted.UpgradeLevel, crafted.Quality);
        Assert.Equal(baseAtk + qualityAtk + expectedSpec.AttackBonus, hero.TotalAttack);
        Assert.Equal(baseDef + expectedSpec.DefenseBonus, hero.TotalDefense);
        Assert.Equal(baseMaxHp + expectedSpec.HpBonus, hero.TotalMaxHp);

        Assert.Contains($"特化({CraftingPolicyHelper.GetSpecializationDisplayName(resolved)})", craftLog);
        Assert.Contains(ItemQualityHelper.GetDisplayLabel(crafted.Quality), craftLog);
        Assert.Contains(crafted.SpecializationBonus.FormatCompactLabel(), craftLog);
    }

    [Fact]
    public void EnhanceEquippedItem_Specialized_AccumulatesBonus()
    {
        var engine = CreateEngineAtBase(gold: 500);
        AddOre(engine, ItemQuality.Normal, 3);
        var hero = engine.Session.Party.Members[0];
        var sword = new ItemInstance("iron_sword", 1, quality: ItemQuality.Normal);
        hero.Equip(sword, engine.ItemRegistry);

        int initialAtk = hero.TotalAttack;
        Assert.True(engine.EnhanceEquippedItem(hero.Id, EquipmentSlot.Weapon, CraftingPolicy.Specialized, CraftingSpecialization.Attack));
        Assert.True(engine.EnhanceEquippedItem(hero.Id, EquipmentSlot.Weapon, CraftingPolicy.Specialized, CraftingSpecialization.Defense));

        Assert.Equal(2, sword.UpgradeLevel);
        Assert.Equal(new EquipmentBonusData(AttackBonus: 1, DefenseBonus: 1), sword.SpecializationBonus);
        Assert.Equal(initialAtk + 4 + 1, hero.TotalAttack); // +2 per upgrade level, +1 attack specialization
        Assert.Equal(hero.Defense + 1, hero.TotalDefense);
        Assert.Contains("特化(防御)", engine.Session.GameLog[^1]);
    }

    // ══════════════════════════════════════════════
    //  (d) Cursed ring remains unenhanceable across all policies
    // ══════════════════════════════════════════════

    [Theory]
    [InlineData(CraftingPolicy.Standard)]
    [InlineData(CraftingPolicy.Careful)]
    [InlineData(CraftingPolicy.Rush)]
    [InlineData(CraftingPolicy.Specialized)]
    public void CursedRing_CannotBeEnhanced_UnderAnyPolicy(CraftingPolicy policy)
    {
        var engine = CreateEngineAtBase(gold: 500);
        AddOre(engine, ItemQuality.Normal, 5);
        var hero = engine.Session.Party.Members[0];
        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);

        var ring = CursedRingFactory.CreateFrom(hero, InheritanceOrigin.Retirement);
        InventoryService.AddInstance(stash, ring, engine.ItemRegistry);

        // Stash enhancement blocked
        Assert.False(engine.EnhanceStashEquipment(ItemRegistry.CursedRingDefinitionId, policy, CraftingSpecialization.Attack));
        Assert.Equal(0, ring.UpgradeLevel);
        Assert.Equal(500, engine.Session.Party.TotalGold);
        Assert.Equal(5, engine.GetAvailableBaseItemCount("iron_ore"));
        Assert.Contains("呪いの指輪は鍛冶強化できない。", engine.Session.GameLog[^1]);

        // Equipped enhancement blocked
        Assert.True(engine.EquipItemInstance(hero.Id, ring.InstanceId));
        Assert.False(engine.EnhanceEquippedItem(hero.Id, EquipmentSlot.Accessory, policy, CraftingSpecialization.Hp));
        Assert.Equal(0, ring.UpgradeLevel);
        Assert.False(ring.HasSpecialization);
        Assert.Equal(500, engine.Session.Party.TotalGold);
        Assert.Equal(5, engine.GetAvailableBaseItemCount("iron_ore"));
        Assert.Contains("呪いの指輪は鍛冶強化できない。", engine.Session.GameLog[^1]);
    }

    // ══════════════════════════════════════════════
    //  (e) Save/Load round-trip & legacy compatibility
    // ══════════════════════════════════════════════

    [Fact]
    public void SaveLoad_PreservesPolicyQualityAndSpecializationBonus()
    {
        var engine = CreateEngineAtBase(gold: 500);
        engine.SetCraftingPolicy(CraftingPolicy.Specialized, CraftingSpecialization.Defense);

        var hero = engine.Session.Party.Members[0];
        var equippedSword = new ItemInstance(
            "iron_sword",
            1,
            upgradeLevel: 2,
            quality: ItemQuality.Rare,
            specializationBonus: new EquipmentBonusData(AttackBonus: 3, DefenseBonus: 2));
        var stashSword = new ItemInstance(
            "iron_sword",
            1,
            upgradeLevel: 1,
            quality: ItemQuality.Fine,
            specializationBonus: new EquipmentBonusData(HpBonus: 15));

        hero.Equip(equippedSword, engine.ItemRegistry);
        InventoryService.AddInstance(engine.Session.GetSharedInventory(InventoryKind.Stash), stashSword, engine.ItemRegistry);

        int expectedAtk = hero.TotalAttack;
        int expectedDef = hero.TotalDefense;
        int expectedMaxHp = hero.TotalMaxHp;

        var json = JsonSerializer.Serialize(engine.CreateSaveData());
        var loadedData = JsonSerializer.Deserialize<GameSaveData>(json);
        Assert.NotNull(loadedData);

        var restored = new GameEngine();
        restored.LoadSaveData(loadedData!);

        Assert.Equal(CraftingPolicy.Specialized, restored.Session.SelectedCraftingPolicy);
        Assert.Equal(CraftingSpecialization.Defense, restored.Session.SelectedCraftingSpecialization);

        var restoredHero = restored.Session.Party.Members[0];
        var restoredEquipped = restoredHero.Equipment[EquipmentSlot.Weapon]!;
        Assert.Equal(ItemQuality.Rare, restoredEquipped.Quality);
        Assert.Equal(2, restoredEquipped.UpgradeLevel);
        Assert.Equal(new EquipmentBonusData(AttackBonus: 3, DefenseBonus: 2), restoredEquipped.SpecializationBonus);
        Assert.Equal(expectedAtk, restoredHero.TotalAttack);
        Assert.Equal(expectedDef, restoredHero.TotalDefense);
        Assert.Equal(expectedMaxHp, restoredHero.TotalMaxHp);

        var restoredStashSword = restored.Session.GetSharedInventory(InventoryKind.Stash)
            .Entries.Single(e => e.DefinitionId == "iron_sword").Item;
        Assert.Equal(ItemQuality.Fine, restoredStashSword.Quality);
        Assert.Equal(1, restoredStashSword.UpgradeLevel);
        Assert.Equal(new EquipmentBonusData(HpBonus: 15), restoredStashSword.SpecializationBonus);
    }

    [Fact]
    public void SaveLoad_LegacySaveWithoutPolicyOrSpecialization_UsesSafeDefaults()
    {
        const string legacyJson = """
        {
          "SaveFormatVersion": 2,
          "RunSeed": 42,
          "RngState": [1, 2, 3, 4],
          "SessionState": {
            "Players": [
              {
                "Id": "11111111-1111-1111-1111-111111111111",
                "Name": "LegacyHero",
                "Level": 1,
                "MaxHp": 100,
                "CurrentHp": 100,
                "Attack": 10,
                "Defense": 5,
                "Experience": 0,
                "Gold": 100,
                "CarryCapacity": 50,
                "PersonalInventory": {
                  "Kind": 0,
                  "MaxWeight": 50,
                  "Entries": []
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
            "SharedInventories": []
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

        Assert.Equal(CraftingPolicy.Standard, engine.Session.SelectedCraftingPolicy);
        Assert.Equal(CraftingSpecialization.Auto, engine.Session.SelectedCraftingSpecialization);
        var weapon = engine.Session.Party.Members[0].Equipment[EquipmentSlot.Weapon]!;
        Assert.Equal(EquipmentBonusData.None, weapon.SpecializationBonus);
    }
}
