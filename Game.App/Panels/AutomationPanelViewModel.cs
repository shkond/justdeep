using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Game.Core;
using Game.Core.Automation;
using Game.Core.Items;

namespace Game.App.Panels;

public sealed record QualityFilterOption(ItemQuality Quality, string DisplayName);

/// <summary>
/// Automation settings panel — lets the user configure expedition rules
/// (auto-return, HP threshold, target floor, auto-potion, loot quality filter, auto-leave shop)
/// and base rules (auto-sell, potion restock, re-expedition conditions, auto start floor).
/// Visible when a game is active (not MainMenu or GameOver).
/// </summary>
public partial class AutomationPanelViewModel : PanelViewModelBase
{
    private bool _isSyncingFromStore;

    public override string PanelId => "Automation";
    public override string Title => "自動化設定";

    public IReadOnlyList<QualityFilterOption> LootQualityOptions { get; } =
    [
        new(ItemQuality.Poor, "粗悪以上"),
        new(ItemQuality.Normal, "通常以上"),
        new(ItemQuality.Fine, "上質以上"),
        new(ItemQuality.Rare, "希少以上"),
        new(ItemQuality.Legendary, "伝説のみ"),
    ];

    public IReadOnlyList<QualityFilterOption> AutoSellQualityOptions { get; } =
    [
        new(ItemQuality.Poor, "粗悪以下"),
        new(ItemQuality.Normal, "通常以下"),
        new(ItemQuality.Fine, "上質以下"),
        new(ItemQuality.Rare, "希少以下"),
    ];

    // ── Expedition rules ──

    [ObservableProperty]
    private bool _autoReturnEnabled = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RetreatHpThresholdText))]
    private double _retreatHpThresholdPercent = 30;

    [ObservableProperty]
    private bool _targetFloorRetreatEnabled;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TargetFloorText))]
    private double _targetFloorValue = 5;

    [ObservableProperty]
    private bool _autoPotionEnabled;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AutoPotionHpThresholdText))]
    private double _autoPotionHpThresholdPercent = 50;

    [ObservableProperty]
    private bool _lootQualityFilterEnabled;

    [ObservableProperty]
    private QualityFilterOption _selectedLootQualityOption;

    [ObservableProperty]
    private bool _autoLeaveShopEnabled;

    // ── Base rules ──

    [ObservableProperty]
    private bool _autoSellEnabled;

    [ObservableProperty]
    private QualityFilterOption _selectedAutoSellQualityOption;

    [ObservableProperty]
    private bool _autoRestockPotionEnabled;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AutoRestockPotionCountText))]
    private double _autoRestockPotionCountValue = 3;

    [ObservableProperty]
    private bool _autoReexpeditionEnabled = true;

    [ObservableProperty]
    private bool _requirePotionRestockForReexpedition;

    [ObservableProperty]
    private bool _autoSelectStartFloorEnabled;

    public string RetreatHpThresholdText => $"撤退HPしきい値: {Math.Round(RetreatHpThresholdPercent):0}%";
    public string TargetFloorText => $"目標階層: 第{Math.Clamp((int)Math.Round(TargetFloorValue), 1, AutomationSettings.MaxTargetFloor)}階";
    public string AutoPotionHpThresholdText => $"ポーション使用HP: {Math.Round(AutoPotionHpThresholdPercent):0}%";
    public string AutoRestockPotionCountText => $"補充目標数: {Math.Clamp((int)Math.Round(AutoRestockPotionCountValue), 0, AutomationSettings.MaxRestockPotionCount)}個";

    public AutomationPanelViewModel(IUiStateStore store, IGameCommands commands)
        : base(store, commands)
    {
        _selectedLootQualityOption = LootQualityOptions.First(o => o.Quality == ItemQuality.Normal);
        _selectedAutoSellQualityOption = AutoSellQualityOptions.First(o => o.Quality == ItemQuality.Poor);
    }

    protected override void OnStateChanged(UiState state)
    {
        IsVisible = state.Mode != GameState.MainMenu
                 && state.Mode != GameState.GameOver;

        try
        {
            _isSyncingFromStore = true;
            AutoReturnEnabled = state.AutoReturnEnabled;
            RetreatHpThresholdPercent = Math.Round(Math.Clamp(state.RetreatHpThreshold, 0.0, 1.0) * 100.0);
            TargetFloorRetreatEnabled = state.TargetFloorRetreatEnabled;
            TargetFloorValue = Math.Clamp(state.TargetFloor, 1, AutomationSettings.MaxTargetFloor);
            AutoPotionEnabled = state.AutoPotionEnabled;
            AutoPotionHpThresholdPercent = Math.Round(Math.Clamp(state.AutoPotionHpThreshold, 0.0, 1.0) * 100.0);
            LootQualityFilterEnabled = state.LootQualityFilterEnabled;
            SelectedLootQualityOption = LootQualityOptions.FirstOrDefault(o => o.Quality == state.MinimumLootQuality)
                ?? LootQualityOptions.First(o => o.Quality == ItemQuality.Normal);
            AutoLeaveShopEnabled = state.AutoLeaveShopEnabled;

            AutoSellEnabled = state.AutoSellEnabled;
            SelectedAutoSellQualityOption = AutoSellQualityOptions.FirstOrDefault(o => o.Quality == state.AutoSellMaxQuality)
                ?? AutoSellQualityOptions.First(o => o.Quality == ItemQuality.Poor);
            AutoRestockPotionEnabled = state.AutoRestockPotionEnabled;
            AutoRestockPotionCountValue = Math.Clamp(state.AutoRestockPotionCount, 0, AutomationSettings.MaxRestockPotionCount);
            AutoReexpeditionEnabled = state.AutoReexpeditionEnabled;
            RequirePotionRestockForReexpedition = state.RequirePotionRestockForReexpedition;
            AutoSelectStartFloorEnabled = state.AutoSelectStartFloorEnabled;
        }
        finally
        {
            _isSyncingFromStore = false;
        }
    }

    partial void OnAutoReturnEnabledChanged(bool value)
    {
        if (_isSyncingFromStore) return;
        Commands.SetAutoReturnEnabled(value);
    }

    partial void OnRetreatHpThresholdPercentChanged(double value)
    {
        if (_isSyncingFromStore) return;
        double clamped = Math.Clamp(Math.Round(value), 0.0, 100.0);
        Commands.SetRetreatHpThreshold(clamped / 100.0);
    }

    partial void OnTargetFloorRetreatEnabledChanged(bool value)
    {
        if (_isSyncingFromStore) return;
        int floor = Math.Clamp((int)Math.Round(TargetFloorValue), 1, AutomationSettings.MaxTargetFloor);
        Commands.SetTargetFloorRetreat(value, floor);
    }

    partial void OnTargetFloorValueChanged(double value)
    {
        if (_isSyncingFromStore) return;
        int floor = Math.Clamp((int)Math.Round(value), 1, AutomationSettings.MaxTargetFloor);
        Commands.SetTargetFloorRetreat(TargetFloorRetreatEnabled, floor);
    }

    partial void OnAutoPotionEnabledChanged(bool value)
    {
        if (_isSyncingFromStore) return;
        double clamped = Math.Clamp(Math.Round(AutoPotionHpThresholdPercent), 0.0, 100.0);
        Commands.SetAutoPotion(value, clamped / 100.0);
    }

    partial void OnAutoPotionHpThresholdPercentChanged(double value)
    {
        if (_isSyncingFromStore) return;
        double clamped = Math.Clamp(Math.Round(value), 0.0, 100.0);
        Commands.SetAutoPotion(AutoPotionEnabled, clamped / 100.0);
    }

    partial void OnLootQualityFilterEnabledChanged(bool value)
    {
        if (_isSyncingFromStore) return;
        Commands.SetLootQualityFilter(value, SelectedLootQualityOption.Quality);
    }

    partial void OnSelectedLootQualityOptionChanged(QualityFilterOption value)
    {
        if (value is null || _isSyncingFromStore) return;
        Commands.SetLootQualityFilter(LootQualityFilterEnabled, value.Quality);
    }

    partial void OnAutoLeaveShopEnabledChanged(bool value)
    {
        if (_isSyncingFromStore) return;
        Commands.SetAutoLeaveShopEnabled(value);
    }

    partial void OnAutoSellEnabledChanged(bool value)
    {
        if (_isSyncingFromStore) return;
        Commands.SetAutoSell(value, SelectedAutoSellQualityOption.Quality);
    }

    partial void OnSelectedAutoSellQualityOptionChanged(QualityFilterOption value)
    {
        if (value is null || _isSyncingFromStore) return;
        Commands.SetAutoSell(AutoSellEnabled, value.Quality);
    }

    partial void OnAutoRestockPotionEnabledChanged(bool value)
    {
        if (_isSyncingFromStore) return;
        int count = Math.Clamp((int)Math.Round(AutoRestockPotionCountValue), 0, AutomationSettings.MaxRestockPotionCount);
        Commands.SetAutoRestockPotion(value, count);
    }

    partial void OnAutoRestockPotionCountValueChanged(double value)
    {
        if (_isSyncingFromStore) return;
        int count = Math.Clamp((int)Math.Round(value), 0, AutomationSettings.MaxRestockPotionCount);
        Commands.SetAutoRestockPotion(AutoRestockPotionEnabled, count);
    }

    partial void OnAutoReexpeditionEnabledChanged(bool value)
    {
        if (_isSyncingFromStore) return;
        Commands.SetAutoReexpeditionEnabled(value);
    }

    partial void OnRequirePotionRestockForReexpeditionChanged(bool value)
    {
        if (_isSyncingFromStore) return;
        Commands.SetRequirePotionRestockForReexpedition(value);
    }

    partial void OnAutoSelectStartFloorEnabledChanged(bool value)
    {
        if (_isSyncingFromStore) return;
        Commands.SetAutoSelectStartFloorEnabled(value);
    }
}
