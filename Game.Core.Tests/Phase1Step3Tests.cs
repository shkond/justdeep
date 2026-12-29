using Game.Core;
using Game.Core.Base;
using Game.Core.Items;
using Game.Core.States;
using Xunit;

namespace Game.Core.Tests;

public class Phase1Step3Tests
{
    private static GameEngine CreateEngineAtBase(ulong seed = 42, int gold = 500, int ironOre = 20)
    {
        var engine = new GameEngine();
        engine.StartNewGame(["Hero"], seed);
        engine.TransitionTo(new InBaseMode());
        engine.Session.AutoRelaunchInBase = false;
        engine.Session.Party.Members[0].Gold = gold;
        if (ironOre > 0)
        {
            InventoryService.AddItem(
                engine.Session.GetSharedInventory(InventoryKind.Stash),
                "iron_ore",
                ironOre,
                engine.ItemRegistry);
        }
        return engine;
    }

    // ══════════════════════════════════════════════
    //  Crafting & Enhancement
    // ══════════════════════════════════════════════

    [Fact]
    public void CraftItem_ConsumesMaterialsAndGold_AndAddsOutputToStash()
    {
        var engine = CreateEngineAtBase(gold: 100, ironOre: 5);
        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);

        bool crafted = engine.CraftItem("craft_iron_sword");

        Assert.True(crafted);
        Assert.Equal(2, engine.GetAvailableBaseItemCount("iron_ore"));
        Assert.Equal(80, engine.Session.Party.TotalGold);
        Assert.Equal(1, InventoryService.CountItem(stash, "iron_sword"));
    }

    [Fact]
    public void CraftItem_ConsumesFromPartyInventoryWhenStashIsShort()
    {
        var engine = CreateEngineAtBase(gold: 100, ironOre: 1);
        InventoryService.AddItem(engine.Session.Party.Members[0].PersonalInventory, "iron_ore", 2, engine.ItemRegistry);

        bool crafted = engine.CraftItem("craft_iron_sword");

        Assert.True(crafted);
        Assert.Equal(0, engine.GetAvailableBaseItemCount("iron_ore"));
        Assert.Equal(80, engine.Session.Party.TotalGold);
    }

    [Fact]
    public void CraftItem_InsufficientResourcesOrWrongState_FailsAtomically()
    {
        var engine = CreateEngineAtBase(gold: 10, ironOre: 5);
        Assert.False(engine.CraftItem("craft_iron_sword")); // gold too low (needs 20)
        Assert.Equal(5, engine.GetAvailableBaseItemCount("iron_ore"));
        Assert.Equal(10, engine.Session.Party.TotalGold);

        engine.Session.Party.Members[0].Gold = 100;
        engine.TransitionTo(new InDungeonMode());
        Assert.False(engine.CraftItem("craft_healing_potion"));
        Assert.Equal(5, engine.GetAvailableBaseItemCount("iron_ore"));
    }

    [Fact]
    public void EnhanceEquippedItem_IncreasesUpgradeLevelAndAttack_AndPersistsThroughUnequipAndSave()
    {
        var engine = CreateEngineAtBase(gold: 200, ironOre: 10);
        var hero = engine.Session.Party.Members[0];
        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);
        InventoryService.AddItem(stash, "iron_sword", 1, engine.ItemRegistry);
        Assert.True(engine.EquipItem(hero.Id, "iron_sword"));

        int atkWithBaseSword = hero.TotalAttack; // 10 + 5 = 15

        // First enhancement: 1 ore, 30G
        Assert.True(engine.EnhanceEquippedItem(hero.Id, EquipmentSlot.Weapon));
        Assert.Equal(1, hero.Equipment[EquipmentSlot.Weapon]!.UpgradeLevel);
        Assert.Equal(atkWithBaseSword + 2, hero.TotalAttack);
        Assert.Equal(9, engine.GetAvailableBaseItemCount("iron_ore"));
        Assert.Equal(170, engine.Session.Party.TotalGold);

        // Second enhancement: 2 ore, 60G
        Assert.True(engine.EnhanceEquippedItem(hero.Id, EquipmentSlot.Weapon));
        Assert.Equal(2, hero.Equipment[EquipmentSlot.Weapon]!.UpgradeLevel);
        Assert.Equal(atkWithBaseSword + 4, hero.TotalAttack);
        Assert.Equal(7, engine.GetAvailableBaseItemCount("iron_ore"));
        Assert.Equal(110, engine.Session.Party.TotalGold);

        // Round-trip via Save/Load preserves equipped UpgradeLevel
        var save = engine.CreateSaveData();
        var restoredEngine = new GameEngine();
        restoredEngine.LoadSaveData(save);
        var restoredHero = restoredEngine.Session.Party.Members[0];
        Assert.Equal(2, restoredHero.Equipment[EquipmentSlot.Weapon]!.UpgradeLevel);
        Assert.Equal(atkWithBaseSword + 4, restoredHero.TotalAttack);

        // Unequip and re-equip preserves UpgradeLevel
        Assert.True(restoredEngine.UnequipItem(restoredHero.Id, EquipmentSlot.Weapon));
        Assert.Equal(hero.Attack, restoredHero.TotalAttack);
        Assert.True(restoredEngine.EquipItem(restoredHero.Id, "iron_sword"));
        Assert.Equal(2, restoredHero.Equipment[EquipmentSlot.Weapon]!.UpgradeLevel);
        Assert.Equal(atkWithBaseSword + 4, restoredHero.TotalAttack);
    }

    [Fact]
    public void EnhanceStashEquipment_UpgradesStoredItem()
    {
        var engine = CreateEngineAtBase(gold: 100, ironOre: 5);
        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);
        InventoryService.AddItem(stash, "iron_sword", 1, engine.ItemRegistry);

        Assert.True(engine.EnhanceStashEquipment("iron_sword"));
        Assert.Equal(1, stash.Entries.First(e => e.DefinitionId == "iron_sword").Item.UpgradeLevel);
        Assert.Equal(4, engine.GetAvailableBaseItemCount("iron_ore"));
        Assert.Equal(70, engine.Session.Party.TotalGold);
    }

    // ══════════════════════════════════════════════
    //  Hiring & Party Formation
    // ══════════════════════════════════════════════

    [Fact]
    public void HireMember_DeductsGoldWithoutDuplicating_AndAddsToReserve()
    {
        var engine = CreateEngineAtBase(gold: 120, ironOre: 0);

        Assert.True(engine.HireMember("  Mage  "));
        Assert.Equal(70, engine.Session.Party.TotalGold);
        Assert.Single(engine.Session.ReserveMembers);
        Assert.Equal("Mage", engine.Session.ReserveMembers[0].Name);
        Assert.Equal(0, engine.Session.ReserveMembers[0].Gold);

        // Blank name fails without spending gold
        Assert.False(engine.HireMember("   "));
        Assert.Equal(70, engine.Session.Party.TotalGold);

        // Insufficient gold fails
        engine.Session.Party.Members[0].Gold = 10;
        Assert.False(engine.HireMember("Tank"));
        Assert.Single(engine.Session.ReserveMembers);
    }

    [Fact]
    public void PartyFormation_AddRemoveSwap_EnforcesLimitsAndConservesGold()
    {
        var engine = CreateEngineAtBase(gold: 300, ironOre: 0);
        var leader = engine.Session.Party.Members[0];

        Assert.False(engine.RemoveFromParty(leader.Id)); // min 1 member guard

        Assert.True(engine.HireMember("M1"));
        Assert.True(engine.HireMember("M2"));
        Assert.True(engine.HireMember("M3"));
        Assert.True(engine.HireMember("M4"));
        Assert.Equal(100, engine.Session.Party.TotalGold); // 300 - 4*50

        var r1 = engine.Session.ReserveMembers[0];
        var r2 = engine.Session.ReserveMembers[1];
        var r3 = engine.Session.ReserveMembers[2];
        var r4 = engine.Session.ReserveMembers[3];

        Assert.True(engine.AddToParty(r1.Id));
        Assert.True(engine.AddToParty(r2.Id));
        Assert.True(engine.AddToParty(r3.Id));
        Assert.Equal(Party.MaxMembers, engine.Session.Party.Members.Count);

        // Max 4 member guard
        Assert.False(engine.AddToParty(r4.Id));
        Assert.Equal(Party.MaxMembers, engine.Session.Party.Members.Count);
        Assert.Single(engine.Session.ReserveMembers);

        // Swap leader with reserve preserves slot index and gold total
        leader.Gold = 60;
        r1.Gold = 40;
        Assert.True(engine.SwapPartyMember(leader.Id, r4.Id));
        Assert.Equal("M4", engine.Session.Party.Members[0].Name);
        Assert.Contains(engine.Session.ReserveMembers, m => m.Id == leader.Id);
        Assert.Equal(100, engine.Session.Party.TotalGold);

        // Remove member moves gold back to leader (M4)
        Assert.True(engine.RemoveFromParty(r1.Id));
        Assert.Equal(3, engine.Session.Party.Members.Count);
        Assert.Equal(0, r1.Gold);
        Assert.Equal(100, engine.Session.Party.TotalGold);
        Assert.Equal(100, engine.Session.Party.Members[0].Gold);
    }

    // ══════════════════════════════════════════════
    //  Base Facility Upgrades & Bonuses
    // ══════════════════════════════════════════════

    [Fact]
    public void UpgradeFacility_ConsumesResourcesAtomically_AndEnforcesMaxLevel()
    {
        var engine = CreateEngineAtBase(gold: 5000, ironOre: 100);

        Assert.True(engine.UpgradeFacility(FacilityType.Infirmary));
        Assert.Equal(1, engine.Session.Facilities.GetLevel(FacilityType.Infirmary));
        Assert.Equal(98, engine.GetAvailableBaseItemCount("iron_ore")); // -2
        Assert.Equal(4950, engine.Session.Party.TotalGold); // -50

        // Upgrade to max level (5)
        for (int i = 1; i < BaseFacilities.MaxLevel; i++)
        {
            Assert.True(engine.UpgradeFacility(FacilityType.Infirmary));
        }

        Assert.Equal(BaseFacilities.MaxLevel, engine.Session.Facilities.GetLevel(FacilityType.Infirmary));
        int oreAtMax = engine.GetAvailableBaseItemCount("iron_ore");
        int goldAtMax = engine.Session.Party.TotalGold;

        Assert.False(engine.UpgradeFacility(FacilityType.Infirmary));
        Assert.Equal(oreAtMax, engine.GetAvailableBaseItemCount("iron_ore"));
        Assert.Equal(goldAtMax, engine.Session.Party.TotalGold);
    }

    [Fact]
    public void UpgradeFacility_FailsAtomicallyWhenGoldOrMaterialIsShort()
    {
        var engine = CreateEngineAtBase(gold: 20, ironOre: 10);
        Assert.False(engine.UpgradeFacility(FacilityType.Armory));
        Assert.Equal(0, engine.Session.Facilities.GetLevel(FacilityType.Armory));
        Assert.Equal(10, engine.GetAvailableBaseItemCount("iron_ore"));
        Assert.Equal(20, engine.Session.Party.TotalGold);

        engine.Session.Party.Members[0].Gold = 200;
        engine.Session.GetSharedInventory(InventoryKind.Stash).Entries.Clear();
        Assert.False(engine.UpgradeFacility(FacilityType.Armory));
        Assert.Equal(200, engine.Session.Party.TotalGold);
    }

    [Fact]
    public void Facilities_ApplyRecoveryExplorationReturnAndCombatBonuses_AndSaveRoundTrip()
    {
        // Infirmary recovery bonus
        var baseRecoveryEngine = CreateEngineAtBase(gold: 500, ironOre: 10);
        baseRecoveryEngine.Session.Party.Members[0].CurrentHp = 10;

        var infirmaryEngine = CreateEngineAtBase(gold: 500, ironOre: 10);
        Assert.True(infirmaryEngine.UpgradeFacility(FacilityType.Infirmary));
        infirmaryEngine.Session.Party.Members[0].CurrentHp = 10;

        baseRecoveryEngine.Tick(0.5);
        infirmaryEngine.Tick(0.5);
        Assert.True(infirmaryEngine.Session.Party.Members[0].CurrentHp
            > baseRecoveryEngine.Session.Party.Members[0].CurrentHp);

        // ScoutGuild return speed bonus
        var scoutEngine = CreateEngineAtBase(gold: 500, ironOre: 10);
        Assert.True(scoutEngine.UpgradeFacility(FacilityType.ScoutGuild));
        var normalReturn = ReturningMode.CreateForSession(baseRecoveryEngine.Session);
        var fasterReturn = ReturningMode.CreateForSession(scoutEngine.Session);
        Assert.True(fasterReturn.RemainingTime < normalReturn.RemainingTime);

        // Armory combat attack & defense bonus
        var armoryEngine = CreateEngineAtBase(gold: 500, ironOre: 10);
        Assert.True(armoryEngine.UpgradeFacility(FacilityType.Armory));

        var controlCombat = new GameEngine();
        controlCombat.StartNewGame(["Hero"], seed: 77);
        controlCombat.Session.CurrentEnemy = new Enemy("標的", 200, 25, 0, 10, 10);
        controlCombat.TransitionTo(new InCombatMode());

        armoryEngine.StartNewGame(["Hero"], seed: 77);
        armoryEngine.Session.Facilities.SetLevel(FacilityType.Armory, 2);
        armoryEngine.Session.CurrentEnemy = new Enemy("標的", 200, 25, 0, 10, 10);
        armoryEngine.TransitionTo(new InCombatMode());

        controlCombat.Tick(1.0);
        armoryEngine.Tick(1.0);

        Assert.True(armoryEngine.Session.CurrentEnemy!.CurrentHp < controlCombat.Session.CurrentEnemy!.CurrentHp);
        Assert.True(armoryEngine.Session.Party.Members[0].CurrentHp > controlCombat.Session.Party.Members[0].CurrentHp);

        // Save/Load preserves facility levels and reserve members
        var saveEngine = CreateEngineAtBase(gold: 500, ironOre: 10);
        Assert.True(saveEngine.UpgradeFacility(FacilityType.ScoutGuild));
        Assert.True(saveEngine.HireMember("Scout"));
        var save = saveEngine.CreateSaveData();

        var loaded = new GameEngine();
        loaded.LoadSaveData(save);
        Assert.Equal(1, loaded.Session.Facilities.GetLevel(FacilityType.ScoutGuild));
        Assert.Single(loaded.Session.ReserveMembers);
        Assert.Equal("Scout", loaded.Session.ReserveMembers[0].Name);
        Assert.False(loaded.Session.AutoRelaunchInBase);
    }
}
