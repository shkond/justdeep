using Game.App.Services;
using Game.Core;
using Game.Core.Items;
using Game.Core.States;
using Xunit;

namespace Game.App.Tests;

public class JsonFileSaveStorageTests
{
    [Fact]
    public void ExistsAndLoad_WhenFileMissing_ReturnsFalseAndNull()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"justdeep_test_{Guid.NewGuid():N}");
        var filePath = Path.Combine(tempDir, "save.json");

        try
        {
            var storage = new JsonFileSaveStorage(filePath);

            Assert.False(storage.Exists());
            Assert.Null(storage.Load());
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void SaveAndLoad_CreatesDirectoryAndRoundTripsSaveData()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"justdeep_test_{Guid.NewGuid():N}");
        var filePath = Path.Combine(tempDir, "nested", "save.json");

        try
        {
            var storage = new JsonFileSaveStorage(filePath);
            var engine = new GameEngine(storage);
            engine.StartNewGame(["Hero"], seed: 314);
            engine.UpdateAutomation(0.5, autoReturnEnabled: true, autoReexpeditionEnabled: false);
            engine.Session.CurrentFloor = 4;
            engine.Session.CurrentEnemy = new Enemy("ドラゴン", 200, 25, 10, 120, 65) { CurrentHp = 130 };
            InventoryService.AddItem(engine.Session.Party.Members[0].PersonalInventory, "iron_ore", 4, engine.ItemRegistry);
            InventoryService.AddItem(engine.Session.GetSharedInventory(InventoryKind.Stash), "healing_potion", 2, engine.ItemRegistry);
            engine.TransitionTo(new InCombatMode());

            Assert.True(engine.SaveGame());
            Assert.True(storage.Exists());
            Assert.False(File.Exists($"{filePath}.tmp"));

            var loaded = new GameEngine(storage);
            Assert.True(loaded.LoadGame());

            Assert.Equal(314UL, loaded.RunSeed);
            Assert.Equal(4, loaded.Session.CurrentFloor);
            Assert.Equal(GameState.InCombat, loaded.Session.CurrentStateId);
            Assert.NotNull(loaded.Session.CurrentEnemy);
            Assert.Equal("ドラゴン", loaded.Session.CurrentEnemy!.Name);
            Assert.Equal(130, loaded.Session.CurrentEnemy.CurrentHp);
            Assert.Equal(0.5, loaded.Automation.RetreatHpThreshold);
            Assert.True(loaded.Automation.AutoReturnEnabled);
            Assert.False(loaded.Automation.AutoReexpeditionEnabled);
            Assert.Single(loaded.Session.Party.Members[0].PersonalInventory.Entries);
            Assert.Equal(4, loaded.Session.Party.Members[0].PersonalInventory.Entries[0].Quantity);
            Assert.Single(loaded.Session.GetSharedInventory(InventoryKind.Stash).Entries);
            Assert.Equal(2, loaded.Session.GetSharedInventory(InventoryKind.Stash).Entries[0].Quantity);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }
}
