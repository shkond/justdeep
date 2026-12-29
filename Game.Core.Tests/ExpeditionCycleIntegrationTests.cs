using Game.Core;
using Game.Core.Items;
using Game.Core.States;
using Xunit;

namespace Game.Core.Tests;

public class ExpeditionCycleIntegrationTests
{
    private static Player Leader(GameEngine engine) => engine.Session.Party.Members[0];

    [Fact]
    public void FullCycle_BaseToDungeon_AutoProgress_HpRetreat_ReturnSettleRecover_Reexpedition()
    {
        var engine = new GameEngine();
        // Use a deterministic seed whose RNG-generated solo Hero acquires loot before HP-triggered retreat.
        engine.StartNewGame(["Hero"], seed: 4, startInBase: true);

        Assert.Equal(GameState.InBase, engine.Session.CurrentStateId);
        Assert.IsType<InBaseMode>(engine.CurrentMode);
        Assert.Equal(0, engine.Session.ExpeditionCount);

        // 1. Depart from base
        engine.LaunchExpedition();
        Assert.Equal(GameState.InDungeon, engine.Session.CurrentStateId);
        Assert.IsType<InDungeonMode>(engine.CurrentMode);
        Assert.Equal(1, engine.Session.ExpeditionCount);

        // 2. Auto-progress dungeon & combat until retreat triggers naturally
        var visitedModes = new HashSet<GameState> { engine.Session.CurrentStateId };
        bool acquiredLootDuringRun = false;

        for (int i = 0; i < 300; i++)
        {
            engine.Tick(0.5);
            visitedModes.Add(engine.Session.CurrentStateId);

            if (engine.Session.Party.GetTotalCarriedItemCount() > 0)
            {
                acquiredLootDuringRun = true;
            }

            if (engine.Session.CurrentStateId is GameState.Returning or GameState.GameOver)
            {
                break;
            }
        }

        Assert.Contains(GameState.InCombat, visitedModes);
        Assert.Equal(GameState.Returning, engine.Session.CurrentStateId);
        Assert.IsType<ReturningMode>(engine.CurrentMode);
        Assert.True(acquiredLootDuringRun, "Expected the party to acquire at least one loot item before retreating.");

        // 3. Return to base and verify settlement/reset
        int carriedBeforeReturn = engine.Session.Party.GetTotalCarriedItemCount();
        Assert.True(carriedBeforeReturn > 0);

        for (int i = 0; i < 100; i++)
        {
            engine.Tick(0.5);
            if (engine.Session.CurrentStateId == GameState.InBase)
            {
                break;
            }
        }

        Assert.Equal(GameState.InBase, engine.Session.CurrentStateId);
        Assert.IsType<InBaseMode>(engine.CurrentMode);
        Assert.Null(engine.Session.CurrentEnemy);
        Assert.Equal(0, engine.Session.RoomsExplored);
        Assert.Equal(0, engine.Session.Party.GetTotalCarriedItemCount());
        Assert.Equal(0, engine.Session.Party.GetTotalCarriedWeight(engine.ItemRegistry));

        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);
        int stashTotal = stash.Entries.Sum(e => e.Quantity);
        Assert.Equal(carriedBeforeReturn, stashTotal);
        Assert.NotEmpty(engine.Session.LastSettlementSummary);

        // 4. Recover at base and auto re-launch 2nd expedition
        for (int i = 0; i < 100; i++)
        {
            engine.Tick(0.5);
            if (engine.Session.CurrentStateId == GameState.InDungeon)
            {
                break;
            }
        }

        Assert.Equal(GameState.InDungeon, engine.Session.CurrentStateId);
        Assert.IsType<InDungeonMode>(engine.CurrentMode);
        Assert.True(engine.Session.Party.IsFullyHealed);
        Assert.Equal(2, engine.Session.ExpeditionCount);

        // Confirm the 2nd expedition continues ticking cleanly
        int logCountBefore = engine.Session.GameLog.Count;
        for (int i = 0; i < 6; i++)
        {
            engine.Tick(0.5);
        }

        Assert.True(engine.Session.GameLog.Count > logCountBefore);
        Assert.NotEqual(GameState.GameOver, engine.Session.CurrentStateId);
    }

    [Fact]
    public void FullCycle_InventoryFullRetreat_SettlesLootToStash_AndAllowsReexpedition()
    {
        var engine = new GameEngine();
        // Use a deterministic seed whose re-launched expedition does not immediately roll a Shop room.
        engine.StartNewGame(["Hero"], seed: 4, startInBase: true);
        engine.LaunchExpedition();
        Assert.Equal(1, engine.Session.ExpeditionCount);

        // Fill personal inventory to >= 90% of derived carry capacity
        int oreCount = (int)Math.Floor(Leader(engine).CarryCapacity / 2.0);
        var added = InventoryService.AddItem(Leader(engine).PersonalInventory, "iron_ore", oreCount, engine.ItemRegistry);
        Assert.True(added.Success);
        Assert.True(engine.Session.Party.IsInventoryFull(engine.ItemRegistry));

        // Next exploration tick triggers inventory-full retreat
        engine.Tick(1.0);
        Assert.Equal(GameState.Returning, engine.Session.CurrentStateId);
        Assert.Contains(engine.Session.GameLog, line => line.Contains("インベントリ満杯"));

        // Tick through returning to base
        for (int i = 0; i < 50; i++)
        {
            engine.Tick(0.5);
            if (engine.Session.CurrentStateId == GameState.InBase)
            {
                break;
            }
        }

        Assert.Equal(GameState.InBase, engine.Session.CurrentStateId);
        Assert.Empty(Leader(engine).PersonalInventory.Entries);
        Assert.Equal(0, engine.Session.RoomsExplored);

        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);
        int ironOreInStash = stash.Entries
            .Where(e => e.DefinitionId == "iron_ore")
            .Sum(e => e.Quantity);
        Assert.True(ironOreInStash >= oreCount);
        Assert.Contains("鉄鉱石", engine.Session.LastSettlementSummary);

        // Re-launch 2nd expedition; personal bag is empty so it should not immediately retreat
        engine.LaunchExpedition();
        Assert.Equal(GameState.InDungeon, engine.Session.CurrentStateId);
        Assert.Equal(2, engine.Session.ExpeditionCount);

        engine.Tick(1.0);
        Assert.True(
            engine.Session.CurrentStateId is GameState.InDungeon or GameState.InCombat,
            $"Expected InDungeon or InCombat after re-launch, got {engine.Session.CurrentStateId}");
    }

    [Fact]
    public void FullCycle_ManualRetreat_FromDungeonAndCombat_ReturnsSettlesAndRelaunches()
    {
        var engine = new GameEngine();
        Assert.False(engine.RequestRetreat()); // MainMenu

        engine.StartNewGame(["Hero"], seed: 42, startInBase: true);
        Assert.False(engine.RequestRetreat()); // InBase

        // Expedition 1: manual retreat from InDungeon
        engine.LaunchExpedition();
        Assert.Equal(1, engine.Session.ExpeditionCount);
        InventoryService.AddItem(Leader(engine).PersonalInventory, "healing_potion", 2, engine.ItemRegistry);

        Assert.True(engine.RequestRetreat());
        Assert.Equal(GameState.Returning, engine.Session.CurrentStateId);
        Assert.False(engine.RequestRetreat()); // Already returning

        for (int i = 0; i < 50; i++)
        {
            engine.Tick(0.5);
            if (engine.Session.CurrentStateId == GameState.InBase) break;
        }

        Assert.Equal(GameState.InBase, engine.Session.CurrentStateId);
        Assert.Empty(Leader(engine).PersonalInventory.Entries);
        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);
        Assert.Equal(2, stash.Entries.Where(e => e.DefinitionId == "healing_potion").Sum(e => e.Quantity));

        // Expedition 2: manual retreat from InCombat
        engine.LaunchExpedition();
        Assert.Equal(2, engine.Session.ExpeditionCount);

        engine.Session.CurrentEnemy = Enemy.CreateGoblin(1);
        engine.TransitionTo(new InCombatMode());
        Assert.Equal(GameState.InCombat, engine.Session.CurrentStateId);

        Assert.True(engine.RequestRetreat());
        Assert.Equal(GameState.Returning, engine.Session.CurrentStateId);
        Assert.Null(engine.Session.CurrentEnemy);

        for (int i = 0; i < 50; i++)
        {
            engine.Tick(0.5);
            if (engine.Session.CurrentStateId == GameState.InBase) break;
        }

        Assert.Equal(GameState.InBase, engine.Session.CurrentStateId);

        // Expedition 3: launch cleanly again
        engine.LaunchExpedition();
        Assert.Equal(GameState.InDungeon, engine.Session.CurrentStateId);
        Assert.Equal(3, engine.Session.ExpeditionCount);
    }

    [Fact]
    public void MultiMemberParty_WithDownedMember_RecoversAllMembersAtBase_AndRelaunches()
    {
        var engine = new GameEngine();
        engine.StartNewGame(["Hero", "Mage"], seed: 42, startInBase: false);

        var hero = engine.Session.Party.Members[0];
        var mage = engine.Session.Party.Members[1];
        hero.CurrentHp = 20;
        mage.CurrentHp = 0;

        engine.TransitionTo(new InBaseMode());

        for (int i = 0; i < 80; i++)
        {
            engine.Tick(0.5);
            if (engine.Session.CurrentStateId == GameState.InDungeon)
            {
                break;
            }
        }

        Assert.Equal(GameState.InDungeon, engine.Session.CurrentStateId);
        Assert.Equal(hero.MaxHp, hero.CurrentHp);
        Assert.Equal(mage.MaxHp, mage.CurrentHp);
        Assert.True(engine.Session.Party.IsFullyHealed);
    }

    [Fact]
    public void SaveAndLoad_PreservesExpeditionCountAndSettlementSummary()
    {
        var engine = new GameEngine();
        engine.StartNewGame(["Hero"], seed: 42, startInBase: true);
        engine.LaunchExpedition();
        InventoryService.AddItem(Leader(engine).PersonalInventory, "iron_ore", 3, engine.ItemRegistry);
        engine.TransitionTo(new InBaseMode());

        Assert.Equal(1, engine.Session.ExpeditionCount);
        Assert.Contains("鉄鉱石 x3", engine.Session.LastSettlementSummary);

        var save = engine.CreateSaveData();

        var loaded = new GameEngine();
        loaded.LoadSaveData(save);

        Assert.Equal(1, loaded.Session.ExpeditionCount);
        Assert.Equal(engine.Session.LastSettlementSummary, loaded.Session.LastSettlementSummary);

        var loadedStash = loaded.Session.GetSharedInventory(InventoryKind.Stash);
        Assert.Equal(3, loadedStash.Entries.Where(e => e.DefinitionId == "iron_ore").Sum(e => e.Quantity));
    }
}
