using System.Text.Json;
using Game.Core;
using Game.Core.Adventurers;
using Game.Core.Items;
using Game.Core.Save;
using Game.Core.States;
using Xunit;

namespace Game.Core.Tests;

public class SaveLoadTests
{
    private sealed class InMemorySaveStorage : ISaveStorage
    {
        public GameSaveData? Stored { get; private set; }
        public int SaveCallCount { get; private set; }

        public void Save(GameSaveData data)
        {
            SaveCallCount++;
            var json = JsonSerializer.Serialize(data);
            Stored = JsonSerializer.Deserialize<GameSaveData>(json);
        }

        public GameSaveData? Load()
        {
            if (Stored is null)
                return null;

            var json = JsonSerializer.Serialize(Stored);
            return JsonSerializer.Deserialize<GameSaveData>(json);
        }

        public bool Exists() => Stored is not null;
    }

    private static GameEngine CreateEngineWithState(ISaveStorage? storage = null)
    {
        var engine = new GameEngine(storage);
        engine.StartNewGame(["Hero", "Mage"], seed: 2026);
        engine.UpdateAutomation(0.45, autoReturnEnabled: false, autoReexpeditionEnabled: false);
        engine.Automation.TaskQueue.Add("explore_floor");

        engine.Session.CurrentFloor = 3;
        engine.Session.RoomsExplored = 2;

        var hero = engine.Session.Party.Members[0];
        hero.Level = 4;
        hero.CurrentHp = 112;
        hero.Experience = 42;
        hero.Gold = 321;
        hero.AssignedRole = AdventurerRole.Vanguard;
        InventoryService.AddItem(hero.PersonalInventory, "iron_ore", 3, engine.ItemRegistry);

        var mage = engine.Session.Party.Members[1];
        mage.Level = 3;
        mage.CurrentHp = 95;
        mage.Gold = 80;
        mage.AssignedRole = AdventurerRole.Mage;
        InventoryService.AddItem(mage.PersonalInventory, "healing_potion", 2, engine.ItemRegistry);

        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);
        InventoryService.AddItem(stash, "iron_sword", 1, engine.ItemRegistry);

        engine.Session.AddToLog("Custom checkpoint entry");
        return engine;
    }

    [Fact]
    public void SaveAndLoad_WithoutStorage_ReturnsFalse()
    {
        var engine = new GameEngine();
        engine.StartNewGame(["Hero"], seed: 42);

        Assert.False(engine.HasSaveData());
        Assert.False(engine.SaveGame());
        Assert.False(engine.LoadGame());
    }

    [Fact]
    public void LoadGame_WhenStorageEmpty_ReturnsFalse()
    {
        var storage = new InMemorySaveStorage();
        var engine = new GameEngine(storage);

        Assert.False(engine.HasSaveData());
        Assert.False(engine.LoadGame());
    }

    [Fact]
    public void SaveAndLoad_JsonRoundTrip_RestoresFullGameState()
    {
        var storage = new InMemorySaveStorage();
        var original = CreateEngineWithState(storage);
        var originalHero = original.Session.Party.Members[0];
        var originalHeroId = originalHero.Id;
        var originalHeroStats = originalHero.Stats;
        var expectedHeroMaxHp = originalHero.MaxHp;
        var expectedHeroAttack = originalHero.Attack;
        var expectedHeroDefense = originalHero.Defense;
        var expectedHeroCarryCapacity = originalHero.CarryCapacity;
        var originalMage = original.Session.Party.Members[1];
        var originalMageId = originalMage.Id;
        var originalMageStats = originalMage.Stats;
        var originalRngState = original.Rng.GetState();

        Assert.True(original.SaveGame());
        Assert.True(original.HasSaveData());

        var restored = new GameEngine(storage);
        Assert.True(restored.LoadGame());

        Assert.Equal(original.RunSeed, restored.RunSeed);
        Assert.Equal(originalRngState, restored.Rng.GetState());
        Assert.Equal(original.Session.CurrentFloor, restored.Session.CurrentFloor);
        Assert.Equal(original.Session.RoomsExplored, restored.Session.RoomsExplored);
        Assert.Equal(original.Session.CurrentStateId, restored.Session.CurrentStateId);
        Assert.Equal(original.Session.GameLog, restored.Session.GameLog);

        Assert.Equal(0.45, restored.Automation.RetreatHpThreshold);
        Assert.False(restored.Automation.AutoReturnEnabled);
        Assert.False(restored.Automation.AutoReexpeditionEnabled);
        Assert.Equal(["explore_floor"], restored.Automation.TaskQueue);

        Assert.Equal(2, restored.Session.Party.Members.Count);
        var hero = restored.Session.Party.Members[0];
        Assert.Equal(originalHeroId, hero.Id);
        Assert.Equal("Hero", hero.Name);
        Assert.Equal(4, hero.Level);
        Assert.Equal(originalHeroStats, hero.Stats);
        Assert.Equal(AdventurerRole.Vanguard, hero.AssignedRole);
        Assert.Equal(expectedHeroMaxHp, hero.MaxHp);
        Assert.Equal(112, hero.CurrentHp);
        Assert.Equal(expectedHeroAttack, hero.Attack);
        Assert.Equal(expectedHeroDefense, hero.Defense);
        Assert.Equal(42, hero.Experience);
        Assert.Equal(321, hero.Gold);
        Assert.Equal(expectedHeroCarryCapacity, hero.CarryCapacity);
        Assert.Single(hero.PersonalInventory.Entries);
        Assert.Equal("iron_ore", hero.PersonalInventory.Entries[0].DefinitionId);
        Assert.Equal(3, hero.PersonalInventory.Entries[0].Quantity);

        var mage = restored.Session.Party.Members[1];
        Assert.Equal(originalMageId, mage.Id);
        Assert.Equal("Mage", mage.Name);
        Assert.Equal(originalMageStats, mage.Stats);
        Assert.Equal(AdventurerRole.Mage, mage.AssignedRole);
        Assert.Single(mage.PersonalInventory.Entries);
        Assert.Equal("healing_potion", mage.PersonalInventory.Entries[0].DefinitionId);
        Assert.Equal(2, mage.PersonalInventory.Entries[0].Quantity);

        var stash = restored.Session.GetSharedInventory(InventoryKind.Stash);
        Assert.Single(stash.Entries);
        Assert.Equal("iron_sword", stash.Entries[0].DefinitionId);
    }

    [Fact]
    public void SaveAndLoad_InDungeonMode_RestoresActionTimer()
    {
        var storage = new InMemorySaveStorage();
        var original = CreateEngineWithState(storage);
        original.CurrentMode.ActionTimer = 0.6;
        original.SaveGame();

        var restored = new GameEngine(storage);
        restored.LoadGame();

        var mode = Assert.IsType<InDungeonMode>(restored.CurrentMode);
        Assert.Equal(0.6, mode.ActionTimer, 5);
        Assert.Equal(GameState.InDungeon, restored.Session.CurrentStateId);
    }

    [Fact]
    public void SaveAndLoad_InCombatMode_RestoresEnemyAndPreservesOnResave()
    {
        var storage = new InMemorySaveStorage();
        var original = CreateEngineWithState(storage);
        original.Session.CurrentEnemy = new Enemy("オーク", 90, 14, 6, 45, 30) { CurrentHp = 52 };
        original.TransitionTo(new InCombatMode());
        var combatMode = Assert.IsType<InCombatMode>(original.CurrentMode);
        combatMode.ActionTimer = 0.4;
        combatMode.TurnCount = 3;
        original.SaveGame();

        var restored = new GameEngine(storage);
        restored.LoadGame();

        var restoredMode = Assert.IsType<InCombatMode>(restored.CurrentMode);
        Assert.Equal(GameState.InCombat, restored.Session.CurrentStateId);
        Assert.Equal(0.4, restoredMode.ActionTimer, 5);
        Assert.Equal(3, restoredMode.TurnCount);
        Assert.NotNull(restored.Session.CurrentEnemy);
        Assert.Equal("オーク", restored.Session.CurrentEnemy!.Name);
        Assert.Equal(52, restored.Session.CurrentEnemy.CurrentHp);

        // Immediately re-saving must retain CurrentEnemy (verifies InCombatMode._enemy restoration)
        var resaved = restored.CreateSaveData();
        var resavedCombat = Assert.IsType<InCombatModeData>(resaved.ModeState);
        Assert.NotNull(resavedCombat.CurrentEnemy);
        Assert.Equal("オーク", resavedCombat.CurrentEnemy!.Name);
        Assert.Equal(52, resavedCombat.CurrentEnemy.CurrentHp);
    }

    [Fact]
    public void SaveAndLoad_ReturningMode_RestoresRemainingTime()
    {
        var storage = new InMemorySaveStorage();
        var original = CreateEngineWithState(storage);
        original.TransitionTo(new ReturningMode(3.5));
        original.CurrentMode.ActionTimer = 0.25;
        original.SaveGame();

        var restored = new GameEngine(storage);
        restored.LoadGame();

        var returning = Assert.IsType<ReturningMode>(restored.CurrentMode);
        Assert.Equal(GameState.Returning, restored.Session.CurrentStateId);
        Assert.Equal(3.5, returning.RemainingTime, 5);
        Assert.Equal(0.25, returning.ActionTimer, 5);
    }

    [Fact]
    public void SaveAndLoad_InBaseMode_RestoresRecoveryTimer()
    {
        var storage = new InMemorySaveStorage();
        var original = CreateEngineWithState(storage);
        original.TransitionTo(new InBaseMode());
        var baseMode = Assert.IsType<InBaseMode>(original.CurrentMode);
        baseMode.ActionTimer = 0.2;
        baseMode.RecoveryTimer = 4.5;
        original.SaveGame();

        var restored = new GameEngine(storage);
        restored.LoadGame();

        var restoredBase = Assert.IsType<InBaseMode>(restored.CurrentMode);
        Assert.Equal(GameState.InBase, restored.Session.CurrentStateId);
        Assert.Equal(0.2, restoredBase.ActionTimer, 5);
        Assert.Equal(4.5, restoredBase.RecoveryTimer, 5);
        Assert.False(restoredBase.IsFullyRecovered);
    }

    [Fact]
    public void SaveAndLoad_SeedAndRngReproducibility_ContinuesIdentically()
    {
        var storage = new InMemorySaveStorage();
        var engine1 = new GameEngine(storage);
        engine1.StartNewGame(["Hero"], seed: 98765);

        for (int i = 0; i < 5; i++)
        {
            engine1.Tick(1.0);
        }

        Assert.True(engine1.SaveGame());

        var engine2 = new GameEngine(storage);
        Assert.True(engine2.LoadGame());

        for (int i = 0; i < 20; i++)
        {
            engine1.Tick(1.0);
            engine2.Tick(1.0);
        }

        Assert.Equal(engine1.Session.CurrentStateId, engine2.Session.CurrentStateId);
        Assert.Equal(engine1.Session.CurrentFloor, engine2.Session.CurrentFloor);
        Assert.Equal(engine1.Session.RoomsExplored, engine2.Session.RoomsExplored);
        Assert.Equal(engine1.Session.Party.Members[0].CurrentHp, engine2.Session.Party.Members[0].CurrentHp);
        Assert.Equal(engine1.Session.Party.Members[0].Gold, engine2.Session.Party.Members[0].Gold);
        Assert.Equal(engine1.Session.GameLog, engine2.Session.GameLog);
    }

    [Fact]
    public void ReturningToBase_AutoSavesState()
    {
        var storage = new InMemorySaveStorage();
        var engine = new GameEngine(storage);
        bool savedEventFired = false;
        engine.GameSaved += () => savedEventFired = true;

        engine.StartNewGame(["Hero"], seed: 77);
        engine.SetRetreatHpThreshold(0.55);
        engine.SetAutoReexpeditionEnabled(false);
        engine.Session.CurrentFloor = 2;
        engine.Session.Party.Members[0].CurrentHp = 40;
        engine.TransitionTo(new ReturningMode(0.5));

        engine.Tick(0.5);

        Assert.Equal(GameState.InBase, engine.Session.CurrentStateId);
        Assert.True(savedEventFired);
        Assert.Equal(1, storage.SaveCallCount);
        Assert.NotNull(storage.Stored);
        Assert.IsType<InBaseModeData>(storage.Stored!.ModeState);

        var loaded = new GameEngine(storage);
        Assert.True(loaded.LoadGame());
        Assert.Equal(GameState.InBase, loaded.Session.CurrentStateId);
        Assert.Equal(2, loaded.Session.CurrentFloor);
        Assert.Equal(40, loaded.Session.Party.Members[0].CurrentHp);
        Assert.Equal(0.55, loaded.Automation.RetreatHpThreshold);
        Assert.False(loaded.Automation.AutoReexpeditionEnabled);
    }
}
