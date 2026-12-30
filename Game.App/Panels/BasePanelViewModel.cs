using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Game.Core;
using Game.Core.Crafting;
using Game.Core.Dungeon;
using Game.Core.Immortality;
using Game.Core.Items;

namespace Game.App.Panels;

public sealed record StartFloorOption(int Floor, string DisplayName);

public sealed record CraftingPolicyOption(
    CraftingPolicy Policy,
    CraftingSpecialization Specialization,
    string DisplayName,
    string Description);

public sealed class EquipmentItemRowViewModel
{
    public string DisplayText { get; }
    public string DetailText { get; }
    public bool HasDetail { get; }
    public bool CanEquip { get; }
    public IRelayCommand EquipCommand { get; }

    public EquipmentItemRowViewModel(
        InventoryItemSnapshot item,
        Guid targetPlayerId,
        IGameCommands commands,
        bool canEquip = true)
    {
        CanEquip = canEquip;

        if (item.IsCursedRing)
        {
            DisplayText = $"【呪い】{item.Name}";
            DetailText = item.InheritanceSummary ?? "";
            HasDetail = !string.IsNullOrEmpty(DetailText);
            EquipCommand = new RelayCommand(
                () =>
                {
                    if (item.InstanceId.HasValue)
                    {
                        commands.EquipItemInstance(targetPlayerId, item.InstanceId.Value);
                    }
                    else
                    {
                        commands.EquipItem(targetPlayerId, item.DefinitionId);
                    }
                },
                () => canEquip);
        }
        else
        {
            var upgradeSuffix = item.UpgradeLevel > 0 ? $" +{item.UpgradeLevel}" : "";
            var specSuffix = item.SpecializationBonus.HasAnyBonus
                ? $" {item.SpecializationBonus.FormatCompactLabel()}"
                : "";
            DisplayText = $"{item.Name}{upgradeSuffix}{specSuffix} x{item.Quantity}";
            DetailText = "";
            HasDetail = false;
            EquipCommand = new RelayCommand(
                () =>
                {
                    if (item.InstanceId.HasValue)
                    {
                        commands.EquipItemInstance(targetPlayerId, item.InstanceId.Value);
                    }
                    else
                    {
                        commands.EquipItem(targetPlayerId, item.DefinitionId);
                    }
                },
                () => canEquip);
        }
    }
}

public sealed class CraftingRecipeRowViewModel
{
    public string DisplayText { get; }
    public string CostText { get; }
    public bool CanCraft { get; }
    public IRelayCommand CraftCommand { get; }

    public CraftingRecipeRowViewModel(CraftingRecipeSnapshot recipe, IGameCommands commands)
    {
        DisplayText = $"{recipe.Name} → {recipe.OutputName}";
        CostText = $"必要: {recipe.CostSummary}";
        CanCraft = recipe.CanCraft;
        CraftCommand = new RelayCommand(() => commands.CraftItem(recipe.RecipeId), () => recipe.CanCraft);
    }
}

public sealed class PartyMemberRowViewModel
{
    public string DisplayText { get; }
    public bool CanRemove { get; }
    public bool CanRetire { get; }
    public bool IsImmortal { get; }
    public string ImmortalityStatusText { get; }
    public bool HasImmortalityStatus { get; }
    public bool CanPerformImmortalityRitual { get; }
    public bool ShowImmortalityRitualButton { get; }
    public string ImmortalityRitualLabel { get; }
    public IRelayCommand RemoveCommand { get; }
    public IRelayCommand RetireCommand { get; }
    public IRelayCommand PerformImmortalityRitualCommand { get; }

    public PartyMemberRowViewModel(
        PlayerSnapshot player,
        bool canRemove,
        bool canRetire,
        IGameCommands commands)
    {
        var immortalPrefix = player.IsImmortal ? "【不死】" : "";
        var traitSuffix = string.IsNullOrEmpty(player.TraitName) ? "" : $" [{player.TraitName}/熟練{player.CombatProficiency}]";
        var accessorySuffix = player.EquippedAccessory is null ? "" : $" 飾:{player.EquippedAccessory}";
        var blessingSuffix = player.IsImmortal ? $" [加護:{(player.ImmortalReviveAvailable ? "有" : "無")}]" : "";
        DisplayText = $"{immortalPrefix}{player.Name} (Lv.{player.Level} HP:{player.CurrentHp}/{player.MaxHp} ATK:{player.Attack} DEF:{player.Defense}){traitSuffix}{accessorySuffix}{blessingSuffix}";
        CanRemove = canRemove;
        CanRetire = canRetire && !player.IsImmortal;
        IsImmortal = player.IsImmortal;
        ImmortalityStatusText = player.ImmortalityStatusText;
        HasImmortalityStatus = !string.IsNullOrEmpty(player.ImmortalityStatusText);
        CanPerformImmortalityRitual = player.CanPerformImmortalityRitual;
        ShowImmortalityRitualButton = !player.IsImmortal;
        ImmortalityRitualLabel = $"不死化の儀式 ({ImmortalityRules.FormatCost()})";
        RemoveCommand = new RelayCommand(() => commands.RemoveFromParty(player.PlayerId), () => canRemove);
        RetireCommand = new RelayCommand(() => commands.RetireAdventurer(player.PlayerId), () => CanRetire);
        PerformImmortalityRitualCommand = new RelayCommand(
            () => commands.PerformImmortalityRitual(player.PlayerId),
            () => player.CanPerformImmortalityRitual);
    }
}

public sealed class ReserveMemberRowViewModel
{
    public string DisplayText { get; }
    public bool CanAdd { get; }
    public bool CanSwap { get; }
    public bool CanRetire { get; }
    public bool IsImmortal { get; }
    public string ImmortalityStatusText { get; }
    public bool HasImmortalityStatus { get; }
    public bool CanPerformImmortalityRitual { get; }
    public bool ShowImmortalityRitualButton { get; }
    public string ImmortalityRitualLabel { get; }
    public IRelayCommand AddCommand { get; }
    public IRelayCommand SwapWithLeaderCommand { get; }
    public IRelayCommand RetireCommand { get; }
    public IRelayCommand PerformImmortalityRitualCommand { get; }

    public ReserveMemberRowViewModel(
        PlayerSnapshot reserve,
        bool canAdd,
        Guid? leaderId,
        IGameCommands commands)
    {
        var immortalPrefix = reserve.IsImmortal ? "【不死】" : "";
        var traitSuffix = string.IsNullOrEmpty(reserve.TraitName) ? "" : $" [{reserve.TraitName}/熟練{reserve.CombatProficiency}]";
        var accessorySuffix = reserve.EquippedAccessory is null ? "" : $" 飾:{reserve.EquippedAccessory}";
        var blessingSuffix = reserve.IsImmortal ? $" [加護:{(reserve.ImmortalReviveAvailable ? "有" : "無")}]" : "";
        DisplayText = $"{immortalPrefix}{reserve.Name} (Lv.{reserve.Level} HP:{reserve.CurrentHp}/{reserve.MaxHp}){traitSuffix}{accessorySuffix}{blessingSuffix}";
        CanAdd = canAdd;
        CanSwap = leaderId.HasValue;
        CanRetire = !reserve.IsImmortal;
        IsImmortal = reserve.IsImmortal;
        ImmortalityStatusText = reserve.ImmortalityStatusText;
        HasImmortalityStatus = !string.IsNullOrEmpty(reserve.ImmortalityStatusText);
        CanPerformImmortalityRitual = reserve.CanPerformImmortalityRitual;
        ShowImmortalityRitualButton = !reserve.IsImmortal;
        ImmortalityRitualLabel = $"不死化の儀式 ({ImmortalityRules.FormatCost()})";
        AddCommand = new RelayCommand(() => commands.AddToParty(reserve.PlayerId), () => canAdd);
        SwapWithLeaderCommand = new RelayCommand(
            () =>
            {
                if (leaderId.HasValue)
                    commands.SwapPartyMember(leaderId.Value, reserve.PlayerId);
            },
            () => leaderId.HasValue);
        RetireCommand = new RelayCommand(() => commands.RetireAdventurer(reserve.PlayerId), () => !reserve.IsImmortal);
        PerformImmortalityRitualCommand = new RelayCommand(
            () => commands.PerformImmortalityRitual(reserve.PlayerId),
            () => reserve.CanPerformImmortalityRitual);
    }
}

public sealed class FacilityRowViewModel
{
    public string DisplayText { get; }
    public string EffectText { get; }
    public string CostText { get; }
    public bool CanUpgrade { get; }
    public IRelayCommand UpgradeCommand { get; }

    public FacilityRowViewModel(FacilitySnapshot facility, IGameCommands commands)
    {
        DisplayText = $"{facility.Name} Lv.{facility.Level}/{facility.MaxLevel}";
        EffectText = facility.EffectSummary;
        CostText = $"強化: {facility.UpgradeCostSummary}";
        CanUpgrade = facility.CanUpgrade;
        UpgradeCommand = new RelayCommand(
            () => commands.UpgradeFacility(facility.FacilityType),
            () => facility.CanUpgrade);
    }
}

/// <summary>
/// Base (拠点) panel — visible only during InBase mode.
/// Shows HP recovery progress, loot settlement/stash summary, re-expedition button,
/// potion/equipment controls, crafting/enhancement, hiring/formation, and facility upgrades.
/// </summary>
public partial class BasePanelViewModel : PanelViewModelBase
{
    public override string PanelId => "Base";
    public override string Title => "拠点";

    private Guid? _leaderId;
    private Guid? _potionTargetId;
    private int _partyTotalGold;

    [ObservableProperty]
    private double _hpPercent = 100;

    [ObservableProperty]
    private string _baseStatusText = "";

    [ObservableProperty]
    private string _stashInfo = "";

    [ObservableProperty]
    private string _expeditionButtonText = "遠征へ出発";

    [ObservableProperty]
    private bool _canLaunchExpedition;

    [ObservableProperty]
    private bool _autoRelaunchInBase = true;

    [ObservableProperty]
    private bool _canLoadGame;

    [ObservableProperty]
    private string _resourceSummaryText = "";

    [ObservableProperty]
    private bool _canUsePotion;

    [ObservableProperty]
    private string _equippedWeaponText = "武器: なし";

    [ObservableProperty]
    private string _equippedArmorText = "防具: なし";

    [ObservableProperty]
    private string _equippedAccessoryText = "装飾品: なし";

    [ObservableProperty]
    private string _equippedAccessoryDetailText = "";

    [ObservableProperty]
    private bool _hasEquippedAccessoryDetails;

    [ObservableProperty]
    private bool _canUnequipWeapon;

    [ObservableProperty]
    private bool _canUnequipArmor;

    [ObservableProperty]
    private bool _canUnequipAccessory;

    [ObservableProperty]
    private bool _isAccessoryCurseBound;

    [ObservableProperty]
    private bool _canPurifyAccessory;

    [ObservableProperty]
    private string _purifyAccessoryLabel = "解呪して外す";

    [ObservableProperty]
    private bool _canEnhanceWeapon;

    [ObservableProperty]
    private string _enhanceWeaponLabel = "武器強化";

    [ObservableProperty]
    private string _newMemberName = "";

    [ObservableProperty]
    private bool _canHireMember;

    private bool _isSyncingFromStore;

    public IReadOnlyList<CraftingPolicyOption> PolicyOptions { get; } =
    [
        new(CraftingPolicy.Standard, CraftingSpecialization.Auto, "通常", "標準費用・標準品質"),
        new(CraftingPolicy.Careful, CraftingSpecialization.Auto, "丁寧", "費用1.5倍・高品質になりやすい"),
        new(CraftingPolicy.Rush, CraftingSpecialization.Auto, "急ぎ", "費用0.5倍・品質が下がりやすい"),
        new(CraftingPolicy.Specialized, CraftingSpecialization.Auto, "特化 (自動)", "費用1.3倍・部位に応じた補正を付与"),
        new(CraftingPolicy.Specialized, CraftingSpecialization.Attack, "特化 (攻撃)", "費用1.3倍・装備に攻撃補正を付与"),
        new(CraftingPolicy.Specialized, CraftingSpecialization.Defense, "特化 (防御)", "費用1.3倍・装備に防御補正を付与"),
        new(CraftingPolicy.Specialized, CraftingSpecialization.Hp, "特化 (HP)", "費用1.3倍・装備にHP補正を付与"),
    ];

    [ObservableProperty]
    private CraftingPolicyOption _selectedPolicyOption;

    [ObservableProperty]
    private string _selectedPolicyDescription = "標準費用・標準品質";

    public ObservableCollection<StartFloorOption> StartFloorOptions { get; } =
    [
        new(1, DungeonProgression.FormatStartFloorLabel(1))
    ];

    [ObservableProperty]
    private StartFloorOption? _selectedStartFloorOption;

    [ObservableProperty]
    private string _deepestFloorSummaryText = "最深到達: 第1階";

    public ObservableCollection<EquipmentItemRowViewModel> EquippableItems { get; } = [];
    public ObservableCollection<CraftingRecipeRowViewModel> Recipes { get; } = [];
    public ObservableCollection<PartyMemberRowViewModel> PartyMembers { get; } = [];
    public ObservableCollection<ReserveMemberRowViewModel> ReserveMembers { get; } = [];
    public ObservableCollection<FacilityRowViewModel> Facilities { get; } = [];

    public BasePanelViewModel(IUiStateStore store, IGameCommands commands)
        : base(store, commands)
    {
        _selectedPolicyOption = PolicyOptions[0];
        _selectedPolicyDescription = _selectedPolicyOption.Description;
        _selectedStartFloorOption ??= StartFloorOptions[0];
    }

    partial void OnSelectedStartFloorOptionChanged(StartFloorOption? value)
    {
        if (value is null || _isSyncingFromStore) return;
        Commands.SetStartFloor(value.Floor);
    }

    partial void OnSelectedPolicyOptionChanged(CraftingPolicyOption value)
    {
        if (value is null) return;
        SelectedPolicyDescription = value.Description;
        if (_isSyncingFromStore) return;
        Commands.SetCraftingPolicy(value.Policy, value.Specialization);
    }

    partial void OnNewMemberNameChanged(string value)
    {
        UpdateCanHireMember();
    }

    protected override void OnStateChanged(UiState state)
    {
        IsVisible = state.Mode == GameState.InBase;
        CanLoadGame = state.HasSaveData;

        if (!IsVisible) return;

        try
        {
            _isSyncingFromStore = true;
            var matchedOption = PolicyOptions.FirstOrDefault(o =>
                    o.Policy == state.SelectedCraftingPolicy
                    && (state.SelectedCraftingPolicy != CraftingPolicy.Specialized
                        || o.Specialization == state.SelectedCraftingSpecialization))
                ?? PolicyOptions[0];
            SelectedPolicyOption = matchedOption;
            SelectedPolicyDescription = matchedOption.Description;

            var unlockedFloors = state.UnlockedStartFloors is { Count: > 0 }
                ? state.UnlockedStartFloors
                : DungeonProgression.GetUnlockedStartFloors(state.DeepestFloorReached);
            if (StartFloorOptions.Count != unlockedFloors.Count
                || !StartFloorOptions.Select(o => o.Floor).SequenceEqual(unlockedFloors))
            {
                StartFloorOptions.Clear();
                foreach (var floor in unlockedFloors)
                {
                    StartFloorOptions.Add(new StartFloorOption(floor, DungeonProgression.FormatStartFloorLabel(floor)));
                }
            }

            SelectedStartFloorOption = StartFloorOptions.FirstOrDefault(o => o.Floor == state.SelectedStartFloor)
                ?? StartFloorOptions.FirstOrDefault();
            DeepestFloorSummaryText = $"最深到達: 第{state.DeepestFloorReached}階";
        }
        finally
        {
            _isSyncingFromStore = false;
        }

        var player = state.Players.Count > 0 ? state.Players[0] : null;
        _leaderId = player?.PlayerId;
        _partyTotalGold = state.PartyTotalGold;

        var hasPlayers = state.Players.Count > 0;
        var totalCurrentHp = state.Players.Sum(p => p.CurrentHp);
        var totalMaxHp = state.Players.Sum(p => p.MaxHp);
        var allFullyHealed = hasPlayers && state.Players.All(p => p.CurrentHp >= p.MaxHp);

        HpPercent = totalMaxHp > 0
            ? (double)totalCurrentHp / totalMaxHp * 100 : 0;
        CanLaunchExpedition = allFullyHealed;
        ExpeditionButtonText = state.ExpeditionCount == 0 ? "遠征へ出発" : "再遠征する";
        BaseStatusText = !hasPlayers
            ? "休息中… プレイヤー情報なし"
            : allFullyHealed
                ? "HP全回復！ 遠征の準備が整った。"
                : $"休息中… HP: {totalCurrentHp}/{totalMaxHp}";

        var stashText = string.IsNullOrEmpty(state.StashSummary)
            ? "倉庫: 空"
            : $"倉庫: {state.StashSummary}";

        StashInfo = string.IsNullOrEmpty(state.LastSettlementSummary)
            ? stashText
            : $"前回の精算: {state.LastSettlementSummary}\n{stashText}";

        AutoRelaunchInBase = state.AutoRelaunchInBase;
        ResourceSummaryText = $"資金: {state.PartyTotalGold}G  |  ポーション: {state.PotionCount}  |  鉄鉱石: {state.IronOreCount}";

        var potionTarget = state.Players.FirstOrDefault(p => p.CurrentHp > 0 && p.CurrentHp < p.MaxHp) ?? player;
        _potionTargetId = potionTarget?.PlayerId;
        CanUsePotion = potionTarget is not null
            && potionTarget.CurrentHp > 0
            && potionTarget.CurrentHp < potionTarget.MaxHp
            && (state.PotionCount > 0 || potionTarget.Gold >= 30);

        EquippedWeaponText = $"武器: {player?.EquippedWeapon ?? "なし"}";
        EquippedArmorText = $"防具: {player?.EquippedArmor ?? "なし"}";
        EquippedAccessoryText = $"装飾品: {player?.EquippedAccessory ?? "なし"}";
        EquippedAccessoryDetailText = player?.EquippedAccessoryDetails ?? "";
        HasEquippedAccessoryDetails = !string.IsNullOrEmpty(EquippedAccessoryDetailText);

        CanUnequipWeapon = player?.EquippedWeapon is not null;
        CanUnequipArmor = player?.EquippedArmor is not null;
        IsAccessoryCurseBound = player?.IsAccessoryCurseBound == true;
        CanUnequipAccessory = player?.EquippedAccessory is not null && !IsAccessoryCurseBound;

        bool isLeaderImmortal = player?.IsImmortal == true;
        int purifyCost = player?.AccessoryCurseRemovalCost ?? 0;
        PurifyAccessoryLabel = IsAccessoryCurseBound
            ? (isLeaderImmortal ? "魂と融合(解呪不可)" : $"解呪して外す ({purifyCost}G)")
            : "解呪して外す";
        CanPurifyAccessory = IsAccessoryCurseBound && !isLeaderImmortal && state.PartyTotalGold >= purifyCost;

        int weaponUpgradeLevel = player?.WeaponUpgradeLevel ?? 0;
        int enhanceOreCost = 1 + weaponUpgradeLevel;
        int enhanceGoldCost = CraftingCalculator.GetGoldCost(
            30 * (1 + weaponUpgradeLevel),
            state.SelectedCraftingPolicy);
        var enhancePolicySuffix = state.SelectedCraftingPolicy == CraftingPolicy.Standard
            ? ""
            : $" [{CraftingPolicyHelper.FormatPolicyLabel(state.SelectedCraftingPolicy, state.SelectedCraftingSpecialization)}]";
        EnhanceWeaponLabel = $"武器強化{enhancePolicySuffix} (鉄鉱石x{enhanceOreCost}, {enhanceGoldCost}G)";
        CanEnhanceWeapon = CanUnequipWeapon
            && state.IronOreCount >= enhanceOreCost
            && state.PartyTotalGold >= enhanceGoldCost;

        EquippableItems.Clear();
        if (_leaderId.HasValue && state.AvailableItems is not null)
        {
            foreach (var item in state.AvailableItems.Where(i => i.Category == ItemCategory.Equipment))
            {
                bool canEquipItem = !(item.Slot == EquipmentSlot.Accessory && IsAccessoryCurseBound);
                EquippableItems.Add(new EquipmentItemRowViewModel(item, _leaderId.Value, Commands, canEquipItem));
            }
        }

        Recipes.Clear();
        if (state.CraftingRecipes is not null)
        {
            foreach (var recipe in state.CraftingRecipes)
            {
                Recipes.Add(new CraftingRecipeRowViewModel(recipe, Commands));
            }
        }

        PartyMembers.Clear();
        bool canRemove = state.Players.Count > 1;
        int totalRosterCount = state.Players.Count + (state.ReservePlayers?.Count ?? 0);
        bool canRetirePartyMember = totalRosterCount > 1;
        foreach (var member in state.Players)
        {
            PartyMembers.Add(new PartyMemberRowViewModel(member, canRemove, canRetirePartyMember && !member.IsImmortal, Commands));
        }

        ReserveMembers.Clear();
        bool canAdd = state.Players.Count < Party.MaxMembers;
        if (state.ReservePlayers is not null)
        {
            foreach (var reserve in state.ReservePlayers)
            {
                ReserveMembers.Add(new ReserveMemberRowViewModel(reserve, canAdd, _leaderId, Commands));
            }
        }

        Facilities.Clear();
        if (state.Facilities is not null)
        {
            foreach (var facility in state.Facilities)
            {
                Facilities.Add(new FacilityRowViewModel(facility, Commands));
            }
        }

        UpdateCanHireMember();
    }

    private void UpdateCanHireMember()
    {
        CanHireMember = !string.IsNullOrWhiteSpace(NewMemberName)
            && _partyTotalGold >= GameEngine.HireMemberGoldCost;
    }

    [RelayCommand]
    private void LaunchExpedition()
    {
        Commands.LaunchExpedition();
    }

    [RelayCommand]
    private void ToggleAutoRelaunch()
    {
        Commands.SetAutoRelaunchInBase(!AutoRelaunchInBase);
    }

    [RelayCommand]
    private void UsePotion()
    {
        if (_potionTargetId.HasValue)
        {
            Commands.UsePotion(_potionTargetId.Value);
        }
    }

    [RelayCommand]
    private void UnequipWeapon()
    {
        if (_leaderId.HasValue)
        {
            Commands.UnequipItem(_leaderId.Value, EquipmentSlot.Weapon);
        }
    }

    [RelayCommand]
    private void UnequipArmor()
    {
        if (_leaderId.HasValue)
        {
            Commands.UnequipItem(_leaderId.Value, EquipmentSlot.Armor);
        }
    }

    [RelayCommand]
    private void UnequipAccessory()
    {
        if (_leaderId.HasValue)
        {
            Commands.UnequipItem(_leaderId.Value, EquipmentSlot.Accessory);
        }
    }

    [RelayCommand]
    private void PurifyAccessory()
    {
        if (_leaderId.HasValue)
        {
            Commands.PurifyCursedRing(_leaderId.Value);
        }
    }

    [RelayCommand]
    private void EnhanceWeapon()
    {
        if (_leaderId.HasValue)
        {
            Commands.EnhanceEquippedItem(_leaderId.Value, EquipmentSlot.Weapon);
        }
    }

    [RelayCommand]
    private void HireMember()
    {
        if (string.IsNullOrWhiteSpace(NewMemberName)) return;
        Commands.HireMember(NewMemberName);
        NewMemberName = "";
    }

    [RelayCommand]
    private void SaveGame()
    {
        Commands.SaveGame();
    }

    [RelayCommand]
    private void LoadGame()
    {
        Commands.LoadGame();
    }
}
