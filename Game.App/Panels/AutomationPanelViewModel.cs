using System;
using CommunityToolkit.Mvvm.ComponentModel;
using Game.Core;

namespace Game.App.Panels;

/// <summary>
/// Automation settings panel — lets the user configure retreat HP threshold,
/// auto-return, and auto-reexpedition behavior.
/// Visible when a game is active (not MainMenu or GameOver).
/// </summary>
public partial class AutomationPanelViewModel : PanelViewModelBase
{
    private bool _isSyncingFromStore;

    public override string PanelId => "Automation";
    public override string Title => "自動化設定";

    [ObservableProperty]
    private bool _autoReturnEnabled = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RetreatHpThresholdText))]
    private double _retreatHpThresholdPercent = 30;

    [ObservableProperty]
    private bool _autoReexpeditionEnabled = true;

    public string RetreatHpThresholdText => $"撤退HPしきい値: {Math.Round(RetreatHpThresholdPercent):0}%";

    public AutomationPanelViewModel(IUiStateStore store, IGameCommands commands)
        : base(store, commands)
    {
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
            AutoReexpeditionEnabled = state.AutoReexpeditionEnabled;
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

    partial void OnAutoReexpeditionEnabledChanged(bool value)
    {
        if (_isSyncingFromStore) return;
        Commands.SetAutoReexpeditionEnabled(value);
    }
}
