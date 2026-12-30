using System.Text.Json;
using Game.Core;
using Game.Core.Base;
using Game.Core.Crafting;
using Game.Core.Immortality;
using Game.Core.Items;
using Game.Core.Save;
using Game.Core.States;
using Xunit;

namespace Game.Core.Tests;

public class Phase3IntegrationTests
{
    private static Player Leader(GameEngine engine) => engine.Session.Party.Members[0];

    private static GameEngine RoundTripJson(GameEngine source)
    {
        var json = JsonSerializer.Serialize(source.CreateSaveData());
        var data = JsonSerializer.Deserialize<GameSaveData>(json);
        Assert.NotNull(data);

        var restored = new GameEngine();
        restored.LoadSaveData(data!);
        return restored;
    }

    private static ItemInstance CreateGenerationTwoRingInStash(GameEngine engine)
    {
        var setup = new GameEngine();
        setup.StartNewGame(["Gen1", "Gen2", "Holder"], seed: 101, startInBase: true);
        setup.Session.AutoRelaunchInBase = false;

        var gen1 = setup.Session.Party.Members[0];
        gen1.Level = 5;
        gen1.CombatProficiency = 10;
        gen1.Trait = AdventurerTrait.Vanguard;
        Assert.True(setup.RetireAdventurer(gen1.Id, out var gen1Ring));
        Assert.NotNull(gen1Ring);

        var gen2 = setup.Session.Party.Members[0];
        gen2.Level = 6;
        gen2.CombatProficiency = 12;
        gen2.Trait = AdventurerTrait.Guardian;
        Assert.True(setup.EquipItemInstance(gen2.Id, gen1Ring!.InstanceId));
        Assert.True(setup.RetireAdventurer(gen2.Id, out var gen2Ring));
        Assert.NotNull(gen2Ring);
        Assert.Equal(2, gen2Ring!.CursedRing!.Generation);

        InventoryService.AddInstance(
            engine.Session.GetSharedInventory(InventoryKind.Stash),
            gen2Ring,
            engine.ItemRegistry);
        return gen2Ring;
    }

    private static void AssertPlayersEqual(IReadOnlyList<Player> expected, IReadOnlyList<Player> actual, bool compareInstanceIds = true)
    {
        Assert.Equal(expected.Count, actual.Count);
        for (int i = 0; i < expected.Count; i++)
        {
            var e = expected[i];
            var a = actual[i];
            Assert.Equal(e.Id, a.Id);
            Assert.Equal(e.Name, a.Name);
            Assert.Equal(e.Level, a.Level);
            Assert.Equal(e.MaxHp, a.MaxHp);
            Assert.Equal(e.CurrentHp, a.CurrentHp);
            Assert.Equal(e.Attack, a.Attack);
            Assert.Equal(e.Defense, a.Defense);
            Assert.Equal(e.Experience, a.Experience);
            Assert.Equal(e.Gold, a.Gold);
            Assert.Equal(e.CombatProficiency, a.CombatProficiency);
            Assert.Equal(e.Trait, a.Trait);
            Assert.Equal(e.IsImmortal, a.IsImmortal);
            Assert.Equal(e.ImmortalReviveAvailable, a.ImmortalReviveAvailable);
            Assert.Equal(e.CarryCapacity, a.CarryCapacity);
            Assert.Equal(e.PersonalInventory.Rules.MaxWeight, a.PersonalInventory.Rules.MaxWeight);
            AssertContainersEqual(e.PersonalInventory, a.PersonalInventory, compareInstanceIds);

            foreach (var slot in Enum.GetValues<EquipmentSlot>())
            {
                var ei = e.Equipment[slot];
                var ai = a.Equipment[slot];
                if (ei is null)
                {
                    Assert.Null(ai);
                }
                else
                {
                    Assert.NotNull(ai);
                    if (compareInstanceIds)
                    {
                        Assert.Equal(ei.InstanceId, ai!.InstanceId);
                    }
                    Assert.Equal(ei.DefinitionId, ai!.DefinitionId);
                    Assert.Equal(ei.UpgradeLevel, ai.UpgradeLevel);
                    Assert.Equal(ei.Quality, ai.Quality);
                    Assert.Equal(ei.SpecializationBonus, ai.SpecializationBonus);
                    Assert.Equal(ei.CursedRing, ai.CursedRing);
                }
            }
        }
    }

    private static void AssertContainersEqual(InventoryContainer expected, InventoryContainer actual, bool compareInstanceIds = true)
    {
        Assert.Equal(expected.Entries.Count, actual.Entries.Count);
        for (int i = 0; i < expected.Entries.Count; i++)
        {
            var e = expected.Entries[i].Item;
            var a = actual.Entries[i].Item;
            if (compareInstanceIds)
            {
                Assert.Equal(e.InstanceId, a.InstanceId);
            }
            Assert.Equal(e.DefinitionId, a.DefinitionId);
            Assert.Equal(e.Quantity, a.Quantity);
            Assert.Equal(e.UpgradeLevel, a.UpgradeLevel);
            Assert.Equal(e.Quality, a.Quality);
            Assert.Equal(e.SpecializationBonus, a.SpecializationBonus);
            Assert.Equal(e.CursedRing, a.CursedRing);
        }
    }

    private static void AssertFullEngineStateEqual(GameEngine expected, GameEngine actual, bool compareInstanceIds = true)
    {
        Assert.Equal(expected.RunSeed, actual.RunSeed);
        Assert.Equal(expected.Rng.GetState(), actual.Rng.GetState());
        Assert.Equal(expected.Session.CurrentStateId, actual.Session.CurrentStateId);
        Assert.Equal(expected.Session.CurrentFloor, actual.Session.CurrentFloor);
        Assert.Equal(expected.Session.DeepestFloorReached, actual.Session.DeepestFloorReached);
        Assert.Equal(expected.Session.SelectedStartFloor, actual.Session.SelectedStartFloor);
        Assert.Equal(expected.Session.RoomsExplored, actual.Session.RoomsExplored);
        Assert.Equal(expected.Session.ExpeditionCount, actual.Session.ExpeditionCount);
        Assert.Equal(expected.Session.LastSettlementSummary, actual.Session.LastSettlementSummary);
        Assert.Equal(expected.Session.SelectedCraftingPolicy, actual.Session.SelectedCraftingPolicy);
        Assert.Equal(expected.Session.SelectedCraftingSpecialization, actual.Session.SelectedCraftingSpecialization);

        AssertPlayersEqual(expected.Session.Party.Members, actual.Session.Party.Members, compareInstanceIds);
        AssertPlayersEqual(expected.Session.ReserveMembers, actual.Session.ReserveMembers, compareInstanceIds);
        AssertContainersEqual(
            expected.Session.GetSharedInventory(InventoryKind.Stash),
            actual.Session.GetSharedInventory(InventoryKind.Stash),
            compareInstanceIds);

        Assert.Equal(expected.Session.GameLog, actual.Session.GameLog);
    }

    // ══════════════════════════════════════════════
    //  1. Full Phase 3 multi-cycle integration test
    // ══════════════════════════════════════════════

    [Fact]
    public void FullPhase3Cycle_MultiRun_DeepExpedition_CraftEnhance_LineageAndImmortality_WithMidRunSaveLoadDeterminism()
    {
        const ulong fixedSeed = 20260606UL;

        var engine = new GameEngine();
        engine.StartNewGame(["Gen1", "Gen2", "Immortal", "Mortal"], seed: fixedSeed, startInBase: true);
        engine.Session.Party.Members[0].Gold = 3000;

        // Build a real Generation 2 cursed ring in-session via two retirements
        var gen1 = engine.Session.Party.Members[0];
        gen1.Level = 5;
        gen1.CombatProficiency = 10;
        gen1.Trait = AdventurerTrait.Vanguard;
        Assert.True(engine.RetireAdventurer(gen1.Id, out var gen1Ring));
        Assert.NotNull(gen1Ring);
        Assert.Equal(1, gen1Ring!.CursedRing!.Generation);

        var gen2 = engine.Session.Party.Members[0];
        gen2.Level = 6;
        gen2.CombatProficiency = 12;
        gen2.Trait = AdventurerTrait.Guardian;
        Assert.True(engine.EquipItemInstance(gen2.Id, gen1Ring.InstanceId));
        Assert.True(engine.RetireAdventurer(gen2.Id, out var gen2Ring));
        Assert.NotNull(gen2Ring);
        Assert.Equal(2, gen2Ring!.CursedRing!.Generation);

        Assert.True(engine.HireMember("Successor"));
        var immortal = engine.Session.Party.Members[0];
        var mortal = engine.Session.Party.Members[1];
        var successor = engine.Session.ReserveMembers[0];

        immortal.Level = ImmortalityRules.RequiredLevel;
        immortal.MaxHp = 650;
        immortal.CurrentHp = 650;
        immortal.Attack = 220;
        immortal.Defense = 90;
        immortal.CombatProficiency = ImmortalityRules.RequiredProficiency;

        mortal.Level = 8;
        mortal.MaxHp = 450;
        mortal.CurrentHp = 450;
        mortal.Attack = 150;
        mortal.Defense = 65;
        mortal.CombatProficiency = 20;

        successor.Level = 6;
        successor.MaxHp = 350;
        successor.CurrentHp = 350;
        successor.Attack = 130;
        successor.Defense = 55;
        successor.CombatProficiency = 15;

        engine.Session.DeepestFloorReached = ImmortalityRules.RequiredDeepestFloor;
        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);

        // Upgrade Armory to Lv.2 (2 + 4 = 6 ore) + ritual (10 ore)
        InventoryService.AddItem(stash, "iron_ore", 16, engine.ItemRegistry, ItemQuality.Normal);
        Assert.True(engine.UpgradeFacility(FacilityType.Armory));
        Assert.True(engine.UpgradeFacility(FacilityType.Armory));
        Assert.Equal(2, engine.Session.Facilities.GetLevel(FacilityType.Armory));

        // Fuse Gen2 ring and perform the immortality ritual
        Assert.True(engine.EquipItemInstance(immortal.Id, gen2Ring.InstanceId));
        Assert.True(engine.PerformImmortalityRitual(immortal.Id));
        Assert.True(immortal.IsImmortal);
        Assert.True(immortal.ImmortalReviveAvailable);

        // Seed 2 Poor ore after base consumption so auto-sell handles them at launch
        InventoryService.AddItem(stash, "iron_ore", 2, engine.ItemRegistry, ItemQuality.Poor);

        // Configure Phase 3 Step 4 automation rules for deep runs (11F -> 12F)
        engine.SetAutoReturnEnabled(true);
        engine.SetRetreatHpThreshold(0.25);
        engine.SetTargetFloorRetreat(true, targetFloor: 12);
        engine.SetAutoPotion(true, hpThreshold: 0.65);
        engine.SetLootQualityFilter(true, ItemQuality.Normal);
        engine.SetAutoLeaveShopEnabled(true);
        engine.SetAutoSell(true, ItemQuality.Poor);
        engine.SetAutoRestockPotion(true, targetCount: 3);
        engine.SetRequirePotionRestockForReexpedition(true);
        engine.SetAutoSelectStartFloorEnabled(true);
        engine.SetAutoReexpeditionEnabled(true);

        // Launch Cycle 1: auto-selects floor 11 (deep tier) and auto-sells Poor ore
        engine.LaunchExpedition();
        Assert.Equal(1, engine.Session.ExpeditionCount);
        Assert.Equal(11, engine.Session.SelectedStartFloor);
        Assert.Equal(11, engine.Session.CurrentFloor);
        Assert.Equal(0, InventoryService.CountItem(stash, "iron_ore", ItemQuality.Poor));
        Assert.Contains(engine.Session.GameLog, l => l.Contains("自動売却:"));
        Assert.Contains(engine.Session.GameLog, l => l.Contains("自動補充:"));

        // Advance Cycle 1 until return to base
        bool sawCycle1Base = false;
        for (int i = 0; i < 600; i++)
        {
            engine.Tick(0.5);
            if (engine.Session.ExpeditionCount == 1 && engine.Session.CurrentStateId == GameState.InBase)
            {
                sawCycle1Base = true;
                break;
            }
        }

        Assert.True(sawCycle1Base, "Cycle 1 should reach floor 12, retreat, return, and settle at base.");
        Assert.True(engine.Session.DeepestFloorReached >= 12);
        Assert.Equal(11, engine.Session.SelectedStartFloor);
        Assert.Contains(engine.Session.GameLog, l => l.Contains("深淵の追跡者") || l.Contains("黒曜石のゴーレム") || l.Contains("影の死神"));
        Assert.Contains(engine.Session.GameLog, l => l.Contains("深淵の覇王"));
        Assert.Contains(engine.Session.GameLog, l => l.Contains("癒やしの泉") || l.Contains("罠が作動した") || l.Contains("素材採掘ポイント"));
        Assert.Contains(engine.Session.GameLog, l => l.Contains("目標階層（第12階）到達"));

        // Step 2: Craft with Specialized(Attack) and enhance with Careful at base using looted deep-floor ore
        Assert.True(engine.GetAvailableBaseItemCount("iron_ore") >= 4,
            $"Expected Cycle 1 deep expedition to yield >= 4 iron_ore, got {engine.GetAvailableBaseItemCount("iron_ore")}.");

        Assert.True(engine.CraftItem("craft_iron_sword", CraftingPolicy.Specialized, CraftingSpecialization.Attack));
        var craftedSword = stash.Entries
            .Where(e => e.DefinitionId == "iron_sword" && e.Item.HasSpecialization)
            .Select(e => e.Item)
            .Last();
        Assert.True(craftedSword.SpecializationBonus.AttackBonus > 0);
        Assert.Contains(engine.Session.GameLog, l => l.Contains("加工成功！") && l.Contains("特化(攻撃)"));

        int atkBeforeEquip = immortal.TotalAttack;
        Assert.True(engine.EquipItemInstance(immortal.Id, craftedSword.InstanceId));
        Assert.True(immortal.TotalAttack > atkBeforeEquip);
        Assert.True(engine.EnhanceEquippedItem(immortal.Id, EquipmentSlot.Weapon, CraftingPolicy.Careful));
        Assert.Equal(1, immortal.Equipment[EquipmentSlot.Weapon]!.UpgradeLevel);
        Assert.Equal(craftedSword.InstanceId, immortal.Equipment[EquipmentSlot.Weapon]!.InstanceId);
        Assert.Contains(engine.Session.GameLog, l => l.Contains("[方針:丁寧"));

        // Step 5 + Phase 2 coexistence: immortal cannot retire/purify, mortal can retire and pass down ring
        Assert.False(engine.RetireAdventurer(immortal.Id));
        Assert.False(engine.PurifyCursedRing(immortal.Id));
        Assert.True(engine.RetireAdventurer(mortal.Id, out var mortalRing));
        Assert.NotNull(mortalRing);
        Assert.Equal(1, mortalRing!.CursedRing!.Generation);
        Assert.NotNull(InventoryService.FindInstanceById(stash, mortalRing.InstanceId));
        Assert.True(engine.AddToParty(successor.Id));

        // Advance into Cycle 2, then snapshot mid-run via JSON and fork restored engine
        bool reachedCycle2MidRun = false;
        for (int i = 0; i < 120; i++)
        {
            engine.Tick(0.5);
            if (engine.Session.ExpeditionCount == 2
                && engine.Session.CurrentStateId is GameState.InDungeon or GameState.InCombat
                && engine.Session.RoomsExplored >= 1)
            {
                reachedCycle2MidRun = true;
                break;
            }
        }
        Assert.True(reachedCycle2MidRun, "Expected Cycle 2 to launch and explore at least one room before mid-run save.");

        var restored = RoundTripJson(engine);
        AssertFullEngineStateEqual(engine, restored);

        // Continue both engines through Cycle 3 return to base
        bool reachedCycle3Base = false;
        for (int i = 0; i < 1200; i++)
        {
            engine.Tick(0.5);
            restored.Tick(0.5);

            if (engine.Session.ExpeditionCount == 3 && engine.Session.CurrentStateId == GameState.InBase)
            {
                reachedCycle3Base = true;
                break;
            }
        }

        Assert.True(reachedCycle3Base, "Expected Cycles 2 and 3 to complete automatically and return to base.");
        AssertFullEngineStateEqual(engine, restored, compareInstanceIds: false);
        Assert.Equal(3, engine.Session.GameLog.Count(l => l.Contains("目標階層（第12階）到達")));
    }

    // ══════════════════════════════════════════════
    //  2. Immortality + mortality coexistence & succession
    // ══════════════════════════════════════════════

    [Fact]
    public void ImmortalAndMortalCoexistence_BlessingRevive_AutoRetreat_MortalDeath_SoulAnnihilation_AndSuccession()
    {
        var engine = new GameEngine();
        engine.StartNewGame(["Immortal", "Mortal"], seed: 42, startInBase: true);
        engine.Session.AutoRelaunchInBase = false;
        engine.Session.Party.Members[0].Gold = 2000;
        Assert.True(engine.HireMember("Successor"));

        var immortal = engine.Session.Party.Members[0];
        var mortal = engine.Session.Party.Members[1];
        var successor = engine.Session.ReserveMembers[0];
        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);

        // Prepare immortal with Gen 2 ring
        var gen2Ring = CreateGenerationTwoRingInStash(engine);
        immortal.Level = ImmortalityRules.RequiredLevel;
        immortal.MaxHp = 280;
        immortal.CurrentHp = 280;
        immortal.Attack = 35;
        immortal.Defense = 20;
        immortal.CombatProficiency = ImmortalityRules.RequiredProficiency;
        engine.Session.DeepestFloorReached = ImmortalityRules.RequiredDeepestFloor;
        InventoryService.AddItem(stash, ImmortalityRules.RitualMaterialId, ImmortalityRules.RitualMaterialCost, engine.ItemRegistry);
        Assert.True(engine.EquipItemInstance(immortal.Id, gen2Ring.InstanceId));
        Assert.True(engine.PerformImmortalityRitual(immortal.Id));

        // Prepare mortal with Gen 1 ring
        var mortalAnc = new Player("MortalAnc") { Level = 4, Attack = 16, Defense = 10, MaxHp = 150, CurrentHp = 150, CombatProficiency = 10 };
        var gen1Ring = CursedRingFactory.CreateFrom(mortalAnc, InheritanceOrigin.Retirement);
        InventoryService.AddInstance(stash, gen1Ring, engine.ItemRegistry);
        Assert.True(engine.EquipItemInstance(mortal.Id, gen1Ring.InstanceId));

        engine.SetAutoReturnEnabled(true);
        engine.SetRetreatHpThreshold(0.30);

        // Expedition 1: Immortal takes lethal hit -> revives at 30% TotalMaxHp -> auto-retreats cleanly
        engine.LaunchExpedition();
        immortal.CurrentHp = 1;
        immortal.Defense = 0;
        mortal.MaxHp = 500;
        mortal.CurrentHp = 500;
        mortal.Defense = 200; // Keeps mortal alive and above retreat threshold
        engine.Session.CurrentEnemy = new Enemy("深淵の処刑人", 5000, 999, 0, 10, 10);
        engine.TransitionTo(new InCombatMode());

        int expectedReviveHp = Math.Max(1, (int)Math.Floor(immortal.TotalMaxHp * ImmortalityRules.ReviveHpRatio));
        for (int i = 0; i < 30 && immortal.ImmortalReviveAvailable; i++)
        {
            engine.Tick(1.0);
        }

        Assert.True(immortal.IsAlive);
        Assert.False(immortal.ImmortalReviveAvailable);
        Assert.Equal(expectedReviveHp, immortal.CurrentHp);
        Assert.Equal(GameState.Returning, engine.Session.CurrentStateId);
        Assert.Contains(engine.Session.GameLog, l => l.Contains("不滅の加護"));

        // Arrive at base and relaunch Expedition 2 -> blessing refills
        engine.TransitionTo(new InBaseMode());
        engine.LaunchExpedition();
        Assert.True(immortal.ImmortalReviveAvailable);

        // Mortal dies while immortal is shielded -> generates Gen 2 ring + salvages Gen 1 ring
        engine.SetAutoReturnEnabled(false);
        immortal.CurrentHp = immortal.TotalMaxHp;
        immortal.Defense = 5000;
        mortal.CurrentHp = 1;
        mortal.Defense = 0;
        engine.Session.CurrentEnemy = new Enemy("深淵の処刑人", 5000, 999, 0, 10, 10);
        engine.TransitionTo(new InCombatMode());

        for (int i = 0; i < 30 && engine.Session.Party.FindById(mortal.Id) is not null; i++)
        {
            engine.Tick(1.0);
        }

        Assert.Null(engine.Session.Party.FindById(mortal.Id));
        var ringsAfterMortalDeath = stash.Entries.Where(e => e.Item.IsCursedRing).Select(e => e.Item).ToList();
        Assert.Equal(2, ringsAfterMortalDeath.Count);
        Assert.Contains(ringsAfterMortalDeath, r => r.InstanceId == gen1Ring.InstanceId && r.CursedRing!.Generation == 1);
        Assert.Contains(ringsAfterMortalDeath, r => r.CursedRing!.PredecessorName == "Mortal" && r.CursedRing.Origin == InheritanceOrigin.Death && r.CursedRing.Generation == 2);

        // Now immortal consumes blessing and suffers soul annihilation -> no new ring, fused ring salvaged, successor rescues to base
        immortal.CurrentHp = 1;
        immortal.Defense = 0;
        engine.Session.CurrentEnemy = new Enemy("深淵の覇王", 5000, 999, 0, 10, 10);
        engine.TransitionTo(new InCombatMode());

        engine.Tick(1.0); // First lethal hit -> revives
        Assert.True(immortal.IsAlive);
        Assert.False(immortal.ImmortalReviveAvailable);
        Assert.Equal(GameState.InCombat, engine.Session.CurrentStateId);

        engine.Tick(1.0); // Second lethal hit -> soul annihilation + wipe rescue
        Assert.Equal(GameState.InBase, engine.Session.CurrentStateId);
        Assert.Single(engine.Session.Party.Members);
        Assert.Equal(successor.Id, engine.Session.Party.Members[0].Id);
        Assert.Empty(engine.Session.ReserveMembers);
        Assert.Contains(engine.Session.GameLog, l => l.Contains("魂は消滅した"));

        var finalRings = stash.Entries.Where(e => e.Item.IsCursedRing).Select(e => e.Item).ToList();
        Assert.Equal(3, finalRings.Count);
        Assert.DoesNotContain(finalRings, r => r.CursedRing!.PredecessorName == "Immortal");
        var salvagedFusedRing = Assert.Single(finalRings, r => r.InstanceId == gen2Ring.InstanceId);
        Assert.Equal(2, salvagedFusedRing.CursedRing!.Generation);

        // Successor inherits the fused Gen 2 ring, survives JSON round-trip, and launches expedition
        Assert.True(engine.EquipItemInstance(successor.Id, salvagedFusedRing.InstanceId));
        var loaded = RoundTripJson(engine);
        var loadedSuccessor = Leader(loaded);
        Assert.Equal(salvagedFusedRing.InstanceId, loadedSuccessor.Equipment[EquipmentSlot.Accessory]?.InstanceId);
        Assert.Equal(2, loadedSuccessor.EquippedCursedRing!.Generation);
        loaded.LaunchExpedition();
        Assert.Equal(GameState.InDungeon, loaded.Session.CurrentStateId);
    }

    // ══════════════════════════════════════════════
    //  3. Mid-run save/load across all 5 active modes
    // ══════════════════════════════════════════════

    [Fact]
    public void MidRunSaveLoad_AllFiveActiveModes_ReproducesIdenticallyIncludingShoppingAndBaseBoundaries()
    {
        // 1. InDungeon
        {
            var baseline = new GameEngine();
            baseline.StartNewGame(["Hero"], seed: 5050);
            baseline.Tick(0.5);
            var restored = RoundTripJson(baseline);
            for (int i = 0; i < 20; i++)
            {
                baseline.Tick(0.5);
                restored.Tick(0.5);
            }
            AssertFullEngineStateEqual(baseline, restored, compareInstanceIds: false);
        }

        // 2. InCombat
        {
            var baseline = new GameEngine();
            baseline.StartNewGame(["Hero"], seed: 6060);
            baseline.Session.CurrentEnemy = new Enemy("オーク", 120, 12, 3, 35, 25);
            baseline.TransitionTo(new InCombatMode());
            baseline.Tick(1.0);
            var restored = RoundTripJson(baseline);
            for (int i = 0; i < 20; i++)
            {
                baseline.Tick(0.5);
                restored.Tick(0.5);
            }
            AssertFullEngineStateEqual(baseline, restored, compareInstanceIds: false);
        }

        // 3. Shopping (save immediately after BuyShopItem and re-save immediately after load with no Tick)
        {
            var baseline = new GameEngine();
            baseline.StartNewGame(["Hero"], seed: 7070);
            Leader(baseline).Gold = 200;
            baseline.TransitionTo(new ShoppingMode());
            Assert.True(baseline.BuyShopItem("healing_potion", 1));
            int expectedStockAfterBuy = baseline.Session.CurrentShopStock.Single(s => s.DefinitionId == "healing_potion").Stock;

            var restored = RoundTripJson(baseline);
            Assert.Equal(expectedStockAfterBuy, restored.Session.CurrentShopStock.Single(s => s.DefinitionId == "healing_potion").Stock);

            // Re-save immediately without ticking — stock snapshot must not be empty or stale
            var resaved = RoundTripJson(restored);
            Assert.Equal(expectedStockAfterBuy, resaved.Session.CurrentShopStock.Single(s => s.DefinitionId == "healing_potion").Stock);

            baseline.LeaveShop();
            resaved.LeaveShop();
            for (int i = 0; i < 15; i++)
            {
                baseline.Tick(0.5);
                resaved.Tick(0.5);
            }
            AssertFullEngineStateEqual(baseline, resaved, compareInstanceIds: false);
        }

        // 4. Returning
        {
            var baseline = new GameEngine();
            baseline.StartNewGame(["Hero"], seed: 8080);
            baseline.TransitionTo(new ReturningMode(2.5));
            baseline.Tick(0.5);
            var restored = RoundTripJson(baseline);
            for (int i = 0; i < 20; i++)
            {
                baseline.Tick(0.5);
                restored.Tick(0.5);
            }
            AssertFullEngineStateEqual(baseline, restored, compareInstanceIds: false);
        }

        // 5a. InBase — recovery completion boundary (IsFullyRecovered must remain false until next tick logs)
        {
            var baseline = new GameEngine();
            baseline.StartNewGame(["Hero"], seed: 9090, startInBase: true);
            baseline.Session.ExpeditionCount = 1;
            baseline.SetAutoRelaunchInBase(true);
            baseline.SetAutoReexpeditionEnabled(true);
            Leader(baseline).CurrentHp = Leader(baseline).TotalMaxHp - 1;
            baseline.TransitionTo(new InBaseMode());
            baseline.Tick(0.5); // Heals to full; IsFullyRecovered is still false
            Assert.True(baseline.Session.Party.IsFullyHealed);
            Assert.False(Assert.IsType<InBaseMode>(baseline.CurrentMode).IsFullyRecovered);

            var restored = RoundTripJson(baseline);
            Assert.False(Assert.IsType<InBaseMode>(restored.CurrentMode).IsFullyRecovered);

            baseline.Tick(0.5);
            restored.Tick(0.5);
            Assert.Contains(baseline.Session.GameLog, l => l.Contains("HP全回復。再遠征を自動開始する。"));
            AssertFullEngineStateEqual(baseline, restored, compareInstanceIds: false);
        }

        // 5b. InBase — potion restock standby boundary (LoggedStandby prevents duplicate waiting log)
        {
            var baseline = new GameEngine();
            baseline.StartNewGame(["Hero"], seed: 9191, startInBase: true);
            baseline.Session.ExpeditionCount = 1;
            Leader(baseline).Gold = 0;
            Leader(baseline).CurrentHp = Leader(baseline).TotalMaxHp;
            baseline.SetAutoRelaunchInBase(true);
            baseline.SetAutoReexpeditionEnabled(true);
            baseline.SetAutoRestockPotion(true, targetCount: 2);
            baseline.SetRequirePotionRestockForReexpedition(true);
            baseline.TransitionTo(new InBaseMode());
            baseline.Tick(0.5); // Logs waiting message once and sets LoggedStandby = true
            Assert.True(Assert.IsType<InBaseModeData>(baseline.CreateSaveData().ModeState).LoggedStandby);

            var restored = RoundTripJson(baseline);
            Assert.True(Assert.IsType<InBaseModeData>(restored.CreateSaveData().ModeState).LoggedStandby);

            for (int i = 0; i < 3; i++)
            {
                baseline.Tick(0.5);
                restored.Tick(0.5);
            }
            Assert.Equal(1, baseline.Session.GameLog.Count(l => l.Contains("ポーション補充未完了")));
            AssertFullEngineStateEqual(baseline, restored, compareInstanceIds: false);

            Leader(baseline).Gold = 60;
            Leader(restored).Gold = 60;
            baseline.Tick(0.5);
            restored.Tick(0.5);
            Assert.Equal(GameState.InDungeon, baseline.Session.CurrentStateId);
            AssertFullEngineStateEqual(baseline, restored, compareInstanceIds: false);
        }
    }

    // ══════════════════════════════════════════════
    //  4. Integration bug-fix regression tests
    // ══════════════════════════════════════════════

    [Fact]
    public void IntegrationBugFixRegressions_RetreatTotalMaxHp_EquipClamp_BenchCarryReturn_LevelUpMaxWeight()
    {
        // Bug 1: ShouldRetreatAt uses TotalMaxHp (including equipment / cursed ring HP bonuses)
        {
            var engine = new GameEngine();
            engine.StartNewGame(["Hero"], seed: 1, startInBase: true);
            var hero = Leader(engine);
            hero.MaxHp = 100;
            var hpWeapon = new ItemInstance("iron_sword", 1, quality: ItemQuality.Normal, specializationBonus: new EquipmentBonusData(HpBonus: 60));
            hero.Equip(hpWeapon, engine.ItemRegistry);
            Assert.Equal(160, hero.TotalMaxHp);

            hero.CurrentHp = 45; // 45/160 = 28.1% <= 30% (would be 45/100 = 45% under old bug)
            Assert.True(hero.ShouldRetreatAt(0.30));

            hero.CurrentHp = 50; // 50/160 = 31.25% > 30%
            Assert.False(hero.ShouldRetreatAt(0.30));
        }

        // Bug 2: Direct Equip replacement clamps CurrentHp to TotalMaxHp; load restores without premature clamp
        {
            var engine = new GameEngine();
            engine.StartNewGame(["Hero"], seed: 2, startInBase: true);
            var hero = Leader(engine);
            var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);

            var hpSword = new ItemInstance("iron_sword", 1, specializationBonus: new EquipmentBonusData(HpBonus: 30));
            var plainSword = new ItemInstance("iron_sword", 1);
            InventoryService.AddInstance(stash, hpSword, engine.ItemRegistry);
            InventoryService.AddInstance(stash, plainSword, engine.ItemRegistry);

            Assert.True(engine.EquipItemInstance(hero.Id, hpSword.InstanceId));
            hero.CurrentHp = hero.TotalMaxHp;
            Assert.Equal(130, hero.CurrentHp);

            // Load round-trip with full buffed HP keeps 130 (no premature clamp during slot restore)
            var loaded = RoundTripJson(engine);
            Assert.Equal(130, Leader(loaded).CurrentHp);

            // Corrupted/over-cap HP in save gets clamped after all equipment loads
            var saveData = loaded.CreateSaveData();
            saveData.SessionState.Players[0].CurrentHp = 150;
            var clampedLoaded = new GameEngine();
            clampedLoaded.LoadSaveData(saveData);
            Assert.Equal(130, Leader(clampedLoaded).CurrentHp);

            // Directly replacing HP-bonus weapon with plain weapon clamps CurrentHp to 100
            Assert.True(engine.EquipItemInstance(hero.Id, plainSword.InstanceId));
            Assert.Equal(100, hero.TotalMaxHp);
            Assert.Equal(100, hero.CurrentHp);
        }

        // Bug 5: RemoveFromParty / SwapPartyMember returns carried items to Stash while keeping equipment
        {
            var engine = new GameEngine();
            engine.StartNewGame(["Lead", "Bench"], seed: 3, startInBase: true);
            var lead = engine.Session.Party.Members[0];
            var bench = engine.Session.Party.Members[1];
            lead.Gold = 200;

            var benchSword = new ItemInstance("iron_sword", 1);
            bench.Equip(benchSword, engine.ItemRegistry);
            var leadSword = new ItemInstance("iron_sword", 1);
            lead.Equip(leadSword, engine.ItemRegistry);

            engine.SetAutoRestockPotion(true, targetCount: 2);
            engine.ApplyBaseAutomationRules();
            int goldAfterRestock = engine.Session.Party.TotalGold;
            Assert.Equal(2, engine.GetAvailableBaseItemCount("healing_potion"));

            // Ensure Bench carries 1 potion, then remove Bench to reserve
            Assert.True(InventoryService.MoveItem(lead.PersonalInventory, bench.PersonalInventory, "healing_potion", 1, engine.ItemRegistry).Success);
            Assert.True(engine.RemoveFromParty(bench.Id));
            Assert.Empty(bench.PersonalInventory.Entries);
            Assert.Equal(benchSword.InstanceId, bench.Equipment[EquipmentSlot.Weapon]?.InstanceId);
            Assert.Equal(2, engine.GetAvailableBaseItemCount("healing_potion"));

            // Re-running base automation must NOT buy a duplicate potion
            engine.ApplyBaseAutomationRules();
            Assert.Equal(goldAfterRestock, engine.Session.Party.TotalGold);

            // Swap Lead (who carries potions) with Bench -> Lead's carried items return to Stash, equipment stays
            Assert.True(engine.SwapPartyMember(lead.Id, bench.Id));
            Assert.Empty(lead.PersonalInventory.Entries);
            Assert.Equal(leadSword.InstanceId, lead.Equipment[EquipmentSlot.Weapon]?.InstanceId);
            Assert.Equal(2, engine.GetAvailableBaseItemCount("healing_potion"));

            engine.ApplyBaseAutomationRules();
            Assert.Equal(goldAfterRestock, engine.Session.Party.TotalGold);
        }

        // Bug 6: Level-up keeps PersonalInventory.Rules.MaxWeight synchronized with CarryCapacity
        {
            var player = new Player("Carrier");
            var party = new Party([player]);
            var registry = ItemRegistry.CreateDefault();

            Assert.Equal(50.0, player.CarryCapacity);
            Assert.Equal(50.0, player.PersonalInventory.Rules.MaxWeight);
            Assert.Equal(50.0, party.GetTotalCarryCapacity());

            player.GainExperience(100); // Level 1 -> 2 (+5 CarryCapacity)

            Assert.Equal(2, player.Level);
            Assert.Equal(55.0, player.CarryCapacity);
            Assert.Equal(55.0, player.PersonalInventory.Rules.MaxWeight);
            Assert.Equal(55.0, party.GetTotalCarryCapacity());
            Assert.True(InventoryService.CanAdd(player.PersonalInventory, "iron_ore", 27, registry)); // 54 <= 55
            Assert.False(InventoryService.CanAdd(player.PersonalInventory, "iron_ore", 28, registry)); // 56 > 55
        }
    }
}
