using System.Text.Json;
using Game.Core;
using Game.Core.Adventurers;
using Game.Core.Items;
using Game.Core.Save;
using Game.Core.States;
using Xunit;

namespace Game.Core.Tests;

public class Phase2Step2Tests
{
    private static GameEngine CreateBaseEngineWithDefaultPlayer(
        ulong seed = 42,
        int gold = 500,
        int ironOre = 20,
        IReadOnlyList<TraitType>? traits = null)
    {
        var engine = new GameEngine();
        engine.StartNewGame(["Hero"], seed: seed, startInBase: true);
        engine.Session.AutoRelaunchInBase = false;
        var hero = new Player("Hero", AdventurerStats.Default, traits: traits) { Gold = gold };
        engine.Session.Party = new Party([hero]);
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
    //  Traits: Definitions & Generation
    // ══════════════════════════════════════════════

    [Fact]
    public void TraitType_HasElevenTraits_AndTraitFactoryCreatesAll()
    {
        var all = Enum.GetValues<TraitType>();
        Assert.Equal(11, all.Length);

        foreach (var type in all)
        {
            var trait = TraitFactory.Create(type);
            Assert.Equal(type, trait.Type);
            Assert.False(string.IsNullOrWhiteSpace(trait.DisplayName));
            Assert.False(string.IsNullOrWhiteSpace(trait.Description));
            Assert.Equal(trait.DisplayName, TraitFactory.GetDisplayName(type));
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => TraitFactory.Create((TraitType)999));
    }

    [Fact]
    public void TraitFactory_GenerateTraits_IsDeterministicDistinctAndOneToTwo()
    {
        var rng1 = new XoshiroRng(20261230);
        var rng2 = new XoshiroRng(20261230);

        for (ulong seed = 1; seed <= 100; seed++)
        {
            var traits = TraitFactory.GenerateTraits(new XoshiroRng(seed));
            Assert.InRange(traits.Count, 1, 2);
            Assert.Equal(traits.Count, traits.Distinct().Count());
        }

        for (int i = 0; i < 20; i++)
        {
            Assert.Equal(TraitFactory.GenerateTraits(rng1), TraitFactory.GenerateTraits(rng2));
        }

        Assert.Empty(TraitFactory.GenerateTraits(new XoshiroRng(5), 0));
        var allTraits = TraitFactory.GenerateTraits(new XoshiroRng(5), 99);
        Assert.Equal(11, allTraits.Count);
        Assert.Equal(11, allTraits.Distinct().Count());
    }

    [Fact]
    public void GameEngine_StartNewGameAndHireMember_AssignDeterministicTraits()
    {
        var engine1 = new GameEngine();
        engine1.StartNewGame(["Hero", "Ally"], seed: 777, startInBase: true);
        engine1.Session.Party.Members[0].Gold = 200;
        Assert.True(engine1.HireMember("Recruit"));

        var engine2 = new GameEngine();
        engine2.StartNewGame(["Hero", "Ally"], seed: 777, startInBase: true);
        engine2.Session.Party.Members[0].Gold = 200;
        Assert.True(engine2.HireMember("Recruit"));

        Assert.InRange(engine1.Session.Party.Members[0].Traits.Count, 1, 2);
        Assert.InRange(engine1.Session.Party.Members[1].Traits.Count, 1, 2);
        Assert.InRange(engine1.Session.ReserveMembers[0].Traits.Count, 1, 2);

        Assert.Equal(engine1.Session.Party.Members[0].Traits, engine2.Session.Party.Members[0].Traits);
        Assert.Equal(engine1.Session.Party.Members[1].Traits, engine2.Session.Party.Members[1].Traits);
        Assert.Equal(engine1.Session.ReserveMembers[0].Traits, engine2.Session.ReserveMembers[0].Traits);
        Assert.Contains(engine1.Session.GameLog, line => line.Contains("特性:"));
    }

    [Fact]
    public void Player_SetTraitsAndHasTrait_OverwriteAndApplyPackMuleCarryBonus()
    {
        var player = new Player("Porter", AdventurerStats.Default);
        Assert.False(player.HasTrait(TraitType.PackMule));
        Assert.Equal(35.0, player.CarryCapacity);
        Assert.Equal(35.0, player.PersonalInventory.Rules.MaxWeight);

        player.SetTraits([TraitType.PackMule, TraitType.PackMule]);
        Assert.Single(player.Traits);
        Assert.True(player.HasTrait(TraitType.PackMule));
        Assert.Equal(45.0, player.CarryCapacity);
        Assert.Equal(45.0, player.PersonalInventory.Rules.MaxWeight);

        // Overwrite replaces previous traits and resyncs inventory capacity
        player.SetTraits([TraitType.Brawler]);
        Assert.False(player.HasTrait(TraitType.PackMule));
        Assert.True(player.HasTrait(TraitType.Brawler));
        Assert.Equal(35.0, player.CarryCapacity);
        Assert.Equal(35.0, player.PersonalInventory.Rules.MaxWeight);
    }

    // ══════════════════════════════════════════════
    //  Traits & Proficiency: Combat Effects
    // ══════════════════════════════════════════════

    [Fact]
    public void Combat_BrawlerAndMeleeProficiency_IncreaseDamageAndAwardXp()
    {
        var control = new GameEngine();
        control.StartNewGame(["Hero"], seed: 123);
        var controlHero = new Player("Hero", AdventurerStats.Default);
        control.Session.Party = new Party([controlHero]);
        control.Session.CurrentEnemy = new Enemy("標的", 200, 1, 0, 10, 10);
        control.TransitionTo(new InCombatMode());

        var brawler = new GameEngine();
        brawler.StartNewGame(["Hero"], seed: 123);
        var brawlerHero = new Player("Hero", AdventurerStats.Default, traits: [TraitType.Brawler]);
        brawlerHero.Proficiency.SetEntry(ProficiencyKind.MeleeCombat, level: 2, xp: 0); // +10%
        brawler.Session.Party = new Party([brawlerHero]);
        brawler.Session.CurrentEnemy = new Enemy("標的", 200, 1, 0, 10, 10);
        brawler.TransitionTo(new InCombatMode());

        control.Tick(1.0);
        brawler.Tick(1.0);

        int controlDamage = 200 - control.Session.CurrentEnemy!.CurrentHp;
        int brawlerDamage = 200 - brawler.Session.CurrentEnemy!.CurrentHp;
        Assert.True(brawlerDamage > controlDamage, $"Expected brawler damage ({brawlerDamage}) > control damage ({controlDamage}).");
        Assert.Equal(1, controlHero.Proficiency.GetXp(ProficiencyKind.MeleeCombat));
        Assert.Equal(1, brawlerHero.Proficiency.GetXp(ProficiencyKind.MeleeCombat));
    }

    [Fact]
    public void Combat_IronSkin_ReducesIncomingDamage()
    {
        var normal = new Player("Normal", AdventurerStats.Default);
        var ironSkin = new Player("Tank", AdventurerStats.Default, traits: [TraitType.IronSkin]);

        normal.TakeDamage(27);   // 27 - 7 = 20
        ironSkin.TakeDamage(27); // floor(20 * 0.90) = 18

        Assert.Equal(80, normal.CurrentHp);
        Assert.Equal(82, ironSkin.CurrentHp);
        Assert.Equal(18, 100 - ironSkin.CurrentHp);

        // Verify inside InCombatMode and logged damage matches actual HP loss
        var engine = new GameEngine();
        engine.StartNewGame(["Tank"], seed: 55);
        var tank = new Player("Tank", AdventurerStats.Default, traits: [TraitType.IronSkin]);
        engine.Session.Party = new Party([tank]);
        engine.Session.CurrentEnemy = new Enemy("強敵", 200, 40, 0, 10, 10);
        engine.TransitionTo(new InCombatMode());

        int hpBefore = tank.CurrentHp;
        engine.Tick(1.0);
        int actualLost = hpBefore - tank.CurrentHp;
        Assert.True(actualLost > 0);
        Assert.Contains(engine.Session.GameLog, line => line.Contains($"{tank.Name}に{actualLost}ダメージ！"));
    }

    [Fact]
    public void Combat_Bloodlust_HealsOneHpOnKill_AndRespectsMaxHpCap()
    {
        var engine = new GameEngine();
        engine.StartNewGame(["Slayer"], seed: 10);
        var slayer = new Player("Slayer", AdventurerStats.Default, traits: [TraitType.Bloodlust]) { CurrentHp = 80 };
        engine.Session.Party = new Party([slayer]);
        engine.Session.CurrentEnemy = new Enemy("弱い敵", 1, 1, 0, 10, 5);
        engine.TransitionTo(new InCombatMode());

        engine.Tick(1.0);

        Assert.Equal(81, slayer.CurrentHp);
        Assert.Contains(engine.Session.GameLog, line => line.Contains("渇血") && line.Contains("HP 1 回復"));

        // Cap at TotalMaxHp when already full
        slayer.CurrentHp = slayer.TotalMaxHp;
        engine.Session.CurrentEnemy = new Enemy("弱い敵2", 1, 1, 0, 10, 5);
        engine.TransitionTo(new InCombatMode());
        engine.Tick(1.0);
        Assert.Equal(slayer.TotalMaxHp, slayer.CurrentHp);
    }

    // ══════════════════════════════════════════════
    //  Traits & Proficiency: Crafting Effects
    // ══════════════════════════════════════════════

    [Fact]
    public void CraftItem_AppliesMeticulousAndItemCraftingBonus_AndAwardsXp()
    {
        var hero = new Player("Hero", AdventurerStats.Default) { Gold = 500 };
        var crafter = new Player("Smith", AdventurerStats.Default, assignedRole: AdventurerRole.Crafter, traits: [TraitType.Meticulous]);
        Assert.Equal(0.20, crafter.GetCraftingBonus(), 5);

        // Set ItemCrafting Lv.16 (+0.80) + Meticulous (+0.20) = 1.00 guaranteed bonus tier
        crafter.Proficiency.SetEntry(ProficiencyKind.ItemCrafting, level: 16, xp: 0);
        Assert.Equal(1.00, crafter.GetCraftingBonus(), 5);

        var engine = CreateBaseEngineWithDefaultPlayer(gold: 500, ironOre: 20);
        engine.Session.Party = new Party([hero]);
        engine.Session.ReserveMembers.Add(crafter);

        // Equipment craft gains UpgradeLevel bonus while preserving output quantity
        Assert.True(engine.CraftItem("craft_iron_sword"));
        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);
        var swordEntry = stash.Entries.Single(e => e.DefinitionId == "iron_sword");
        Assert.Equal(1, swordEntry.Quantity);
        Assert.Equal(1, swordEntry.Item.UpgradeLevel);
        Assert.Equal(3, crafter.Proficiency.GetXp(ProficiencyKind.ItemCrafting));
        Assert.Equal(0, hero.Proficiency.GetXp(ProficiencyKind.ItemCrafting));

        // Consumable craft gains extra output quantity
        Assert.True(engine.CraftItem("craft_healing_potion"));
        Assert.Equal(2, InventoryService.CountItem(stash, "healing_potion"));
        Assert.Equal(6, crafter.Proficiency.GetXp(ProficiencyKind.ItemCrafting));

        // Equipment enhancement awards +3 ItemCrafting XP
        Assert.True(engine.EnhanceStashEquipment("iron_sword"));
        Assert.Equal(9, crafter.Proficiency.GetXp(ProficiencyKind.ItemCrafting));
    }

    // ══════════════════════════════════════════════
    //  ProficiencyRecord & Live Hooks
    // ══════════════════════════════════════════════

    [Fact]
    public void ProficiencyRecord_AddXpAndBonusFormulas_MatchIssue18()
    {
        var player = new Player("Hero");
        Assert.NotNull(player.Proficiency);
        Assert.Equal(0, player.Proficiency.GetXp(ProficiencyKind.MeleeCombat));
        Assert.Equal(0, player.Proficiency.GetLevel(ProficiencyKind.MeleeCombat));

        Assert.Equal(0, player.Proficiency.AddXp(ProficiencyKind.MeleeCombat, 0));
        Assert.Equal(0, player.Proficiency.AddXp(ProficiencyKind.MeleeCombat, -5));

        Assert.Equal(0, player.Proficiency.AddXp(ProficiencyKind.MeleeCombat, 15));
        Assert.Equal(15, player.Proficiency.GetXp(ProficiencyKind.MeleeCombat));
        Assert.Equal(0, player.Proficiency.GetLevel(ProficiencyKind.MeleeCombat));

        // 15 + 30 = 45 -> 2 level-ups, 5 XP remainder
        Assert.Equal(2, player.Proficiency.AddXp(ProficiencyKind.MeleeCombat, 30));
        Assert.Equal(2, player.Proficiency.GetLevel(ProficiencyKind.MeleeCombat));
        Assert.Equal(5, player.Proficiency.GetXp(ProficiencyKind.MeleeCombat));

        Assert.Equal(0.15, ProficiencyRecord.GetCraftingBonus(3), 5);
        Assert.Equal(6.0, ProficiencyRecord.GetCarryBonus(3), 5);
        Assert.Equal(0.15, ProficiencyRecord.GetHealBonus(3), 5);
        Assert.Equal(0.15, ProficiencyRecord.GetMeleeBonus(3), 5);
    }

    [Fact]
    public void ReturningMode_AwardsCarryingXpOnlyOnReturn_AndSyncsCarryCapacityOnLevelUp()
    {
        var engine = CreateBaseEngineWithDefaultPlayer();
        var hero = engine.Session.Party.Members[0];

        // StartNewGame(startInBase: true) must NOT award Carrying XP
        Assert.Equal(0, hero.Proficiency.GetXp(ProficiencyKind.Carrying));
        Assert.Equal(0, hero.Proficiency.GetLevel(ProficiencyKind.Carrying));

        hero.Proficiency.SetEntry(ProficiencyKind.Carrying, level: 0, xp: 19);
        engine.TransitionTo(new ReturningMode(0.5));
        engine.Tick(0.5);

        Assert.Equal(GameState.InBase, engine.Session.CurrentStateId);
        Assert.Equal(1, hero.Proficiency.GetLevel(ProficiencyKind.Carrying));
        Assert.Equal(0, hero.Proficiency.GetXp(ProficiencyKind.Carrying));
        Assert.Equal(37.0, hero.CarryCapacity);
        Assert.Equal(37.0, hero.PersonalInventory.Rules.MaxWeight);
    }

    [Fact]
    public void HealingProvided_AppliesBonusAndAwardsXp_ForPotionAndBaseRecovery()
    {
        var engine = CreateBaseEngineWithDefaultPlayer(gold: 200, ironOre: 0);
        var hero = engine.Session.Party.Members[0];
        hero.Proficiency.SetEntry(ProficiencyKind.HealingProvided, level: 4, xp: 0); // +20%
        hero.CurrentHp = 10;

        // Potion heals 50 * 1.2 = 60, awarding 60 / 10 = 6 XP
        engine.UsePotion(hero.Id);
        Assert.Equal(70, hero.CurrentHp);
        Assert.Equal(6, hero.Proficiency.GetXp(ProficiencyKind.HealingProvided));

        // Base recovery tick: baseHeal = ceil(100 / 20) = 5 -> 5 * 1.2 = 6
        engine.Tick(0.5);
        Assert.Equal(76, hero.CurrentHp);

        // With Infirmary Lv.2 (+10/tick): baseHeal = 15 -> 15 * 1.2 = 18 -> +1 XP
        engine.Session.Facilities.SetLevel(Game.Core.Base.FacilityType.Infirmary, 2);
        engine.Tick(0.5);
        Assert.Equal(94, hero.CurrentHp);
        Assert.Equal(7, hero.Proficiency.GetXp(ProficiencyKind.HealingProvided));
    }

    // ══════════════════════════════════════════════
    //  Save / Load Round-Trip & Legacy Compatibility
    // ══════════════════════════════════════════════

    [Fact]
    public void SaveAndLoad_JsonRoundTrip_PreservesTraitsAndProficienciesForPartyAndReserve()
    {
        var engine = CreateBaseEngineWithDefaultPlayer(gold: 300, ironOre: 5);
        var hero = engine.Session.Party.Members[0];
        hero.SetTraits([TraitType.PackMule, TraitType.Bloodlust]);
        hero.Proficiency.SetEntry(ProficiencyKind.MeleeCombat, level: 2, xp: 11);
        hero.Proficiency.SetEntry(ProficiencyKind.Carrying, level: 3, xp: 4);

        Assert.True(engine.HireMember("Reserve"));
        var reserve = engine.Session.ReserveMembers[0];
        reserve.SetTraits([TraitType.Meticulous, TraitType.FearResistant]);
        reserve.Proficiency.SetEntry(ProficiencyKind.ItemCrafting, level: 1, xp: 17);

        var save = engine.CreateSaveData();
        var json = JsonSerializer.Serialize(save);
        var deserialized = JsonSerializer.Deserialize<GameSaveData>(json)!;

        var loaded = new GameEngine();
        loaded.LoadSaveData(deserialized);

        var loadedHero = loaded.Session.Party.Members[0];
        Assert.Equal([TraitType.PackMule, TraitType.Bloodlust], loadedHero.Traits);
        Assert.Equal(2, loadedHero.Proficiency.GetLevel(ProficiencyKind.MeleeCombat));
        Assert.Equal(11, loadedHero.Proficiency.GetXp(ProficiencyKind.MeleeCombat));
        Assert.Equal(3, loadedHero.Proficiency.GetLevel(ProficiencyKind.Carrying));
        Assert.Equal(4, loadedHero.Proficiency.GetXp(ProficiencyKind.Carrying));
        Assert.Equal(51.0, loadedHero.CarryCapacity); // 35 + 10 (PackMule) + 6 (Carrying Lv.3)
        Assert.Equal(51.0, loadedHero.PersonalInventory.Rules.MaxWeight);

        var loadedReserve = loaded.Session.ReserveMembers[0];
        Assert.Equal([TraitType.Meticulous, TraitType.FearResistant], loadedReserve.Traits);
        Assert.Equal(1, loadedReserve.Proficiency.GetLevel(ProficiencyKind.ItemCrafting));
        Assert.Equal(17, loadedReserve.Proficiency.GetXp(ProficiencyKind.ItemCrafting));
    }

    [Fact]
    public void LoadSaveData_LegacySaveWithoutTraitsOrProficiencies_DefaultsSafely()
    {
        var engine = CreateBaseEngineWithDefaultPlayer();
        var save = engine.CreateSaveData();
        save.SessionState.Players[0].Traits = null!;
        save.SessionState.Players[0].Proficiencies = null!;

        var json = JsonSerializer.Serialize(save);
        var deserialized = JsonSerializer.Deserialize<GameSaveData>(json)!;

        var loaded = new GameEngine();
        loaded.LoadSaveData(deserialized);

        var loadedHero = loaded.Session.Party.Members[0];
        Assert.Empty(loadedHero.Traits);
        Assert.Empty(loadedHero.Proficiency.GetNonZeroEntries());
        Assert.Equal(35.0, loadedHero.CarryCapacity);
        Assert.Equal(35.0, loadedHero.PersonalInventory.Rules.MaxWeight);
    }
}
