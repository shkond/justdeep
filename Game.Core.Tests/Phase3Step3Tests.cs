using System.Text.Json;
using Game.Core;
using Game.Core.Dungeon;
using Game.Core.Items;
using Game.Core.Save;
using Game.Core.States;
using Xunit;

namespace Game.Core.Tests;

public class Phase3Step3Tests
{
    private static GameEngine CreateEngineAtBase(ulong seed = 42, int gold = 500)
    {
        var engine = new GameEngine();
        engine.StartNewGame(["Hero"], seed, startInBase: true);
        engine.Session.AutoRelaunchInBase = false;
        engine.Session.Party.Members[0].Gold = gold;
        return engine;
    }

    private static ulong FindFirstRollSeed(int minInclusive, int maxExclusive)
    {
        for (ulong s = 1; s < 5000; s++)
        {
            var probe = new XoshiroRng(s);
            int roll = probe.Next(100);
            if (roll >= minInclusive && roll < maxExclusive)
            {
                return s;
            }
        }

        throw new InvalidOperationException($"No seed found for roll range [{minInclusive}, {maxExclusive}).");
    }

    // ══════════════════════════════════════════════
    //  (a) Floor-tiered enemy tables & scaling
    // ══════════════════════════════════════════════

    [Fact]
    public void EnemyTableRegistry_ReturnsTierAppropriateEnemiesAndBosses()
    {
        var registry = EnemyTableRegistry.CreateDefault();

        Assert.Equal("shallow", registry.GetTier(0).TierId);
        Assert.Equal("shallow", registry.GetTier(1).TierId);
        Assert.Equal("shallow", registry.GetTier(5).TierId);
        Assert.Equal("mid", registry.GetTier(6).TierId);
        Assert.Equal("mid", registry.GetTier(10).TierId);
        Assert.Equal("deep", registry.GetTier(11).TierId);
        Assert.Equal("deep", registry.GetTier(30).TierId);

        static HashSet<string> SampleRegularNames(EnemyTableRegistry reg, int floor)
        {
            var rng = new XoshiroRng(20260303);
            var names = new HashSet<string>();
            for (int i = 0; i < 120; i++)
            {
                names.Add(reg.CreateRegularEnemy(floor, rng).Name);
            }
            return names;
        }

        Assert.True(SampleRegularNames(registry, 1).SetEquals(["スライム", "ゴブリン", "オーク"]));
        Assert.True(SampleRegularNames(registry, 6).SetEquals(["スケルトンナイト", "ガーゴイル", "ダークメイジ"]));
        Assert.True(SampleRegularNames(registry, 11).SetEquals(["深淵の追跡者", "黒曜石のゴーレム", "影の死神"]));

        Assert.Equal("ドラゴン", registry.CreateBoss(1, new XoshiroRng(1)).Name);
        Assert.Equal("ドラゴン", registry.CreateBoss(5, new XoshiroRng(1)).Name);
        Assert.Equal("紅蓮のワイバーン", registry.CreateBoss(6, new XoshiroRng(1)).Name);
        Assert.Equal("紅蓮のワイバーン", registry.CreateBoss(10, new XoshiroRng(1)).Name);
        Assert.Equal("深淵の覇王", registry.CreateBoss(11, new XoshiroRng(1)).Name);
        Assert.Equal("深淵の覇王", registry.CreateBoss(20, new XoshiroRng(1)).Name);
    }

    [Fact]
    public void EnemyTableRegistry_ScalesStatsAcrossTiersAndEndlessFloors_AndIsDeterministic()
    {
        var registry = EnemyTableRegistry.Default;

        var boss1 = registry.CreateBoss(1, new XoshiroRng(1));
        var boss6 = registry.CreateBoss(6, new XoshiroRng(1));
        var boss11 = registry.CreateBoss(11, new XoshiroRng(1));
        var boss15 = registry.CreateBoss(15, new XoshiroRng(1));
        var boss16 = registry.CreateBoss(16, new XoshiroRng(1));
        var boss20 = registry.CreateBoss(20, new XoshiroRng(1));

        Assert.True(boss1.MaxHp < boss6.MaxHp && boss6.MaxHp < boss11.MaxHp);
        Assert.True(boss1.Attack < boss6.Attack && boss6.Attack < boss11.Attack);
        Assert.True(boss15.MaxHp < boss16.MaxHp && boss16.MaxHp < boss20.MaxHp);
        Assert.True(boss15.ExpReward < boss20.ExpReward);

        // Exact match with legacy Tier 1 Dragon formula
        var legacyDragon = Enemy.CreateDragon(3);
        var tableDragon = registry.CreateBoss(3, new XoshiroRng(99));
        Assert.Equal(legacyDragon.Name, tableDragon.Name);
        Assert.Equal(legacyDragon.MaxHp, tableDragon.MaxHp);
        Assert.Equal(legacyDragon.Attack, tableDragon.Attack);
        Assert.Equal(legacyDragon.Defense, tableDragon.Defense);

        // Endless scaling beyond floor 15 exceeds pure linear scaling
        var abyssalLord = registry.Tiers.Last().Bosses[0].Archetype;
        int pureLinearHp20 = abyssalLord.BaseHp + 20 * abyssalLord.HpPerFloor;
        Assert.True(boss20.MaxHp > pureLinearHp20);

        // Seed reproducibility
        var seqA = Enumerable.Range(0, 20).Select(_ => Enemy.CreateForFloor(7, false, new XoshiroRng(42))).ToList();
        var rngA = new XoshiroRng(777);
        var rngB = new XoshiroRng(777);
        for (int i = 0; i < 20; i++)
        {
            var eA = registry.CreateRegularEnemy(8, rngA);
            var eB = registry.CreateRegularEnemy(8, rngB);
            Assert.Equal(eA.Name, eB.Name);
            Assert.Equal(eA.MaxHp, eB.MaxHp);
            Assert.Equal(eA.Attack, eB.Attack);
        }
        Assert.NotEmpty(seqA);
    }

    [Fact]
    public void InDungeon_SpawnsEnemiesAndBossesFromCurrentFloorTier()
    {
        ulong combatSeed = FindFirstRollSeed(0, 50);

        var midEngine = new GameEngine();
        midEngine.StartNewGame(["Hero"], combatSeed);
        midEngine.Session.CurrentFloor = 6;
        midEngine.Tick(1.0);
        Assert.Equal(GameState.InCombat, midEngine.Session.CurrentStateId);
        Assert.Contains(midEngine.Session.CurrentEnemy!.Name, new[] { "スケルトンナイト", "ガーゴイル", "ダークメイジ" });

        var deepBossEngine = new GameEngine();
        deepBossEngine.StartNewGame(["Hero"], seed: 12);
        deepBossEngine.Session.CurrentFloor = 11;
        deepBossEngine.Session.RoomsExplored = 4; // next room is 5 -> boss
        deepBossEngine.Tick(1.0);
        Assert.Equal(GameState.InCombat, deepBossEngine.Session.CurrentStateId);
        Assert.Equal("深淵の覇王", deepBossEngine.Session.CurrentEnemy!.Name);
    }

    // ══════════════════════════════════════════════
    //  (b) Dungeon event rooms
    // ══════════════════════════════════════════════

    [Fact]
    public void DungeonEvent_HealingSpring_HealsAliveOnlyAndDoesNotOverheal()
    {
        var engine = new GameEngine();
        engine.StartNewGame(["Hero", "Mage"], seed: 42);
        engine.Session.CurrentFloor = 5;

        var hero = engine.Session.Party.Members[0];
        var mage = engine.Session.Party.Members[1];
        hero.CurrentHp = 40;
        mage.CurrentHp = 0; // downed

        bool overflow = DungeonEventResolver.ResolveEvent(DungeonEventType.HealingSpring, engine.Session, engine);

        Assert.False(overflow);
        Assert.Equal(80, hero.CurrentHp); // 40 + max(10, round(100*0.30)) + 5*2 = 40 + 30 + 10
        Assert.Equal(0, mage.CurrentHp);
        Assert.Contains(engine.Session.GameLog, l => l.Contains("癒やしの泉") && l.Contains("40"));

        hero.CurrentHp = hero.TotalMaxHp;
        DungeonEventResolver.ResolveEvent(DungeonEventType.HealingSpring, engine.Session, engine);
        Assert.Equal(hero.TotalMaxHp, hero.CurrentHp);
        Assert.Contains(engine.Session.GameLog, l => l.Contains("満タン"));
    }

    [Fact]
    public void DungeonEvent_Trap_ScalesWithFloor_IsNonLethal_AndTriggersRetreat()
    {
        var shallowEngine = new GameEngine();
        shallowEngine.StartNewGame(["Hero"], seed: 10);
        shallowEngine.Session.CurrentFloor = 1;
        var shallowHero = shallowEngine.Session.Party.Members[0];
        shallowHero.CurrentHp = shallowHero.TotalMaxHp;
        DungeonEventResolver.ResolveEvent(DungeonEventType.Trap, shallowEngine.Session, shallowEngine);
        int shallowDamage = shallowHero.TotalMaxHp - shallowHero.CurrentHp;

        var deepEngine = new GameEngine();
        deepEngine.StartNewGame(["Hero"], seed: 10);
        deepEngine.Session.CurrentFloor = 12;
        var deepHero = deepEngine.Session.Party.Members[0];
        deepHero.CurrentHp = deepHero.TotalMaxHp;
        DungeonEventResolver.ResolveEvent(DungeonEventType.Trap, deepEngine.Session, deepEngine);
        int deepDamage = deepHero.TotalMaxHp - deepHero.CurrentHp;

        Assert.True(shallowDamage > 0);
        Assert.True(deepDamage > shallowDamage, $"Expected deep trap damage ({deepDamage}) > shallow ({shallowDamage}).");

        // Non-lethal: never drops HP below 1
        deepHero.CurrentHp = 2;
        DungeonEventResolver.ResolveEvent(DungeonEventType.Trap, deepEngine.Session, deepEngine);
        Assert.Equal(1, deepHero.CurrentHp);

        // Post-room retreat via InDungeonMode when trap drops HP below threshold
        ulong eventSeed = FindFirstRollSeed(85, 97);
        ulong trapEventSeed = 0;
        for (ulong s = 1; s < 5000; s++)
        {
            var probe = new XoshiroRng(s);
            int roomRoll = probe.Next(100);
            if (roomRoll >= 85 && roomRoll < 97)
            {
                int eventRoll = probe.Next(100);
                if (eventRoll >= 30 && eventRoll < 60)
                {
                    trapEventSeed = s;
                    break;
                }
            }
        }
        Assert.NotEqual(0UL, eventSeed);
        Assert.NotEqual(0UL, trapEventSeed);

        var retreatEngine = new GameEngine();
        retreatEngine.StartNewGame(["Hero"], trapEventSeed);
        retreatEngine.SetRetreatHpThreshold(0.3);
        retreatEngine.Session.Party.Members[0].CurrentHp = 35;
        retreatEngine.Tick(1.0);

        Assert.Equal(GameState.Returning, retreatEngine.Session.CurrentStateId);
    }

    [Fact]
    public void DungeonEvent_MiningPoint_YieldsHigherQualityAndQuantityAtDeeperFloors_AndReportsOverflow()
    {
        const int sampleSize = 600;

        static (double AvgQuality, double AvgQty) SampleMining(int floor)
        {
            double qualitySum = 0;
            double qtySum = 0;
            for (int i = 0; i < sampleSize; i++)
            {
                var engine = new GameEngine();
                engine.StartNewGame(["Hero"], seed: (ulong)(1000 + i));
                engine.Session.CurrentFloor = floor;
                DungeonEventResolver.ResolveEvent(DungeonEventType.MiningPoint, engine.Session, engine);

                var entries = engine.Session.Party.Members[0].PersonalInventory.Entries;
                foreach (var entry in entries)
                {
                    Assert.Equal("iron_ore", entry.DefinitionId);
                    qualitySum += (int)entry.Item.Quality * entry.Quantity;
                    qtySum += entry.Quantity;
                }
            }

            return (qualitySum / qtySum, qtySum / sampleSize);
        }

        var (floor1Quality, floor1Qty) = SampleMining(1);
        var (floor12Quality, floor12Qty) = SampleMining(12);

        Assert.True(floor12Quality > floor1Quality,
            $"Expected floor 12 quality ({floor12Quality:F3}) > floor 1 ({floor1Quality:F3}).");
        Assert.True(floor12Qty > floor1Qty,
            $"Expected floor 12 qty ({floor12Qty:F3}) > floor 1 ({floor1Qty:F3}).");

        // Overflow detection when inventory is already full
        var fullEngine = new GameEngine();
        fullEngine.StartNewGame(["Hero"], seed: 42);
        var hero = fullEngine.Session.Party.Members[0];
        InventoryService.AddItem(hero.PersonalInventory, "iron_ore", 25, fullEngine.ItemRegistry); // 50.0 / 50.0
        bool overflow = DungeonEventResolver.ResolveEvent(DungeonEventType.MiningPoint, fullEngine.Session, fullEngine);
        Assert.True(overflow);
        Assert.Contains(fullEngine.Session.GameLog, l => l.Contains("持ちきれなかった"));
    }

    [Fact]
    public void InDungeon_EventRoomRoll_IsDeterministic_AndPreservesEmptyAndShopRanges()
    {
        ulong eventSeed = FindFirstRollSeed(85, 97);
        ulong emptySeed = FindFirstRollSeed(97, 100);

        var e1 = new GameEngine();
        e1.StartNewGame(["Hero"], eventSeed);
        e1.Tick(1.0);

        var e2 = new GameEngine();
        e2.StartNewGame(["Hero"], eventSeed);
        e2.Tick(1.0);

        Assert.Equal(e1.Session.GameLog, e2.Session.GameLog);
        Assert.Contains(e1.Session.GameLog, l => l.Contains("癒やしの泉") || l.Contains("罠が作動した") || l.Contains("素材採掘ポイント"));

        var emptyEngine = new GameEngine();
        emptyEngine.StartNewGame(["Hero"], emptySeed);
        emptyEngine.Tick(1.0);
        Assert.Contains(emptyEngine.Session.GameLog, l => l.Contains("空の部屋だ。"));
    }

    // ══════════════════════════════════════════════
    //  (c) DeepestFloorReached tracking
    // ══════════════════════════════════════════════

    [Fact]
    public void BossDefeat_UpdatesDeepestFloorReached_LogsCheckpointUnlock_AndRetainsRecord()
    {
        var engine = new GameEngine();
        engine.StartNewGame(["Hero"], seed: 42);
        var hero = engine.Session.Party.Members[0];
        hero.Attack = 500;
        hero.MaxHp = 1000;
        hero.CurrentHp = 1000;

        // Defeat floor 1 boss -> floor 2
        engine.Session.CurrentFloor = 1;
        engine.Session.RoomsExplored = 5;
        engine.Session.CurrentEnemy = new Enemy("ドラゴン", 1, 1, 0, 10, 10);
        engine.TransitionTo(new InCombatMode());
        engine.Tick(1.0);

        Assert.Equal(2, engine.Session.CurrentFloor);
        Assert.Equal(2, engine.Session.DeepestFloorReached);
        Assert.Contains(engine.Session.GameLog, l => l.Contains("最深到達階層を更新！ 第2階"));

        // Defeat floor 5 boss -> floor 6 (checkpoint unlock!)
        engine.Session.CurrentFloor = 5;
        engine.Session.RoomsExplored = 5;
        engine.Session.CurrentEnemy = new Enemy("ドラゴン", 1, 1, 0, 10, 10);
        engine.TransitionTo(new InCombatMode());
        engine.Tick(1.0);

        Assert.Equal(6, engine.Session.CurrentFloor);
        Assert.Equal(6, engine.Session.DeepestFloorReached);
        Assert.Contains(engine.Session.GameLog, l => l.Contains("新たな出発階層【第6階】が解放された"));

        // Relaunching from floor 1 must NOT lower DeepestFloorReached
        engine.TransitionTo(new InBaseMode());
        Assert.True(engine.SetStartFloor(1));
        engine.LaunchExpedition();
        Assert.Equal(1, engine.Session.CurrentFloor);
        Assert.Equal(6, engine.Session.DeepestFloorReached);
    }

    // ══════════════════════════════════════════════
    //  (d) Start floor selection & launch
    // ══════════════════════════════════════════════

    [Fact]
    public void StartFloorSelection_ValidatesCheckpoints_AndLaunchesAtSelectedFloor()
    {
        var engine = CreateEngineAtBase();
        Assert.Equal([1], engine.GetUnlockedStartFloors());
        Assert.False(engine.SetStartFloor(6));
        Assert.False(engine.SetStartFloor(2));

        engine.Session.DeepestFloorReached = 12;
        Assert.Equal([1, 6, 11], engine.GetUnlockedStartFloors());

        Assert.False(engine.SetStartFloor(7));
        Assert.False(engine.SetStartFloor(16));
        Assert.True(engine.SetStartFloor(6));
        Assert.Equal(6, engine.Session.SelectedStartFloor);

        engine.LaunchExpedition();
        Assert.Equal(GameState.InDungeon, engine.Session.CurrentStateId);
        Assert.Equal(6, engine.Session.CurrentFloor);
        Assert.Equal(12, engine.Session.DeepestFloorReached);

        // Auto-relaunch from base uses SelectedStartFloor (11)
        Assert.True(engine.SetStartFloor(11));
        var hero = engine.Session.Party.Members[0];
        hero.CurrentHp = hero.TotalMaxHp - 1;
        engine.TransitionTo(new InBaseMode());
        engine.Session.AutoRelaunchInBase = true;
        engine.SetAutoReexpeditionEnabled(true);

        for (int i = 0; i < 20; i++)
        {
            engine.Tick(0.5);
            if (engine.Session.CurrentStateId == GameState.InDungeon)
                break;
        }

        Assert.Equal(GameState.InDungeon, engine.Session.CurrentStateId);
        Assert.Equal(11, engine.Session.CurrentFloor);
    }

    // ══════════════════════════════════════════════
    //  (e) Save/Load & legacy compatibility
    // ══════════════════════════════════════════════

    [Fact]
    public void SaveLoad_PreservesDeepestAndSelectedStartFloor()
    {
        var engine = CreateEngineAtBase();
        engine.Session.DeepestFloorReached = 14;
        Assert.True(engine.SetStartFloor(11));

        var json = JsonSerializer.Serialize(engine.CreateSaveData());
        var loadedData = JsonSerializer.Deserialize<GameSaveData>(json);
        Assert.NotNull(loadedData);

        var restored = new GameEngine();
        restored.LoadSaveData(loadedData!);

        Assert.Equal(14, restored.Session.DeepestFloorReached);
        Assert.Equal(11, restored.Session.SelectedStartFloor);
        Assert.Equal([1, 6, 11], restored.GetUnlockedStartFloors());

        restored.LaunchExpedition();
        Assert.Equal(11, restored.Session.CurrentFloor);
    }

    [Theory]
    [InlineData(1, 1, 1)]
    [InlineData(7, 7, 1)]
    public void SaveLoad_LegacySaveWithoutFloorRecords_RestoresSafely(
        int legacyCurrentFloor,
        int expectedDeepest,
        int expectedStartFloor)
    {
        string legacyJson = $$"""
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
                "EquippedItems": []
              }
            ],
            "ReservePlayers": [],
            "CurrentFloor": {{legacyCurrentFloor}},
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

        Assert.Equal(legacyCurrentFloor, engine.Session.CurrentFloor);
        Assert.Equal(expectedDeepest, engine.Session.DeepestFloorReached);
        Assert.Equal(expectedStartFloor, engine.Session.SelectedStartFloor);
    }

    [Theory]
    [InlineData(6, 4, 1)]
    [InlineData(6, 11, 6)]
    [InlineData(12, 0, 1)]
    public void SaveLoad_InvalidSelectedStartFloor_NormalizesToValidCheckpoint(
        int deepest,
        int invalidSelected,
        int expectedNormalized)
    {
        var engine = CreateEngineAtBase();
        engine.Session.DeepestFloorReached = deepest;
        engine.Session.SelectedStartFloor = invalidSelected;

        var saveData = engine.CreateSaveData();
        saveData.SessionState.SelectedStartFloor = invalidSelected;

        var restored = new GameEngine();
        restored.LoadSaveData(saveData);

        Assert.Equal(deepest, restored.Session.DeepestFloorReached);
        Assert.Equal(expectedNormalized, restored.Session.SelectedStartFloor);
    }
}
