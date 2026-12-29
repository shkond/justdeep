using System.Text.Json;
using Game.Core;
using Game.Core.Adventurers;
using Game.Core.Items;
using Game.Core.Save;
using Game.Core.States;
using Xunit;

namespace Game.Core.Tests;

public class Phase2Step1Tests
{
    // ══════════════════════════════════════════════
    //  AdventurerStatsFactory
    // ══════════════════════════════════════════════

    [Fact]
    public void StatsFactory_SameSeed_ProducesIdenticalSequence()
    {
        var rng1 = new XoshiroRng(20261229);
        var rng2 = new XoshiroRng(20261229);

        for (int i = 0; i < 10; i++)
        {
            var s1 = AdventurerStatsFactory.Generate(rng1);
            var s2 = AdventurerStatsFactory.Generate(rng2);
            Assert.Equal(s1, s2);
        }
    }

    [Fact]
    public void StatsFactory_Across200Seeds_EnforcesTotal30Min1AndBiasedGroups()
    {
        for (ulong seed = 1; seed <= 200; seed++)
        {
            var rng = new XoshiroRng(seed);
            var s = AdventurerStatsFactory.Generate(rng);
            int[] values = [s.STR, s.DEX, s.INT, s.SEN, s.END, s.WIL];

            Assert.All(values, v => Assert.InRange(v, 1, 9));
            Assert.Equal(AdventurerStatsFactory.TotalPoints, s.Total);

            Array.Sort(values);
            // 2 low (<=4), 2 mid (4..6), 2 high (>=6)
            Assert.InRange(values[0], 1, 4);
            Assert.InRange(values[1], 1, 4);
            Assert.InRange(values[2], 4, 6);
            Assert.InRange(values[3], 4, 6);
            Assert.InRange(values[4], 6, 9);
            Assert.InRange(values[5], 6, 9);
        }
    }

    [Fact]
    public void StatsFactory_DifferentSeeds_ProduceVariedDistributions()
    {
        var results = Enumerable.Range(1, 30)
            .Select(seed => AdventurerStatsFactory.Generate(new XoshiroRng((ulong)seed)))
            .ToHashSet();

        Assert.True(results.Count > 5, $"Expected varied stats across seeds, got only {results.Count} unique stat blocks.");
    }

    // ══════════════════════════════════════════════
    //  AdventurerStats & Player Derived Stats
    // ══════════════════════════════════════════════

    [Fact]
    public void AdventurerStats_DerivedFormulas_MatchIssue15()
    {
        var s = new AdventurerStats
        {
            STR = 7,
            DEX = 6,
            INT = 4,
            SEN = 5,
            END = 6,
            WIL = 2,
        };

        Assert.Equal(30, s.Total);
        Assert.Equal(50 + 6 * 10, s.BaseMaxHp);          // 110
        Assert.Equal(10 + 2 * 5, s.BaseMaxMp);           // 20
        Assert.Equal(7 * 2, s.MeleeAttack);              // 14
        Assert.Equal(6 + 7 / 2, s.BaseDefense);          // 9
        Assert.Equal(20.0 + 7 * 3.0, s.CarryCapacity);   // 41.0
        Assert.Equal(6 * 2, s.HitBonus);                 // 12
        Assert.Equal(2 + 5 / 2, s.ScoutRange);           // 4
    }

    [Fact]
    public void Player_DerivedStats_IncludeEquipmentAndLevelScaling_WithoutMutatingStats()
    {
        var stats = new AdventurerStats
        {
            STR = 8,
            DEX = 4,
            INT = 3,
            SEN = 4,
            END = 7,
            WIL = 4,
        };
        var player = new Player("Fighter", stats);

        Assert.Equal(stats, player.Stats);
        Assert.Equal(120, player.MaxHp);
        Assert.Equal(16, player.Attack);
        Assert.Equal(11, player.Defense);
        Assert.Equal(44.0, player.CarryCapacity);
        Assert.Equal(44.0, player.PersonalInventory.Rules.MaxWeight);

        var registry = ItemRegistry.CreateDefault();
        registry.Register(new ItemDefinition(
            id: "test_armor",
            name: "テスト鎧",
            description: "防御+4、HP+15。",
            category: ItemCategory.Equipment,
            equipmentData: new EquipmentData(EquipmentSlot.Armor, DefenseBonus: 4, HpBonus: 15)));

        player.Equip(new ItemInstance("iron_sword"), registry);
        player.Equip(new ItemInstance("test_armor"), registry);

        Assert.Equal(135, player.TotalMaxHp);
        Assert.Equal(21, player.TotalAttack);
        Assert.Equal(15, player.TotalDefense);

        // Level 1 -> Level 3 (100 + 200 = 300 exp)
        player.GainExperience(300);
        Assert.Equal(3, player.Level);
        Assert.Equal(stats, player.Stats); // Immutable
        Assert.Equal(120 + 40, player.MaxHp);
        Assert.Equal(16 + 6, player.Attack);
        Assert.Equal(11 + 4, player.Defense);
        Assert.Equal(44.0 + 10.0, player.CarryCapacity);
        Assert.Equal(54.0, player.PersonalInventory.Rules.MaxWeight);
        Assert.Equal(175, player.TotalMaxHp);
        Assert.Equal(175, player.CurrentHp);
        Assert.Equal(27, player.TotalAttack);
        Assert.Equal(19, player.TotalDefense);
    }

    [Fact]
    public void GameEngine_StartNewGameAndHireMember_GenerateDeterministicStatsViaRng()
    {
        var engine1 = new GameEngine();
        engine1.StartNewGame(["Hero"], seed: 777, startInBase: true);
        engine1.Session.Party.Members[0].Gold = 200;
        Assert.True(engine1.HireMember("Recruit"));

        var engine2 = new GameEngine();
        engine2.StartNewGame(["Hero"], seed: 777, startInBase: true);
        engine2.Session.Party.Members[0].Gold = 200;
        Assert.True(engine2.HireMember("Recruit"));

        var hero1 = engine1.Session.Party.Members[0];
        var hero2 = engine2.Session.Party.Members[0];
        var rec1 = engine1.Session.ReserveMembers[0];
        var rec2 = engine2.Session.ReserveMembers[0];

        Assert.Equal(hero1.Stats, hero2.Stats);
        Assert.Equal(rec1.Stats, rec2.Stats);
        Assert.Equal(30, hero1.Stats.Total);
        Assert.Equal(30, rec1.Stats.Total);
        Assert.All(
            new[] { hero1.Stats.STR, hero1.Stats.DEX, hero1.Stats.INT, hero1.Stats.SEN, hero1.Stats.END, hero1.Stats.WIL },
            v => Assert.True(v >= 1));
    }

    // ══════════════════════════════════════════════
    //  AdventurerRole & RoleAptitude
    // ══════════════════════════════════════════════

    [Fact]
    public void AdventurerRole_HasExactlyTenRoles()
    {
        Assert.Equal(10, Enum.GetValues<AdventurerRole>().Length);
    }

    [Fact]
    public void RoleAptitude_ScoresAndRanking_MatchIssue16()
    {
        var s = new AdventurerStats
        {
            STR = 7,
            DEX = 5,
            INT = 3,
            SEN = 4,
            END = 8,
            WIL = 3,
        };
        var aptitude = new RoleAptitude(s);

        Assert.Equal(7 * 3 + 8 * 2, aptitude.GetScore(AdventurerRole.Vanguard));           // 37
        Assert.Equal(8 * 3 + 3 * 2 + 7, aptitude.GetScore(AdventurerRole.Tank));           // 37
        Assert.Equal(4 * 3 + 5 * 2, aptitude.GetScore(AdventurerRole.Scout));              // 22
        Assert.Equal(4 * 2 + 5 * 2 + 3, aptitude.GetScore(AdventurerRole.Archer));         // 21
        Assert.Equal(3 * 3 + 3 * 2, aptitude.GetScore(AdventurerRole.Mage));               // 15
        Assert.Equal(3 * 3 + 3 * 2, aptitude.GetScore(AdventurerRole.Cleric));             // 15
        Assert.Equal(7 * 3 + 8 * 2, aptitude.GetScore(AdventurerRole.Porter));             // 37
        Assert.Equal(5 * 3 + 3 * 2 + 3, aptitude.GetScore(AdventurerRole.Crafter));        // 24
        Assert.Equal(4 * 2 + 3 * 2 + 3 + 7, aptitude.GetScore(AdventurerRole.Commander));  // 24
        Assert.Equal(7 * 2 + 5 * 2 + 3, aptitude.GetScore(AdventurerRole.Engineer));       // 27

        // Vanguard and Porter share the exact formula per Issue #16
        Assert.Equal(aptitude.GetScore(AdventurerRole.Vanguard), aptitude.GetScore(AdventurerRole.Porter));

        var ranked = aptitude.Ranked().ToList();
        Assert.Equal(10, ranked.Count);
        for (int i = 1; i < ranked.Count; i++)
        {
            Assert.True(ranked[i - 1].Score >= ranked[i].Score);
        }

        var top3 = aptitude.TopRoles(3).ToList();
        Assert.Equal([AdventurerRole.Vanguard, AdventurerRole.Tank, AdventurerRole.Porter], top3);
    }

    [Fact]
    public void RoleAptitude_SpecializedStats_RecommendExpectedRoles()
    {
        var casterStats = new AdventurerStats { STR = 2, DEX = 3, INT = 9, SEN = 4, END = 3, WIL = 9 };
        var casterTop = new RoleAptitude(casterStats).TopRoles(2).ToList();
        Assert.Equal([AdventurerRole.Mage, AdventurerRole.Cleric], casterTop);

        var scoutStats = new AdventurerStats { STR = 3, DEX = 8, INT = 3, SEN = 9, END = 3, WIL = 4 };
        var scoutTop = new RoleAptitude(scoutStats).TopRoles(2).ToList();
        Assert.Equal([AdventurerRole.Scout, AdventurerRole.Archer], scoutTop);
    }

    // ══════════════════════════════════════════════
    //  GameEngine.AssignRole
    // ══════════════════════════════════════════════

    [Fact]
    public void AssignRole_InBase_UpdatesPartyAndReserve_AndGuardsInvalidStates()
    {
        var engine = new GameEngine();
        engine.StartNewGame(["Hero"], seed: 42, startInBase: true);
        var hero = engine.Session.Party.Members[0];
        hero.Gold = 200;
        Assert.True(engine.HireMember("Reserve"));
        var reserve = engine.Session.ReserveMembers[0];

        Assert.Null(hero.AssignedRole);
        Assert.Null(reserve.AssignedRole);

        Assert.True(engine.AssignRole(hero.Id, AdventurerRole.Tank));
        Assert.Equal(AdventurerRole.Tank, hero.AssignedRole);

        Assert.True(engine.AssignRole(reserve.Id, AdventurerRole.Crafter));
        Assert.Equal(AdventurerRole.Crafter, reserve.AssignedRole);

        Assert.True(engine.AssignRole(hero.Id, null));
        Assert.Null(hero.AssignedRole);

        Assert.False(engine.AssignRole(Guid.NewGuid(), AdventurerRole.Scout));

        engine.LaunchExpedition();
        Assert.Equal(GameState.InDungeon, engine.Session.CurrentStateId);
        Assert.False(engine.AssignRole(hero.Id, AdventurerRole.Vanguard));
        Assert.Null(hero.AssignedRole);
    }

    // ══════════════════════════════════════════════
    //  Save / Load Round-Trip & Legacy Compatibility
    // ══════════════════════════════════════════════

    [Fact]
    public void SaveAndLoad_JsonRoundTrip_PreservesStatsAndAssignedRolesForPartyAndReserve()
    {
        var engine = new GameEngine();
        engine.StartNewGame(["Hero", "Ally"], seed: 1234, startInBase: true);
        var hero = engine.Session.Party.Members[0];
        var ally = engine.Session.Party.Members[1];
        hero.Gold = 200;
        Assert.True(engine.HireMember("Porter"));
        var reserve = engine.Session.ReserveMembers[0];

        hero.Level = 3;
        Assert.True(engine.AssignRole(hero.Id, AdventurerRole.Commander));
        Assert.True(engine.AssignRole(reserve.Id, AdventurerRole.Porter));

        var save = engine.CreateSaveData();
        var json = JsonSerializer.Serialize(save);
        var deserialized = JsonSerializer.Deserialize<GameSaveData>(json)!;

        var loaded = new GameEngine();
        loaded.LoadSaveData(deserialized);

        var loadedHero = loaded.Session.Party.Members[0];
        var loadedAlly = loaded.Session.Party.Members[1];
        var loadedReserve = loaded.Session.ReserveMembers[0];

        Assert.Equal(hero.Stats, loadedHero.Stats);
        Assert.Equal(AdventurerRole.Commander, loadedHero.AssignedRole);
        Assert.Equal(hero.MaxHp, loadedHero.MaxHp);
        Assert.Equal(hero.Attack, loadedHero.Attack);
        Assert.Equal(hero.Defense, loadedHero.Defense);
        Assert.Equal(hero.CarryCapacity, loadedHero.CarryCapacity);

        Assert.Equal(ally.Stats, loadedAlly.Stats);
        Assert.Null(loadedAlly.AssignedRole);

        Assert.Equal(reserve.Stats, loadedReserve.Stats);
        Assert.Equal(AdventurerRole.Porter, loadedReserve.AssignedRole);
    }

    [Fact]
    public void LoadSaveData_LegacySaveWithoutStatsOrRole_DefaultsSafely()
    {
        var engine = new GameEngine();
        engine.StartNewGame(["LegacyHero"], seed: 99, startInBase: true);
        var save = engine.CreateSaveData();

        var legacyPlayer = save.SessionState.Players[0];
        legacyPlayer.Stats = null;
        legacyPlayer.AssignedRole = null;
        legacyPlayer.Traits = [];
        legacyPlayer.Proficiencies = [];
        legacyPlayer.Level = 2;
        legacyPlayer.CurrentHp = 85;

        var json = JsonSerializer.Serialize(save);
        var deserialized = JsonSerializer.Deserialize<GameSaveData>(json)!;

        var loaded = new GameEngine();
        loaded.LoadSaveData(deserialized);

        var player = loaded.Session.Party.Members[0];
        Assert.Equal(AdventurerStats.Default, player.Stats);
        Assert.Null(player.AssignedRole);
        Assert.Equal(2, player.Level);
        Assert.Equal(120, player.MaxHp);
        Assert.Equal(85, player.CurrentHp);
        Assert.Equal(13, player.Attack);
        Assert.Equal(9, player.Defense);
        Assert.Equal(40.0, player.CarryCapacity);
    }
}
