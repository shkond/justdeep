using Game.App.Panels;
using Game.Core;
using Xunit;

using Game.Core.Base;
using Game.Core.Crafting;
using Game.Core.Items;

namespace Game.App.Tests;

/// <summary>
/// Stub IGameCommands for panel VM tests — records calls for verification.
/// </summary>
public class StubGameCommands : IGameCommands
{
    public int StartGameCallCount { get; private set; }
    public int UsePotionCallCount { get; private set; }
    public int LaunchExpeditionCallCount { get; private set; }
    public List<int> StartFloorCalls { get; } = [];
    public int RetreatCallCount { get; private set; }
    public int SaveGameCallCount { get; private set; }
    public int LoadGameCallCount { get; private set; }
    public List<Guid> UsePotionTargets { get; } = [];
    public List<(Guid PlayerId, string DefId)> EquipCalls { get; } = [];
    public List<(Guid PlayerId, Guid InstanceId)> EquipInstanceCalls { get; } = [];
    public List<(Guid PlayerId, EquipmentSlot Slot)> UnequipCalls { get; } = [];
    public List<Guid> PurifyCalls { get; } = [];
    public List<(string DefId, int Quantity)> BuyCalls { get; } = [];
    public int LeaveShopCallCount { get; private set; }
    public List<(CraftingPolicy Policy, CraftingSpecialization Specialization)> CraftingPolicyCalls { get; } = [];
    public List<string> CraftCalls { get; } = [];
    public List<(Guid PlayerId, EquipmentSlot Slot)> EnhanceCalls { get; } = [];
    public List<string> HireCalls { get; } = [];
    public List<Guid> AddToPartyCalls { get; } = [];
    public List<Guid> RemoveFromPartyCalls { get; } = [];
    public List<(Guid PartyId, Guid ReserveId)> SwapCalls { get; } = [];
    public List<Guid> RetireCalls { get; } = [];
    public List<Guid> PerformImmortalityRitualCalls { get; } = [];
    public List<FacilityType> UpgradeFacilityCalls { get; } = [];
    public List<bool> AutoRelaunchCalls { get; } = [];
    public List<double> RetreatThresholdCalls { get; } = [];
    public List<bool> AutoReturnCalls { get; } = [];
    public List<bool> AutoReexpeditionCalls { get; } = [];
    public List<(bool Enabled, int? TargetFloor)> TargetFloorRetreatCalls { get; } = [];
    public List<(bool Enabled, double? Threshold)> AutoPotionCalls { get; } = [];
    public List<(bool Enabled, ItemQuality? MinQuality)> LootQualityFilterCalls { get; } = [];
    public List<bool> AutoLeaveShopCalls { get; } = [];
    public List<(bool Enabled, ItemQuality? MaxQuality)> AutoSellCalls { get; } = [];
    public List<(bool Enabled, int? TargetCount)> AutoRestockPotionCalls { get; } = [];
    public List<bool> RequirePotionRestockCalls { get; } = [];
    public List<bool> AutoSelectStartFloorCalls { get; } = [];

    public void StartGame() => StartGameCallCount++;
    public void UsePotion(Guid playerId)
    {
        UsePotionCallCount++;
        UsePotionTargets.Add(playerId);
    }

    public void LaunchExpedition() => LaunchExpeditionCallCount++;
    public void SetStartFloor(int floor) => StartFloorCalls.Add(floor);
    public void Retreat() => RetreatCallCount++;
    public void EquipItem(Guid playerId, string definitionId) => EquipCalls.Add((playerId, definitionId));
    public void EquipItemInstance(Guid playerId, Guid instanceId) => EquipInstanceCalls.Add((playerId, instanceId));
    public void UnequipItem(Guid playerId, EquipmentSlot slot) => UnequipCalls.Add((playerId, slot));
    public void PurifyCursedRing(Guid playerId) => PurifyCalls.Add(playerId);
    public void BuyShopItem(string definitionId, int quantity = 1) => BuyCalls.Add((definitionId, quantity));
    public void LeaveShop() => LeaveShopCallCount++;
    public void SetCraftingPolicy(CraftingPolicy policy, CraftingSpecialization specialization = CraftingSpecialization.Auto)
        => CraftingPolicyCalls.Add((policy, specialization));
    public void CraftItem(string recipeId) => CraftCalls.Add(recipeId);
    public void EnhanceEquippedItem(Guid playerId, EquipmentSlot slot) => EnhanceCalls.Add((playerId, slot));
    public void HireMember(string name) => HireCalls.Add(name);
    public void AddToParty(Guid reservePlayerId) => AddToPartyCalls.Add(reservePlayerId);
    public void RemoveFromParty(Guid partyPlayerId) => RemoveFromPartyCalls.Add(partyPlayerId);
    public void SwapPartyMember(Guid partyPlayerId, Guid reservePlayerId) => SwapCalls.Add((partyPlayerId, reservePlayerId));
    public void RetireAdventurer(Guid playerId) => RetireCalls.Add(playerId);
    public void PerformImmortalityRitual(Guid playerId) => PerformImmortalityRitualCalls.Add(playerId);
    public void UpgradeFacility(FacilityType facilityType) => UpgradeFacilityCalls.Add(facilityType);
    public void SetAutoRelaunchInBase(bool enabled) => AutoRelaunchCalls.Add(enabled);
    public void SaveGame() => SaveGameCallCount++;
    public void LoadGame() => LoadGameCallCount++;
    public void SetRetreatHpThreshold(double threshold) => RetreatThresholdCalls.Add(threshold);
    public void SetAutoReturnEnabled(bool enabled) => AutoReturnCalls.Add(enabled);
    public void SetAutoReexpeditionEnabled(bool enabled) => AutoReexpeditionCalls.Add(enabled);
    public void SetTargetFloorRetreat(bool enabled, int? targetFloor = null) => TargetFloorRetreatCalls.Add((enabled, targetFloor));
    public void SetAutoPotion(bool enabled, double? hpThreshold = null) => AutoPotionCalls.Add((enabled, hpThreshold));
    public void SetLootQualityFilter(bool enabled, ItemQuality? minimumQuality = null) => LootQualityFilterCalls.Add((enabled, minimumQuality));
    public void SetAutoLeaveShopEnabled(bool enabled) => AutoLeaveShopCalls.Add(enabled);
    public void SetAutoSell(bool enabled, ItemQuality? maxQuality = null) => AutoSellCalls.Add((enabled, maxQuality));
    public void SetAutoRestockPotion(bool enabled, int? targetCount = null) => AutoRestockPotionCalls.Add((enabled, targetCount));
    public void SetRequirePotionRestockForReexpedition(bool enabled) => RequirePotionRestockCalls.Add(enabled);
    public void SetAutoSelectStartFloorEnabled(bool enabled) => AutoSelectStartFloorCalls.Add(enabled);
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
        engine.StartNewGame(["Hero"], seed: 42, startInBase: true);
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
    //  Phase 2 Step 4: Cursed Ring & Retirement UI
    // ══════════════════════════════════════════════

    [Fact]
    public void Base_CursedRingAndRetireCommands_RouteThroughIGameCommands()
    {
        var store = new UiStateStore();
        var commands = new StubGameCommands();
        var vm = new BasePanelViewModel(store, commands);

        var leader = MakePlayer(name: "Heir", gold: 200) with
        {
            EquippedAccessory = "Veteranの呪いの指輪",
            EquippedAccessoryDetails = "前任:Veteran(Lv.4/熟練8/引退/第1代) | ATK+4 DEF+2 HP+10 熟練+4 EXP+13%",
            IsAccessoryCurseBound = true,
            AccessoryCurseRemovalCost = 70,
            TraitName = "先陣の気概",
            CombatProficiency = 4
        };
        var reserve = MakePlayer(name: "Recruit", gold: 0) with
        {
            TraitName = "不屈の守り",
            CombatProficiency = 0
        };
        var ringInstanceId = Guid.NewGuid();

        store.Update(UiState.Initial with
        {
            Mode = GameState.InBase,
            Players = [leader],
            ReservePlayers = [reserve],
            PartyTotalGold = 200,
            AvailableItems =
            [
                new InventoryItemSnapshot(
                    DefinitionId: ItemRegistry.CursedRingDefinitionId,
                    Name: "Otherの呪いの指輪",
                    Category: ItemCategory.Equipment,
                    Quantity: 1,
                    UpgradeLevel: 0,
                    Slot: EquipmentSlot.Accessory,
                    InstanceId: ringInstanceId,
                    IsCursedRing: true,
                    InheritanceSummary: "前任:Other(Lv.3/戦死) | ATK+5")
            ]
        });

        Assert.Contains("Veteranの呪いの指輪", vm.EquippedAccessoryText);
        Assert.True(vm.HasEquippedAccessoryDetails);
        Assert.Contains("前任:Veteran", vm.EquippedAccessoryDetailText);
        Assert.True(vm.IsAccessoryCurseBound);
        Assert.False(vm.CanUnequipAccessory);
        Assert.True(vm.CanPurifyAccessory);
        Assert.Contains("70G", vm.PurifyAccessoryLabel);

        vm.PurifyAccessoryCommand.Execute(null);
        Assert.Equal([leader.PlayerId], commands.PurifyCalls);

        // Accessory row cannot be equipped while current accessory is curse-bound
        Assert.Single(vm.EquippableItems);
        Assert.False(vm.EquippableItems[0].CanEquip);
        Assert.True(vm.EquippableItems[0].HasDetail);
        Assert.Contains("【呪い】Otherの呪いの指輪", vm.EquippableItems[0].DisplayText);

        // Retire buttons work for both party and reserve when total roster > 1
        Assert.Single(vm.PartyMembers);
        Assert.True(vm.PartyMembers[0].CanRetire);
        vm.PartyMembers[0].RetireCommand.Execute(null);
        Assert.Single(vm.ReserveMembers);
        Assert.True(vm.ReserveMembers[0].CanRetire);
        vm.ReserveMembers[0].RetireCommand.Execute(null);
        Assert.Equal([leader.PlayerId, reserve.PlayerId], commands.RetireCalls);

        // When accessory slot is unlocked, equipping a cursed ring routes to EquipItemInstance
        store.Update(UiState.Initial with
        {
            Mode = GameState.InBase,
            Players = [MakePlayer(name: "Heir", gold: 200)],
            PartyTotalGold = 200,
            AvailableItems =
            [
                new InventoryItemSnapshot(
                    DefinitionId: ItemRegistry.CursedRingDefinitionId,
                    Name: "Otherの呪いの指輪",
                    Category: ItemCategory.Equipment,
                    Quantity: 1,
                    UpgradeLevel: 0,
                    Slot: EquipmentSlot.Accessory,
                    InstanceId: ringInstanceId,
                    IsCursedRing: true,
                    InheritanceSummary: "前任:Other(Lv.3/戦死) | ATK+5")
            ]
        });

        Assert.True(vm.EquippableItems[0].CanEquip);
        vm.EquippableItems[0].EquipCommand.Execute(null);
        Assert.Single(commands.EquipInstanceCalls);
        Assert.Equal(ringInstanceId, commands.EquipInstanceCalls[0].InstanceId);
    }

    [Fact]
    public void UiStateProjection_ProjectsMultipleCursedRingsIndividually_AndPlayerInfoDisplaysAccessory()
    {
        var engine = new GameEngine();
        engine.StartNewGame(["Alpha", "Beta"], seed: 42, startInBase: true);
        var alpha = engine.Session.Party.Members[0];
        var beta = engine.Session.Party.Members[1];
        alpha.Level = 3;
        alpha.CombatProficiency = 6;
        beta.Level = 2;
        beta.CombatProficiency = 3;

        var ringA = CursedRingFactory.CreateFrom(alpha, InheritanceOrigin.Retirement);
        var ringB = CursedRingFactory.CreateFrom(beta, InheritanceOrigin.Death);
        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);
        InventoryService.AddInstance(stash, ringA, engine.ItemRegistry);
        InventoryService.AddInstance(stash, ringB, engine.ItemRegistry);

        var stateBeforeEquip = UiStateProjection.FromEngine(engine);
        var ringSnapshots = stateBeforeEquip.AvailableItems!
            .Where(i => i.IsCursedRing)
            .ToList();
        Assert.Equal(2, ringSnapshots.Count);
        Assert.Contains(ringSnapshots, r => r.InstanceId == ringA.InstanceId && r.Name.Contains("Alpha"));
        Assert.Contains(ringSnapshots, r => r.InstanceId == ringB.InstanceId && r.Name.Contains("Beta"));
        Assert.Contains("Alphaの呪いの指輪", stateBeforeEquip.StashSummary);
        Assert.Contains("Betaの呪いの指輪", stateBeforeEquip.StashSummary);

        Assert.True(engine.EquipItemInstance(alpha.Id, ringA.InstanceId));
        var store = new UiStateStore();
        var playerInfo = new PlayerInfoPanelViewModel(store, new StubGameCommands());
        store.Update(UiStateProjection.FromEngine(engine));

        Assert.Contains("特性:", playerInfo.PlayerStats);
        Assert.Contains("熟練度:", playerInfo.PlayerStats);
        Assert.Contains("装飾品: Alphaの呪いの指輪", playerInfo.PlayerStats);
        Assert.Contains("前任:Alpha", playerInfo.PlayerStats);
    }

    [Fact]
    public void UiStateProjection_AndPanels_ReflectItemQualities_AndEquipSelectedQualityInstance()
    {
        var engine = new GameEngine();
        engine.StartNewGame(["Hero"], seed: 42, startInBase: true);
        var hero = engine.Session.Party.Members[0];
        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);

        InventoryService.AddItem(hero.PersonalInventory, "iron_ore", 2, engine.ItemRegistry, ItemQuality.Fine);
        InventoryService.AddItem(stash, "iron_ore", 3, engine.ItemRegistry, ItemQuality.Poor);
        InventoryService.AddItem(stash, "iron_ore", 1, engine.ItemRegistry, ItemQuality.Normal);

        var normalSword = new ItemInstance("iron_sword", 1, quality: ItemQuality.Normal);
        var rareSword = new ItemInstance("iron_sword", 1, upgradeLevel: 1, quality: ItemQuality.Rare);
        InventoryService.AddInstance(stash, normalSword, engine.ItemRegistry);
        InventoryService.AddInstance(stash, rareSword, engine.ItemRegistry);

        var state = UiStateProjection.FromEngine(engine);
        Assert.Contains("上質な鉄鉱石 x2", state.CarriedItemsSummary);
        Assert.Contains("粗悪な鉄鉱石 x3", state.StashSummary);
        Assert.Contains("鉄鉱石 x1", state.StashSummary);

        var store = new UiStateStore();
        var commands = new StubGameCommands();
        var basePanel = new BasePanelViewModel(store, commands);
        var playerInfo = new PlayerInfoPanelViewModel(store, commands);
        store.Update(state);

        Assert.Equal(2, basePanel.EquippableItems.Count);
        Assert.Equal("希少な鉄の剣 +1 x1", basePanel.EquippableItems[0].DisplayText);
        Assert.Equal("鉄の剣 x1", basePanel.EquippableItems[1].DisplayText);

        basePanel.EquippableItems[0].EquipCommand.Execute(null);
        Assert.Single(commands.EquipInstanceCalls);
        Assert.Equal(rareSword.InstanceId, commands.EquipInstanceCalls[0].InstanceId);

        Assert.True(engine.EquipItemInstance(hero.Id, rareSword.InstanceId));
        store.Update(UiStateProjection.FromEngine(engine));
        Assert.Contains("希少な鉄の剣 +1", basePanel.EquippedWeaponText);
        Assert.Contains("武器: 希少な鉄の剣 +1", playerInfo.PlayerStats);
    }

    [Fact]
    public void BasePanel_CraftingPolicySelection_DispatchesCommandAndUpdatesCostsAndSpecializationDisplay()
    {
        var engine = new GameEngine();
        engine.StartNewGame(["Hero"], seed: 42, startInBase: true);
        var hero = engine.Session.Party.Members[0];
        hero.Gold = 25; // Enough for Standard sword (20G), not Careful sword (30G) or Standard enhance (30G)
        var stash = engine.Session.GetSharedInventory(InventoryKind.Stash);
        InventoryService.AddItem(stash, "iron_ore", 5, engine.ItemRegistry, ItemQuality.Fine);

        var equippedSword = new ItemInstance("iron_sword", 1, quality: ItemQuality.Normal);
        hero.Equip(equippedSword, engine.ItemRegistry);

        var specializedSword = new ItemInstance(
            "iron_sword",
            1,
            quality: ItemQuality.Fine,
            specializationBonus: new EquipmentBonusData(AttackBonus: 3));
        InventoryService.AddInstance(stash, specializedSword, engine.ItemRegistry);

        var store = new UiStateStore();
        var commands = new StubGameCommands();
        var basePanel = new BasePanelViewModel(store, commands);
        store.Update(UiStateProjection.FromEngine(engine));

        // Specialized equipment displays its bonus label separately
        Assert.Contains(basePanel.EquippableItems, i => i.DisplayText == "上質な鉄の剣 [攻+3] x1");

        // Initial Standard policy: sword recipe (20G) craftable, weapon enhance (30G) not affordable with 25G
        var swordRecipe = basePanel.Recipes.Single(r => r.DisplayText.Contains("鉄の剣"));
        Assert.Contains("20G", swordRecipe.CostText);
        Assert.True(swordRecipe.CanCraft);
        Assert.Contains("30G", basePanel.EnhanceWeaponLabel);
        Assert.False(basePanel.CanEnhanceWeapon);

        // Selecting Careful dispatches command
        var carefulOption = basePanel.PolicyOptions.Single(o => o.Policy == CraftingPolicy.Careful);
        basePanel.SelectedPolicyOption = carefulOption;
        Assert.Single(commands.CraftingPolicyCalls);
        Assert.Equal((CraftingPolicy.Careful, CraftingSpecialization.Auto), commands.CraftingPolicyCalls[0]);

        // Applying Careful to engine updates store -> BasePanel reflects higher costs
        engine.SetCraftingPolicy(CraftingPolicy.Careful);
        store.Update(UiStateProjection.FromEngine(engine));
        swordRecipe = basePanel.Recipes.Single(r => r.DisplayText.Contains("鉄の剣"));
        Assert.Contains("30G", swordRecipe.CostText);
        Assert.False(swordRecipe.CanCraft);
        Assert.Contains("[丁寧]", basePanel.EnhanceWeaponLabel);
        Assert.Contains("45G", basePanel.EnhanceWeaponLabel);
        Assert.False(basePanel.CanEnhanceWeapon);

        // Selecting Rush reduces enhancement cost to 15G -> affordable with 25G
        engine.SetCraftingPolicy(CraftingPolicy.Rush);
        store.Update(UiStateProjection.FromEngine(engine));
        swordRecipe = basePanel.Recipes.Single(r => r.DisplayText.Contains("鉄の剣"));
        Assert.Contains("10G", swordRecipe.CostText);
        Assert.True(swordRecipe.CanCraft);
        Assert.Contains("[急ぎ]", basePanel.EnhanceWeaponLabel);
        Assert.Contains("15G", basePanel.EnhanceWeaponLabel);
        Assert.True(basePanel.CanEnhanceWeapon);

        // Sync from store does not re-dispatch SetCraftingPolicy
        Assert.Single(commands.CraftingPolicyCalls);
    }

    // ══════════════════════════════════════════════
    //  Phase 3 Step 3: Deepest Floor & Start Floor UI
    // ══════════════════════════════════════════════

    [Theory]
    [InlineData(GameState.InBase)]
    [InlineData(GameState.InDungeon)]
    [InlineData(GameState.InCombat)]
    [InlineData(GameState.Shopping)]
    [InlineData(GameState.Returning)]
    public void PlayerInfo_ShowsDeepestFloorReached_InAllActiveModes(GameState mode)
    {
        var store = new UiStateStore();
        var vm = new PlayerInfoPanelViewModel(store, new StubGameCommands());

        store.Update(MakeState(mode) with { DeepestFloorReached = 12 });

        Assert.Contains("最深到達: 第12階", vm.GameStatus);
    }

    [Fact]
    public void BasePanel_StartFloorSelection_SyncsWithoutEchoAndDispatchesUserSelection()
    {
        var engine = new GameEngine();
        engine.StartNewGame(["Hero"], seed: 42, startInBase: true);
        engine.Session.DeepestFloorReached = 12;
        engine.SetStartFloor(6);

        var store = new UiStateStore();
        var commands = new StubGameCommands();
        var vm = new BasePanelViewModel(store, commands);

        store.Update(UiStateProjection.FromEngine(engine));

        Assert.Equal("最深到達: 第12階", vm.DeepestFloorSummaryText);
        Assert.Equal([1, 6, 11], vm.StartFloorOptions.Select(o => o.Floor).ToArray());
        Assert.Equal(6, vm.SelectedStartFloorOption?.Floor);
        Assert.Empty(commands.StartFloorCalls);

        // User selects floor 11 -> dispatches command
        vm.SelectedStartFloorOption = vm.StartFloorOptions.Single(o => o.Floor == 11);
        Assert.Equal([11], commands.StartFloorCalls);

        // Applying change on engine & re-syncing does not echo
        engine.SetStartFloor(11);
        store.Update(UiStateProjection.FromEngine(engine));
        Assert.Equal(11, vm.SelectedStartFloorOption?.Floor);
        Assert.Single(commands.StartFloorCalls);
    }

    [Fact]
    public void UiStateStore_DetectsChangesToDeepFloorFields()
    {
        var store = new UiStateStore();
        int notifyCount = 0;
        store.Subscribe(_ => notifyCount++);
        Assert.Equal(1, notifyCount);

        var baseState = MakeState(GameState.InBase) with
        {
            DeepestFloorReached = 1,
            SelectedStartFloor = 1,
            UnlockedStartFloors = [1]
        };
        store.Update(baseState);
        Assert.Equal(2, notifyCount);

        // Identical array contents do not notify
        store.Update(baseState with { UnlockedStartFloors = [1] });
        Assert.Equal(2, notifyCount);

        // DeepestFloorReached change notifies
        var updatedDeepest = baseState with { DeepestFloorReached = 6 };
        store.Update(updatedDeepest);
        Assert.Equal(3, notifyCount);

        // UnlockedStartFloors change notifies
        var updatedUnlocked = updatedDeepest with { UnlockedStartFloors = [1, 6] };
        store.Update(updatedUnlocked);
        Assert.Equal(4, notifyCount);

        // SelectedStartFloor change notifies
        store.Update(updatedUnlocked with { SelectedStartFloor = 6 });
        Assert.Equal(5, notifyCount);
    }

    // ══════════════════════════════════════════════
    //  Phase 3 Step 4: Extended Automation UI
    // ══════════════════════════════════════════════

    [Fact]
    public void Automation_ExtendedFields_StoreSyncDoesNotEchoAndUserChangesInvokeCommands()
    {
        var store = new UiStateStore();
        var commands = new StubGameCommands();
        var vm = new AutomationPanelViewModel(store, commands);

        store.Update(MakeState(GameState.InDungeon) with
        {
            TargetFloorRetreatEnabled = true,
            TargetFloor = 8,
            AutoPotionEnabled = true,
            AutoPotionHpThreshold = 0.65,
            LootQualityFilterEnabled = true,
            MinimumLootQuality = ItemQuality.Fine,
            AutoLeaveShopEnabled = true,
            AutoSellEnabled = true,
            AutoSellMaxQuality = ItemQuality.Normal,
            AutoRestockPotionEnabled = true,
            AutoRestockPotionCount = 5,
            RequirePotionRestockForReexpedition = true,
            AutoSelectStartFloorEnabled = true
        });

        Assert.True(vm.TargetFloorRetreatEnabled);
        Assert.Equal(8, vm.TargetFloorValue);
        Assert.Equal("目標階層: 第8階", vm.TargetFloorText);
        Assert.True(vm.AutoPotionEnabled);
        Assert.Equal(65, vm.AutoPotionHpThresholdPercent);
        Assert.Equal("ポーション使用HP: 65%", vm.AutoPotionHpThresholdText);
        Assert.True(vm.LootQualityFilterEnabled);
        Assert.Equal(ItemQuality.Fine, vm.SelectedLootQualityOption.Quality);
        Assert.True(vm.AutoLeaveShopEnabled);
        Assert.True(vm.AutoSellEnabled);
        Assert.Equal(ItemQuality.Normal, vm.SelectedAutoSellQualityOption.Quality);
        Assert.True(vm.AutoRestockPotionEnabled);
        Assert.Equal(5, vm.AutoRestockPotionCountValue);
        Assert.Equal("補充目標数: 5個", vm.AutoRestockPotionCountText);
        Assert.True(vm.RequirePotionRestockForReexpedition);
        Assert.True(vm.AutoSelectStartFloorEnabled);

        Assert.Empty(commands.TargetFloorRetreatCalls);
        Assert.Empty(commands.AutoPotionCalls);
        Assert.Empty(commands.LootQualityFilterCalls);
        Assert.Empty(commands.AutoLeaveShopCalls);
        Assert.Empty(commands.AutoSellCalls);
        Assert.Empty(commands.AutoRestockPotionCalls);
        Assert.Empty(commands.RequirePotionRestockCalls);
        Assert.Empty(commands.AutoSelectStartFloorCalls);

        // User changes dispatch commands
        vm.TargetFloorRetreatEnabled = false;
        vm.TargetFloorValue = 12;
        vm.AutoPotionEnabled = false;
        vm.AutoPotionHpThresholdPercent = 40;
        vm.LootQualityFilterEnabled = false;
        vm.SelectedLootQualityOption = vm.LootQualityOptions.Single(o => o.Quality == ItemQuality.Rare);
        vm.AutoLeaveShopEnabled = false;
        vm.AutoSellEnabled = false;
        vm.SelectedAutoSellQualityOption = vm.AutoSellQualityOptions.Single(o => o.Quality == ItemQuality.Fine);
        vm.AutoRestockPotionEnabled = false;
        vm.AutoRestockPotionCountValue = 9;
        vm.RequirePotionRestockForReexpedition = false;
        vm.AutoSelectStartFloorEnabled = false;

        Assert.Equal([(false, 8), (false, 12)], commands.TargetFloorRetreatCalls);
        Assert.Equal([(false, 0.65), (false, 0.40)], commands.AutoPotionCalls);
        Assert.Equal([(false, ItemQuality.Fine), (false, ItemQuality.Rare)], commands.LootQualityFilterCalls);
        Assert.Equal([false], commands.AutoLeaveShopCalls);
        Assert.Equal([(false, ItemQuality.Normal), (false, ItemQuality.Fine)], commands.AutoSellCalls);
        Assert.Equal([(false, 5), (false, 9)], commands.AutoRestockPotionCalls);
        Assert.Equal([false], commands.RequirePotionRestockCalls);
        Assert.Equal([false], commands.AutoSelectStartFloorCalls);
    }

    [Fact]
    public void UiStateStore_DetectsChangesToAllExtendedAutomationFields()
    {
        var store = new UiStateStore();
        int notifyCount = 0;
        store.Subscribe(_ => notifyCount++);

        var current = MakeState(GameState.InBase);
        store.Update(current);
        int baseline = notifyCount;

        // Identical state must not notify
        store.Update(current with { });
        Assert.Equal(baseline, notifyCount);

        var updates = new Func<UiState, UiState>[]
        {
            s => s with { TargetFloorRetreatEnabled = true },
            s => s with { TargetFloor = 10 },
            s => s with { AutoPotionEnabled = true },
            s => s with { AutoPotionHpThreshold = 0.7 },
            s => s with { LootQualityFilterEnabled = true },
            s => s with { MinimumLootQuality = ItemQuality.Fine },
            s => s with { AutoLeaveShopEnabled = true },
            s => s with { AutoSellEnabled = true },
            s => s with { AutoSellMaxQuality = ItemQuality.Normal },
            s => s with { AutoRestockPotionEnabled = true },
            s => s with { AutoRestockPotionCount = 6 },
            s => s with { RequirePotionRestockForReexpedition = true },
            s => s with { AutoSelectStartFloorEnabled = true },
        };

        for (int i = 0; i < updates.Length; i++)
        {
            current = updates[i](current);
            store.Update(current);
            Assert.Equal(baseline + i + 1, notifyCount);
        }
    }

    // ══════════════════════════════════════════════
    //  Phase 3 Step 5: Immortality UI
    // ══════════════════════════════════════════════

    [Fact]
    public void Base_ImmortalityRitualCommands_RouteThroughIGameCommands_ForPartyAndReserve()
    {
        var store = new UiStateStore();
        var commands = new StubGameCommands();
        var vm = new BasePanelViewModel(store, commands);

        var eligibleLead = MakePlayer(name: "Veteran", level: 10, gold: 600) with
        {
            ImmortalityStatusText = "不死化条件 Lv10/10✓ 熟練30/30✓ 最深11/11✓ 指輪世代2/2✓",
            CanPerformImmortalityRitual = true
        };
        var ineligibleMember = MakePlayer(name: "Rookie", level: 2, gold: 0) with
        {
            ImmortalityStatusText = "不死化条件 Lv2/10✗ 熟練0/30✗ 最深11/11✓ 指輪世代0/2✗",
            CanPerformImmortalityRitual = false
        };
        var eligibleReserve = MakePlayer(name: "BackupVet", level: 10, gold: 0) with
        {
            ImmortalityStatusText = "不死化条件 Lv10/10✓ 熟練30/30✓ 最深11/11✓ 指輪世代2/2✓",
            CanPerformImmortalityRitual = true
        };

        store.Update(UiState.Initial with
        {
            Mode = GameState.InBase,
            Players = [eligibleLead, ineligibleMember],
            ReservePlayers = [eligibleReserve],
            PartyTotalGold = 600,
            IronOreCount = 10
        });

        Assert.Equal(2, vm.PartyMembers.Count);
        Assert.True(vm.PartyMembers[0].HasImmortalityStatus);
        Assert.Contains("Lv10/10✓", vm.PartyMembers[0].ImmortalityStatusText);
        Assert.True(vm.PartyMembers[0].ShowImmortalityRitualButton);
        Assert.True(vm.PartyMembers[0].CanPerformImmortalityRitual);
        Assert.Contains("500G", vm.PartyMembers[0].ImmortalityRitualLabel);
        Assert.Contains("鉄鉱石x10", vm.PartyMembers[0].ImmortalityRitualLabel);
        vm.PartyMembers[0].PerformImmortalityRitualCommand.Execute(null);

        Assert.False(vm.PartyMembers[1].CanPerformImmortalityRitual);
        Assert.False(vm.PartyMembers[1].PerformImmortalityRitualCommand.CanExecute(null));

        Assert.Single(vm.ReserveMembers);
        Assert.True(vm.ReserveMembers[0].ShowImmortalityRitualButton);
        Assert.True(vm.ReserveMembers[0].CanPerformImmortalityRitual);
        vm.ReserveMembers[0].PerformImmortalityRitualCommand.Execute(null);

        Assert.Equal([eligibleLead.PlayerId, eligibleReserve.PlayerId], commands.PerformImmortalityRitualCalls);
    }

    [Fact]
    public void Base_ImmortalMembers_HideRitualButton_DisableRetireAndPurify_AndShowBlessingState()
    {
        var store = new UiStateStore();
        var commands = new StubGameCommands();
        var vm = new BasePanelViewModel(store, commands);

        var immortalLead = MakePlayer(name: "Eternal", level: 12, gold: 1000) with
        {
            EquippedAccessory = "Ancestorsの呪いの指輪",
            IsAccessoryCurseBound = true,
            AccessoryCurseRemovalCost = 100,
            IsImmortal = true,
            ImmortalReviveAvailable = true,
            ImmortalityStatusText = "不死化済み",
            CanPerformImmortalityRitual = false
        };
        var immortalReserve = MakePlayer(name: "Sleeper", level: 11, gold: 0) with
        {
            IsImmortal = true,
            ImmortalReviveAvailable = false,
            ImmortalityStatusText = "不死化済み",
            CanPerformImmortalityRitual = false
        };

        store.Update(UiState.Initial with
        {
            Mode = GameState.InBase,
            Players = [immortalLead],
            ReservePlayers = [immortalReserve],
            PartyTotalGold = 1000
        });

        Assert.False(vm.CanPurifyAccessory);
        Assert.Contains("解呪不可", vm.PurifyAccessoryLabel);

        var leadRow = Assert.Single(vm.PartyMembers);
        Assert.True(leadRow.IsImmortal);
        Assert.Contains("【不死】", leadRow.DisplayText);
        Assert.Contains("[加護:有]", leadRow.DisplayText);
        Assert.False(leadRow.ShowImmortalityRitualButton);
        Assert.False(leadRow.CanRetire);
        Assert.False(leadRow.RetireCommand.CanExecute(null));

        var reserveRow = Assert.Single(vm.ReserveMembers);
        Assert.True(reserveRow.IsImmortal);
        Assert.Contains("【不死】", reserveRow.DisplayText);
        Assert.Contains("[加護:無]", reserveRow.DisplayText);
        Assert.False(reserveRow.ShowImmortalityRitualButton);
        Assert.False(reserveRow.CanRetire);
        Assert.False(reserveRow.RetireCommand.CanExecute(null));
    }

    [Fact]
    public void Projection_EndToEnd_ShowsLiveImmortalityConditions_AndPlayerInfoStatus()
    {
        var engine = new GameEngine();
        engine.StartNewGame(["Gen1", "Gen2", "Candidate"], seed: 42, startInBase: true);
        engine.Session.AutoRelaunchInBase = false;

        var gen1 = engine.Session.Party.Members[0];
        gen1.Level = 5;
        gen1.CombatProficiency = 10;
        Assert.True(engine.RetireAdventurer(gen1.Id, out var gen1Ring));

        var gen2 = engine.Session.Party.Members[0];
        gen2.Level = 6;
        gen2.CombatProficiency = 12;
        Assert.True(engine.EquipItemInstance(gen2.Id, gen1Ring!.InstanceId));
        Assert.True(engine.RetireAdventurer(gen2.Id, out var gen2Ring));

        var candidate = engine.Session.Party.Members[0];
        candidate.Level = 10;
        candidate.CombatProficiency = 30;
        candidate.Gold = 600;
        engine.Session.DeepestFloorReached = 11;
        Assert.True(engine.EquipItemInstance(candidate.Id, gen2Ring!.InstanceId));
        InventoryService.AddItem(
            engine.Session.GetSharedInventory(InventoryKind.Stash),
            "iron_ore",
            10,
            engine.ItemRegistry);

        var store = new UiStateStore();
        var commands = new StubGameCommands();
        var baseVm = new BasePanelViewModel(store, commands);
        var playerInfo = new PlayerInfoPanelViewModel(store, commands);

        store.Update(UiStateProjection.FromEngine(engine));

        var row = Assert.Single(baseVm.PartyMembers);
        Assert.True(row.CanPerformImmortalityRitual);
        Assert.Contains("指輪世代2/2✓", row.ImmortalityStatusText);
        Assert.DoesNotContain("【不死】", playerInfo.PlayerStats);

        // Perform ritual and re-project
        Assert.True(engine.PerformImmortalityRitual(candidate.Id));
        store.Update(UiStateProjection.FromEngine(engine));

        var immortalRow = Assert.Single(baseVm.PartyMembers);
        Assert.True(immortalRow.IsImmortal);
        Assert.False(immortalRow.ShowImmortalityRitualButton);
        Assert.Equal("不死化済み", immortalRow.ImmortalityStatusText);
        Assert.Contains("状態: 【不死】 (加護:有)", playerInfo.PlayerStats);

        // Leaving base disables CanPerformImmortalityRitual projection on eligible mortal
        candidate.IsImmortal = false;
        engine.Session.Party.Members[0].Gold = 600;
        InventoryService.AddItem(
            engine.Session.GetSharedInventory(InventoryKind.Stash),
            "iron_ore",
            10,
            engine.ItemRegistry);
        engine.LaunchExpedition();
        var dungeonState = UiStateProjection.FromEngine(engine);
        Assert.False(dungeonState.Players[0].CanPerformImmortalityRitual);
    }
}
