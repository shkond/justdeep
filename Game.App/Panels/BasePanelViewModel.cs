using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Game.Core;

namespace Game.App.Panels;

/// <summary>
/// Base (拠点) panel — visible only during InBase mode.
/// Shows HP recovery progress, loot settlement/stash summary, and expedition button.
/// </summary>
public partial class BasePanelViewModel : PanelViewModelBase
{
    public override string PanelId => "Base";
    public override string Title => "拠点";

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

    public BasePanelViewModel(IUiStateStore store, IGameCommands commands)
        : base(store, commands)
    {
    }

    protected override void OnStateChanged(UiState state)
    {
        IsVisible = state.Mode == GameState.InBase;

        if (IsVisible)
        {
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
        }
    }

    [RelayCommand]
    private void LaunchExpedition()
    {
        Commands.LaunchExpedition();
    }
}
