using System.Text.Json;
using Game.Core;
using Game.Core.Items;
using Game.Core.Save;
using Game.Core.States;
using Xunit;

namespace Game.Core.Tests;

public class Phase2Step4Tests
{
    private static GameEngine CreateEngineAtBase(
        IEnumerable<string>? partyNames = null,
        ulong seed = 42,
        int gold = 500)
    {
        var engine = new GameEngine();
        engine.StartNewGame(partyNames ?? ["Veteran"], seed, startInBase: true);
        engine.Session.AutoRelaunchInBase = false;
        engine.Session.Party.Members[0].Gold = gold;
        return engine;
    }

    private static Player CreateTrainedVeteran(string name, int level, int proficiency, AdventurerTrait trait)
    {
        var player = new Player(name)
        {
            Level = level,
            MaxHp = 100 + (level - 1) * 20,
            CurrentHp = 100 + (level - 1) * 20,
            Attack = 10 + (level - 1) * 3,
            Defense = 5 + (level - 1) * 2,
            CombatProficiency = proficiency,
            Trait = trait
        };
        return player;
    }

    [Fact]
    public void RetireAdventurer_GeneratesCursedRingInStash_WithStatsProficiencyAndTrait()
    {
        var engine = CreateEngineAtBase(["Veteran", "Successor"], gold: 300);
        var veteran = engine.Session.Party.Members[0];
        veteran.Level = 5;
        veteran.MaxHp = 180;
        veteran.CurrentHp = 180;
        veteran.Attack = 22;
        veteran.Defense = 13;
        veteran.CombatProficiency = 14;
        veteran.Trait = AdventurerTrait.Vanguard;
        veteran.Gold = 120;

        InventoryService.AddItem(veteran.PersonalInventory, "iron_sword", 1, engine.ItemRegistry);
        Assert.True(engine.EquipItem(veteran.Id, "iron_sword"));
        InventoryService.AddItem(veteran.PersonalInventory, "healing_potion", 2, engine.ItemRegistry);

        Assert.True(engine.RetireAdventurer(veteran.Id, out var createdRing));
        Assert.NotNull(createdRing);
        Assert.True(createdRing!.IsCursedRing);
        Assert.True(createdRing.IsCurseBound);

        var ringData = createdRing.CursedRing!;
        Assert.Equal("Veteran", ringData.PredecessorName);
        Assert.Equal(5, ringData.PredecessorLevel);
        Assert.Equal(14, ringData.PredecessorProficiency);
        Assert.Equal(AdventurerTrait.Vanguard, ringData.InheritedTrait);
        Assert.Equal(InheritanceOrigin.Retirement, ringData.Origin);
        Assert.Equal(1, ringData.Generation);
        Assert.True(ringData.AttackBonus >= 8); // floor(22*0.25)=5 + Vanguard(2+5/3=3)
        Assert.True(ringData.DefenseBonus > 0);
        Assert.True(ringData.MaxHpBonus > 0);
        Assert.True(ringData.ProficiencyBonus > 0);
        Assert.True(ringData.ExpGainBonusPercent > 5);

        // Veteran removed and gold conserved on remaining party member (50 default + 120 from veteran)
        Assert.Single(engine.Session.Party.Members);
        Assert.Equal("Successor", engine.Session.Party.Members[0].Name);
        Assert.Equal(170, engine.Session.Party.TotalGold);

        // Ring, sword, and potions salvaged into Stash
        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);
        var storedRing = InventoryService.FindInstanceById(stash, createdRing.InstanceId);
        Assert.NotNull(storedRing);
        Assert.Equal(1, InventoryService.CountItem(stash, "iron_sword"));
        Assert.Equal(2, InventoryService.CountItem(stash, "healing_potion"));
        Assert.Contains(engine.Session.GameLog, l => l.Contains("引退") && l.Contains("Veteranの呪いの指輪"));
    }

    [Fact]
    public void RetireAdventurer_OnlyRemainingAdventurer_FailsSafelyWithoutGeneratingRing()
    {
        var engine = CreateEngineAtBase(["Solo"], gold: 100);
        var solo = engine.Session.Party.Members[0];

        bool retired = engine.RetireAdventurer(solo.Id, out var createdRing);

        Assert.False(retired);
        Assert.Null(createdRing);
        Assert.Single(engine.Session.Party.Members);
        Assert.Empty(engine.Session.GetSharedInventory(InventoryKind.Stash).Entries);
    }

    [Fact]
    public void CombatDeath_InMultiMemberParty_GeneratesCursedRingInStash_AndRemovesFallen()
    {
        var engine = CreateEngineAtBase(["Tank", "Fallen"], seed: 100);
        var tank = engine.Session.Party.Members[0];
        var fallen = engine.Session.Party.Members[1];
        tank.Defense = 50; // Keeps tank alive
        fallen.CurrentHp = 1;
        fallen.Level = 3;
        fallen.Attack = 16;
        fallen.Defense = 0;
        fallen.CombatProficiency = 9;
        fallen.Trait = AdventurerTrait.Guardian;
        fallen.Gold = 75;
        InventoryService.AddItem(fallen.PersonalInventory, "iron_sword", 1, engine.ItemRegistry);
        Assert.True(engine.EquipItem(fallen.Id, "iron_sword"));

        engine.LaunchExpedition();
        engine.Session.CurrentEnemy = new Enemy("強敵", 500, 40, 0, 10, 10);
        engine.TransitionTo(new InCombatMode());

        // Advance turns until Fallen is struck and dies (target selection is RNG-based)
        for (int i = 0; i < 20; i++)
        {
            engine.Tick(1.0);
            if (engine.Session.Party.FindById(fallen.Id) is null)
                break;
        }

        Assert.Null(engine.Session.Party.FindById(fallen.Id));
        Assert.Single(engine.Session.Party.Members);
        Assert.Equal(GameState.InCombat, engine.Session.CurrentStateId);

        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);
        var ringEntry = Assert.Single(stash.Entries.Where(e => e.Item.IsCursedRing));
        Assert.Equal(InheritanceOrigin.Death, ringEntry.Item.CursedRing!.Origin);
        Assert.Equal("Fallen", ringEntry.Item.CursedRing.PredecessorName);
        Assert.Equal(AdventurerTrait.Guardian, ringEntry.Item.CursedRing.InheritedTrait);
        Assert.Equal(1, InventoryService.CountItem(stash, "iron_sword"));
        Assert.Equal(575, engine.Session.Party.TotalGold);
    }

    [Fact]
    public void CombatDeath_PartyWipeWithReserve_GeneratesCursedRing_PromotesReserve_AndReturnsToBase()
    {
        var engine = CreateEngineAtBase(["Hero"], gold: 100);
        Assert.True(engine.HireMember("Backup"));
        var hero = engine.Session.Party.Members[0];
        var backup = engine.Session.ReserveMembers[0];
        hero.CurrentHp = 1;
        hero.Defense = 0;
        hero.Level = 2;
        hero.CombatProficiency = 6;
        InventoryService.AddItem(hero.PersonalInventory, "iron_ore", 3, engine.ItemRegistry);

        engine.LaunchExpedition();
        engine.Session.CurrentEnemy = new Enemy("ドラゴン", 500, 99, 0, 10, 10);
        engine.TransitionTo(new InCombatMode());

        engine.Tick(1.0);

        Assert.Equal(GameState.InBase, engine.Session.CurrentStateId);
        Assert.Single(engine.Session.Party.Members);
        Assert.Equal(backup.Id, engine.Session.Party.Members[0].Id);
        Assert.Empty(engine.Session.ReserveMembers);
        Assert.Equal(50, engine.Session.Party.TotalGold); // 100 - 50 hire cost conserved onto successor

        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);
        var ringEntry = Assert.Single(stash.Entries.Where(e => e.Item.IsCursedRing));
        Assert.Equal(InheritanceOrigin.Death, ringEntry.Item.CursedRing!.Origin);
        Assert.Equal("Hero", ringEntry.Item.CursedRing.PredecessorName);
        Assert.Equal(3, InventoryService.CountItem(stash, "iron_ore"));
    }

    [Fact]
    public void CombatDeath_PartyWipeWithoutReserve_GeneratesCursedRing_AndTriggersGameOver()
    {
        var engine = CreateEngineAtBase(["Lone"], gold: 50);
        var lone = engine.Session.Party.Members[0];
        lone.CurrentHp = 1;
        lone.Defense = 0;

        engine.LaunchExpedition();
        engine.Session.CurrentEnemy = new Enemy("魔王", 500, 99, 0, 10, 10);
        engine.TransitionTo(new InCombatMode());

        engine.Tick(1.0);

        Assert.Equal(GameState.GameOver, engine.Session.CurrentStateId);
        Assert.Single(engine.Session.Party.Members); // Party invariant >= 1 preserved

        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);
        var ringEntry = Assert.Single(stash.Entries.Where(e => e.Item.IsCursedRing));
        Assert.Equal("Lone", ringEntry.Item.CursedRing!.PredecessorName);
        Assert.Equal(InheritanceOrigin.Death, ringEntry.Item.CursedRing.Origin);
    }

    [Fact]
    public void CursedRing_EquipAppliesInheritedBonuses_AndCursePenalties_InCombatAndBase()
    {
        var veteran = CreateTrainedVeteran("OldHero", level: 6, proficiency: 15, AdventurerTrait.Seeker);
        var ring = CursedRingFactory.CreateFrom(veteran, InheritanceOrigin.Death);
        var data = ring.CursedRing!;

        // ── Control vs Ring-bearer combat comparison ──
        var controlEngine = new GameEngine();
        controlEngine.StartNewGame(["Rookie"], seed: 777);
        controlEngine.Session.CurrentEnemy = new Enemy("標的", 300, 10, 0, 10, 10);
        controlEngine.TransitionTo(new InCombatMode());

        var ringEngine = new GameEngine();
        ringEngine.StartNewGame(["Rookie"], seed: 777);
        var rookie = ringEngine.Session.Party.Members[0];
        int baseAtk = rookie.TotalAttack;
        int baseDef = rookie.TotalDefense;
        int baseMaxHp = rookie.TotalMaxHp;
        InventoryService.AddInstance(ringEngine.Session.GetSharedInventory(InventoryKind.Stash), ring, ringEngine.ItemRegistry);
        ringEngine.TransitionTo(new InBaseMode());
        Assert.True(ringEngine.EquipItemInstance(rookie.Id, ring.InstanceId));

        Assert.Equal(baseAtk + data.AttackBonus, rookie.TotalAttack);
        Assert.Equal(baseDef + data.DefenseBonus, rookie.TotalDefense);
        Assert.Equal(baseMaxHp + data.MaxHpBonus, rookie.TotalMaxHp);
        Assert.Equal(data.ProficiencyBonus, rookie.EffectiveProficiency);
        Assert.Equal(data.ExpGainBonusPercent, rookie.ExpGainBonusPercent);

        // Bonus EXP applied
        rookie.GainExperience(50);
        int expectedExp = 50 + Math.Max(1, (int)Math.Floor(50 * (data.ExpGainBonusPercent / 100.0)));
        Assert.Equal(expectedExp, rookie.Experience);

        // Combat damage comparison (keep HP full so enemy counterattack doesn't trigger GameOver)
        rookie.CurrentHp = rookie.TotalMaxHp;
        ringEngine.Session.CurrentEnemy = new Enemy("標的", 300, 10, 0, 10, 10);
        ringEngine.TransitionTo(new InCombatMode());

        controlEngine.Tick(1.0);
        ringEngine.Tick(1.0);

        int controlDmg = 300 - controlEngine.Session.CurrentEnemy!.CurrentHp;
        int ringDmg = 300 - ringEngine.Session.CurrentEnemy!.CurrentHp;
        Assert.True(ringDmg > controlDmg, $"Expected ring damage ({ringDmg}) > control ({controlDmg}).");

        // Verify recoil triggers when HP > 1 and logs it
        var recoilEngine = new GameEngine();
        recoilEngine.StartNewGame(["Rookie"], seed: 777);
        var recoilHero = recoilEngine.Session.Party.Members[0];
        recoilHero.CurrentHp = 50;
        recoilHero.Equip(ring.CloneSingle(), recoilEngine.ItemRegistry);
        recoilEngine.Session.CurrentEnemy = new Enemy("案山子", 1, 0, 0, 10, 10);
        recoilEngine.TransitionTo(new InCombatMode());
        recoilEngine.Tick(1.0);
        Assert.Equal(50 - data.CombatCurseRecoil, recoilHero.CurrentHp);
        Assert.Contains(recoilEngine.Session.GameLog, l => l.Contains("精気を蝕む"));

        // Verify recoil does not kill when HP == 1
        var oneHpEngine = new GameEngine();
        oneHpEngine.StartNewGame(["Rookie"], seed: 777);
        var oneHpHero = oneHpEngine.Session.Party.Members[0];
        oneHpHero.CurrentHp = 1;
        oneHpHero.Equip(ring.CloneSingle(), oneHpEngine.ItemRegistry);
        oneHpEngine.Session.CurrentEnemy = new Enemy("案山子", 1, 0, 0, 10, 10);
        oneHpEngine.TransitionTo(new InCombatMode());
        oneHpEngine.Tick(1.0);
        Assert.Equal(1, oneHpHero.CurrentHp);
        Assert.True(oneHpHero.IsAlive);

        // Base recovery penalty (always heals at least 1 HP/tick)
        var baseNormal = CreateEngineAtBase(["Rookie"]);
        baseNormal.Session.Party.Members[0].CurrentHp = 10;
        baseNormal.Tick(0.5);
        int normalHealed = baseNormal.Session.Party.Members[0].CurrentHp - 10;

        var baseCursed = CreateEngineAtBase(["Rookie"]);
        var cursedHero = baseCursed.Session.Party.Members[0];
        cursedHero.Equip(ring.CloneSingle(), baseCursed.ItemRegistry);
        cursedHero.CurrentHp = 10;
        baseCursed.Tick(0.5);
        int cursedHealed = cursedHero.CurrentHp - 10;

        int expectedCursedHeal = Math.Max(1, Math.Max(1, cursedHero.TotalMaxHp / 20) - data.BaseRecoveryPenalty);
        Assert.Equal(expectedCursedHeal, cursedHealed);
        Assert.True(cursedHealed < normalHealed || normalHealed == 1);
    }

    [Fact]
    public void CursedRing_CurseBinding_BlocksUnequipAndReplacement_UntilPurifiedAtBase()
    {
        var engine = CreateEngineAtBase(["Hero"], gold: 500);
        engine.ItemRegistry.Register(new ItemDefinition(
            id: "normal_ring",
            name: "普通の指輪",
            description: "通常の装飾品。",
            category: ItemCategory.Equipment,
            equipmentData: new EquipmentData(EquipmentSlot.Accessory, HpBonus: 10)));

        var hero = engine.Session.Party.Members[0];
        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);
        var ring = CursedRingFactory.CreateFrom(CreateTrainedVeteran("Anc", 3, 5, AdventurerTrait.Vitality), InheritanceOrigin.Retirement);
        InventoryService.AddInstance(stash, ring, engine.ItemRegistry);
        InventoryService.AddItem(stash, "normal_ring", 1, engine.ItemRegistry);

        Assert.True(engine.EquipItemInstance(hero.Id, ring.InstanceId));
        Assert.True(hero.IsSlotCurseBound(EquipmentSlot.Accessory));

        // Cannot unequip or replace while bound
        Assert.False(engine.UnequipItem(hero.Id, EquipmentSlot.Accessory));
        Assert.False(engine.EquipItem(hero.Id, "normal_ring"));
        Assert.Equal(1, InventoryService.CountItem(stash, "normal_ring"));
        Assert.Equal(ring.InstanceId, hero.Equipment[EquipmentSlot.Accessory]!.InstanceId);

        // Cannot enhance cursed ring
        InventoryService.AddItem(stash, "iron_ore", 10, engine.ItemRegistry);
        Assert.False(engine.EnhanceEquippedItem(hero.Id, EquipmentSlot.Accessory));

        // Cannot purify outside base
        engine.TransitionTo(new InDungeonMode());
        Assert.False(engine.PurifyCursedRing(hero.Id));
        engine.TransitionTo(new InBaseMode());

        // Insufficient gold blocks purify
        hero.Gold = 0;
        Assert.False(engine.PurifyCursedRing(hero.Id));

        // Purify with enough gold removes ring into stash and unlocks slot
        int cost = ring.CursedRing!.CurseRemovalCost;
        hero.Gold = cost + 20;
        Assert.True(engine.PurifyCursedRing(hero.Id));
        Assert.Equal(20, hero.Gold);
        Assert.Null(hero.Equipment[EquipmentSlot.Accessory]);
        Assert.NotNull(InventoryService.FindInstanceById(stash, ring.InstanceId));

        // Now normal ring can be equipped
        Assert.True(engine.EquipItem(hero.Id, "normal_ring"));
        Assert.Equal("normal_ring", hero.Equipment[EquipmentSlot.Accessory]!.DefinitionId);
    }

    [Fact]
    public void EquipItemInstance_WithMultipleCursedRings_EquipsSelectedInstance()
    {
        var engine = CreateEngineAtBase(["Heir"], gold: 200);
        var heir = engine.Session.Party.Members[0];
        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);

        var ringA = CursedRingFactory.CreateFrom(
            CreateTrainedVeteran("Alpha", 2, 4, AdventurerTrait.Vanguard), InheritanceOrigin.Retirement);
        var ringB = CursedRingFactory.CreateFrom(
            CreateTrainedVeteran("Beta", 5, 12, AdventurerTrait.Guardian), InheritanceOrigin.Death);

        InventoryService.AddInstance(stash, ringA, engine.ItemRegistry);
        InventoryService.AddInstance(stash, ringB, engine.ItemRegistry);

        Assert.True(engine.EquipItemInstance(heir.Id, ringA.InstanceId));
        Assert.Equal(ringA.InstanceId, heir.Equipment[EquipmentSlot.Accessory]!.InstanceId);
        Assert.Equal("Alpha", heir.EquippedCursedRing!.PredecessorName);
        Assert.NotNull(InventoryService.FindInstanceById(stash, ringB.InstanceId));
        Assert.Null(InventoryService.FindInstanceById(stash, ringA.InstanceId));
    }

    [Fact]
    public void SaveAndLoad_JsonRoundTrip_PreservesCursedRingInStashAndEquipped_AndReexpeditionLoop()
    {
        var engine = CreateEngineAtBase(["Pioneer", "Heir"], seed: 2026, gold: 400);
        var pioneer = engine.Session.Party.Members[0];
        pioneer.Level = 4;
        pioneer.MaxHp = 160;
        pioneer.CurrentHp = 160;
        pioneer.Attack = 19;
        pioneer.Defense = 11;
        pioneer.CombatProficiency = 10;
        pioneer.Trait = AdventurerTrait.Vanguard;

        // 1. Retire pioneer -> ring goes to Stash
        Assert.True(engine.RetireAdventurer(pioneer.Id, out var createdRing));
        Assert.NotNull(createdRing);

        // 2. JSON round-trip while ring is in Stash
        var save1Json = JsonSerializer.Serialize(engine.CreateSaveData());
        var restored1 = new GameEngine();
        restored1.LoadSaveData(JsonSerializer.Deserialize<GameSaveData>(save1Json)!);

        var stash1 = restored1.Session.GetSharedInventory(InventoryKind.Stash);
        var stashRing = InventoryService.FindInstanceById(stash1, createdRing!.InstanceId);
        Assert.NotNull(stashRing);
        Assert.Equal(createdRing.CursedRing, stashRing!.CursedRing);

        // 3. Equip onto next-gen adventurer
        var heir = restored1.Session.Party.Members[0];
        Assert.Equal("Heir", heir.Name);
        int atkBefore = heir.TotalAttack;
        int defBefore = heir.TotalDefense;
        int hpBefore = heir.TotalMaxHp;
        Assert.True(restored1.EquipItemInstance(heir.Id, stashRing.InstanceId));

        // 4. JSON round-trip while ring is equipped
        var save2Json = JsonSerializer.Serialize(restored1.CreateSaveData());
        var restored2 = new GameEngine();
        restored2.LoadSaveData(JsonSerializer.Deserialize<GameSaveData>(save2Json)!);

        var restoredHeir = restored2.Session.Party.Members[0];
        var equippedRing = restoredHeir.Equipment[EquipmentSlot.Accessory];
        Assert.NotNull(equippedRing);
        Assert.Equal(createdRing.InstanceId, equippedRing!.InstanceId);
        Assert.Equal(createdRing.CursedRing, equippedRing.CursedRing);
        Assert.True(restoredHeir.IsSlotCurseBound(EquipmentSlot.Accessory));
        Assert.Equal(atkBefore + createdRing.CursedRing!.AttackBonus, restoredHeir.TotalAttack);
        Assert.Equal(defBefore + createdRing.CursedRing.DefenseBonus, restoredHeir.TotalDefense);
        Assert.Equal(hpBefore + createdRing.CursedRing.MaxHpBonus, restoredHeir.TotalMaxHp);
        Assert.Equal(createdRing.CursedRing.ProficiencyBonus, restoredHeir.EffectiveProficiency);

        // 5. Re-expedition loop proceeds cleanly with inherited ring
        restored2.LaunchExpedition();
        Assert.Equal(GameState.InDungeon, restored2.Session.CurrentStateId);
        for (int i = 0; i < 5; i++)
        {
            restored2.Tick(1.0);
        }
        Assert.NotEqual(GameState.MainMenu, restored2.Session.CurrentStateId);
    }

    [Fact]
    public void SecondGeneration_RetireWhileWearingCursedRing_ReturnsOldRingAndIncrementsGeneration()
    {
        var engine = CreateEngineAtBase(["Gen1", "Gen2", "Gen3"], gold: 300);
        var gen1 = engine.Session.Party.Members[0];
        gen1.Level = 3;
        gen1.Attack = 16;
        gen1.Defense = 9;
        gen1.MaxHp = 140;
        gen1.CurrentHp = 140;
        gen1.CombatProficiency = 8;

        Assert.True(engine.RetireAdventurer(gen1.Id, out var gen1Ring));
        Assert.Equal(1, gen1Ring!.CursedRing!.Generation);

        var gen2 = engine.Session.Party.Members[0];
        Assert.Equal("Gen2", gen2.Name);
        Assert.True(engine.EquipItemInstance(gen2.Id, gen1Ring.InstanceId));

        // Base stats stay separate from ring bonus when creating gen2's ring
        int gen2BaseAtk = gen2.Attack;
        int gen2ExpectedRateAtk = Math.Max(1, (int)Math.Floor(gen2BaseAtk * 0.25))
                                  + (gen2.Trait == AdventurerTrait.Vanguard ? 2 + gen2.Level / 3 : 0);

        Assert.True(engine.RetireAdventurer(gen2.Id, out var gen2Ring));
        Assert.Equal(2, gen2Ring!.CursedRing!.Generation);
        Assert.Equal(gen2ExpectedRateAtk, gen2Ring.CursedRing.AttackBonus);

        // Both Gen1's old ring and Gen2's new ring live independently in Stash
        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);
        Assert.NotNull(InventoryService.FindInstanceById(stash, gen1Ring.InstanceId));
        Assert.NotNull(InventoryService.FindInstanceById(stash, gen2Ring.InstanceId));
    }
}
