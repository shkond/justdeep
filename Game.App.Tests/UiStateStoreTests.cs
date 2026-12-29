using Game.App.Panels;
using Game.Core;
using Xunit;

namespace Game.App.Tests;

public class UiStateStoreTests
{
    [Fact]
    public void Initial_State_IsMainMenu()
    {
        var store = new UiStateStore();
        Assert.Equal(GameState.MainMenu, store.Current.Mode);
    }

    [Fact]
    public void Subscribe_ReceivesCurrentStateImmediately()
    {
        var store = new UiStateStore();
        UiState? received = null;

        store.Subscribe(s => received = s);

        Assert.NotNull(received);
        Assert.Equal(store.Current, received);
    }

    [Fact]
    public void Update_DifferentState_NotifiesSubscribers()
    {
        var store = new UiStateStore();
        int notifyCount = 0;
        UiState? lastState = null;

        store.Subscribe(s => { notifyCount++; lastState = s; });

        // notifyCount == 1 from initial subscription
        Assert.Equal(1, notifyCount);

        var newState = UiState.Initial with { Mode = GameState.InDungeon };
        store.Update(newState);

        Assert.Equal(2, notifyCount);
        Assert.Equal(GameState.InDungeon, lastState!.Mode);
    }

    [Fact]
    public void Update_SameState_DoesNotNotify()
    {
        var store = new UiStateStore();
        int notifyCount = 0;

        store.Subscribe(s => notifyCount++);
        Assert.Equal(1, notifyCount); // Initial

        // Update with identical state
        store.Update(UiState.Initial);

        Assert.Equal(1, notifyCount); // No additional notification
    }

    [Fact]
    public void Dispose_StopsNotifications()
    {
        var store = new UiStateStore();
        int notifyCount = 0;

        var sub = store.Subscribe(s => notifyCount++);
        Assert.Equal(1, notifyCount); // Initial

        sub.Dispose();

        store.Update(UiState.Initial with { Mode = GameState.InDungeon });
        Assert.Equal(1, notifyCount); // No further notification
    }

    [Fact]
    public void Multiple_Subscribers_AllNotified()
    {
        var store = new UiStateStore();
        int count1 = 0, count2 = 0;

        store.Subscribe(s => count1++);
        store.Subscribe(s => count2++);

        store.Update(UiState.Initial with { Mode = GameState.InDungeon });

        Assert.Equal(2, count1); // Initial + update
        Assert.Equal(2, count2);
    }

    [Fact]
    public void Update_Current_ReflectsNewState()
    {
        var store = new UiStateStore();
        var newState = UiState.Initial with
        {
            Players =
            [
                new PlayerSnapshot(
                    PlayerId: Guid.NewGuid(),
                    Name: "テスト",
                    Level: 1,
                    CurrentHp: 100,
                    MaxHp: 100,
                    Attack: 10,
                    Defense: 5,
                    Experience: 0,
                    Gold: 0)
            ]
        };

        store.Update(newState);

        Assert.Single(store.Current.Players);
        Assert.Equal("テスト", store.Current.Players[0].Name);
    }

    [Fact]
    public void Update_DistinctArraysWithSameContents_DoesNotNotify()
    {
        var store = new UiStateStore();
        var playerId = Guid.NewGuid();
        var player = new PlayerSnapshot(playerId, "Hero", 1, 100, 100, 10, 5, 0, 50);

        store.Update(UiState.Initial with
        {
            Mode = GameState.InDungeon,
            Players = new[] { player },
            GameLog = new[] { "start" }
        });

        int notifyCount = 0;
        store.Subscribe(_ => notifyCount++);
        Assert.Equal(1, notifyCount);

        store.Update(UiState.Initial with
        {
            Mode = GameState.InDungeon,
            Players = new[] { player with { } },
            GameLog = new[] { "start" }
        });

        Assert.Equal(1, notifyCount);
    }

    [Fact]
    public void Update_AppendedLogEntryInNewSnapshot_Notifies()
    {
        var store = new UiStateStore();
        store.Update(UiState.Initial with { GameLog = new[] { "line1" } });

        int notifyCount = 0;
        store.Subscribe(_ => notifyCount++);
        Assert.Equal(1, notifyCount);

        store.Update(UiState.Initial with { GameLog = new[] { "line1", "line2" } });

        Assert.Equal(2, notifyCount);
        Assert.Equal(2, store.Current.GameLog.Count);
    }

    [Fact]
    public void Update_PlayerSnapshotWithDistinctRoleAptitudesArrays_SameContents_DoesNotNotify()
    {
        var store = new UiStateStore();
        var playerId = Guid.NewGuid();
        var stats = new AdventurerStatsSnapshot(7, 5, 4, 4, 6, 4);
        var player1 = new PlayerSnapshot(
            playerId, "Hero", 1, 110, 110, 14, 9, 0, 50,
            Stats: stats,
            CarryCapacity: 41.0,
            AssignedRole: Game.Core.Adventurers.AdventurerRole.Vanguard,
            AssignedRoleName: "前衛",
            RecommendedRolesSummary: "前衛(33) / 荷物持ち(33) / 盾(33)",
            RoleAptitudes:
            [
                new RoleAptitudeSnapshot(Game.Core.Adventurers.AdventurerRole.Vanguard, "前衛", 33),
                new RoleAptitudeSnapshot(Game.Core.Adventurers.AdventurerRole.Porter, "荷物持ち", 33),
            ]);

        store.Update(UiState.Initial with
        {
            Mode = GameState.InBase,
            Players = new[] { player1 }
        });

        int notifyCount = 0;
        store.Subscribe(_ => notifyCount++);
        Assert.Equal(1, notifyCount);

        var player2 = player1 with
        {
            RoleAptitudes = new[]
            {
                new RoleAptitudeSnapshot(Game.Core.Adventurers.AdventurerRole.Vanguard, "前衛", 33),
                new RoleAptitudeSnapshot(Game.Core.Adventurers.AdventurerRole.Porter, "荷物持ち", 33),
            }
        };

        store.Update(UiState.Initial with
        {
            Mode = GameState.InBase,
            Players = new[] { player2 }
        });

        Assert.Equal(1, notifyCount);
    }

    [Fact]
    public void Update_PlayerSnapshotTraitsAndProficiencies_DeduplicatesEqualAndNotifiesOnChange()
    {
        var store = new UiStateStore();
        var playerId = Guid.NewGuid();
        var player1 = new PlayerSnapshot(
            playerId, "Hero", 1, 100, 100, 10, 7, 0, 50,
            Traits: [new TraitSnapshot(Game.Core.Adventurers.TraitType.PackMule, "力持ち", "最大運搬量が10kg増加する。")],
            TraitsSummary: "力持ち",
            Proficiencies:
            [
                new ProficiencySnapshot(Game.Core.Adventurers.ProficiencyKind.MeleeCombat, "近接戦闘", 0, 4, 20),
            ],
            ProficienciesSummary: "近接戦闘 Lv.0(4/20)");

        store.Update(UiState.Initial with
        {
            Mode = GameState.InBase,
            Players = [player1],
        });

        int notifyCount = 0;
        store.Subscribe(_ => notifyCount++);
        Assert.Equal(1, notifyCount);

        // Distinct arrays with identical contents must not notify
        var equalClone = player1 with
        {
            Traits = new[] { new TraitSnapshot(Game.Core.Adventurers.TraitType.PackMule, "力持ち", "最大運搬量が10kg増加する。") },
            Proficiencies = new[]
            {
                new ProficiencySnapshot(Game.Core.Adventurers.ProficiencyKind.MeleeCombat, "近接戦闘", 0, 4, 20),
            },
        };
        store.Update(UiState.Initial with
        {
            Mode = GameState.InBase,
            Players = [equalClone],
        });
        Assert.Equal(1, notifyCount);

        // Changed proficiency XP/level must notify
        var xpChanged = player1 with
        {
            Proficiencies = new[]
            {
                new ProficiencySnapshot(Game.Core.Adventurers.ProficiencyKind.MeleeCombat, "近接戦闘", 1, 0, 20),
            },
            ProficienciesSummary = "近接戦闘 Lv.1(0/20)",
        };
        store.Update(UiState.Initial with
        {
            Mode = GameState.InBase,
            Players = [xpChanged],
        });
        Assert.Equal(2, notifyCount);

        // Changed trait must notify
        var traitChanged = xpChanged with
        {
            Traits = new[] { new TraitSnapshot(Game.Core.Adventurers.TraitType.Brawler, "剛腕", "近接攻撃のダメージが10%増加する。") },
            TraitsSummary = "剛腕",
        };
        store.Update(UiState.Initial with
        {
            Mode = GameState.InBase,
            Players = [traitChanged],
        });
        Assert.Equal(3, notifyCount);
    }

    [Fact]
    public void Update_Phase2Step3Fields_DeduplicatesEqualAndNotifiesOnChange()
    {
        var store = new UiStateStore();
        var playerId = Guid.NewGuid();
        var player = new PlayerSnapshot(
            playerId, "Hero", 1, 100, 100, 10, 7, 0, 50,
            EquippedShield: "鉄の盾",
            EquippedLegs: "韋駄天のブーツ",
            EffectiveStats: new AdventurerStatsSnapshot(6, 7, 5, 6, 6, 5));

        var baseState = UiState.Initial with
        {
            Mode = GameState.InBase,
            Players = [player],
            ActiveCrafterSummary = "加工担当: Hero",
            MaterialQualitySummary = "鉄鉱石の品質内訳: 普通x3",
        };
        store.Update(baseState);

        int notifyCount = 0;
        store.Subscribe(_ => notifyCount++);
        Assert.Equal(1, notifyCount);

        // Identical clone must not notify
        store.Update(baseState with
        {
            Players = [player with { EffectiveStats = new AdventurerStatsSnapshot(6, 7, 5, 6, 6, 5) }],
        });
        Assert.Equal(1, notifyCount);

        // Shield change must notify
        store.Update(baseState with { Players = [player with { EquippedShield = "[逸品]鉄の盾" }] });
        Assert.Equal(2, notifyCount);

        // Legs change must notify
        store.Update(baseState with { Players = [player with { EquippedLegs = "[上質]韋駄天のブーツ" }] });
        Assert.Equal(3, notifyCount);

        // EffectiveStats change must notify
        store.Update(baseState with { Players = [player with { EffectiveStats = new AdventurerStatsSnapshot(7, 7, 5, 6, 6, 5) }] });
        Assert.Equal(4, notifyCount);

        // ActiveCrafterSummary change must notify
        store.Update(baseState with { ActiveCrafterSummary = "加工担当: Smith" });
        Assert.Equal(5, notifyCount);

        // MaterialQualitySummary change must notify
        store.Update(baseState with { MaterialQualitySummary = "鉄鉱石の品質内訳: 逸品x1" });
        Assert.Equal(6, notifyCount);
    }
}
