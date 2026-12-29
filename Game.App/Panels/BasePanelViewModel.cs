using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Game.Core;
using Game.Core.Adventurers;
using Game.Core.Crafting;
using Game.Core.Items;

namespace Game.App.Panels;

public sealed class CraftingPolicyOptionViewModel
{
    public CraftingPolicy Policy { get; }
    public string Label { get; }
    public string Description { get; }

    public CraftingPolicyOptionViewModel(CraftingPolicy policy, string label, string description)
    {
        Policy = policy;
        Label = label;
        Description = description;
    }

    public override string ToString() => Label;
}

public sealed class RoleOptionViewModel
{
    public AdventurerRole? Role { get; }
    public string Label { get; }

    public RoleOptionViewModel(AdventurerRole? role, string label)
    {
        Role = role;
        Label = label;
    }

    public override string ToString() => Label;
}

internal static class MemberRoleUiHelper
{
    public static IReadOnlyList<RoleOptionViewModel> BuildRoleOptions(PlayerSnapshot player)
    {
        var options = new List<RoleOptionViewModel> { new(null, "未任命") };

        if (player.RoleAptitudes is { Count: > 0 })
        {
            foreach (var aptitude in player.RoleAptitudes)
            {
                options.Add(new RoleOptionViewModel(aptitude.Role, $"{aptitude.DisplayName} (適性:{aptitude.Score})"));
            }
        }
        else
        {
            foreach (var role in Enum.GetValues<AdventurerRole>())
            {
                options.Add(new RoleOptionViewModel(role, RoleAptitude.GetDisplayName(role)));
            }
        }

        return options;
    }

    public static string FormatStatsText(PlayerSnapshot player)
    {
        var s = player.EffectiveStats ?? player.Stats;
        if (s is null) return "";
        return $"STR:{s.STR} DEX:{s.DEX} INT:{s.INT} SEN:{s.SEN} END:{s.END} WIL:{s.WIL}";
    }

    public static string FormatRecommendedRolesText(PlayerSnapshot player)
        => string.IsNullOrEmpty(player.RecommendedRolesSummary)
            ? ""
            : $"おすすめ役職: {player.RecommendedRolesSummary}";

    public static string FormatTraitsText(PlayerSnapshot player)
        => string.IsNullOrEmpty(player.TraitsSummary)
            ? ""
            : $"特性: {player.TraitsSummary}";

    public static string FormatProficienciesText(PlayerSnapshot player)
        => string.IsNullOrEmpty(player.ProficienciesSummary)
            ? ""
            : $"熟練: {player.ProficienciesSummary}";
}

public sealed class EquipmentItemRowViewModel
{
    public string DisplayText { get; }
    public IRelayCommand EquipCommand { get; }

    public EquipmentItemRowViewModel(InventoryItemSnapshot item, Guid targetPlayerId, IGameCommands commands)
    {
        var slotPrefix = item.Slot.HasValue ? $"[{EquipmentSlotHelper.GetDisplayName(item.Slot.Value)}] " : "";
        var formattedName = ItemQualityHelper.FormatItemName(item.Name, item.Quality, item.UpgradeLevel, item.Specialization);
        DisplayText = $"{slotPrefix}{formattedName} x{item.Quantity}";
        EquipCommand = new RelayCommand(() => commands.EquipItem(targetPlayerId, item.DefinitionId));
    }
}

public sealed class CraftingRecipeRowViewModel
{
    public string DisplayText { get; }
    public string CostText { get; }
    public bool CanCraft { get; }
    public IRelayCommand CraftCommand { get; }

    public CraftingRecipeRowViewModel(
        CraftingRecipeSnapshot recipe,
        CraftingPolicy policy,
        string costSummary,
        bool canCraft,
        IGameCommands commands)
    {
        DisplayText = $"{recipe.Name} → {recipe.OutputName}";
        CostText = $"必要: {costSummary}";
        CanCraft = canCraft;
        CraftCommand = new RelayCommand(() => commands.CraftItem(recipe.RecipeId, policy), () => canCraft);
    }
}

public sealed partial class PartyMemberRowViewModel : ObservableObject
{
    private readonly Guid _playerId;
    private AdventurerRole? _currentRole;
    private readonly IGameCommands _commands;
    private readonly bool _isInitializing;

    public string DisplayText { get; }
    public string StatsText { get; }
    public string RecommendedRolesText { get; }
    public string TraitsText { get; }
    public string ProficienciesText { get; }
    public IReadOnlyList<RoleOptionViewModel> RoleOptions { get; }
    public bool CanRemove { get; }
    public IRelayCommand RemoveCommand { get; }

    [ObservableProperty]
    private RoleOptionViewModel? _selectedRoleOption;

    public PartyMemberRowViewModel(PlayerSnapshot player, bool canRemove, IGameCommands commands)
    {
        _playerId = player.PlayerId;
        _currentRole = player.AssignedRole;
        _commands = commands;
        _isInitializing = true;

        DisplayText = $"{player.Name} [{player.AssignedRoleName}] (Lv.{player.Level} HP:{player.CurrentHp}/{player.MaxHp} ATK:{player.Attack} DEF:{player.Defense} 運搬:{player.CarryCapacity:F0})";
        StatsText = MemberRoleUiHelper.FormatStatsText(player);
        RecommendedRolesText = MemberRoleUiHelper.FormatRecommendedRolesText(player);
        TraitsText = MemberRoleUiHelper.FormatTraitsText(player);
        ProficienciesText = MemberRoleUiHelper.FormatProficienciesText(player);
        RoleOptions = MemberRoleUiHelper.BuildRoleOptions(player);
        SelectedRoleOption = RoleOptions.FirstOrDefault(o => o.Role == _currentRole) ?? RoleOptions[0];
        CanRemove = canRemove;
        RemoveCommand = new RelayCommand(() => commands.RemoveFromParty(player.PlayerId), () => canRemove);

        _isInitializing = false;
    }

    partial void OnSelectedRoleOptionChanged(RoleOptionViewModel? value)
    {
        if (!_isInitializing && value is not null && value.Role != _currentRole)
        {
            _currentRole = value.Role;
            _commands.AssignRole(_playerId, value.Role);
        }
    }
}

public sealed partial class ReserveMemberRowViewModel : ObservableObject
{
    private readonly Guid _playerId;
    private AdventurerRole? _currentRole;
    private readonly IGameCommands _commands;
    private readonly bool _isInitializing;

    public string DisplayText { get; }
    public string StatsText { get; }
    public string RecommendedRolesText { get; }
    public string TraitsText { get; }
    public string ProficienciesText { get; }
    public IReadOnlyList<RoleOptionViewModel> RoleOptions { get; }
    public bool CanAdd { get; }
    public bool CanSwap { get; }
    public IRelayCommand AddCommand { get; }
    public IRelayCommand SwapWithLeaderCommand { get; }

    [ObservableProperty]
    private RoleOptionViewModel? _selectedRoleOption;

    public ReserveMemberRowViewModel(
        PlayerSnapshot reserve,
        bool canAdd,
        Guid? leaderId,
        IGameCommands commands)
    {
        _playerId = reserve.PlayerId;
        _currentRole = reserve.AssignedRole;
        _commands = commands;
        _isInitializing = true;

        DisplayText = $"{reserve.Name} [{reserve.AssignedRoleName}] (Lv.{reserve.Level} HP:{reserve.CurrentHp}/{reserve.MaxHp} 運搬:{reserve.CarryCapacity:F0})";
        StatsText = MemberRoleUiHelper.FormatStatsText(reserve);
        RecommendedRolesText = MemberRoleUiHelper.FormatRecommendedRolesText(reserve);
        TraitsText = MemberRoleUiHelper.FormatTraitsText(reserve);
        ProficienciesText = MemberRoleUiHelper.FormatProficienciesText(reserve);
        RoleOptions = MemberRoleUiHelper.BuildRoleOptions(reserve);
        SelectedRoleOption = RoleOptions.FirstOrDefault(o => o.Role == _currentRole) ?? RoleOptions[0];
        CanAdd = canAdd;
        CanSwap = leaderId.HasValue;
        AddCommand = new RelayCommand(() => commands.AddToParty(reserve.PlayerId), () => canAdd);
        SwapWithLeaderCommand = new RelayCommand(
            () =>
            {
                if (leaderId.HasValue)
                    commands.SwapPartyMember(leaderId.Value, reserve.PlayerId);
            },
            () => leaderId.HasValue);

        _isInitializing = false;
    }

    partial void OnSelectedRoleOptionChanged(RoleOptionViewModel? value)
    {
        if (!_isInitializing && value is not null && value.Role != _currentRole)
        {
            _currentRole = value.Role;
            _commands.AssignRole(_playerId, value.Role);
        }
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
    private IReadOnlyList<CraftingRecipeSnapshot> _cachedRecipes = [];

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
    private string _equippedShieldText = "盾: なし";

    [ObservableProperty]
    private string _equippedLegsText = "足: なし";

    [ObservableProperty]
    private string _equippedAccessoryText = "装飾品: なし";

    [ObservableProperty]
    private bool _canUnequipWeapon;

    [ObservableProperty]
    private bool _canUnequipArmor;

    [ObservableProperty]
    private bool _canUnequipShield;

    [ObservableProperty]
    private bool _canUnequipLegs;

    [ObservableProperty]
    private bool _canUnequipAccessory;

    [ObservableProperty]
    private bool _canEnhanceWeapon;

    [ObservableProperty]
    private string _enhanceWeaponLabel = "武器強化";

    [ObservableProperty]
    private CraftingPolicyOptionViewModel? _selectedCraftingPolicyOption;

    [ObservableProperty]
    private string _selectedCraftingPolicyDescription = "";

    [ObservableProperty]
    private string _activeCrafterSummary = "";

    [ObservableProperty]
    private string _materialQualitySummary = "";

    [ObservableProperty]
    private string _newMemberName = "";

    [ObservableProperty]
    private bool _canHireMember;

    public IReadOnlyList<CraftingPolicyOptionViewModel> CraftingPolicyOptions { get; }
    public ObservableCollection<EquipmentItemRowViewModel> EquippableItems { get; } = [];
    public ObservableCollection<CraftingRecipeRowViewModel> Recipes { get; } = [];
    public ObservableCollection<PartyMemberRowViewModel> PartyMembers { get; } = [];
    public ObservableCollection<ReserveMemberRowViewModel> ReserveMembers { get; } = [];
    public ObservableCollection<FacilityRowViewModel> Facilities { get; } = [];

    public BasePanelViewModel(IUiStateStore store, IGameCommands commands)
        : base(store, commands)
    {
        CraftingPolicyOptions = Enum.GetValues<CraftingPolicy>()
            .Select(policy =>
            {
                var spec = CraftingPolicyHelper.GetSpec(policy);
                return new CraftingPolicyOptionViewModel(policy, spec.DisplayName, spec.Description);
            })
            .ToArray();
        SelectedCraftingPolicyOption = CraftingPolicyOptions.First(o => o.Policy == CraftingPolicy.Standard);
        SelectedCraftingPolicyDescription = SelectedCraftingPolicyOption.Description;
    }

    partial void OnNewMemberNameChanged(string value)
    {
        UpdateCanHireMember();
    }

    partial void OnSelectedCraftingPolicyOptionChanged(CraftingPolicyOptionViewModel? value)
    {
        SelectedCraftingPolicyDescription = value?.Description ?? "";
        RebuildRecipes();
    }

    protected override void OnStateChanged(UiState state)
    {
        IsVisible = state.Mode == GameState.InBase;
        CanLoadGame = state.HasSaveData;

        if (!IsVisible) return;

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
        ActiveCrafterSummary = state.ActiveCrafterSummary;
        MaterialQualitySummary = state.MaterialQualitySummary;

        var potionTarget = state.Players.FirstOrDefault(p => p.CurrentHp > 0 && p.CurrentHp < p.MaxHp) ?? player;
        _potionTargetId = potionTarget?.PlayerId;
        CanUsePotion = potionTarget is not null
            && potionTarget.CurrentHp > 0
            && potionTarget.CurrentHp < potionTarget.MaxHp
            && (state.PotionCount > 0 || potionTarget.Gold >= 30);

        EquippedWeaponText = $"武器: {player?.EquippedWeapon ?? "なし"}";
        EquippedArmorText = $"防具: {player?.EquippedArmor ?? "なし"}";
        EquippedShieldText = $"盾: {player?.EquippedShield ?? "なし"}";
        EquippedLegsText = $"足: {player?.EquippedLegs ?? "なし"}";
        EquippedAccessoryText = $"装飾品: {player?.EquippedAccessory ?? "なし"}";
        CanUnequipWeapon = player?.EquippedWeapon is not null;
        CanUnequipArmor = player?.EquippedArmor is not null;
        CanUnequipShield = player?.EquippedShield is not null;
        CanUnequipLegs = player?.EquippedLegs is not null;
        CanUnequipAccessory = player?.EquippedAccessory is not null;

        int weaponUpgradeLevel = player?.WeaponUpgradeLevel ?? 0;
        int enhanceOreCost = 1 + weaponUpgradeLevel;
        int enhanceGoldCost = 30 * (1 + weaponUpgradeLevel);
        EnhanceWeaponLabel = $"武器強化 (鉄鉱石x{enhanceOreCost}, {enhanceGoldCost}G)";
        CanEnhanceWeapon = CanUnequipWeapon
            && state.IronOreCount >= enhanceOreCost
            && state.PartyTotalGold >= enhanceGoldCost;

        EquippableItems.Clear();
        if (_leaderId.HasValue && state.AvailableItems is not null)
        {
            foreach (var item in state.AvailableItems.Where(i => i.Category == ItemCategory.Equipment))
            {
                EquippableItems.Add(new EquipmentItemRowViewModel(item, _leaderId.Value, Commands));
            }
        }

        _cachedRecipes = state.CraftingRecipes ?? [];
        RebuildRecipes();

        PartyMembers.Clear();
        bool canRemove = state.Players.Count > 1;
        foreach (var member in state.Players)
        {
            PartyMembers.Add(new PartyMemberRowViewModel(member, canRemove, Commands));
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

    private void RebuildRecipes()
    {
        Recipes.Clear();
        var policy = SelectedCraftingPolicyOption?.Policy ?? CraftingPolicy.Standard;

        foreach (var recipe in _cachedRecipes)
        {
            string costText;
            bool canCraft;
            if (recipe.BaseGoldCost == 0 && string.IsNullOrEmpty(recipe.IngredientsSummary))
            {
                costText = recipe.CostSummary;
                canCraft = recipe.CanCraft;
            }
            else
            {
                int goldCost = CraftingPolicyHelper.GetEffectiveGoldCost(recipe.BaseGoldCost, policy);
                costText = goldCost > 0
                    ? (string.IsNullOrEmpty(recipe.IngredientsSummary)
                        ? $"{goldCost}G"
                        : $"{recipe.IngredientsSummary}, {goldCost}G")
                    : recipe.IngredientsSummary;
                canCraft = recipe.HasIngredients && _partyTotalGold >= goldCost;
            }

            Recipes.Add(new CraftingRecipeRowViewModel(recipe, policy, costText, canCraft, Commands));
        }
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
    private void UnequipShield()
    {
        if (_leaderId.HasValue)
        {
            Commands.UnequipItem(_leaderId.Value, EquipmentSlot.Shield);
        }
    }

    [RelayCommand]
    private void UnequipLegs()
    {
        if (_leaderId.HasValue)
        {
            Commands.UnequipItem(_leaderId.Value, EquipmentSlot.Legs);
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
