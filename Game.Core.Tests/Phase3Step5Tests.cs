using System.Text.Json;
using Game.Core;
using Game.Core.Immortality;
using Game.Core.Items;
using Game.Core.Save;
using Game.Core.States;
using Xunit;

namespace Game.Core.Tests;

public class Phase3Step5Tests
{
    private static GameEngine CreateEngineAtBase(
        IEnumerable<string>? partyNames = null,
        ulong seed = 42,
        int gold = 1000)
    {
        var engine = new GameEngine();
        engine.StartNewGame(partyNames ?? ["Hero"], seed, startInBase: true);
        engine.Session.AutoRelaunchInBase = false;
        engine.Session.Party.Members[0].Gold = gold;
        return engine;
    }

    private static ItemInstance CreateGenerationTwoRing(GameEngine engine)
    {
        // Build a real Generation 2 cursed ring via 2 generations of RetireAdventurer.
        var setupEngine = CreateEngineAtBase(["Gen1", "Gen2", "Holder"], gold: 500);
        var gen1 = setupEngine.Session.Party.Members[0];
        gen1.Level = 5;
        gen1.CombatProficiency = 10;
        gen1.Trait = AdventurerTrait.Vanguard;

        Assert.True(setupEngine.RetireAdventurer(gen1.Id, out var gen1Ring));
        Assert.NotNull(gen1Ring);
        Assert.Equal(1, gen1Ring!.CursedRing!.Generation);

        var gen2 = setupEngine.Session.Party.Members[0];
        gen2.Level = 6;
        gen2.CombatProficiency = 12;
        gen2.Trait = AdventurerTrait.Guardian;
        Assert.True(setupEngine.EquipItemInstance(gen2.Id, gen1Ring.InstanceId));

        Assert.True(setupEngine.RetireAdventurer(gen2.Id, out var gen2Ring));
        Assert.NotNull(gen2Ring);
        Assert.Equal(2, gen2Ring!.CursedRing!.Generation);

        // Clone into target engine's stash by adding the exact ItemInstance
        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);
        InventoryService.AddInstance(stash, gen2Ring, engine.ItemRegistry);
        return gen2Ring;
    }

    private static ItemInstance CreateGenerationOneRing(GameEngine engine)
    {
        var setupEngine = CreateEngineAtBase(["Gen1", "Holder"], gold: 500);
        var gen1 = setupEngine.Session.Party.Members[0];
        gen1.Level = 5;
        gen1.CombatProficiency = 10;

        Assert.True(setupEngine.RetireAdventurer(gen1.Id, out var gen1Ring));
        Assert.NotNull(gen1Ring);
        Assert.Equal(1, gen1Ring!.CursedRing!.Generation);

        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);
        InventoryService.AddInstance(stash, gen1Ring, engine.ItemRegistry);
        return gen1Ring;
    }

    private static Player PrepareEligibleAdventurer(
        GameEngine engine,
        Player player,
        int gold = ImmortalityRules.RitualGoldCost,
        int oreCount = ImmortalityRules.RitualMaterialCost,
        ItemQuality oreQuality = ItemQuality.Normal)
    {
        player.Level = ImmortalityRules.RequiredLevel;
        player.MaxHp = 280;
        player.CurrentHp = 280;
        player.Attack = 37;
        player.Defense = 23;
        player.CombatProficiency = ImmortalityRules.RequiredProficiency;
        engine.Session.DeepestFloorReached = ImmortalityRules.RequiredDeepestFloor;

        var ring = CreateGenerationTwoRing(engine);
        Assert.True(engine.EquipItemInstance(player.Id, ring.InstanceId));

        if (gold > 0)
        {
            engine.Session.Party.Members[0].Gold = gold;
        }
        if (oreCount > 0)
        {
            var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);
            InventoryService.AddItem(stash, ImmortalityRules.RitualMaterialId, oreCount, engine.ItemRegistry, oreQuality);
        }

        return player;
    }

    // ══════════════════════════════════════════════
    //  (a) Unmet conditions reject ritual cleanly
    // ══════════════════════════════════════════════

    [Fact]
    public void PerformImmortalityRitual_UnmetConditions_FailsWithoutSideEffectsOrRngConsumption()
    {
        // Level < 10
        {
            var engine = CreateEngineAtBase(["Candidate"]);
            var candidate = PrepareEligibleAdventurer(engine, engine.Session.Party.Members[0]);
            candidate.Level = ImmortalityRules.RequiredLevel - 1;
            var rngBefore = engine.Rng.GetState();
            int goldBefore = engine.Session.Party.TotalGold;
            int oreBefore = engine.GetAvailableBaseItemCount(ImmortalityRules.RitualMaterialId);

            Assert.False(engine.PerformImmortalityRitual(candidate.Id));
            Assert.False(candidate.IsImmortal);
            Assert.Equal(goldBefore, engine.Session.Party.TotalGold);
            Assert.Equal(oreBefore, engine.GetAvailableBaseItemCount(ImmortalityRules.RitualMaterialId));
            Assert.Equal(rngBefore, engine.Rng.GetState());
            Assert.Contains(engine.Session.GameLog, l => l.Contains("条件を満たしていません"));
        }

        // Raw CombatProficiency < 30 even when ring pushes EffectiveProficiency >= 30
        {
            var engine = CreateEngineAtBase(["Candidate"]);
            var candidate = PrepareEligibleAdventurer(engine, engine.Session.Party.Members[0]);
            candidate.CombatProficiency = ImmortalityRules.RequiredProficiency - 1;
            Assert.True(candidate.EffectiveProficiency >= ImmortalityRules.RequiredProficiency);

            var eval = engine.EvaluateImmortality(candidate);
            Assert.False(eval.ConditionsMet);
            Assert.False(engine.PerformImmortalityRitual(candidate.Id));
            Assert.False(candidate.IsImmortal);
        }

        // DeepestFloorReached < 11
        {
            var engine = CreateEngineAtBase(["Candidate"]);
            var candidate = PrepareEligibleAdventurer(engine, engine.Session.Party.Members[0]);
            engine.Session.DeepestFloorReached = ImmortalityRules.RequiredDeepestFloor - 1;

            Assert.False(engine.PerformImmortalityRitual(candidate.Id));
            Assert.False(candidate.IsImmortal);
        }

        // No cursed ring
        {
            var engine = CreateEngineAtBase(["Candidate"]);
            var candidate = engine.Session.Party.Members[0];
            candidate.Level = ImmortalityRules.RequiredLevel;
            candidate.CombatProficiency = ImmortalityRules.RequiredProficiency;
            engine.Session.DeepestFloorReached = ImmortalityRules.RequiredDeepestFloor;
            InventoryService.AddItem(
                engine.Session.GetSharedInventory(InventoryKind.Stash),
                ImmortalityRules.RitualMaterialId,
                ImmortalityRules.RitualMaterialCost,
                engine.ItemRegistry);

            Assert.False(engine.PerformImmortalityRitual(candidate.Id));
            Assert.False(candidate.IsImmortal);
        }

        // Generation 1 cursed ring (< 2)
        {
            var engine = CreateEngineAtBase(["Candidate"]);
            var candidate = engine.Session.Party.Members[0];
            candidate.Level = ImmortalityRules.RequiredLevel;
            candidate.CombatProficiency = ImmortalityRules.RequiredProficiency;
            engine.Session.DeepestFloorReached = ImmortalityRules.RequiredDeepestFloor;
            var gen1Ring = CreateGenerationOneRing(engine);
            Assert.True(engine.EquipItemInstance(candidate.Id, gen1Ring.InstanceId));
            InventoryService.AddItem(
                engine.Session.GetSharedInventory(InventoryKind.Stash),
                ImmortalityRules.RitualMaterialId,
                ImmortalityRules.RitualMaterialCost,
                engine.ItemRegistry);

            Assert.False(engine.PerformImmortalityRitual(candidate.Id));
            Assert.False(candidate.IsImmortal);
        }

        // Insufficient gold (< 500G)
        {
            var engine = CreateEngineAtBase(["Candidate"]);
            var candidate = PrepareEligibleAdventurer(
                engine,
                engine.Session.Party.Members[0],
                gold: ImmortalityRules.RitualGoldCost - 1);

            Assert.False(engine.PerformImmortalityRitual(candidate.Id));
            Assert.False(candidate.IsImmortal);
            Assert.Equal(ImmortalityRules.RitualGoldCost - 1, engine.Session.Party.TotalGold);
            Assert.Equal(ImmortalityRules.RitualMaterialCost, engine.GetAvailableBaseItemCount(ImmortalityRules.RitualMaterialId));
            Assert.Contains(engine.Session.GameLog, l => l.Contains("ゴールドが足りません"));
        }

        // Insufficient iron_ore (< 10)
        {
            var engine = CreateEngineAtBase(["Candidate"]);
            var candidate = PrepareEligibleAdventurer(
                engine,
                engine.Session.Party.Members[0],
                oreCount: ImmortalityRules.RitualMaterialCost - 1);

            Assert.False(engine.PerformImmortalityRitual(candidate.Id));
            Assert.False(candidate.IsImmortal);
            Assert.Equal(ImmortalityRules.RitualGoldCost, engine.Session.Party.TotalGold);
            Assert.Equal(ImmortalityRules.RitualMaterialCost - 1, engine.GetAvailableBaseItemCount(ImmortalityRules.RitualMaterialId));
            Assert.Contains(engine.Session.GameLog, l => l.Contains("素材が足りません"));
        }

        // Outside InBase (during expedition)
        {
            var engine = CreateEngineAtBase(["Candidate"]);
            var candidate = PrepareEligibleAdventurer(engine, engine.Session.Party.Members[0]);
            engine.LaunchExpedition();

            Assert.False(engine.PerformImmortalityRitual(candidate.Id));
            Assert.False(candidate.IsImmortal);
            Assert.Contains(engine.Session.GameLog, l => l.Contains("拠点でのみ"));
        }

        // Dead candidate
        {
            var engine = CreateEngineAtBase(["Candidate"]);
            var candidate = PrepareEligibleAdventurer(engine, engine.Session.Party.Members[0]);
            candidate.CurrentHp = 0;

            Assert.False(engine.EvaluateImmortality(candidate).ConditionsMet);
            Assert.False(engine.PerformImmortalityRitual(candidate.Id));
            Assert.False(candidate.IsImmortal);
        }

        // Already immortal
        {
            var engine = CreateEngineAtBase(["Candidate"]);
            var candidate = PrepareEligibleAdventurer(engine, engine.Session.Party.Members[0]);
            Assert.True(engine.PerformImmortalityRitual(candidate.Id));

            engine.Session.Party.Members[0].Gold = ImmortalityRules.RitualGoldCost;
            InventoryService.AddItem(
                engine.Session.GetSharedInventory(InventoryKind.Stash),
                ImmortalityRules.RitualMaterialId,
                ImmortalityRules.RitualMaterialCost,
                engine.ItemRegistry);

            Assert.False(engine.PerformImmortalityRitual(candidate.Id));
            Assert.Contains(engine.Session.GameLog, l => l.Contains("既に不死者"));
        }
    }

    // ══════════════════════════════════════════════
    //  (b) Ritual succeeds for party and reserve
    // ══════════════════════════════════════════════

    [Fact]
    public void PerformImmortalityRitual_PartyMember_SucceedsConsumingLowQualityOreFirst()
    {
        var engine = CreateEngineAtBase(["Candidate"]);
        var candidate = PrepareEligibleAdventurer(engine, engine.Session.Party.Members[0], gold: 700, oreCount: 0);
        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);
        InventoryService.AddItem(stash, ImmortalityRules.RitualMaterialId, 6, engine.ItemRegistry, ItemQuality.Poor);
        InventoryService.AddItem(stash, ImmortalityRules.RitualMaterialId, 4, engine.ItemRegistry, ItemQuality.Normal);
        InventoryService.AddItem(stash, ImmortalityRules.RitualMaterialId, 5, engine.ItemRegistry, ItemQuality.Rare);

        var eval = engine.GetImmortalityEvaluation(candidate.Id);
        Assert.NotNull(eval);
        Assert.True(eval!.ConditionsMet);
        Assert.True(eval.CanPerformRitual);

        var rngBefore = engine.Rng.GetState();

        Assert.True(engine.PerformImmortalityRitual(candidate.Id));
        Assert.True(candidate.IsImmortal);
        Assert.True(candidate.ImmortalReviveAvailable);
        Assert.Equal(200, engine.Session.Party.TotalGold);
        Assert.Equal(0, InventoryService.CountItem(stash, ImmortalityRules.RitualMaterialId, ItemQuality.Poor));
        Assert.Equal(0, InventoryService.CountItem(stash, ImmortalityRules.RitualMaterialId, ItemQuality.Normal));
        Assert.Equal(5, InventoryService.CountItem(stash, ImmortalityRules.RitualMaterialId, ItemQuality.Rare));
        Assert.Equal(rngBefore, engine.Rng.GetState());
        Assert.Contains(engine.Session.GameLog, l => l.Contains("不死化の儀式が成功"));
    }

    [Fact]
    public void PerformImmortalityRitual_ReserveMember_Succeeds()
    {
        var engine = CreateEngineAtBase(["Leader"], gold: 600);
        Assert.True(engine.HireMember("ReserveVet"));
        var reserve = engine.Session.ReserveMembers[0];
        PrepareEligibleAdventurer(engine, reserve, gold: ImmortalityRules.RitualGoldCost, oreCount: ImmortalityRules.RitualMaterialCost);

        Assert.True(engine.PerformImmortalityRitual(reserve.Id));
        Assert.True(reserve.IsImmortal);
        Assert.True(reserve.ImmortalReviveAvailable);
        Assert.Equal(0, engine.Session.Party.TotalGold);
        Assert.Equal(0, engine.GetAvailableBaseItemCount(ImmortalityRules.RitualMaterialId));
    }

    // ══════════════════════════════════════════════
    //  (c) Benefits and drawbacks in combat & base
    // ══════════════════════════════════════════════

    [Fact]
    public void UndyingBlessing_RevivesOncePerExpedition_AndRefillsOnNextLaunch()
    {
        var engine = CreateEngineAtBase(["Immortal"], seed: 100);
        var hero = PrepareEligibleAdventurer(engine, engine.Session.Party.Members[0]);
        Assert.True(engine.PerformImmortalityRitual(hero.Id));
        engine.SetAutoReturnEnabled(false);

        int expectedReviveHp = Math.Max(1, (int)Math.Floor(hero.TotalMaxHp * ImmortalityRules.ReviveHpRatio));

        engine.LaunchExpedition();
        hero.CurrentHp = 1;
        hero.Defense = 0;
        engine.Session.CurrentEnemy = new Enemy("強敵", 5000, 999, 0, 10, 10);
        engine.TransitionTo(new InCombatMode());

        engine.Tick(1.0);

        Assert.True(hero.IsAlive);
        Assert.Equal(expectedReviveHp, hero.CurrentHp);
        Assert.False(hero.ImmortalReviveAvailable);
        Assert.Equal(GameState.InCombat, engine.Session.CurrentStateId);
        Assert.Empty(engine.Session.GetSharedInventory(InventoryKind.Stash).Entries.Where(e => e.Item.IsCursedRing));
        Assert.Contains(engine.Session.GameLog, l => l.Contains("不滅の加護"));

        // Return to base and launch a new expedition -> blessing refills
        engine.TransitionTo(new InBaseMode());
        engine.LaunchExpedition();
        Assert.True(hero.ImmortalReviveAvailable);
    }

    [Fact]
    public void Immortal_ContinuesGrowthNormally_AndCannotRetireOrPurify()
    {
        var engine = CreateEngineAtBase(["Immortal", "Partner"], gold: 1000);
        var hero = PrepareEligibleAdventurer(engine, engine.Session.Party.Members[0], gold: 1000);
        Assert.True(engine.PerformImmortalityRitual(hero.Id));

        int levelBefore = hero.Level;
        int profBefore = hero.CombatProficiency;
        hero.GainExperience(levelBefore * 100);
        Assert.Equal(levelBefore + 1, hero.Level);
        Assert.True(hero.CombatProficiency > profBefore);

        // Retirement blocked
        Assert.False(engine.RetireAdventurer(hero.Id, out var createdRing));
        Assert.Null(createdRing);
        Assert.Contains(engine.Session.Party.Members, m => m.Id == hero.Id);
        Assert.Empty(engine.Session.GetSharedInventory(InventoryKind.Stash).Entries.Where(e => e.Item.IsCursedRing));
        Assert.Contains(engine.Session.GameLog, l => l.Contains("不死者のため引退できません"));

        // Purification blocked
        int goldBefore = engine.Session.Party.TotalGold;
        var ringBefore = hero.Equipment[EquipmentSlot.Accessory];
        Assert.NotNull(ringBefore);
        Assert.False(engine.PurifyCursedRing(hero.Id));
        Assert.Equal(goldBefore, engine.Session.Party.TotalGold);
        Assert.Same(ringBefore, hero.Equipment[EquipmentSlot.Accessory]);
        Assert.Contains(engine.Session.GameLog, l => l.Contains("魂と融合しているため解呪できません"));
    }

    [Fact]
    public void Immortal_HasHalvedBaseRecovery_AndExtraCombatRecoilWithoutConsumingBlessing()
    {
        var engine = CreateEngineAtBase(["Mortal", "Immortal"], gold: 1000);
        var mortal = engine.Session.Party.Members[0];
        var immortal = engine.Session.Party.Members[1];

        PrepareEligibleAdventurer(engine, mortal, gold: 1000, oreCount: 0);
        PrepareEligibleAdventurer(engine, immortal, gold: 1000, oreCount: ImmortalityRules.RitualMaterialCost);
        Assert.True(engine.PerformImmortalityRitual(immortal.Id));

        // Verify extra combat recoil
        int baseRingRecoil = immortal.EquippedCursedRing!.CombatCurseRecoil;
        Assert.Equal(baseRingRecoil, mortal.CursedCombatRecoil);
        Assert.Equal(baseRingRecoil + ImmortalityRules.ExtraCombatRecoil, immortal.CursedCombatRecoil);

        // Verify base recovery penalty (single 0.5s tick)
        int sharedMaxHp = Math.Min(mortal.TotalMaxHp, immortal.TotalMaxHp);
        mortal.MaxHp = 200;
        immortal.MaxHp = 200;
        mortal.CurrentHp = 100;
        immortal.CurrentHp = 100;
        int mortalTotalMax = mortal.TotalMaxHp;
        int immortalTotalMax = immortal.TotalMaxHp;
        int mortalExpectedBase = Math.Max(1, mortalTotalMax / 20);
        int mortalExpectedHeal = Math.Max(1, mortalExpectedBase - mortal.CursedRecoveryPenalty);
        int immortalExpectedBase = Math.Max(1, (int)Math.Floor(Math.Max(1, immortalTotalMax / 20) * ImmortalityRules.RecoveryRate));
        int immortalExpectedHeal = Math.Max(1, immortalExpectedBase - immortal.CursedRecoveryPenalty);

        engine.Tick(0.5);

        Assert.Equal(100 + mortalExpectedHeal, mortal.CurrentHp);
        Assert.Equal(100 + immortalExpectedHeal, immortal.CurrentHp);
        Assert.True(immortal.CurrentHp - 100 < mortal.CurrentHp - 100);
        Assert.True(sharedMaxHp > 0);

        // Combat recoil stops at HP 1 and does not consume ImmortalReviveAvailable
        engine.SetAutoReturnEnabled(false);
        mortal.CurrentHp = mortal.TotalMaxHp;
        immortal.CurrentHp = 1;
        engine.LaunchExpedition();
        engine.Session.CurrentEnemy = new Enemy("サンドバッグ", 5000, 1, 0, 10, 10);
        engine.TransitionTo(new InCombatMode());

        // Make sure enemy won't kill immortal on the counterattack by giving high defense
        immortal.Defense = 50;
        engine.Tick(1.0);

        Assert.True(immortal.IsAlive);
        Assert.Equal(1, immortal.CurrentHp);
        Assert.True(immortal.ImmortalReviveAvailable);
    }

    // ══════════════════════════════════════════════
    //  (d) Wipe, succession, and lineage integrity
    // ══════════════════════════════════════════════

    [Fact]
    public void ImmortalDeath_InMultiMemberParty_CreatesNoNewRing_SalvagesFusedRing_AndContinuesCombat()
    {
        var engine = CreateEngineAtBase(["Tank", "Immortal"], seed: 100, gold: 1000);
        var tank = engine.Session.Party.Members[0];
        var immortal = engine.Session.Party.Members[1];
        tank.Defense = 200;
        PrepareEligibleAdventurer(engine, immortal, gold: 1000);
        Assert.True(engine.PerformImmortalityRitual(immortal.Id));
        var fusedRing = immortal.Equipment[EquipmentSlot.Accessory]!;
        immortal.Gold = 123;
        engine.SetAutoReturnEnabled(false);

        InventoryService.AddItem(immortal.PersonalInventory, "iron_sword", 1, engine.ItemRegistry);
        Assert.True(engine.EquipItem(immortal.Id, "iron_sword"));

        engine.LaunchExpedition();
        immortal.ImmortalReviveAvailable = false; // Blessing already spent
        immortal.CurrentHp = 1;
        immortal.Defense = 0;
        int goldBefore = engine.Session.Party.TotalGold;

        engine.Session.CurrentEnemy = new Enemy("強敵", 5000, 100, 0, 10, 10);
        engine.TransitionTo(new InCombatMode());

        for (int i = 0; i < 30 && engine.Session.Party.FindById(immortal.Id) is not null; i++)
        {
            engine.Tick(1.0);
        }

        Assert.Null(engine.Session.Party.FindById(immortal.Id));
        Assert.Single(engine.Session.Party.Members);
        Assert.Equal(GameState.InCombat, engine.Session.CurrentStateId);
        Assert.Equal(goldBefore, engine.Session.Party.TotalGold);

        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);
        var rings = stash.Entries.Where(e => e.Item.IsCursedRing).Select(e => e.Item).ToList();
        var salvagedRing = Assert.Single(rings);
        Assert.Equal(fusedRing.InstanceId, salvagedRing.InstanceId);
        Assert.Equal(2, salvagedRing.CursedRing!.Generation);
        Assert.Equal(1, InventoryService.CountItem(stash, "iron_sword"));
        Assert.Contains(engine.Session.GameLog, l => l.Contains("魂は消滅した"));
    }

    [Fact]
    public void ImmortalDeath_PartyWipeWithReserve_RescuesToBase_AndSuccessorCanInheritFusedRing()
    {
        var engine = CreateEngineAtBase(["Immortal"], seed: 42, gold: 1000);
        Assert.True(engine.HireMember("Successor"));
        var immortal = engine.Session.Party.Members[0];
        var successor = engine.Session.ReserveMembers[0];
        PrepareEligibleAdventurer(engine, immortal, gold: 700);
        Assert.True(engine.PerformImmortalityRitual(immortal.Id));
        var fusedRing = immortal.Equipment[EquipmentSlot.Accessory]!;
        InventoryService.AddItem(immortal.PersonalInventory, "iron_ore", 2, engine.ItemRegistry);
        engine.SetAutoReturnEnabled(false);

        engine.LaunchExpedition();
        immortal.ImmortalReviveAvailable = false;
        immortal.CurrentHp = 1;
        immortal.Defense = 0;
        engine.Session.CurrentEnemy = new Enemy("深淵の主", 5000, 999, 0, 10, 10);
        engine.TransitionTo(new InCombatMode());

        engine.Tick(1.0);

        Assert.Equal(GameState.InBase, engine.Session.CurrentStateId);
        Assert.Single(engine.Session.Party.Members);
        Assert.Equal(successor.Id, engine.Session.Party.Members[0].Id);
        Assert.Empty(engine.Session.ReserveMembers);
        Assert.Equal(200, engine.Session.Party.TotalGold);

        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);
        var salvagedRing = Assert.Single(stash.Entries.Where(e => e.Item.IsCursedRing).Select(e => e.Item));
        Assert.Equal(fusedRing.InstanceId, salvagedRing.InstanceId);
        Assert.Equal(2, salvagedRing.CursedRing!.Generation);
        Assert.Equal(2, InventoryService.CountItem(stash, "iron_ore"));

        // Successor can equip the fused Gen 2 ring and relaunch cleanly
        Assert.True(engine.EquipItemInstance(successor.Id, fusedRing.InstanceId));
        Assert.Equal(2, successor.EquippedCursedRing!.Generation);
        engine.LaunchExpedition();
        Assert.Equal(GameState.InDungeon, engine.Session.CurrentStateId);
    }

    [Fact]
    public void ImmortalDeath_SoloWithoutReserve_RevivesFirst_ThenGameOverOnSecondLethalHit()
    {
        var engine = CreateEngineAtBase(["SoloImmortal"], seed: 42, gold: 1000);
        var hero = PrepareEligibleAdventurer(engine, engine.Session.Party.Members[0]);
        Assert.True(engine.PerformImmortalityRitual(hero.Id));
        var fusedRing = hero.Equipment[EquipmentSlot.Accessory]!;
        engine.SetAutoReturnEnabled(false);

        engine.LaunchExpedition();
        hero.CurrentHp = 1;
        hero.Defense = 0;
        engine.Session.CurrentEnemy = new Enemy("魔王", 5000, 999, 0, 10, 10);
        engine.TransitionTo(new InCombatMode());

        // First lethal hit -> revives instead of GameOver
        engine.Tick(1.0);
        Assert.Equal(GameState.InCombat, engine.Session.CurrentStateId);
        Assert.True(hero.IsAlive);
        Assert.False(hero.ImmortalReviveAvailable);

        // Second lethal hit -> GameOver, no new ring, fused ring returned to stash, party invariant >= 1
        engine.Tick(1.0);
        Assert.Equal(GameState.GameOver, engine.Session.CurrentStateId);
        Assert.Single(engine.Session.Party.Members);

        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);
        var salvagedRing = Assert.Single(stash.Entries.Where(e => e.Item.IsCursedRing).Select(e => e.Item));
        Assert.Equal(fusedRing.InstanceId, salvagedRing.InstanceId);
        Assert.Equal(2, salvagedRing.CursedRing!.Generation);
    }

    // ══════════════════════════════════════════════
    //  (e) Save / Load and legacy compatibility
    // ══════════════════════════════════════════════

    [Fact]
    public void SaveLoad_PreservesImmortalStateForPartyAndReserve()
    {
        var engine = CreateEngineAtBase(["ImmortalLead"], seed: 77, gold: 1500);
        Assert.True(engine.HireMember("ImmortalReserve"));

        var lead = PrepareEligibleAdventurer(engine, engine.Session.Party.Members[0], gold: 1500);
        Assert.True(engine.PerformImmortalityRitual(lead.Id));
        lead.ImmortalReviveAvailable = false;

        var reserve = PrepareEligibleAdventurer(engine, engine.Session.ReserveMembers[0], gold: 1000);
        Assert.True(engine.PerformImmortalityRitual(reserve.Id));
        Assert.True(reserve.ImmortalReviveAvailable);

        var json = JsonSerializer.Serialize(engine.CreateSaveData());
        var restoredData = JsonSerializer.Deserialize<GameSaveData>(json);
        Assert.NotNull(restoredData);

        var restored = new GameEngine();
        restored.LoadSaveData(restoredData!);

        var restoredLead = restored.Session.Party.Members[0];
        Assert.True(restoredLead.IsImmortal);
        Assert.False(restoredLead.ImmortalReviveAvailable);
        Assert.Equal(2, restoredLead.EquippedCursedRing!.Generation);

        var restoredReserve = restored.Session.ReserveMembers[0];
        Assert.True(restoredReserve.IsImmortal);
        Assert.True(restoredReserve.ImmortalReviveAvailable);
        Assert.Equal(2, restoredReserve.EquippedCursedRing!.Generation);
    }

    [Fact]
    public void SaveLoad_LegacyJson_DefaultsImmortalFlagsSafely()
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
                "Name": "LegacyMortal",
                "Level": 5,
                "MaxHp": 180,
                "CurrentHp": 180,
                "Attack": 20,
                "Defense": 10,
                "Experience": 0,
                "Gold": 100,
                "CarryCapacity": 50,
                "PersonalInventory": { "Kind": 0, "MaxWeight": 50, "Entries": [] },
                "EquippedItems": []
              },
              {
                "Id": "22222222-2222-2222-2222-222222222222",
                "Name": "PartialImmortal",
                "Level": 10,
                "MaxHp": 280,
                "CurrentHp": 280,
                "Attack": 37,
                "Defense": 23,
                "Experience": 0,
                "Gold": 100,
                "IsImmortal": true,
                "CarryCapacity": 50,
                "PersonalInventory": { "Kind": 0, "MaxWeight": 50, "Entries": [] },
                "EquippedItems": []
              }
            ],
            "ReservePlayers": [],
            "CurrentFloor": 1,
            "RoomsExplored": 0,
            "ExpeditionCount": 0,
            "GameLog": [],
            "SharedInventories": []
          },
          "ModeState": { "$mode": "InBase", "ActionTimer": 0, "RecoveryTimer": 0 },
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

        var mortal = engine.Session.Party.Members[0];
        Assert.False(mortal.IsImmortal);
        Assert.False(mortal.ImmortalReviveAvailable);

        var partial = engine.Session.Party.Members[1];
        Assert.True(partial.IsImmortal);
        Assert.True(partial.ImmortalReviveAvailable);
    }
}
