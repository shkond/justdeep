using Game.App.Panels;
using Game.Core;
using Game.Core.Adventurers;
using Game.Core.Base;
using Game.Core.Crafting;
using Game.Core.Items;
using Xunit;

namespace Game.App.Tests;

/// <summary>
/// Stub IGameCommands for panel VM tests — records calls for verification.
/// </summary>
public class StubGameCommands : IGameCommands
{
    public int StartGameCallCount { get; private set; }
    public int UsePotionCallCount { get; private set; }
    public int LaunchExpeditionCallCount { get; private set; }
    public int RetreatCallCount { get; private set; }
    public int SaveGameCallCount { get; private set; }
    public int LoadGameCallCount { get; private set; }
    public List<Guid> UsePotionTargets { get; } = [];
    public List<(Guid PlayerId, string DefId)> EquipCalls { get; } = [];
    public List<(Guid PlayerId, EquipmentSlot Slot)> UnequipCalls { get; } = [];
    public List<(string DefId, int Quantity)> BuyCalls { get; } = [];
    public int LeaveShopCallCount { get; private set; }
    public List<string> CraftCalls { get; } = [];
    public List<(string RecipeId, CraftingPolicy Policy)> CraftPolicyCalls { get; } = [];
    public List<(Guid PlayerId, EquipmentSlot Slot)> EnhanceCalls { get; } = [];
    public List<string> HireCalls { get; } = [];
    public List<Guid> AddToPartyCalls { get; } = [];
    public List<Guid> RemoveFromPartyCalls { get; } = [];
    public List<(Guid PartyId, Guid ReserveId)> SwapCalls { get; } = [];
    public List<(Guid PlayerId, AdventurerRole? Role)> AssignRoleCalls { get; } = [];
    public List<FacilityType> UpgradeFacilityCalls { get; } = [];
    public List<bool> AutoRelaunchCalls { get; } = [];
    public List<double> RetreatThresholdCalls { get; } = [];
    public List<bool> AutoReturnCalls { get; } = [];
    public List<bool> AutoReexpeditionCalls { get; } = [];

    public void StartGame() => StartGameCallCount++;
    public void UsePotion(Guid playerId)
    {
        UsePotionCallCount++;
        UsePotionTargets.Add(playerId);
    }

    public void LaunchExpedition() => LaunchExpeditionCallCount++;
    public void Retreat() => RetreatCallCount++;
    public void EquipItem(Guid playerId, string definitionId) => EquipCalls.Add((playerId, definitionId));
    public void UnequipItem(Guid playerId, EquipmentSlot slot) => UnequipCalls.Add((playerId, slot));
    public void BuyShopItem(string definitionId, int quantity = 1) => BuyCalls.Add((definitionId, quantity));
    public void LeaveShop() => LeaveShopCallCount++;
    public void CraftItem(string recipeId, CraftingPolicy policy = CraftingPolicy.Standard)
    {
        CraftCalls.Add(recipeId);
        CraftPolicyCalls.Add((recipeId, policy));
    }
    public void EnhanceEquippedItem(Guid playerId, EquipmentSlot slot) => EnhanceCalls.Add((playerId, slot));
    public void HireMember(string name) => HireCalls.Add(name);
    public void AddToParty(Guid reservePlayerId) => AddToPartyCalls.Add(reservePlayerId);
    public void RemoveFromParty(Guid partyPlayerId) => RemoveFromPartyCalls.Add(partyPlayerId);
    public void SwapPartyMember(Guid partyPlayerId, Guid reservePlayerId) => SwapCalls.Add((partyPlayerId, reservePlayerId));
    public void AssignRole(Guid playerId, AdventurerRole? role) => AssignRoleCalls.Add((playerId, role));
    public void UpgradeFacility(FacilityType facilityType) => UpgradeFacilityCalls.Add(facilityType);
    public void SetAutoRelaunchInBase(bool enabled) => AutoRelaunchCalls.Add(enabled);
    public void SaveGame() => SaveGameCallCount++;
    public void LoadGame() => LoadGameCallCount++;
    public void SetRetreatHpThreshold(double threshold) => RetreatThresholdCalls.Add(threshold);
    public void SetAutoReturnEnabled(bool enabled) => AutoReturnCalls.Add(enabled);
    public void SetAutoReexpeditionEnabled(bool enabled) => AutoReexpeditionCalls.Add(enabled);
}

public class PanelViewModelTests
{
    private static PlayerSnapshot MakePlayer(
        string name = "Hero",
        int level = 1,
        int currentHp = 100,
        int maxHp = 100,
        int attack = 10,
        int defense = 5,
        int experience = 0,
        int gold = 0) =>
        new(
            PlayerId: Guid.NewGuid(),
            Name: name,
            Level: level,
            CurrentHp: currentHp,
            MaxHp: maxHp,
            Attack: attack,
            Defense: defense,
            Experience: experience,
            Gold: gold);

    private static UiState MakeState(GameState mode, string playerName = "Hero") =>
        UiState.Initial with { Mode = mode, Players = [MakePlayer(name: playerName)] };

    // ══════════════════════════════════════════════
    //  MainMenuPanelViewModel
    // ══════════════════════════════════════════════

    [Theory]
    [InlineData(GameState.MainMenu, true)]
    [InlineData(GameState.GameOver, true)]
    [InlineData(GameState.InDungeon, false)]
    [InlineData(GameState.InCombat, false)]
    [InlineData(GameState.InBase, false)]
    [InlineData(GameState.Returning, false)]
    public void MainMenu_VisibilityByMode(GameState mode, bool expected)
    {
        var store = new UiStateStore();
        var vm = new MainMenuPanelViewModel(store, new StubGameCommands());

        store.Update(MakeState(mode));

        Assert.Equal(expected, vm.IsVisible);
    }

    [Fact]
    public void MainMenu_StartGame_InvokesCommand()
    {
        var store = new UiStateStore();
        var commands = new StubGameCommands();
        var vm = new MainMenuPanelViewModel(store, commands);

        vm.StartGameCommand.Execute(null);

        Assert.Equal(1, commands.StartGameCallCount);
    }

    // ══════════════════════════════════════════════
    //  PlayerInfoPanelViewModel
    // ══════════════════════════════════════════════

    [Theory]
    [InlineData(GameState.MainMenu, false)]
    [InlineData(GameState.GameOver, false)]
    [InlineData(GameState.InDungeon, true)]
    [InlineData(GameState.InCombat, true)]
    [InlineData(GameState.InBase, true)]
    [InlineData(GameState.Returning, true)]
    public void PlayerInfo_VisibilityByMode(GameState mode, bool expected)
    {
        var store = new UiStateStore();
        var vm = new PlayerInfoPanelViewModel(store, new StubGameCommands());

        store.Update(MakeState(mode));

        Assert.Equal(expected, vm.IsVisible);
    }

    [Fact]
    public void PlayerInfo_ShowsStats()
    {
        var store = new UiStateStore();
        var vm = new PlayerInfoPanelViewModel(store, new StubGameCommands());

        store.Update(UiState.Initial with
        {
            Mode = GameState.InDungeon,
            Players =
            [
                MakePlayer(
                    name: "テスト勇者",
                    level: 5,
                    currentHp: 80,
                    maxHp: 100,
                    attack: 20,
                    defense: 10,
                    experience: 250,
                    gold: 500)
            ]
        });

        Assert.Contains("テスト勇者", vm.PlayerStats);
        Assert.Contains("レベル: 5", vm.PlayerStats);
        Assert.Contains("HP: 80/100", vm.PlayerStats);
        Assert.Contains("攻撃力: 20", vm.PlayerStats);
        Assert.Contains("防御力: 10", vm.PlayerStats);
        Assert.Contains("ゴールド: 500", vm.PlayerStats);
    }

    [Fact]
    public void PlayerInfo_ShowsDungeonLocation()
    {
        var store = new UiStateStore();
        var vm = new PlayerInfoPanelViewModel(store, new StubGameCommands());

        store.Update(UiState.Initial with
        {
            Mode = GameState.InDungeon,
            CurrentFloor = 3,
            RoomsExplored = 2,
            Players = [MakePlayer(name: "Hero")]
        });

        Assert.Contains("ダンジョン 3階", vm.GameStatus);
        Assert.Contains("2/5", vm.GameStatus);
    }

    [Fact]
    public void PlayerInfo_ShowsBaseLocation()
    {
        var store = new UiStateStore();
        var vm = new PlayerInfoPanelViewModel(store, new StubGameCommands());

        store.Update(MakeState(GameState.InBase));

        Assert.Contains("拠点", vm.GameStatus);
    }

    // ══════════════════════════════════════════════
    //  CombatPanelViewModel
    // ══════════════════════════════════════════════

    [Theory]
    [InlineData(GameState.InCombat, true)]
    [InlineData(GameState.InDungeon, false)]
    [InlineData(GameState.MainMenu, false)]
    [InlineData(GameState.InBase, false)]
    public void Combat_VisibilityByMode(GameState mode, bool expected)
    {
        var store = new UiStateStore();
        var vm = new CombatPanelViewModel(store, new StubGameCommands());

        store.Update(MakeState(mode));

        Assert.Equal(expected, vm.IsVisible);
    }

    [Fact]
    public void Combat_ShowsEnemyInfo()
    {
        var store = new UiStateStore();
        var vm = new CombatPanelViewModel(store, new StubGameCommands());

        store.Update(UiState.Initial with
        {
            Mode = GameState.InCombat,
            EnemyName = "ゴブリン",
            EnemyCurrentHp = 30,
            EnemyMaxHp = 50,
            EnemyAttack = 12,
            EnemyDefense = 5,
            Players = [MakePlayer(name: "Hero")]
        });

        Assert.Contains("ゴブリン", vm.EnemyInfo);
        Assert.Contains("HP: 30/50", vm.EnemyInfo);
        Assert.Contains("攻撃力: 12", vm.EnemyInfo);
        Assert.Contains("防御力: 5", vm.EnemyInfo);
    }

    [Fact]
    public void Combat_NoEnemy_EmptyInfo()
    {
        var store = new UiStateStore();
        var vm = new CombatPanelViewModel(store, new StubGameCommands());

        store.Update(MakeState(GameState.InCombat));

        Assert.Equal("", vm.EnemyInfo);
    }

    // ══════════════════════════════════════════════
    //  BasePanelViewModel
    // ══════════════════════════════════════════════

    [Theory]
    [InlineData(GameState.InBase, true)]
    [InlineData(GameState.InDungeon, false)]
    [InlineData(GameState.MainMenu, false)]
    public void Base_VisibilityByMode(GameState mode, bool expected)
    {
        var store = new UiStateStore();
        var vm = new BasePanelViewModel(store, new StubGameCommands());

        store.Update(MakeState(mode));

        Assert.Equal(expected, vm.IsVisible);
    }

    [Fact]
    public void Base_RecoveryInProgress()
    {
        var store = new UiStateStore();
        var vm = new BasePanelViewModel(store, new StubGameCommands());

        store.Update(UiState.Initial with
        {
            Mode = GameState.InBase,
            Players = [MakePlayer(name: "Hero", currentHp: 50, maxHp: 100)]
        });

        Assert.Contains("休息中", vm.BaseStatusText);
        Assert.Contains("50/100", vm.BaseStatusText);
        Assert.False(vm.CanLaunchExpedition);
        Assert.Equal(50.0, vm.HpPercent);
    }

    [Fact]
    public void Base_FullRecovery()
    {
        var store = new UiStateStore();
        var vm = new BasePanelViewModel(store, new StubGameCommands());

        store.Update(UiState.Initial with
        {
            Mode = GameState.InBase,
            Players = [MakePlayer(name: "Hero", currentHp: 100, maxHp: 100)]
        });

        Assert.Contains("HP全回復", vm.BaseStatusText);
        Assert.True(vm.CanLaunchExpedition);
        Assert.Equal(100.0, vm.HpPercent);
    }

    // ══════════════════════════════════════════════
    //  GameLogPanelViewModel
    // ══════════════════════════════════════════════

    [Fact]
    public void GameLog_ShowsLatest15()
    {
        var store = new UiStateStore();
        var vm = new GameLogPanelViewModel(store, new StubGameCommands());

        var log = new List<string>();
        for (int i = 1; i <= 20; i++)
            log.Add($"Entry {i}");

        store.Update(UiState.Initial with { GameLog = log, Players = [MakePlayer(name: "Hero")] });

        // Should show entries 6-20 (last 15)
        Assert.DoesNotContain("Entry 5", vm.ActionLog);
        Assert.Contains("Entry 6", vm.ActionLog);
        Assert.Contains("Entry 20", vm.ActionLog);
    }

    [Fact]
    public void GameLog_EmptyLog_EmptyOutput()
    {
        var store = new UiStateStore();
        var vm = new GameLogPanelViewModel(store, new StubGameCommands());

        // Initial state has empty log
        Assert.Equal("", vm.ActionLog);
    }

    // ══════════════════════════════════════════════
    //  ShopPanelViewModel & ExpeditionPanelViewModel
    // ══════════════════════════════════════════════

    [Theory]
    [InlineData(GameState.Shopping, true)]
    [InlineData(GameState.InDungeon, false)]
    [InlineData(GameState.InBase, false)]
    public void Shop_VisibilityByMode(GameState mode, bool expected)
    {
        var store = new UiStateStore();
        var vm = new ShopPanelViewModel(store, new StubGameCommands());

        store.Update(MakeState(mode));

        Assert.Equal(expected, vm.IsVisible);
    }

    [Theory]
    [InlineData(GameState.MainMenu, false)]
    [InlineData(GameState.InBase, false)]
    [InlineData(GameState.InDungeon, true)]
    [InlineData(GameState.InCombat, false)]
    [InlineData(GameState.Returning, true)]
    [InlineData(GameState.GameOver, false)]
    public void Expedition_VisibilityByMode(GameState mode, bool expected)
    {
        var store = new UiStateStore();
        var vm = new ExpeditionPanelViewModel(store, new StubGameCommands());

        store.Update(MakeState(mode));

        Assert.Equal(expected, vm.IsVisible);
    }

    [Fact]
    public void Shop_BuyAndLeave_InvokeCommands()
    {
        var store = new UiStateStore();
        var commands = new StubGameCommands();
        var vm = new ShopPanelViewModel(store, commands);

        store.Update(UiState.Initial with
        {
            Mode = GameState.Shopping,
            Players = [MakePlayer(gold: 100)],
            PartyTotalGold = 100,
            ShopItems =
            [
                new ShopItemSnapshot("healing_potion", "回復ポーション", "HP50回復", 30, 5, CanBuy: true),
                new ShopItemSnapshot("iron_sword", "鉄の剣", "標準的な剣", 120, 1, CanBuy: false)
            ]
        });

        Assert.Equal(2, vm.Items.Count);
        Assert.Contains("100G", vm.GoldText);

        vm.Items[0].BuyCommand.Execute(null);
        Assert.Single(commands.BuyCalls);
        Assert.Equal(("healing_potion", 1), commands.BuyCalls[0]);
        Assert.False(vm.Items[1].BuyCommand.CanExecute(null));

        vm.LeaveShopCommand.Execute(null);
        Assert.Equal(1, commands.LeaveShopCallCount);
    }

    [Fact]
    public void Expedition_InDungeon_ShowsProgressAndAllowsRetreat()
    {
        var store = new UiStateStore();
        var commands = new StubGameCommands();
        var vm = new ExpeditionPanelViewModel(store, commands);

        store.Update(UiState.Initial with
        {
            Mode = GameState.InDungeon,
            CurrentFloor = 2,
            RoomsExplored = 3,
            PartyCarriedWeight = 12.5,
            PartyCarryCapacity = 50.0,
            CarriedItemsSummary = "鉄鉱石 x2",
            Players = [MakePlayer()]
        });

        Assert.Contains("遠征中", vm.HeaderText);
        Assert.Contains("第2階", vm.ExpeditionStatusText);
        Assert.Contains("3/5", vm.ExpeditionStatusText);
        Assert.Contains("12.5/50.0", vm.ExpeditionStatusText);
        Assert.Contains("鉄鉱石 x2", vm.CarriedLootText);
        Assert.True(vm.CanRetreat);

        vm.RetreatCommand.Execute(null);
        Assert.Equal(1, commands.RetreatCallCount);
    }

    [Fact]
    public void Expedition_Returning_ShowsRemainingTimeAndDisablesRetreat()
    {
        var store = new UiStateStore();
        var vm = new ExpeditionPanelViewModel(store, new StubGameCommands());

        store.Update(UiState.Initial with
        {
            Mode = GameState.Returning,
            CurrentFloor = 2,
            ReturnRemainingTime = 3.5,
            CarriedItemsSummary = "鉄鉱石 x2",
            Players = [MakePlayer()]
        });

        Assert.Contains("帰還中", vm.HeaderText);
        Assert.Contains("3.5 秒", vm.ExpeditionStatusText);
        Assert.False(vm.CanRetreat);
    }

    [Fact]
    public void Combat_RetreatCommand_InvokesRetreat()
    {
        var store = new UiStateStore();
        var commands = new StubGameCommands();
        var vm = new CombatPanelViewModel(store, commands);

        vm.RetreatCommand.Execute(null);

        Assert.Equal(1, commands.RetreatCallCount);
    }

    // ══════════════════════════════════════════════
    //  BasePanelViewModel preparation commands
    // ══════════════════════════════════════════════

    [Fact]
    public void Base_PreparationCommands_RouteThroughIGameCommands()
    {
        var store = new UiStateStore();
        var commands = new StubGameCommands();
        var vm = new BasePanelViewModel(store, commands);

        var leader = MakePlayer(name: "Hero", currentHp: 60, maxHp: 100, gold: 200) with
        {
            EquippedWeapon = "鉄の剣",
            WeaponUpgradeLevel = 0
        };
        var reserve = MakePlayer(name: "Mage", currentHp: 100, maxHp: 100, gold: 0);

        store.Update(UiState.Initial with
        {
            Mode = GameState.InBase,
            Players = [leader],
            ReservePlayers = [reserve],
            AvailableItems =
            [
                new InventoryItemSnapshot("iron_sword", "鉄の剣", ItemCategory.Equipment, 1, 0, EquipmentSlot.Weapon)
            ],
            CraftingRecipes =
            [
                new CraftingRecipeSnapshot("craft_healing_potion", "回復ポーション調合", "回復ポーションx1", "鉄鉱石x1, 10G", CanCraft: true)
            ],
            Facilities =
            [
                new FacilitySnapshot(FacilityType.Infirmary, "医務室", 0, 5, "拠点回復 +0/tick", "鉄鉱石x2, 50G", CanUpgrade: true)
            ],
            PartyTotalGold = 200,
            PotionCount = 2,
            IronOreCount = 5,
            AutoRelaunchInBase = true
        });

        Assert.True(vm.CanUsePotion);
        vm.UsePotionCommand.Execute(null);
        Assert.Equal([leader.PlayerId], commands.UsePotionTargets);

        Assert.Single(vm.EquippableItems);
        vm.EquippableItems[0].EquipCommand.Execute(null);
        Assert.Equal([(leader.PlayerId, "iron_sword")], commands.EquipCalls);

        Assert.True(vm.CanUnequipWeapon);
        vm.UnequipWeaponCommand.Execute(null);
        Assert.Equal([(leader.PlayerId, EquipmentSlot.Weapon)], commands.UnequipCalls);

        Assert.True(vm.CanEnhanceWeapon);
        vm.EnhanceWeaponCommand.Execute(null);
        Assert.Equal([(leader.PlayerId, EquipmentSlot.Weapon)], commands.EnhanceCalls);

        Assert.Single(vm.Recipes);
        vm.Recipes[0].CraftCommand.Execute(null);
        Assert.Equal(["craft_healing_potion"], commands.CraftCalls);

        vm.NewMemberName = "Knight";
        Assert.True(vm.CanHireMember);
        vm.HireMemberCommand.Execute(null);
        Assert.Equal(["Knight"], commands.HireCalls);

        Assert.Single(vm.ReserveMembers);
        vm.ReserveMembers[0].AddCommand.Execute(null);
        Assert.Equal([reserve.PlayerId], commands.AddToPartyCalls);
        vm.ReserveMembers[0].SwapWithLeaderCommand.Execute(null);
        Assert.Equal([(leader.PlayerId, reserve.PlayerId)], commands.SwapCalls);

        Assert.Single(vm.Facilities);
        vm.Facilities[0].UpgradeCommand.Execute(null);
        Assert.Equal([FacilityType.Infirmary], commands.UpgradeFacilityCalls);

        vm.ToggleAutoRelaunchCommand.Execute(null);
        Assert.Equal([false], commands.AutoRelaunchCalls);
    }

    [Fact]
    public void Base_ShowsStashAndSettlementSummary_AndButtonText()
    {
        var store = new UiStateStore();
        var vm = new BasePanelViewModel(store, new StubGameCommands());

        store.Update(UiState.Initial with
        {
            Mode = GameState.InBase,
            ExpeditionCount = 0,
            StashSummary = "",
            LastSettlementSummary = "",
            Players = [MakePlayer()]
        });

        Assert.Equal("遠征へ出発", vm.ExpeditionButtonText);
        Assert.Contains("倉庫: 空", vm.StashInfo);

        store.Update(UiState.Initial with
        {
            Mode = GameState.InBase,
            ExpeditionCount = 1,
            StashSummary = "鉄鉱石 x4",
            LastSettlementSummary = "鉄鉱石 x2",
            Players = [MakePlayer()]
        });

        Assert.Equal("再遠征する", vm.ExpeditionButtonText);
        Assert.Contains("前回の精算: 鉄鉱石 x2", vm.StashInfo);
        Assert.Contains("倉庫: 鉄鉱石 x4", vm.StashInfo);
    }

    [Fact]
    public void PlayerInfo_ShowsReturningLocationAndRemainingTime()
    {
        var store = new UiStateStore();
        var vm = new PlayerInfoPanelViewModel(store, new StubGameCommands());

        store.Update(UiState.Initial with
        {
            Mode = GameState.Returning,
            CurrentFloor = 3,
            ReturnRemainingTime = 2.5,
            Players = [MakePlayer()]
        });

        Assert.Contains("帰還中", vm.GameStatus);
        Assert.Contains("第3階", vm.GameStatus);
        Assert.Contains("2.5秒", vm.GameStatus);
    }

    // ══════════════════════════════════════════════
    //  End-to-end Reactive UI Cycle
    // ══════════════════════════════════════════════

    [Fact]
    public void ReactiveUiCycle_EngineToStoreToPanels_TracksFullCycle()
    {
        var engine = new GameEngine();
        var store = new UiStateStore();
        var commands = new StubGameCommands();

        var mainMenu = new MainMenuPanelViewModel(store, commands);
        var playerInfo = new PlayerInfoPanelViewModel(store, commands);
        var basePanel = new BasePanelViewModel(store, commands);
        var expedition = new ExpeditionPanelViewModel(store, commands);
        var combat = new CombatPanelViewModel(store, commands);
        var gameLog = new GameLogPanelViewModel(store, commands);

        void Sync() => store.Update(UiStateProjection.FromEngine(engine));

        void AssertSingleWorkspacePanelVisible(string expectedPanelId)
        {
            var workspace = new IPanelViewModel[] { mainMenu, basePanel, expedition, combat };
            var visible = workspace.Where(p => p.IsVisible).Select(p => p.PanelId).ToList();
            Assert.Single(visible);
            Assert.Equal(expectedPanelId, visible[0]);
        }

        // Initial MainMenu
        AssertSingleWorkspacePanelVisible("MainMenu");
        Assert.False(playerInfo.IsVisible);

        // Start in Base
        // Use a deterministic seed that enters combat before encountering a Shop room.
        engine.StartNewGame(["Hero"], seed: 4, startInBase: true);
        Sync();
        AssertSingleWorkspacePanelVisible("Base");
        Assert.True(playerInfo.IsVisible);
        Assert.Equal("遠征へ出発", basePanel.ExpeditionButtonText);
        Assert.Contains("拠点", playerInfo.GameStatus);
        Assert.NotEmpty(gameLog.ActionLog);

        // Depart to Dungeon
        engine.LaunchExpedition();
        Sync();
        AssertSingleWorkspacePanelVisible("Expedition");
        Assert.True(expedition.CanRetreat);

        // Tick until Combat is observed (or force combat if seed skips)
        bool sawCombat = false;
        for (int i = 0; i < 100; i++)
        {
            engine.Tick(0.5);
            Sync();
            if (engine.Session.CurrentStateId == GameState.InCombat)
            {
                sawCombat = true;
                AssertSingleWorkspacePanelVisible("Combat");
                Assert.NotEmpty(combat.EnemyInfo);
                break;
            }
        }
        Assert.True(sawCombat, "Expected to enter combat during exploration.");

        // Add loot and trigger manual retreat from combat
        Game.Core.Items.InventoryService.AddItem(
            engine.Session.Party.Members[0].PersonalInventory,
            "iron_ore",
            2,
            engine.ItemRegistry);
        int expectedOreCount = engine.Session.Party.Members[0].PersonalInventory.Entries
            .Where(e => e.DefinitionId == "iron_ore")
            .Sum(e => e.Quantity);
        Assert.True(expectedOreCount >= 2);
        Assert.True(engine.RequestRetreat());
        Sync();
        AssertSingleWorkspacePanelVisible("Expedition");
        Assert.False(expedition.CanRetreat);
        Assert.Contains("帰還中", expedition.HeaderText);
        Assert.Contains("帰還中", playerInfo.GameStatus);

        // Tick until arrived back at Base
        for (int i = 0; i < 50; i++)
        {
            engine.Tick(0.5);
            Sync();
            if (engine.Session.CurrentStateId == GameState.InBase)
            {
                break;
            }
        }
        AssertSingleWorkspacePanelVisible("Base");
        Assert.Equal("再遠征する", basePanel.ExpeditionButtonText);
        Assert.Contains($"鉄鉱石 x{expectedOreCount}", basePanel.StashInfo);

        // Re-launch 2nd expedition
        engine.LaunchExpedition();
        Sync();
        AssertSingleWorkspacePanelVisible("Expedition");
        Assert.Equal(2, engine.Session.ExpeditionCount);
        Assert.True(expedition.CanRetreat);
    }

    // ══════════════════════════════════════════════
    //  MainMenuPanelViewModel / BasePanelViewModel Save & Load
    // ══════════════════════════════════════════════

    [Fact]
    public void MainMenu_CanLoadGame_ReflectsHasSaveData_AndInvokesCommand()
    {
        var store = new UiStateStore();
        var commands = new StubGameCommands();
        var vm = new MainMenuPanelViewModel(store, commands);

        Assert.False(vm.CanLoadGame);

        store.Update(MakeState(GameState.MainMenu) with { HasSaveData = true });
        Assert.True(vm.CanLoadGame);

        vm.LoadGameCommand.Execute(null);
        Assert.Equal(1, commands.LoadGameCallCount);
    }

    [Fact]
    public void Base_SaveAndLoadCommands_ReflectStateAndInvokeCommands()
    {
        var store = new UiStateStore();
        var commands = new StubGameCommands();
        var vm = new BasePanelViewModel(store, commands);

        Assert.False(vm.CanLoadGame);

        store.Update(MakeState(GameState.InBase) with { HasSaveData = true });
        Assert.True(vm.CanLoadGame);

        vm.SaveGameCommand.Execute(null);
        vm.LoadGameCommand.Execute(null);

        Assert.Equal(1, commands.SaveGameCallCount);
        Assert.Equal(1, commands.LoadGameCallCount);
    }

    // ══════════════════════════════════════════════
    //  AutomationPanelViewModel
    // ══════════════════════════════════════════════

    [Theory]
    [InlineData(GameState.MainMenu, false)]
    [InlineData(GameState.GameOver, false)]
    [InlineData(GameState.InDungeon, true)]
    [InlineData(GameState.InCombat, true)]
    [InlineData(GameState.InBase, true)]
    [InlineData(GameState.Returning, true)]
    public void Automation_VisibilityByMode(GameState mode, bool expected)
    {
        var store = new UiStateStore();
        var vm = new AutomationPanelViewModel(store, new StubGameCommands());

        store.Update(MakeState(mode));

        Assert.Equal(expected, vm.IsVisible);
    }

    [Fact]
    public void Automation_StoreSync_DoesNotEchoCommands()
    {
        var store = new UiStateStore();
        var commands = new StubGameCommands();
        var vm = new AutomationPanelViewModel(store, commands);

        store.Update(MakeState(GameState.InDungeon) with
        {
            RetreatHpThreshold = 0.55,
            AutoReturnEnabled = false,
            AutoReexpeditionEnabled = false
        });

        Assert.Equal(55, vm.RetreatHpThresholdPercent);
        Assert.Equal("撤退HPしきい値: 55%", vm.RetreatHpThresholdText);
        Assert.False(vm.AutoReturnEnabled);
        Assert.False(vm.AutoReexpeditionEnabled);

        Assert.Empty(commands.RetreatThresholdCalls);
        Assert.Empty(commands.AutoReturnCalls);
        Assert.Empty(commands.AutoReexpeditionCalls);
    }

    [Fact]
    public void Automation_UserChanges_InvokeCommands()
    {
        var store = new UiStateStore();
        var commands = new StubGameCommands();
        var vm = new AutomationPanelViewModel(store, commands);

        vm.AutoReturnEnabled = false;
        vm.RetreatHpThresholdPercent = 45;
        vm.AutoReexpeditionEnabled = false;

        Assert.Equal([false], commands.AutoReturnCalls);
        Assert.Equal([0.45], commands.RetreatThresholdCalls);
        Assert.Equal([false], commands.AutoReexpeditionCalls);
        Assert.Equal("撤退HPしきい値: 45%", vm.RetreatHpThresholdText);
    }

    // ══════════════════════════════════════════════
    //  Phase 2 Step 1: Stats & RoleAptitude UI tests
    // ══════════════════════════════════════════════

    [Fact]
    public void PlayerInfo_ShowsCoreStatsAndRoleInfo()
    {
        var store = new UiStateStore();
        var vm = new PlayerInfoPanelViewModel(store, new StubGameCommands());

        var player = MakePlayer(name: "アリス") with
        {
            Stats = new AdventurerStatsSnapshot(8, 5, 3, 4, 7, 3),
            CarryCapacity = 44.0,
            AssignedRole = AdventurerRole.Vanguard,
            AssignedRoleName = "前衛",
            RecommendedRolesSummary = "前衛(38) / 荷物持ち(38) / 盾(35)",
        };

        store.Update(UiState.Initial with
        {
            Mode = GameState.InBase,
            Players = [player]
        });

        Assert.Contains("役職: 前衛", vm.PlayerStats);
        Assert.Contains("運搬上限: 44", vm.PlayerStats);
        Assert.Contains("STR:8 DEX:5 INT:3", vm.PlayerStats);
        Assert.Contains("SEN:4 END:7 WIL:3", vm.PlayerStats);
        Assert.Contains("適性: 前衛(38) / 荷物持ち(38) / 盾(35)", vm.PlayerStats);
    }

    [Fact]
    public void Base_MemberRoleDisplayAndAssignment_RoutesThroughIGameCommands()
    {
        var store = new UiStateStore();
        var commands = new StubGameCommands();
        var vm = new BasePanelViewModel(store, commands);

        var aptitudes = new RoleAptitudeSnapshot[]
        {
            new(AdventurerRole.Vanguard, "前衛", 38),
            new(AdventurerRole.Porter, "荷物持ち", 38),
            new(AdventurerRole.Tank, "盾", 35),
        };

        var leader = MakePlayer(name: "Leader") with
        {
            Stats = new AdventurerStatsSnapshot(8, 5, 3, 4, 7, 3),
            CarryCapacity = 44.0,
            AssignedRole = AdventurerRole.Vanguard,
            AssignedRoleName = "前衛",
            RecommendedRolesSummary = "前衛(38) / 荷物持ち(38) / 盾(35)",
            RoleAptitudes = aptitudes,
        };

        var reserve = MakePlayer(name: "Reserve") with
        {
            Stats = new AdventurerStatsSnapshot(3, 8, 4, 9, 3, 3),
            CarryCapacity = 29.0,
            AssignedRole = null,
            AssignedRoleName = "未任命",
            RecommendedRolesSummary = "偵察(43) / 弓(37) / 加工担当(35)",
            RoleAptitudes =
            [
                new(AdventurerRole.Scout, "偵察", 43),
                new(AdventurerRole.Archer, "弓", 37),
                new(AdventurerRole.Crafter, "加工担当", 35),
            ],
        };

        store.Update(UiState.Initial with
        {
            Mode = GameState.InBase,
            Players = [leader],
            ReservePlayers = [reserve],
        });

        // Initial selection must not echo AssignRole commands
        Assert.Empty(commands.AssignRoleCalls);

        var partyRow = Assert.Single(vm.PartyMembers);
        Assert.Contains("STR:8 DEX:5 INT:3 SEN:4 END:7 WIL:3", partyRow.StatsText);
        Assert.Contains("おすすめ役職: 前衛(38) / 荷物持ち(38) / 盾(35)", partyRow.RecommendedRolesText);
        Assert.Equal(AdventurerRole.Vanguard, partyRow.SelectedRoleOption?.Role);

        var reserveRow = Assert.Single(vm.ReserveMembers);
        Assert.Contains("STR:3 DEX:8 INT:4 SEN:9 END:3 WIL:3", reserveRow.StatsText);
        Assert.Contains("おすすめ役職: 偵察(43) / 弓(37) / 加工担当(35)", reserveRow.RecommendedRolesText);
        Assert.Null(reserveRow.SelectedRoleOption?.Role);

        // Changing role selection invokes AssignRole
        partyRow.SelectedRoleOption = partyRow.RoleOptions.First(o => o.Role == AdventurerRole.Tank);
        reserveRow.SelectedRoleOption = reserveRow.RoleOptions.First(o => o.Role == AdventurerRole.Scout);
        // Clearing role back to unassigned invokes AssignRole with null
        partyRow.SelectedRoleOption = partyRow.RoleOptions.First(o => o.Role is null);

        Assert.Equal(
            [
                (leader.PlayerId, (AdventurerRole?)AdventurerRole.Tank),
                (reserve.PlayerId, (AdventurerRole?)AdventurerRole.Scout),
                (leader.PlayerId, (AdventurerRole?)null),
            ],
            commands.AssignRoleCalls);
    }

    // ══════════════════════════════════════════════
    //  Phase 2 Step 2: Traits & Proficiencies UI tests
    // ══════════════════════════════════════════════

    [Fact]
    public void PlayerInfo_ShowsTraitsAndProficiencies()
    {
        var store = new UiStateStore();
        var vm = new PlayerInfoPanelViewModel(store, new StubGameCommands());

        var player = MakePlayer(name: "ボブ") with
        {
            TraitsSummary = "力持ち / 丁寧",
            ProficienciesSummary = "近接戦闘 Lv.1(3/20) / 加工 Lv.0(6/20) / 運搬 Lv.0(2/20) / 回復 Lv.0(5/20)",
        };

        store.Update(UiState.Initial with
        {
            Mode = GameState.InBase,
            Players = [player],
        });

        Assert.Contains("特性: 力持ち / 丁寧", vm.PlayerStats);
        Assert.Contains("熟練: 近接戦闘 Lv.1(3/20) / 加工 Lv.0(6/20) / 運搬 Lv.0(2/20) / 回復 Lv.0(5/20)", vm.PlayerStats);
    }

    [Fact]
    public void Base_AndProjection_ShowTraitsAndProficienciesForPartyAndReserve()
    {
        var engine = new GameEngine();
        engine.StartNewGame(["Leader"], seed: 42, startInBase: true);
        var leader = engine.Session.Party.Members[0];
        leader.SetTraits([TraitType.PackMule, TraitType.Meticulous]);
        leader.Proficiency.AddXp(ProficiencyKind.MeleeCombat, 23); // Lv.1, XP 3
        leader.Gold = 200;
        Assert.True(engine.HireMember("Reserve"));
        var reserve = engine.Session.ReserveMembers[0];
        reserve.SetTraits([TraitType.Bloodlust]);
        reserve.Proficiency.AddXp(ProficiencyKind.Carrying, 5);

        var projected = UiStateProjection.FromEngine(engine, hasSaveData: false);
        var store = new UiStateStore();
        var vm = new BasePanelViewModel(store, new StubGameCommands());
        store.Update(projected);

        var partyRow = Assert.Single(vm.PartyMembers);
        Assert.Equal("特性: 力持ち / 丁寧", partyRow.TraitsText);
        Assert.Contains("近接戦闘 Lv.1(3/20)", partyRow.ProficienciesText);
        Assert.Contains("加工 Lv.0(0/20)", partyRow.ProficienciesText);
        Assert.Contains("運搬 Lv.0(0/20)", partyRow.ProficienciesText);
        Assert.Contains("回復 Lv.0(0/20)", partyRow.ProficienciesText);

        var reserveRow = Assert.Single(vm.ReserveMembers);
        Assert.Equal("特性: 渇血", reserveRow.TraitsText);
        Assert.Contains("運搬 Lv.0(5/20)", reserveRow.ProficienciesText);
    }

    // ══════════════════════════════════════════════
    //  Phase 2 Step 3: 5-Slot Equipment & Crafting Policy UI tests
    // ══════════════════════════════════════════════

    [Fact]
    public void BaseAndPlayerInfo_FiveSlotEquipment_DisplaysAndRoutesUnequipCommands()
    {
        var store = new UiStateStore();
        var commands = new StubGameCommands();
        var baseVm = new BasePanelViewModel(store, commands);
        var infoVm = new PlayerInfoPanelViewModel(store, commands);

        var leader = MakePlayer(name: "ナイト") with
        {
            EquippedWeapon = "[高品質]鉄の剣(攻撃特化) +1",
            EquippedArmor = "革の鎧",
            EquippedShield = "[上質]鉄の盾",
            EquippedLegs = "[逸品]韋駄天のブーツ(機動特化)",
            EquippedAccessory = "職人の護符",
            EffectiveStats = new AdventurerStatsSnapshot(6, 9, 6, 7, 7, 7),
        };

        store.Update(UiState.Initial with
        {
            Mode = GameState.InBase,
            Players = [leader],
            AvailableItems =
            [
                new InventoryItemSnapshot("iron_shield", "鉄の盾", ItemCategory.Equipment, 1, 0, EquipmentSlot.Shield, ItemQuality.Fine),
            ],
        });

        Assert.Equal("武器: [高品質]鉄の剣(攻撃特化) +1", baseVm.EquippedWeaponText);
        Assert.Equal("防具: 革の鎧", baseVm.EquippedArmorText);
        Assert.Equal("盾: [上質]鉄の盾", baseVm.EquippedShieldText);
        Assert.Equal("足: [逸品]韋駄天のブーツ(機動特化)", baseVm.EquippedLegsText);
        Assert.Equal("装飾品: 職人の護符", baseVm.EquippedAccessoryText);
        Assert.True(baseVm.CanUnequipShield);
        Assert.True(baseVm.CanUnequipLegs);
        Assert.True(baseVm.CanUnequipAccessory);

        Assert.Equal("[盾] [上質]鉄の盾 x1", Assert.Single(baseVm.EquippableItems).DisplayText);

        baseVm.UnequipShieldCommand.Execute(null);
        baseVm.UnequipLegsCommand.Execute(null);
        baseVm.UnequipAccessoryCommand.Execute(null);
        Assert.Equal(
            [
                (leader.PlayerId, EquipmentSlot.Shield),
                (leader.PlayerId, EquipmentSlot.Legs),
                (leader.PlayerId, EquipmentSlot.Accessory),
            ],
            commands.UnequipCalls);

        Assert.Contains("盾: [上質]鉄の盾", infoVm.PlayerStats);
        Assert.Contains("足: [逸品]韋駄天のブーツ(機動特化)", infoVm.PlayerStats);
        Assert.Contains("装飾品: 職人の護符", infoVm.PlayerStats);
        Assert.Contains("STR:6 DEX:9 INT:6", infoVm.PlayerStats);
        Assert.Contains("SEN:7 END:7 WIL:7", infoVm.PlayerStats);
    }

    [Fact]
    public void Base_CraftingPolicySelection_RecalculatesCostAndRoutesPolicy()
    {
        var store = new UiStateStore();
        var commands = new StubGameCommands();
        var vm = new BasePanelViewModel(store, commands);

        store.Update(UiState.Initial with
        {
            Mode = GameState.InBase,
            Players = [MakePlayer(gold: 25)],
            PartyTotalGold = 25,
            ActiveCrafterSummary = "加工担当: Smith (役職:加工担当 / 適性:45 / 加工Lv.2 / 丁寧)",
            MaterialQualitySummary = "鉄鉱石の品質内訳: 高品質x2 / 普通x1",
            CraftingRecipes =
            [
                new CraftingRecipeSnapshot(
                    RecipeId: "craft_iron_sword",
                    Name: "鉄の剣の鍛造",
                    OutputName: "鉄の剣x1",
                    CostSummary: "鉄鉱石x3, 20G",
                    CanCraft: true,
                    BaseGoldCost: 20,
                    IngredientsSummary: "鉄鉱石x3",
                    HasIngredients: true),
            ],
        });

        Assert.Equal("加工担当: Smith (役職:加工担当 / 適性:45 / 加工Lv.2 / 丁寧)", vm.ActiveCrafterSummary);
        Assert.Equal("鉄鉱石の品質内訳: 高品質x2 / 普通x1", vm.MaterialQualitySummary);

        // Standard: 20G <= 25G -> craftable
        var standardRow = Assert.Single(vm.Recipes);
        Assert.Contains("20G", standardRow.CostText);
        Assert.True(standardRow.CanCraft);

        // Careful: 20 * 1.5 = 30G > 25G -> disabled
        vm.SelectedCraftingPolicyOption = vm.CraftingPolicyOptions.First(o => o.Policy == CraftingPolicy.Careful);
        var carefulRow = Assert.Single(vm.Recipes);
        Assert.Contains("30G", carefulRow.CostText);
        Assert.False(carefulRow.CanCraft);

        // Hasty: floor(20 * 0.7) = 14G <= 25G -> enabled and routes Hasty policy
        vm.SelectedCraftingPolicyOption = vm.CraftingPolicyOptions.First(o => o.Policy == CraftingPolicy.Hasty);
        var hastyRow = Assert.Single(vm.Recipes);
        Assert.Contains("14G", hastyRow.CostText);
        Assert.True(hastyRow.CanCraft);
        hastyRow.CraftCommand.Execute(null);

        // Specialized: ceil(20 * 1.25) = 25G <= 25G -> enabled and routes Specialized policy
        vm.SelectedCraftingPolicyOption = vm.CraftingPolicyOptions.First(o => o.Policy == CraftingPolicy.Specialized);
        var specRow = Assert.Single(vm.Recipes);
        Assert.Contains("25G", specRow.CostText);
        Assert.True(specRow.CanCraft);
        specRow.CraftCommand.Execute(null);

        Assert.Equal(
            [
                ("craft_iron_sword", CraftingPolicy.Hasty),
                ("craft_iron_sword", CraftingPolicy.Specialized),
            ],
            commands.CraftPolicyCalls);
    }

    [Fact]
    public void Projection_MapsFiveSlotsQualityAndCraftingSummaries()
    {
        var engine = new GameEngine();
        engine.StartNewGame(["Smith"], seed: 42, startInBase: true);
        var smith = engine.Session.Party.Members[0];
        smith.AssignedRole = AdventurerRole.Crafter;
        smith.SetTraits([TraitType.Meticulous]);
        smith.Proficiency.SetEntry(ProficiencyKind.ItemCrafting, level: 2, xp: 0);

        smith.Equip(new ItemInstance("iron_shield", 1, 1, ItemQuality.Superior, CraftingSpecialization.Defense), engine.ItemRegistry);
        smith.Equip(new ItemInstance("swift_boots", 1, 0, ItemQuality.Fine, CraftingSpecialization.Mobility), engine.ItemRegistry);

        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);
        InventoryService.AddItem(stash, "iron_ore", 2, engine.ItemRegistry, ItemQuality.Superior);
        InventoryService.AddItem(stash, "iron_ore", 1, engine.ItemRegistry, ItemQuality.Poor);

        var projected = UiStateProjection.FromEngine(engine, hasSaveData: false);
        var p = Assert.Single(projected.Players);

        Assert.Equal("[高品質]鉄の盾(防御特化) +1", p.EquippedShield);
        Assert.Equal("[上質]韋駄天のブーツ(機動特化)", p.EquippedLegs);
        Assert.NotNull(p.EffectiveStats);
        Assert.Equal(smith.TotalStr, p.EffectiveStats!.STR);
        Assert.Equal(smith.TotalDex, p.EffectiveStats.DEX);
        Assert.Contains("Smith", projected.ActiveCrafterSummary);
        Assert.Contains("加工Lv.2", projected.ActiveCrafterSummary);
        Assert.Contains("丁寧", projected.ActiveCrafterSummary);
        Assert.Contains("高品質x2", projected.MaterialQualitySummary);
        Assert.Contains("粗悪x1", projected.MaterialQualitySummary);
        Assert.Contains("鉄鉱石 x3", projected.StashSummary);
        Assert.Contains("高品質x2/粗悪x1", projected.StashSummary);
    }
}
