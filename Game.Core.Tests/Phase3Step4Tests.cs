using System.Text.Json;
using Game.Core;
using Game.Core.Automation;
using Game.Core.Dungeon;
using Game.Core.Items;
using Game.Core.Save;
using Game.Core.States;
using Xunit;

namespace Game.Core.Tests;

public class Phase3Step4Tests
{
    private static Player Leader(GameEngine engine) => engine.Session.Party.Members[0];

    private static GameEngine CreateEngineAtBase(ulong seed = 42, int gold = 200, params string[] names)
    {
        var engine = new GameEngine();
        engine.StartNewGame(names.Length > 0 ? names : ["Hero"], seed: seed, startInBase: true);
        Leader(engine).Gold = gold;
        return engine;
    }

    private static ulong FindFirstSeed(Func<XoshiroRng, bool> predicate, ulong maxSeed = 50000)
    {
        for (ulong s = 1; s < maxSeed; s++)
        {
            if (predicate(new XoshiroRng(s)))
                return s;
        }

        throw new InvalidOperationException("No matching seed found.");
    }

    // ══════════════════════════════════════════════
    //  1. Retreat rules & priority
    // ══════════════════════════════════════════════

    [Fact]
    public void EvaluateRetreat_RespectsExplicitPriorityOrder()
    {
        var engine = new GameEngine();
        engine.StartNewGame(["Hero"], seed: 42);
        var hero = Leader(engine);
        hero.MaxHp = 100;
        hero.CurrentHp = 20; // below 30%
        engine.Session.CurrentFloor = 5;
        engine.SetTargetFloorRetreat(true, targetFloor: 3);
        InventoryService.AddItem(hero.PersonalInventory, "iron_ore", 23, engine.ItemRegistry); // 46/50 >= 90%

        // All 3 triggered -> HpCritical wins
        var d1 = AutomationRuleEvaluator.EvaluateRetreat(engine.Session, engine.Automation, engine.ItemRegistry);
        Assert.NotNull(d1);
        Assert.Equal(RetreatRulePriority.HpCritical, d1!.Value.Priority);
        Assert.Equal("HP危険", d1.Value.Reason);

        // HP safe -> TargetFloorReached wins over InventoryFull
        hero.CurrentHp = 90;
        var d2 = AutomationRuleEvaluator.EvaluateRetreat(engine.Session, engine.Automation, engine.ItemRegistry);
        Assert.NotNull(d2);
        Assert.Equal(RetreatRulePriority.TargetFloorReached, d2!.Value.Priority);
        Assert.Contains("目標階層", d2.Value.Reason);

        // Target floor disabled -> InventoryFull triggers
        engine.SetTargetFloorRetreat(false);
        var d3 = AutomationRuleEvaluator.EvaluateRetreat(engine.Session, engine.Automation, engine.ItemRegistry);
        Assert.NotNull(d3);
        Assert.Equal(RetreatRulePriority.InventoryFull, d3!.Value.Priority);
        Assert.Equal("インベントリ満杯", d3.Value.Reason);
    }

    [Fact]
    public void TargetFloorRetreat_TriggersImmediatelyAfterBossReachesTargetFloor()
    {
        var engine = new GameEngine();
        engine.StartNewGame(["Hero"], seed: 100);
        var hero = Leader(engine);
        hero.Attack = 500;
        hero.MaxHp = 500;
        hero.CurrentHp = 500;

        engine.SetTargetFloorRetreat(true, targetFloor: 2);
        engine.Session.CurrentFloor = 1;
        engine.Session.RoomsExplored = 5; // Boss room
        engine.Session.CurrentEnemy = new Enemy("テストドラゴン", 10, 1, 0, 50, 20);
        engine.TransitionTo(new InCombatMode());

        engine.Tick(1.0);

        Assert.Equal(2, engine.Session.CurrentFloor);
        Assert.Equal(GameState.Returning, engine.Session.CurrentStateId);
        Assert.Contains(engine.Session.GameLog, l => l.Contains("目標階層（第2階）到達"));

        // When disabled, reaching floor 2 continues exploring
        var disabledEngine = new GameEngine();
        disabledEngine.StartNewGame(["Hero"], seed: 100);
        var dHero = Leader(disabledEngine);
        dHero.Attack = 500;
        dHero.MaxHp = 500;
        dHero.CurrentHp = 500;

        disabledEngine.SetTargetFloorRetreat(false, targetFloor: 2);
        disabledEngine.Session.CurrentFloor = 1;
        disabledEngine.Session.RoomsExplored = 5;
        disabledEngine.Session.CurrentEnemy = new Enemy("テストドラゴン", 10, 1, 0, 50, 20);
        disabledEngine.TransitionTo(new InCombatMode());

        disabledEngine.Tick(1.0);

        Assert.Equal(2, disabledEngine.Session.CurrentFloor);
        Assert.Equal(GameState.InDungeon, disabledEngine.Session.CurrentStateId);
    }

    // ══════════════════════════════════════════════
    //  2. Auto potion
    // ══════════════════════════════════════════════

    [Fact]
    public void AutoPotion_PrioritizesLowestHpAliveMember_SharesAcrossParty_AndSkipsDownedOrDisabled()
    {
        var engine = new GameEngine();
        engine.StartNewGame(["Tank", "Mage", "Healer"], seed: 42);
        var tank = engine.Session.Party.Members[0];
        var mage = engine.Session.Party.Members[1];
        var healer = engine.Session.Party.Members[2];

        tank.MaxHp = 100;
        tank.CurrentHp = 45; // 45%
        mage.MaxHp = 100;
        mage.CurrentHp = 0;  // downed -> skipped
        healer.MaxHp = 100;
        healer.CurrentHp = 20; // 20% -> lowest alive

        // Only Tank holds 1 potion
        InventoryService.AddItem(tank.PersonalInventory, "healing_potion", 1, engine.ItemRegistry);

        // Disabled -> no potion consumed
        engine.SetAutoPotion(false, hpThreshold: 0.5);
        Assert.Equal(0, AutomationRuleEvaluator.TryApplyAutoPotions(engine.Session, engine.Automation, engine.ItemRegistry));
        Assert.Equal(1, InventoryService.CountItem(tank.PersonalInventory, "healing_potion"));

        // Enabled -> healer gets Tank's potion first
        engine.SetAutoPotion(true, hpThreshold: 0.5);
        int used = AutomationRuleEvaluator.TryApplyAutoPotions(engine.Session, engine.Automation, engine.ItemRegistry);
        Assert.Equal(1, used);
        Assert.Equal(70, healer.CurrentHp); // 20 + 50
        Assert.Equal(45, tank.CurrentHp);
        Assert.Equal(0, mage.CurrentHp);
        Assert.Equal(0, InventoryService.CountItem(tank.PersonalInventory, "healing_potion"));
        Assert.Contains(engine.Session.GameLog, l => l.Contains("自動回復: Healer"));
    }

    [Fact]
    public void AutoPotion_InCombatAndPostTrap_PreventsUnnecessaryRetreat()
    {
        // InCombat: takes damage below 30%, auto-potion heals above 30% -> stays in combat
        var combatEngine = new GameEngine();
        combatEngine.StartNewGame(["Hero"], seed: 42);
        combatEngine.SetAutoReturnEnabled(true);
        combatEngine.SetRetreatHpThreshold(0.3);
        combatEngine.SetAutoPotion(true, hpThreshold: 0.5);

        var cHero = Leader(combatEngine);
        cHero.MaxHp = 100;
        cHero.CurrentHp = 40;
        InventoryService.AddItem(cHero.PersonalInventory, "healing_potion", 1, combatEngine.ItemRegistry);
        combatEngine.Session.CurrentEnemy = new Enemy("頑丈なスライム", 500, 10, 0, 10, 5);
        combatEngine.TransitionTo(new InCombatMode());

        combatEngine.Tick(1.0);

        Assert.Equal(GameState.InCombat, combatEngine.Session.CurrentStateId);
        Assert.Equal(0, InventoryService.CountItem(cHero.PersonalInventory, "healing_potion"));
        Assert.True(cHero.CurrentHp > 30);

        // Post-trap in InDungeon: seed guarantees Event -> Trap
        ulong trapSeed = FindFirstSeed(rng =>
        {
            int roomRoll = rng.Next(100);
            if (roomRoll is < 85 or >= 97) return false;
            int eventRoll = rng.Next(100);
            return eventRoll is >= 30 and < 60;
        });

        var trapEngine = new GameEngine();
        trapEngine.StartNewGame(["Hero"], seed: trapSeed);
        trapEngine.SetRetreatHpThreshold(0.3);
        trapEngine.SetAutoPotion(true, hpThreshold: 0.5);

        var tHero = Leader(trapEngine);
        tHero.MaxHp = 100;
        tHero.CurrentHp = 35;
        InventoryService.AddItem(tHero.PersonalInventory, "healing_potion", 1, trapEngine.ItemRegistry);

        trapEngine.Tick(1.0);

        Assert.Equal(GameState.InDungeon, trapEngine.Session.CurrentStateId);
        Assert.Equal(0, InventoryService.CountItem(tHero.PersonalInventory, "healing_potion"));
        Assert.True(tHero.CurrentHp > 30);
    }

    // ══════════════════════════════════════════════
    //  3. Loot quality filter & carried discard
    // ══════════════════════════════════════════════

    [Fact]
    public void LootQualityFilter_FiltersOnlyMaterials_AvoidsOverflow_AndPreservesRngSequence()
    {
        // Find a seed whose first room is Treasure -> iron_ore -> Poor quality
        ulong poorOreTreasureSeed = FindFirstSeed(rng =>
        {
            if (rng.Next(100) is < 50 or >= 70) return false; // Treasure: [50, 70)
            _ = rng.Next(20, 50); // gold
            if (rng.Next(100) >= 60) return false; // iron_ore: [0, 60)
            _ = rng.Next(2, 5); // qty
            return ItemQualityHelper.RollQuality(1, rng) == ItemQuality.Poor;
        });

        // Baseline without filter
        var unfiltered = new GameEngine();
        unfiltered.StartNewGame(["Hero"], seed: poorOreTreasureSeed);
        unfiltered.SetLootQualityFilter(false);
        unfiltered.Tick(1.0);

        // Filtered
        var filtered = new GameEngine();
        filtered.StartNewGame(["Hero"], seed: poorOreTreasureSeed);
        filtered.SetLootQualityFilter(true, ItemQuality.Normal);
        filtered.Tick(1.0);

        // Unfiltered picked up Poor iron_ore; filtered rejected it without overflow retreat
        Assert.True(InventoryService.CountItem(Leader(unfiltered).PersonalInventory, "iron_ore", ItemQuality.Poor) > 0);
        Assert.Equal(0, InventoryService.CountItem(Leader(filtered).PersonalInventory, "iron_ore"));
        Assert.Equal(GameState.InDungeon, filtered.Session.CurrentStateId);
        Assert.Contains(filtered.Session.GameLog, l => l.Contains("品質フィルタにより") && l.Contains("拾わなかった"));

        // RNG state MUST match identically so seed reproducibility is untouched
        Assert.Equal(unfiltered.Rng.GetState(), filtered.Rng.GetState());

        // Consumables and equipment are never rejected even at Poor quality
        var potionDef = filtered.ItemRegistry.Get("healing_potion");
        var swordDef = filtered.ItemRegistry.Get("iron_sword");
        var oreDef = filtered.ItemRegistry.Get("iron_ore");
        filtered.SetLootQualityFilter(true, ItemQuality.Legendary);
        Assert.False(AutomationRuleEvaluator.ShouldRejectLoot(potionDef, ItemQuality.Poor, filtered.Automation));
        Assert.False(AutomationRuleEvaluator.ShouldRejectLoot(swordDef, ItemQuality.Poor, filtered.Automation));
        Assert.True(AutomationRuleEvaluator.ShouldRejectLoot(oreDef, ItemQuality.Rare, filtered.Automation));
        Assert.False(AutomationRuleEvaluator.ShouldRejectLoot(oreDef, ItemQuality.Legendary, filtered.Automation));
    }

    [Fact]
    public void LootQualityFilter_MiningAndCombatDrops_SkipLowQuality_AndDiscardCarriedMaterialsPreventsFullRetreat()
    {
        // Mining point
        ulong poorMiningSeed = FindFirstSeed(rng =>
        {
            _ = rng.Next(2, 5);
            return ItemQualityHelper.RollQuality(2, rng) == ItemQuality.Poor;
        });

        var miningEngine = new GameEngine();
        miningEngine.StartNewGame(["Hero"], seed: poorMiningSeed);
        miningEngine.SetLootQualityFilter(true, ItemQuality.Normal);
        bool miningOverflow = DungeonEventResolver.ResolveEvent(DungeonEventType.MiningPoint, miningEngine.Session, miningEngine);
        Assert.False(miningOverflow);
        Assert.Equal(0, InventoryService.CountItem(Leader(miningEngine).PersonalInventory, "iron_ore"));
        Assert.Contains(miningEngine.Session.GameLog, l => l.Contains("採掘しなかった"));

        // Combat drop
        ulong poorCombatDropSeed = FindFirstSeed(rng =>
        {
            _ = rng.Next(-2, 3); // player damage jitter
            if (rng.Next(100) >= 75) return false; // iron_ore
            _ = rng.Next(1, 3); // qty
            return ItemQualityHelper.RollQuality(1, rng) == ItemQuality.Poor;
        });

        var combatEngine = new GameEngine();
        combatEngine.StartNewGame(["Hero"], seed: poorCombatDropSeed);
        Leader(combatEngine).Attack = 500;
        combatEngine.SetLootQualityFilter(true, ItemQuality.Normal);
        combatEngine.Session.CurrentEnemy = new Enemy("スライム", 1, 1, 0, 5, 1);
        combatEngine.TransitionTo(new InCombatMode());
        combatEngine.Tick(1.0);
        Assert.Equal(0, InventoryService.CountItem(Leader(combatEngine).PersonalInventory, "iron_ore"));
        Assert.Contains(combatEngine.Session.GameLog, l => l.Contains("品質フィルタにより戦利品"));

        // Discard carried low-quality material before inventory-full retreat check
        ulong nonCombatSeed = FindFirstSeed(rng => rng.Next(100) >= 97); // Empty room
        var discardEngine = new GameEngine();
        discardEngine.StartNewGame(["Hero"], seed: nonCombatSeed);
        discardEngine.SetLootQualityFilter(true, ItemQuality.Fine);
        InventoryService.AddItem(Leader(discardEngine).PersonalInventory, "iron_ore", 20, discardEngine.ItemRegistry, ItemQuality.Poor); // 40 weight
        InventoryService.AddItem(Leader(discardEngine).PersonalInventory, "iron_ore", 3, discardEngine.ItemRegistry, ItemQuality.Fine);  // 6 weight -> total 46/50 >= 90%

        discardEngine.Tick(1.0);

        Assert.Equal(GameState.InDungeon, discardEngine.Session.CurrentStateId);
        Assert.Equal(0, InventoryService.CountItem(Leader(discardEngine).PersonalInventory, "iron_ore", ItemQuality.Poor));
        Assert.Equal(3, InventoryService.CountItem(Leader(discardEngine).PersonalInventory, "iron_ore", ItemQuality.Fine));
        Assert.Contains(discardEngine.Session.GameLog, l => l.Contains("捨てた"));
    }

    [Fact]
    public void AutoLeaveShop_DisabledByDefault_LeavesWhenEnabled()
    {
        var defaultEngine = new GameEngine();
        defaultEngine.StartNewGame(["Hero"], seed: 42);
        defaultEngine.TransitionTo(new ShoppingMode());
        defaultEngine.Tick(1.0);
        Assert.Equal(GameState.Shopping, defaultEngine.Session.CurrentStateId);

        var autoEngine = new GameEngine();
        autoEngine.StartNewGame(["Hero"], seed: 42);
        autoEngine.SetAutoLeaveShopEnabled(true);
        autoEngine.TransitionTo(new ShoppingMode());
        autoEngine.Tick(1.0);
        Assert.Equal(GameState.InDungeon, autoEngine.Session.CurrentStateId);
    }

    // ══════════════════════════════════════════════
    //  4. Base rules: Auto sell, restock, reexpedition, start floor
    // ══════════════════════════════════════════════

    [Fact]
    public void AutoSell_ProtectsHighQualityConsumablesCursedRingsUpgradedSpecializedAndEquippedItems()
    {
        var engine = CreateEngineAtBase(gold: 0);
        var hero = Leader(engine);
        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);

        // Equipped poor sword (must be protected)
        var equippedSword = new ItemInstance("iron_sword", 1, quality: ItemQuality.Poor);
        hero.Equip(equippedSword, engine.ItemRegistry);

        // Stash sellable items (<= Normal)
        InventoryService.AddItem(stash, "iron_ore", 2, engine.ItemRegistry, ItemQuality.Poor);   // unit round(15*0.5*0.8)=6 -> 12G
        InventoryService.AddItem(stash, "iron_ore", 1, engine.ItemRegistry, ItemQuality.Normal); // unit round(15*0.5*1.0)=8 -> 8G
        InventoryService.AddInstance(stash, new ItemInstance("iron_sword", 1, quality: ItemQuality.Poor), engine.ItemRegistry); // round(120*0.5*0.8)=48G

        // Stash protected items
        InventoryService.AddItem(stash, "iron_ore", 1, engine.ItemRegistry, ItemQuality.Fine);
        InventoryService.AddItem(stash, "healing_potion", 2, engine.ItemRegistry, ItemQuality.Normal);
        InventoryService.AddInstance(stash, new ItemInstance("iron_sword", 1, upgradeLevel: 1, quality: ItemQuality.Poor), engine.ItemRegistry);
        InventoryService.AddInstance(stash, new ItemInstance("iron_sword", 1, quality: ItemQuality.Poor, specializationBonus: new EquipmentBonusData(AttackBonus: 2)), engine.ItemRegistry);
        var ring = CursedRingFactory.CreateFrom(new Player("Veteran"), InheritanceOrigin.Retirement);
        InventoryService.AddInstance(stash, ring, engine.ItemRegistry);

        engine.SetAutoSell(true, ItemQuality.Normal);
        int earned = AutomationRuleEvaluator.ExecuteAutoSell(engine.Session, engine.Automation, engine.ItemRegistry);

        Assert.Equal(68, earned); // 12 + 8 + 48
        Assert.Equal(68, engine.Session.Party.TotalGold);
        Assert.Equal(equippedSword.InstanceId, hero.Equipment[EquipmentSlot.Weapon]?.InstanceId);
        Assert.Equal(0, InventoryService.CountItem(stash, "iron_ore", ItemQuality.Poor));
        Assert.Equal(0, InventoryService.CountItem(stash, "iron_ore", ItemQuality.Normal));
        Assert.Equal(1, InventoryService.CountItem(stash, "iron_ore", ItemQuality.Fine));
        Assert.Equal(2, InventoryService.CountItem(stash, "healing_potion"));
        Assert.Equal(2, InventoryService.CountItem(stash, "iron_sword")); // +1 and specialized
        Assert.Equal(1, InventoryService.CountItem(stash, ItemRegistry.CursedRingDefinitionId));
    }

    [Fact]
    public void BasePreparation_RunsAutoSellBeforeAutoRestock_AndRespectsSafeCarryLimit()
    {
        var engine = CreateEngineAtBase(gold: 0);
        var hero = Leader(engine);
        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);

        // Poor iron sword auto-sells for 48G -> funds 1 potion (30G) with 18G remaining
        InventoryService.AddInstance(stash, new ItemInstance("iron_sword", 1, quality: ItemQuality.Poor), engine.ItemRegistry);
        engine.SetAutoSell(true, ItemQuality.Poor);
        engine.SetAutoRestockPotion(true, targetCount: 2);

        engine.ApplyBaseAutomationRules();

        Assert.Equal(18, engine.Session.Party.TotalGold);
        Assert.Equal(1, InventoryService.CountItem(hero.PersonalInventory, "healing_potion"));
        Assert.Equal(0, InventoryService.CountItem(stash, "healing_potion"));

        // Safe carry cap: with tiny remaining weight capacity, potions stay in stash instead of causing instant full retreat
        var cappedEngine = CreateEngineAtBase(gold: 500);
        var cappedHero = Leader(cappedEngine);
        cappedHero.PersonalInventory = InventoryContainer.Create(InventoryKind.Personal, 1.0); // 90% - 5% = 0.85 -> max 1 potion (0.5w)
        cappedEngine.SetAutoRestockPotion(true, targetCount: 4);

        cappedEngine.ApplyBaseAutomationRules();

        Assert.Equal(1, InventoryService.CountItem(cappedHero.PersonalInventory, "healing_potion"));
        Assert.Equal(3, InventoryService.CountItem(cappedEngine.Session.GetSharedInventory(InventoryKind.Stash), "healing_potion"));
        Assert.False(cappedEngine.Session.Party.IsInventoryFull(cappedEngine.ItemRegistry));
    }

    [Fact]
    public void RequirePotionRestockForReexpedition_WaitsUntilRestocked_ThenLaunchesEvenIfAlreadyFullHp()
    {
        var engine = CreateEngineAtBase(gold: 0);
        engine.Session.ExpeditionCount = 1; // Returning from an expedition
        engine.SetAutoReexpeditionEnabled(true);
        engine.SetAutoRestockPotion(true, targetCount: 2);
        engine.SetRequirePotionRestockForReexpedition(true);
        Leader(engine).CurrentHp = Leader(engine).TotalMaxHp; // Already fully healed on return

        engine.TransitionTo(new InBaseMode());
        engine.Tick(0.5);
        engine.Tick(0.5);

        Assert.Equal(GameState.InBase, engine.Session.CurrentStateId);
        Assert.Contains(engine.Session.GameLog, l => l.Contains("ポーション補充未完了（0/2）"));

        // Provide enough gold -> next tick auto-restocks and launches automatically
        Leader(engine).Gold = 60;
        engine.Tick(0.5);

        Assert.Equal(GameState.InDungeon, engine.Session.CurrentStateId);
        Assert.Equal(2, engine.Session.ExpeditionCount);
        Assert.Equal(2, InventoryService.CountItem(Leader(engine).PersonalInventory, "healing_potion"));
    }

    [Fact]
    public void AutoSelectStartFloor_UsesHighestUnlocked_AndAvoidsTargetFloorDeadlock()
    {
        var engine = CreateEngineAtBase(gold: 0);
        engine.Session.DeepestFloorReached = 12; // Unlocked checkpoints: 1, 6, 11
        engine.SetAutoSelectStartFloorEnabled(true);
        engine.SetTargetFloorRetreat(false);

        engine.ApplyBaseAutomationRules();
        Assert.Equal(11, engine.Session.SelectedStartFloor);

        // With TargetFloor = 11, picking 11 would trigger immediate 0-room retreat -> picks 6 instead
        engine.SetTargetFloorRetreat(true, targetFloor: 11);
        engine.ApplyBaseAutomationRules();
        Assert.Equal(6, engine.Session.SelectedStartFloor);

        // With TargetFloor = 6 -> picks 1
        engine.SetTargetFloorRetreat(true, targetFloor: 6);
        engine.ApplyBaseAutomationRules();
        Assert.Equal(1, engine.Session.SelectedStartFloor);

        // With TargetFloor = 1 -> falls back to 1
        engine.SetTargetFloorRetreat(true, targetFloor: 1);
        engine.ApplyBaseAutomationRules();
        Assert.Equal(1, engine.Session.SelectedStartFloor);
    }

    // ══════════════════════════════════════════════
    //  5. Save / Load compatibility & determinism
    // ══════════════════════════════════════════════

    [Fact]
    public void SaveLoad_RoundTripsAllAutomationSettings_AndLegacySaveDefaultsCleanly()
    {
        var engine = CreateEngineAtBase(seed: 777, gold: 200);
        engine.SetRetreatHpThreshold(0.42);
        engine.SetAutoReturnEnabled(false);
        engine.SetAutoReexpeditionEnabled(false);
        engine.SetTargetFloorRetreat(true, targetFloor: 9);
        engine.SetAutoPotion(true, hpThreshold: 0.65);
        engine.SetLootQualityFilter(true, ItemQuality.Fine);
        engine.SetAutoLeaveShopEnabled(true);
        engine.SetAutoSell(true, ItemQuality.Normal);
        engine.SetAutoRestockPotion(true, targetCount: 7);
        engine.SetRequirePotionRestockForReexpedition(true);
        engine.SetAutoSelectStartFloorEnabled(true);

        var json = JsonSerializer.Serialize(engine.CreateSaveData());
        var deserialized = JsonSerializer.Deserialize<GameSaveData>(json);
        Assert.NotNull(deserialized);

        var loaded = new GameEngine();
        loaded.LoadSaveData(deserialized!);

        Assert.Equal(0.42, loaded.Automation.RetreatHpThreshold);
        Assert.False(loaded.Automation.AutoReturnEnabled);
        Assert.False(loaded.Automation.AutoReexpeditionEnabled);
        Assert.True(loaded.Automation.TargetFloorRetreatEnabled);
        Assert.Equal(9, loaded.Automation.TargetFloor);
        Assert.True(loaded.Automation.AutoPotionEnabled);
        Assert.Equal(0.65, loaded.Automation.AutoPotionHpThreshold);
        Assert.True(loaded.Automation.LootQualityFilterEnabled);
        Assert.Equal(ItemQuality.Fine, loaded.Automation.MinimumLootQuality);
        Assert.True(loaded.Automation.AutoLeaveShopEnabled);
        Assert.True(loaded.Automation.AutoSellEnabled);
        Assert.Equal(ItemQuality.Normal, loaded.Automation.AutoSellMaxQuality);
        Assert.True(loaded.Automation.AutoRestockPotionEnabled);
        Assert.Equal(7, loaded.Automation.AutoRestockPotionCount);
        Assert.True(loaded.Automation.RequirePotionRestockForReexpedition);
        Assert.True(loaded.Automation.AutoSelectStartFloorEnabled);

        // Legacy JSON missing all Step 4 properties
        const string legacyJson = """
        {
          "SaveFormatVersion": 2,
          "RunSeed": 99,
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
                "CarryCapacity": 50.0
              }
            ],
            "CurrentFloor": 1,
            "RoomsExplored": 0
          },
          "ModeState": { "$mode": "InBase", "ActionTimer": 0, "RecoveryTimer": 0 },
          "AutomationState": {
            "RetreatHpThreshold": 0.35,
            "AutoReturnEnabled": true,
            "AutoReexpeditionEnabled": false
          }
        }
        """;

        var legacyData = JsonSerializer.Deserialize<GameSaveData>(legacyJson);
        Assert.NotNull(legacyData);

        var legacyLoaded = new GameEngine();
        legacyLoaded.LoadSaveData(legacyData!);

        Assert.Equal(0.35, legacyLoaded.Automation.RetreatHpThreshold);
        Assert.True(legacyLoaded.Automation.AutoReturnEnabled);
        Assert.False(legacyLoaded.Automation.AutoReexpeditionEnabled);
        Assert.False(legacyLoaded.Automation.TargetFloorRetreatEnabled);
        Assert.Equal(5, legacyLoaded.Automation.TargetFloor);
        Assert.False(legacyLoaded.Automation.AutoPotionEnabled);
        Assert.Equal(0.5, legacyLoaded.Automation.AutoPotionHpThreshold);
        Assert.False(legacyLoaded.Automation.LootQualityFilterEnabled);
        Assert.Equal(ItemQuality.Normal, legacyLoaded.Automation.MinimumLootQuality);
        Assert.False(legacyLoaded.Automation.AutoLeaveShopEnabled);
        Assert.False(legacyLoaded.Automation.AutoSellEnabled);
        Assert.Equal(ItemQuality.Poor, legacyLoaded.Automation.AutoSellMaxQuality);
        Assert.False(legacyLoaded.Automation.AutoRestockPotionEnabled);
        Assert.Equal(3, legacyLoaded.Automation.AutoRestockPotionCount);
        Assert.False(legacyLoaded.Automation.RequirePotionRestockForReexpedition);
        Assert.False(legacyLoaded.Automation.AutoSelectStartFloorEnabled);
    }

    [Fact]
    public void SaveLoad_WithActiveAutomationRules_PreservesSeedReproducibility()
    {
        static GameEngine Setup(ulong seed)
        {
            var e = CreateEngineAtBase(seed: seed, gold: 120);
            var hero = Leader(e);
            hero.MaxHp = 250;
            hero.CurrentHp = 250;
            hero.Attack = 50;
            hero.Defense = 15;
            e.SetTargetFloorRetreat(true, targetFloor: 2);
            e.SetAutoPotion(true, hpThreshold: 0.6);
            e.SetLootQualityFilter(true, ItemQuality.Normal);
            e.SetAutoLeaveShopEnabled(true);
            e.SetAutoSell(true, ItemQuality.Poor);
            e.SetAutoRestockPotion(true, targetCount: 2);
            e.SetRequirePotionRestockForReexpedition(true);
            e.SetAutoSelectStartFloorEnabled(true);
            e.LaunchExpedition();
            return e;
        }

        var baseline = Setup(314159);
        for (int i = 0; i < 10; i++)
        {
            baseline.Tick(0.5);
        }

        var saveJson = JsonSerializer.Serialize(baseline.CreateSaveData());
        var restored = new GameEngine();
        restored.LoadSaveData(JsonSerializer.Deserialize<GameSaveData>(saveJson)!);

        for (int i = 0; i < 60; i++)
        {
            baseline.Tick(0.5);
            restored.Tick(0.5);
        }

        Assert.Equal(baseline.Session.CurrentStateId, restored.Session.CurrentStateId);
        Assert.Equal(baseline.Session.CurrentFloor, restored.Session.CurrentFloor);
        Assert.Equal(baseline.Session.RoomsExplored, restored.Session.RoomsExplored);
        Assert.Equal(baseline.Session.ExpeditionCount, restored.Session.ExpeditionCount);
        Assert.Equal(Leader(baseline).CurrentHp, Leader(restored).CurrentHp);
        Assert.Equal(Leader(baseline).Gold, Leader(restored).Gold);
        Assert.Equal(baseline.Rng.GetState(), restored.Rng.GetState());
        Assert.Equal(baseline.Session.GameLog, restored.Session.GameLog);
    }

    // ══════════════════════════════════════════════
    //  6. Full 2-cycle hands-off automation integration test
    // ══════════════════════════════════════════════

    [Fact]
    public void FullAutomation_TwoCycles_TargetFloorRetreat_SellRestockAndRelaunch_WithZeroManualCalls()
    {
        var engine = CreateEngineAtBase(seed: 20260404, gold: 100);
        var hero = Leader(engine);
        hero.MaxHp = 300;
        hero.CurrentHp = 300;
        hero.Attack = 80;
        hero.Defense = 20;

        // Seed stash with sellable poor ore to confirm auto-sell triggers on return
        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);
        InventoryService.AddItem(stash, "iron_ore", 2, engine.ItemRegistry, ItemQuality.Poor);

        engine.SetAutoReturnEnabled(true);
        engine.SetRetreatHpThreshold(0.2);
        engine.SetTargetFloorRetreat(true, targetFloor: 2);
        engine.SetAutoPotion(true, hpThreshold: 0.6);
        engine.SetLootQualityFilter(true, ItemQuality.Normal);
        engine.SetAutoLeaveShopEnabled(true);
        engine.SetAutoSell(true, ItemQuality.Normal);
        engine.SetAutoRestockPotion(true, targetCount: 2);
        engine.SetAutoReexpeditionEnabled(true);
        engine.SetRequirePotionRestockForReexpedition(true);
        engine.SetAutoSelectStartFloorEnabled(true);

        // Only manual action: launch the very first expedition
        engine.LaunchExpedition();
        Assert.Equal(1, engine.Session.ExpeditionCount);
        Assert.Equal(2, InventoryService.CountItem(hero.PersonalInventory, "healing_potion"));

        bool sawCycle1Return = false;
        bool sawCycle2Launch = false;
        bool sawCycle2Return = false;

        for (int i = 0; i < 600; i++)
        {
            engine.Tick(0.5);

            if (!sawCycle1Return && engine.Session.ExpeditionCount == 1 && engine.Session.CurrentStateId == GameState.InBase)
            {
                sawCycle1Return = true;
                Assert.True(engine.Session.DeepestFloorReached >= 2);
                Assert.Equal(1, engine.Session.SelectedStartFloor); // < TargetFloor(2)
                Assert.Equal(0, InventoryService.CountItem(stash, "iron_ore", ItemQuality.Normal));
                Assert.Equal(0, InventoryService.CountItem(stash, "iron_ore", ItemQuality.Poor));
            }
            else if (sawCycle1Return && !sawCycle2Launch && engine.Session.ExpeditionCount == 2 && engine.Session.CurrentStateId == GameState.InDungeon)
            {
                sawCycle2Launch = true;
                Assert.Equal(1, engine.Session.CurrentFloor);
                Assert.Equal(2, InventoryService.CountItem(hero.PersonalInventory, "healing_potion"));
            }
            else if (sawCycle2Launch && !sawCycle2Return && engine.Session.ExpeditionCount == 2 && engine.Session.CurrentStateId == GameState.InBase)
            {
                sawCycle2Return = true;
                break;
            }
        }

        Assert.True(sawCycle1Return, "Expected cycle 1 to reach target floor and return to base automatically.");
        Assert.True(sawCycle2Launch, "Expected cycle 2 to restock and auto-relaunch automatically.");
        Assert.True(sawCycle2Return, "Expected cycle 2 to reach target floor and return to base automatically.");
        Assert.Equal(2, engine.Session.GameLog.Count(l => l.Contains("目標階層（第2階）到達")));
        Assert.Contains(engine.Session.GameLog, l => l.Contains("自動売却:"));
        Assert.Contains(engine.Session.GameLog, l => l.Contains("自動補充:"));
    }
}
