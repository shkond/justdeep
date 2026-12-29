using System.Text.Json;
using Game.Core;
using Game.Core.Adventurers;
using Game.Core.Crafting;
using Game.Core.Items;
using Game.Core.Save;
using Game.Core.States;
using Xunit;

namespace Game.Core.Tests;

public class Phase2Step3Tests
{
    private static GameEngine CreateBaseEngine(
        ulong seed = 42,
        int gold = 500,
        AdventurerStats? stats = null,
        AdventurerRole? role = null,
        IReadOnlyList<TraitType>? traits = null)
    {
        var engine = new GameEngine();
        engine.StartNewGame(["Hero"], seed, startInBase: true);
        engine.Session.AutoRelaunchInBase = false;
        var hero = new Player("Hero", stats ?? AdventurerStats.Default, role, traits) { Gold = gold };
        engine.Session.Party = new Party([hero]);
        return engine;
    }

    // ══════════════════════════════════════════════
    //  5-Slot Equipment & 6 Core Stats
    // ══════════════════════════════════════════════

    [Fact]
    public void EquipmentSlot_AndPlayer_SupportAllFiveSlots_WithCompatibleEnumValues()
    {
        Assert.Equal(0, (int)EquipmentSlot.Weapon);
        Assert.Equal(1, (int)EquipmentSlot.Armor);
        Assert.Equal(2, (int)EquipmentSlot.Accessory);
        Assert.Equal(3, (int)EquipmentSlot.Shield);
        Assert.Equal(4, (int)EquipmentSlot.Legs);

        var player = new Player("Hero", AdventurerStats.Default);
        Assert.Equal(5, player.Equipment.Count);
        foreach (var slot in EquipmentSlotHelper.DisplayOrder)
        {
            Assert.True(player.Equipment.ContainsKey(slot));
            Assert.Null(player.Equipment[slot]);
        }
    }

    [Fact]
    public void EquipAndUnequip_AllFiveSlots_AppliesSixCoreStatsAndDerivedStats()
    {
        var engine = CreateBaseEngine();
        var hero = engine.Session.Party.Members[0];
        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);

        int baseStr = hero.TotalStr;
        int baseDex = hero.TotalDex;
        int baseInt = hero.TotalInt;
        int baseSen = hero.TotalSen;
        int baseEnd = hero.TotalEnd;
        int baseWil = hero.TotalWil;
        int baseMaxHp = hero.TotalMaxHp;
        int baseMaxMp = hero.TotalMaxMp;
        int baseAtk = hero.TotalAttack;
        int baseDef = hero.TotalDefense;
        double baseCarry = hero.CarryCapacity;
        int baseHit = hero.TotalHitBonus;
        int baseScout = hero.TotalScoutRange;

        InventoryService.AddItem(stash, "iron_sword", 1, engine.ItemRegistry);      // ATK+5
        InventoryService.AddItem(stash, "leather_armor", 1, engine.ItemRegistry);   // DEF+4, HP+10, END+1
        InventoryService.AddItem(stash, "iron_shield", 1, engine.ItemRegistry);     // DEF+4, STR+1, END+1
        InventoryService.AddItem(stash, "swift_boots", 1, engine.ItemRegistry);     // DEF+2, DEX+2, SEN+1
        InventoryService.AddItem(stash, "artisan_charm", 1, engine.ItemRegistry);   // HP+15, DEX+1, INT+1, WIL+2

        Assert.True(engine.EquipItem(hero.Id, "iron_sword"));
        Assert.True(engine.EquipItem(hero.Id, "leather_armor"));
        Assert.True(engine.EquipItem(hero.Id, "iron_shield"));
        Assert.True(engine.EquipItem(hero.Id, "swift_boots"));
        Assert.True(engine.EquipItem(hero.Id, "artisan_charm"));

        // 6 core stats: STR+1, DEX+3, INT+1, SEN+1, END+2, WIL+2
        Assert.Equal(baseStr + 1, hero.TotalStr);
        Assert.Equal(baseDex + 3, hero.TotalDex);
        Assert.Equal(baseInt + 1, hero.TotalInt);
        Assert.Equal(baseSen + 1, hero.TotalSen);
        Assert.Equal(baseEnd + 2, hero.TotalEnd);
        Assert.Equal(baseWil + 2, hero.TotalWil);

        // Derived stats reflect both direct equipment bonuses and 6-stat bonuses
        Assert.Equal(baseMaxHp + 20 + 25, hero.TotalMaxHp);       // END+2 => +20, direct HP +10+15
        Assert.Equal(baseMaxMp + 10, hero.TotalMaxMp);            // WIL+2 => +10
        Assert.Equal(baseAtk + 2 + 5, hero.TotalAttack);          // STR+1 => +2, sword +5
        Assert.Equal(baseDef + 3 + 10, hero.TotalDefense);        // END+2, STR 5->6 (STR/2: 2->3) => +3, direct DEF +4+4+2
        Assert.Equal(baseCarry + 3.0, hero.CarryCapacity, 5);     // STR+1 => +3kg
        Assert.Equal(hero.CarryCapacity, hero.PersonalInventory.Rules.MaxWeight, 5);
        Assert.Equal(baseHit + 6, hero.TotalHitBonus);            // DEX+3 => +6
        Assert.Equal(baseScout + (5 + 1) / 2 - 5 / 2, hero.TotalScoutRange);

        // Unequipping Shield & Legs removes bonuses and resyncs carry capacity
        Assert.True(engine.UnequipItem(hero.Id, EquipmentSlot.Shield));
        Assert.Equal(baseStr, hero.TotalStr);
        Assert.Equal(baseCarry, hero.CarryCapacity, 5);
        Assert.Equal(baseCarry, hero.PersonalInventory.Rules.MaxWeight, 5);

        Assert.True(engine.UnequipItem(hero.Id, EquipmentSlot.Legs));
        Assert.Equal(baseDex + 1, hero.TotalDex);
        Assert.Equal(baseSen, hero.TotalSen);
        Assert.Equal(1, InventoryService.CountItem(stash, "iron_shield"));
        Assert.Equal(1, InventoryService.CountItem(stash, "swift_boots"));
    }

    [Fact]
    public void EquipmentData_QualityAndSpecialization_ScaleBonusesMonotonically()
    {
        var sword = new EquipmentData(EquipmentSlot.Weapon, AttackBonus: 5);
        var shield = new EquipmentData(EquipmentSlot.Shield, DefenseBonus: 4, StrBonus: 2, EndBonus: 2);
        var boots = new EquipmentData(EquipmentSlot.Legs, DefenseBonus: 2, DexBonus: 2, SenBonus: 1);
        var charm = new EquipmentData(EquipmentSlot.Accessory, HpBonus: 15, WilBonus: 2);

        int prevAtk = int.MinValue;
        foreach (var q in Enum.GetValues<ItemQuality>())
        {
            int effAtk = sword.GetEffectiveAttackBonus(0, q);
            Assert.True(effAtk > prevAtk, $"Expected attack bonus to increase for {q}, got {effAtk} <= {prevAtk}");
            prevAtk = effAtk;
        }

        // Upgrade scaling on Shield slot works too
        Assert.Equal(8, shield.GetEffectiveDefenseBonus(2, ItemQuality.Normal));
        Assert.Equal(10, shield.GetEffectiveDefenseBonus(2, ItemQuality.Normal, CraftingSpecialization.Defense));
        Assert.Equal(sword.GetEffectiveAttackBonus(0, ItemQuality.Fine) + 2,
            sword.GetEffectiveAttackBonus(0, ItemQuality.Fine, CraftingSpecialization.Attack));
        Assert.Equal(boots.GetEffectiveDexBonus(ItemQuality.Normal) + 1,
            boots.GetEffectiveDexBonus(ItemQuality.Normal, CraftingSpecialization.Mobility));
        Assert.Equal(boots.GetEffectiveSenBonus(ItemQuality.Normal) + 1,
            boots.GetEffectiveSenBonus(ItemQuality.Normal, CraftingSpecialization.Mobility));
        Assert.Equal(charm.GetEffectiveHpBonus(0, ItemQuality.Normal) + 15,
            charm.GetEffectiveHpBonus(0, ItemQuality.Normal, CraftingSpecialization.Vitality));
        Assert.Equal(charm.GetEffectiveWilBonus(ItemQuality.Normal) + 1,
            charm.GetEffectiveWilBonus(ItemQuality.Normal, CraftingSpecialization.Vitality));
    }

    // ══════════════════════════════════════════════
    //  Quality Drops & Inventory Stacking
    // ══════════════════════════════════════════════

    [Fact]
    public void RollDropQuality_IsDeterministicAndVaried_AndScalesWithFloorAndSource()
    {
        var r1 = new XoshiroRng(777);
        var r2 = new XoshiroRng(777);
        for (int i = 0; i < 30; i++)
        {
            Assert.Equal(
                ItemQualityHelper.RollDropQuality(r1, floor: 2, isBossOrTreasure: true),
                ItemQualityHelper.RollDropQuality(r2, floor: 2, isBossOrTreasure: true));
        }

        var distinct = new HashSet<ItemQuality>();
        double floor1Avg = 0;
        double floor6BossAvg = 0;
        var lowRng = new XoshiroRng(1234);
        var highRng = new XoshiroRng(1234);
        const int samples = 300;
        for (int i = 0; i < samples; i++)
        {
            var qLow = ItemQualityHelper.RollDropQuality(lowRng, floor: 1, isBossOrTreasure: false);
            var qHigh = ItemQualityHelper.RollDropQuality(highRng, floor: 6, isBossOrTreasure: true);
            distinct.Add(qLow);
            floor1Avg += ItemQualityHelper.GetBaseScore(qLow);
            floor6BossAvg += ItemQualityHelper.GetBaseScore(qHigh);
        }

        Assert.True(distinct.Count >= 4, $"Expected varied drop qualities, got {distinct.Count}");
        Assert.True(floor6BossAvg / samples > floor1Avg / samples);
    }

    [Fact]
    public void DungeonDropsAndSettlement_PreserveItemQualityAndStackingRules()
    {
        var registry = ItemRegistry.CreateDefault();
        var personal = InventoryContainer.Create(InventoryKind.Personal, 100);
        var stash = InventoryContainer.Create(InventoryKind.Stash);

        InventoryService.AddItem(personal, "iron_ore", 2, registry, ItemQuality.Poor);
        InventoryService.AddItem(personal, "iron_ore", 3, registry, ItemQuality.Masterwork);
        InventoryService.AddItem(personal, "iron_ore", 1, registry, ItemQuality.Masterwork);
        Assert.Equal(2, personal.Entries.Count);
        Assert.Equal(2, personal.Entries.Single(e => e.Item.Quality == ItemQuality.Poor).Quantity);
        Assert.Equal(4, personal.Entries.Single(e => e.Item.Quality == ItemQuality.Masterwork).Quantity);

        var move = InventoryService.MoveItem(personal, stash, "iron_ore", 6, registry);
        Assert.True(move.Success);
        Assert.Empty(personal.Entries);
        Assert.Equal(2, stash.Entries.Count);
        Assert.Equal(2, stash.Entries.Single(e => e.Item.Quality == ItemQuality.Poor).Quantity);
        Assert.Equal(4, stash.Entries.Single(e => e.Item.Quality == ItemQuality.Masterwork).Quantity);

        // Verify dungeon treasure/combat loot actually produces varied qualities across runs
        var observedQualities = new HashSet<ItemQuality>();
        for (ulong seed = 1; seed <= 40; seed++)
        {
            var engine = new GameEngine();
            engine.StartNewGame(["Hero"], seed: seed);
            for (int t = 0; t < 15; t++)
            {
                engine.Tick(1.0);
                if (engine.Session.CurrentStateId == GameState.GameOver) break;
            }

            foreach (var entry in engine.Session.Party.Members[0].PersonalInventory.Entries)
            {
                observedQualities.Add(entry.Item.Quality);
            }
        }

        Assert.True(observedQualities.Count >= 3, $"Expected >= 3 drop qualities across seeds, got {observedQualities.Count}");
    }

    // ══════════════════════════════════════════════
    //  Crafting Policies, Material Quality & Crafter Skills
    // ══════════════════════════════════════════════

    [Fact]
    public void CraftItem_MaterialQuality_InfluencesOutputQuality()
    {
        double RunAverageScore(ItemQuality materialQuality)
        {
            double total = 0;
            const int runs = 40;
            for (ulong seed = 1; seed <= runs; seed++)
            {
                var engine = CreateBaseEngine(seed: seed, gold: 200);
                var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);
                InventoryService.AddItem(stash, "iron_ore", 3, engine.ItemRegistry, materialQuality);

                Assert.True(engine.TryCraftItem("craft_iron_sword", CraftingPolicy.Standard, null, out var outcome));
                Assert.NotNull(outcome);
                total += outcome!.FinalQualityScore;
            }
            return total / runs;
        }

        double poorAvg = RunAverageScore(ItemQuality.Poor);
        double normalAvg = RunAverageScore(ItemQuality.Normal);
        double masterworkAvg = RunAverageScore(ItemQuality.Masterwork);

        Assert.True(masterworkAvg > normalAvg, $"Expected Masterwork ({masterworkAvg}) > Normal ({normalAvg})");
        Assert.True(normalAvg > poorAvg, $"Expected Normal ({normalAvg}) > Poor ({poorAvg})");
    }

    [Fact]
    public void CraftItem_CraftingPolicies_ApplyCostQualityQuantityAndSpecialization()
    {
        // Careful: higher gold cost (20 * 1.5 = 30), consumes high quality first, higher quality score
        var carefulEngine = CreateBaseEngine(seed: 10, gold: 200);
        var carefulStash = carefulEngine.Session.GetSharedInventory(InventoryKind.Stash);
        InventoryService.AddItem(carefulStash, "iron_ore", 2, carefulEngine.ItemRegistry, ItemQuality.Poor);
        InventoryService.AddItem(carefulStash, "iron_ore", 3, carefulEngine.ItemRegistry, ItemQuality.Masterwork);
        Assert.True(carefulEngine.TryCraftItem("craft_iron_sword", CraftingPolicy.Careful, null, out var carefulOutcome));
        Assert.Equal(30, carefulOutcome!.GoldSpent);
        Assert.Equal(170, carefulEngine.Session.Party.TotalGold);
        Assert.Equal(100.0, carefulOutcome.AverageMaterialScore, 5);
        Assert.Equal(2, carefulStash.Entries.Single(e => e.DefinitionId == "iron_ore").Quantity);
        Assert.Equal(ItemQuality.Poor, carefulStash.Entries.Single(e => e.DefinitionId == "iron_ore").Item.Quality);

        // Hasty: lower gold cost (floor(10 * 0.7) = 7), consumes low quality first, +1 consumable quantity
        var hastyEngine = CreateBaseEngine(seed: 10, gold: 200);
        var hastyStash = hastyEngine.Session.GetSharedInventory(InventoryKind.Stash);
        InventoryService.AddItem(hastyStash, "iron_ore", 1, hastyEngine.ItemRegistry, ItemQuality.Poor);
        InventoryService.AddItem(hastyStash, "iron_ore", 2, hastyEngine.ItemRegistry, ItemQuality.Masterwork);
        Assert.True(hastyEngine.TryCraftItem("craft_healing_potion", CraftingPolicy.Hasty, null, out var hastyOutcome));
        Assert.Equal(7, hastyOutcome!.GoldSpent);
        Assert.Equal(193, hastyEngine.Session.Party.TotalGold);
        Assert.Equal(2, hastyOutcome.OutputQuantity); // base 1 + hasty 1
        Assert.Equal(25.0, hastyOutcome.AverageMaterialScore, 5);
        Assert.Equal(ItemQuality.Masterwork, hastyStash.Entries.Single(e => e.DefinitionId == "iron_ore").Item.Quality);

        // Specialized: gold cost ceil(base * 1.25), attaches specialization matching item slot/category
        var specEngine = CreateBaseEngine(seed: 10, gold: 200);
        var specStash = specEngine.Session.GetSharedInventory(InventoryKind.Stash);
        InventoryService.AddItem(specStash, "iron_ore", 10, specEngine.ItemRegistry, ItemQuality.Fine);

        Assert.True(specEngine.TryCraftItem("craft_iron_sword", CraftingPolicy.Specialized, null, out var swordOutcome));
        Assert.Equal(25, swordOutcome!.GoldSpent);
        Assert.Equal(CraftingSpecialization.Attack, swordOutcome.Specialization);

        Assert.True(specEngine.TryCraftItem("craft_iron_shield", CraftingPolicy.Specialized, null, out var shieldOutcome));
        Assert.Equal(19, shieldOutcome!.GoldSpent); // ceil(15 * 1.25)
        Assert.Equal(CraftingSpecialization.Defense, shieldOutcome.Specialization);

        Assert.True(specEngine.TryCraftItem("craft_swift_boots", CraftingPolicy.Specialized, null, out var bootsOutcome));
        Assert.Equal(CraftingSpecialization.Mobility, bootsOutcome!.Specialization);

        Assert.True(specEngine.TryCraftItem("craft_artisan_charm", CraftingPolicy.Specialized, null, out var charmOutcome));
        Assert.Equal(CraftingSpecialization.Vitality, charmOutcome!.Specialization);

        Assert.True(specEngine.TryCraftItem("craft_healing_potion", CraftingPolicy.Specialized, null, out var potionOutcome));
        Assert.Equal(CraftingSpecialization.Potency, potionOutcome!.Specialization);

        // Careful insufficient gold fails atomically (20G available, Careful needs 30G)
        var failEngine = CreateBaseEngine(seed: 10, gold: 20);
        var failStash = failEngine.Session.GetSharedInventory(InventoryKind.Stash);
        InventoryService.AddItem(failStash, "iron_ore", 3, failEngine.ItemRegistry, ItemQuality.Fine);
        Assert.False(failEngine.CraftItem("craft_iron_sword", CraftingPolicy.Careful));
        Assert.Equal(20, failEngine.Session.Party.TotalGold);
        Assert.Equal(3, failEngine.GetAvailableBaseItemCount("iron_ore"));
    }

    [Fact]
    public void CraftItem_CrafterAptitudeMeticulousAndProficiency_ImproveOutputQuality()
    {
        var noviceStats = new AdventurerStats { STR = 8, DEX = 2, INT = 2, SEN = 6, END = 8, WIL = 4 };
        var masterStats = new AdventurerStats { STR = 2, DEX = 9, INT = 8, SEN = 3, END = 2, WIL = 6 };

        var noviceEngine = CreateBaseEngine(seed: 99, gold: 200, stats: noviceStats);
        var masterEngine = CreateBaseEngine(
            seed: 99,
            gold: 200,
            stats: masterStats,
            role: AdventurerRole.Crafter,
            traits: [TraitType.Meticulous, TraitType.OreKnowledge]);
        masterEngine.Session.Party.Members[0].Proficiency.SetEntry(ProficiencyKind.ItemCrafting, level: 4, xp: 0);

        InventoryService.AddItem(noviceEngine.Session.GetSharedInventory(InventoryKind.Stash), "iron_ore", 3, noviceEngine.ItemRegistry, ItemQuality.Normal);
        InventoryService.AddItem(masterEngine.Session.GetSharedInventory(InventoryKind.Stash), "iron_ore", 3, masterEngine.ItemRegistry, ItemQuality.Normal);

        Assert.True(noviceEngine.TryCraftItem("craft_iron_sword", CraftingPolicy.Standard, null, out var noviceOutcome));
        Assert.True(masterEngine.TryCraftItem("craft_iron_sword", CraftingPolicy.Standard, null, out var masterOutcome));

        Assert.True(masterOutcome!.FinalQualityScore > noviceOutcome!.FinalQualityScore,
            $"Expected master score ({masterOutcome.FinalQualityScore}) > novice score ({noviceOutcome.FinalQualityScore}).");
        Assert.True(masterOutcome.OutputQuality > noviceOutcome.OutputQuality);
    }

    [Fact]
    public void Consumable_QualityAndPotencySpecialization_ScaleHealAmount()
    {
        var registry = ItemRegistry.CreateDefault();
        var normalPlayer = new Player("Normal", AdventurerStats.Default) { CurrentHp = 10 };
        var poorPlayer = new Player("Poor", AdventurerStats.Default) { CurrentHp = 10 };
        var potentPlayer = new Player("Potent", AdventurerStats.Default) { CurrentHp = 10 };

        Assert.True(poorPlayer.UseItem(new ItemInstance("healing_potion", 1, 0, ItemQuality.Poor), registry));
        Assert.True(normalPlayer.UseItem(new ItemInstance("healing_potion", 1, 0, ItemQuality.Normal), registry));
        Assert.True(potentPlayer.UseItem(new ItemInstance("healing_potion", 1, 0, ItemQuality.Fine, CraftingSpecialization.Potency), registry));

        Assert.Equal(53, poorPlayer.CurrentHp);   // 10 + round(50 * 0.85) = 53
        Assert.Equal(60, normalPlayer.CurrentHp); // 10 + 50 = 60
        Assert.Equal(79, potentPlayer.CurrentHp); // 10 + round(50 * 1.15 * 1.20) = 79
    }

    // ══════════════════════════════════════════════
    //  Save / Load Round-Trip & Legacy Compatibility
    // ══════════════════════════════════════════════

    [Fact]
    public void SaveAndLoad_JsonRoundTrip_PreservesFiveSlotsQualityAndSpecialization()
    {
        var engine = CreateBaseEngine(seed: 555, gold: 300);
        var hero = engine.Session.Party.Members[0];
        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);

        hero.Equip(new ItemInstance("iron_sword", 1, 1, ItemQuality.Superior, CraftingSpecialization.Attack), engine.ItemRegistry);
        hero.Equip(new ItemInstance("leather_armor", 1, 0, ItemQuality.Fine, CraftingSpecialization.Defense), engine.ItemRegistry);
        hero.Equip(new ItemInstance("iron_shield", 1, 2, ItemQuality.Masterwork, CraftingSpecialization.Defense), engine.ItemRegistry);
        hero.Equip(new ItemInstance("swift_boots", 1, 0, ItemQuality.Fine, CraftingSpecialization.Mobility), engine.ItemRegistry);
        hero.Equip(new ItemInstance("artisan_charm", 1, 1, ItemQuality.Superior, CraftingSpecialization.Vitality), engine.ItemRegistry);

        InventoryService.AddItem(stash, "iron_ore", 4, engine.ItemRegistry, ItemQuality.Superior);
        InventoryService.AddItem(stash, "healing_potion", 2, engine.ItemRegistry, ItemQuality.Fine, CraftingSpecialization.Potency);

        var expectedAtk = hero.TotalAttack;
        var expectedDef = hero.TotalDefense;
        var expectedMaxHp = hero.TotalMaxHp;
        var expectedCarry = hero.CarryCapacity;

        var json = JsonSerializer.Serialize(engine.CreateSaveData());
        var restoredData = JsonSerializer.Deserialize<GameSaveData>(json)!;

        var restored = new GameEngine();
        restored.LoadSaveData(restoredData);

        var rHero = restored.Session.Party.Members[0];
        Assert.Equal(ItemQuality.Superior, rHero.Equipment[EquipmentSlot.Weapon]!.Quality);
        Assert.Equal(CraftingSpecialization.Attack, rHero.Equipment[EquipmentSlot.Weapon]!.Specialization);
        Assert.Equal(ItemQuality.Fine, rHero.Equipment[EquipmentSlot.Armor]!.Quality);
        Assert.Equal(ItemQuality.Masterwork, rHero.Equipment[EquipmentSlot.Shield]!.Quality);
        Assert.Equal(2, rHero.Equipment[EquipmentSlot.Shield]!.UpgradeLevel);
        Assert.Equal(ItemQuality.Fine, rHero.Equipment[EquipmentSlot.Legs]!.Quality);
        Assert.Equal(CraftingSpecialization.Mobility, rHero.Equipment[EquipmentSlot.Legs]!.Specialization);
        Assert.Equal(ItemQuality.Superior, rHero.Equipment[EquipmentSlot.Accessory]!.Quality);
        Assert.Equal(CraftingSpecialization.Vitality, rHero.Equipment[EquipmentSlot.Accessory]!.Specialization);

        Assert.Equal(expectedAtk, rHero.TotalAttack);
        Assert.Equal(expectedDef, rHero.TotalDefense);
        Assert.Equal(expectedMaxHp, rHero.TotalMaxHp);
        Assert.Equal(expectedCarry, rHero.CarryCapacity, 5);
        Assert.Equal(expectedCarry, rHero.PersonalInventory.Rules.MaxWeight, 5);

        var rStash = restored.Session.GetSharedInventory(InventoryKind.Stash);
        var ore = rStash.Entries.Single(e => e.DefinitionId == "iron_ore");
        Assert.Equal(ItemQuality.Superior, ore.Item.Quality);
        Assert.Equal(4, ore.Quantity);
        var potion = rStash.Entries.Single(e => e.DefinitionId == "healing_potion");
        Assert.Equal(ItemQuality.Fine, potion.Item.Quality);
        Assert.Equal(CraftingSpecialization.Potency, potion.Item.Specialization);
        Assert.Equal(2, potion.Quantity);
    }

    [Fact]
    public void LoadSaveData_LegacySaveWithoutQualityOrNewSlots_DefaultsSafely()
    {
        // Simulate a legacy save JSON lacking Quality, Specialization, Shield, and Legs
        var legacyJson = """
        {
          "SaveFormatVersion": 2,
          "RunSeed": 123,
          "RngState": [1, 2, 3, 4],
          "SessionState": {
            "Players": [
              {
                "Id": "00000000-0000-0000-0000-000000000001",
                "Name": "LegacyHero",
                "Level": 1,
                "MaxHp": 100,
                "CurrentHp": 90,
                "Attack": 10,
                "Defense": 7,
                "Experience": 0,
                "Gold": 50,
                "CarryCapacity": 35.0,
                "EquippedItems": [
                  { "Slot": 0, "DefinitionId": "iron_sword", "UpgradeLevel": 1 }
                ],
                "PersonalInventory": {
                  "Kind": 0,
                  "MaxWeight": 35.0,
                  "Entries": [
                    { "DefinitionId": "iron_ore", "Quantity": 3, "UpgradeLevel": 0 }
                  ]
                }
              }
            ],
            "ReservePlayers": [],
            "CurrentFloor": 1,
            "RoomsExplored": 0,
            "ExpeditionCount": 0,
            "SharedInventories": []
          },
          "ModeState": { "$mode": "InBase", "ActionTimer": 0, "RecoveryTimer": 0 }
        }
        """;

        var save = JsonSerializer.Deserialize<GameSaveData>(legacyJson)!;
        var engine = new GameEngine();
        engine.LoadSaveData(save);

        var hero = engine.Session.Party.Members[0];
        Assert.Equal("LegacyHero", hero.Name);
        Assert.Equal(5, hero.Equipment.Count);
        Assert.NotNull(hero.Equipment[EquipmentSlot.Weapon]);
        Assert.Equal(ItemQuality.Normal, hero.Equipment[EquipmentSlot.Weapon]!.Quality);
        Assert.Equal(CraftingSpecialization.None, hero.Equipment[EquipmentSlot.Weapon]!.Specialization);
        Assert.Null(hero.Equipment[EquipmentSlot.Shield]);
        Assert.Null(hero.Equipment[EquipmentSlot.Legs]);

        var ore = Assert.Single(hero.PersonalInventory.Entries);
        Assert.Equal(ItemQuality.Normal, ore.Item.Quality);
        Assert.Equal(CraftingSpecialization.None, ore.Item.Specialization);
    }
}
