using Game.Core;
using Game.Core.Save;
using Game.Core.States;
using Xunit;

namespace Game.Core.Tests;

public class AutomationRuleTests
{
    private static Player Leader(GameEngine engine) => engine.Session.Party.Members[0];

    private static GameEngine CreateStartedEngine(ulong seed = 42, params string[] names)
    {
        var engine = new GameEngine();
        engine.StartNewGame(names.Length > 0 ? names : ["Hero"], seed: seed);
        return engine;
    }

    [Fact]
    public void AutomationDefaults_MatchExpectedValues()
    {
        var data = new AutomationStateData();

        Assert.Equal(0.3, data.RetreatHpThreshold);
        Assert.True(data.AutoReturnEnabled);
        Assert.True(data.AutoReexpeditionEnabled);
        Assert.Empty(data.TaskQueue);
    }

    [Fact]
    public void SetRetreatHpThreshold_ClampsToUnitInterval()
    {
        var engine = CreateStartedEngine();

        engine.SetRetreatHpThreshold(-0.5);
        Assert.Equal(0.0, engine.Automation.RetreatHpThreshold);

        engine.SetRetreatHpThreshold(1.5);
        Assert.Equal(1.0, engine.Automation.RetreatHpThreshold);

        engine.UpdateAutomation(2.0, autoReturnEnabled: false, autoReexpeditionEnabled: false);
        Assert.Equal(1.0, engine.Automation.RetreatHpThreshold);
        Assert.False(engine.Automation.AutoReturnEnabled);
        Assert.False(engine.Automation.AutoReexpeditionEnabled);
    }

    [Theory]
    [InlineData(0.6, 55, true)]
    [InlineData(0.6, 60, true)]
    [InlineData(0.6, 65, false)]
    [InlineData(0.1, 25, false)]
    [InlineData(0.1, 10, true)]
    [InlineData(0.0, 1, false)]
    public void ShouldRetreat_RespectsCustomThreshold(double threshold, int currentHp, bool expected)
    {
        var engine = CreateStartedEngine();
        Leader(engine).MaxHp = 100;
        Leader(engine).CurrentHp = currentHp;
        engine.SetRetreatHpThreshold(threshold);

        Assert.Equal(expected, engine.ShouldRetreat());
    }

    [Fact]
    public void ShouldRetreat_WhenAutoReturnDisabled_ReturnsFalseEvenAtLowHp()
    {
        var engine = CreateStartedEngine();
        Leader(engine).CurrentHp = 1;
        engine.SetRetreatHpThreshold(1.0);
        engine.SetAutoReturnEnabled(false);

        Assert.False(engine.ShouldRetreat());
    }

    [Fact]
    public void ShouldRetreat_MultiParty_ChecksAliveMembersOnly()
    {
        var engine = CreateStartedEngine(names: ["Hero", "Mage"]);
        engine.SetRetreatHpThreshold(0.5);

        var hero = engine.Session.Party.Members[0];
        var mage = engine.Session.Party.Members[1];
        hero.MaxHp = 100;
        hero.CurrentHp = 80;
        mage.MaxHp = 100;
        mage.CurrentHp = 0; // Downed member should not trigger retreat

        Assert.False(engine.ShouldRetreat());

        mage.CurrentHp = 50; // Alive and at 50% threshold
        Assert.True(engine.ShouldRetreat());
    }

    [Fact]
    public void InCombat_AfterVictory_RespectsCustomThreshold()
    {
        var engine = CreateStartedEngine();
        engine.SetRetreatHpThreshold(0.6);

        var weakEnemy = new Enemy("スライム", 1, 1, 0, 10, 5);
        engine.Session.CurrentEnemy = weakEnemy;
        engine.TransitionTo(new InCombatMode());

        Leader(engine).MaxHp = 100;
        Leader(engine).CurrentHp = 50; // Above default 30%, below custom 60%

        engine.Tick(1.0);

        Assert.Equal(GameState.Returning, engine.Session.CurrentStateId);
        Assert.IsType<ReturningMode>(engine.CurrentMode);
    }

    [Fact]
    public void InCombat_AfterVictory_WhenAutoReturnDisabled_ContinuesExploring()
    {
        var engine = CreateStartedEngine();
        engine.SetAutoReturnEnabled(false);

        var weakEnemy = new Enemy("スライム", 1, 1, 0, 10, 5);
        engine.Session.CurrentEnemy = weakEnemy;
        engine.TransitionTo(new InCombatMode());

        Leader(engine).MaxHp = 100;
        Leader(engine).CurrentHp = 10;

        engine.Tick(1.0);

        Assert.Equal(GameState.InDungeon, engine.Session.CurrentStateId);
        Assert.IsType<InDungeonMode>(engine.CurrentMode);
    }

    [Fact]
    public void InCombat_MidCombat_WhenAutoReturnDisabled_DoesNotFlee()
    {
        var engine = CreateStartedEngine();
        engine.SetAutoReturnEnabled(false);

        var enemy = new Enemy("ゴブリン", 999, 10, 0, 10, 5);
        engine.Session.CurrentEnemy = enemy;
        engine.TransitionTo(new InCombatMode());

        Leader(engine).MaxHp = 100;
        Leader(engine).CurrentHp = 20;

        engine.Tick(1.0);

        Assert.Equal(GameState.InCombat, engine.Session.CurrentStateId);
        Assert.IsType<InCombatMode>(engine.CurrentMode);
    }

    [Fact]
    public void InCombat_MidCombat_WhenAutoReturnEnabled_FleesAtThreshold()
    {
        var engine = CreateStartedEngine();
        engine.SetAutoReturnEnabled(true);
        engine.SetRetreatHpThreshold(0.8);

        var enemy = new Enemy("ゴブリン", 999, 10, 0, 10, 5);
        engine.Session.CurrentEnemy = enemy;
        engine.TransitionTo(new InCombatMode());

        Leader(engine).MaxHp = 100;
        Leader(engine).CurrentHp = 75;

        engine.Tick(1.0);

        Assert.Equal(GameState.Returning, engine.Session.CurrentStateId);
        Assert.IsType<ReturningMode>(engine.CurrentMode);
    }

    [Fact]
    public void InDungeon_RespectsCustomThresholdAndAutoReturnToggle()
    {
        // Find a deterministic seed whose first room is non-combat (roll >= 50)
        ulong nonCombatSeed = 0;
        for (ulong s = 1; s < 100; s++)
        {
            var probe = new XoshiroRng(s);
            if (probe.Next(100) >= 50)
            {
                nonCombatSeed = s;
                break;
            }
        }
        Assert.NotEqual(0UL, nonCombatSeed);

        var retreatEngine = CreateStartedEngine(seed: nonCombatSeed);
        retreatEngine.SetRetreatHpThreshold(0.8);
        Leader(retreatEngine).MaxHp = 100;
        Leader(retreatEngine).CurrentHp = 70;
        retreatEngine.Tick(1.0);

        Assert.Equal(GameState.Returning, retreatEngine.Session.CurrentStateId);

        var stayEngine = CreateStartedEngine(seed: nonCombatSeed);
        stayEngine.SetRetreatHpThreshold(0.8);
        stayEngine.SetAutoReturnEnabled(false);
        Leader(stayEngine).MaxHp = 100;
        Leader(stayEngine).CurrentHp = 70;
        stayEngine.Tick(1.0);

        Assert.Equal(GameState.InDungeon, stayEngine.Session.CurrentStateId);
    }

    [Fact]
    public void InBaseMode_WhenAutoReexpeditionDisabled_StaysAtBaseUntilManualLaunch()
    {
        var engine = CreateStartedEngine();
        engine.SetAutoReexpeditionEnabled(false);
        Leader(engine).MaxHp = 100;
        Leader(engine).CurrentHp = 90;
        engine.TransitionTo(new InBaseMode());

        for (int i = 0; i < 10; i++)
        {
            engine.Tick(0.5);
        }

        Assert.Equal(100, Leader(engine).CurrentHp);
        Assert.Equal(GameState.InBase, engine.Session.CurrentStateId);
        Assert.IsType<InBaseMode>(engine.CurrentMode);

        engine.LaunchExpedition();

        Assert.Equal(GameState.InDungeon, engine.Session.CurrentStateId);
        Assert.IsType<InDungeonMode>(engine.CurrentMode);
    }
}
