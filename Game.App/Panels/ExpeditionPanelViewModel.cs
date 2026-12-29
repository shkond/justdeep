using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Game.Core;

namespace Game.App.Panels;

/// <summary>
/// Expedition / Returning panel — visible during InDungeon and Returning modes.
/// Shows progress, carried weight/loot, and manual retreat trigger.
/// </summary>
public partial class ExpeditionPanelViewModel : PanelViewModelBase
{
    public override string PanelId => "Expedition";
    public override string Title => "遠征";

    [ObservableProperty]
    private string _headerText = "";

    [ObservableProperty]
    private string _expeditionStatusText = "";

    [ObservableProperty]
    private string _carriedLootText = "";

    [ObservableProperty]
    private bool _canRetreat;

    public ExpeditionPanelViewModel(IUiStateStore store, IGameCommands commands)
        : base(store, commands)
    {
    }

    protected override void OnStateChanged(UiState state)
    {
        IsVisible = state.Mode == GameState.InDungeon || state.Mode == GameState.Returning;

        if (!IsVisible)
        {
            CanRetreat = false;
            return;
        }

        CarriedLootText = string.IsNullOrEmpty(state.CarriedItemsSummary)
            ? "戦利品: なし"
            : $"戦利品: {state.CarriedItemsSummary}";

        if (state.Mode == GameState.InDungeon)
        {
            HeaderText = "── 遠征中 ──";
            ExpeditionStatusText =
                $"ダンジョン 第{state.CurrentFloor}階（探索 {state.RoomsExplored}/5）\n" +
                $"所持重量: {state.PartyCarriedWeight:F1}/{state.PartyCarryCapacity:F1}";
            CanRetreat = true;
        }
        else
        {
            HeaderText = "── 帰還中 ──";
            ExpeditionStatusText =
                $"第{state.CurrentFloor}階から拠点へ帰還中…\n" +
                $"残り時間: {state.ReturnRemainingTime:F1} 秒";
            CanRetreat = false;
        }
    }

    [RelayCommand]
    private void Retreat()
    {
        Commands.Retreat();
    }
}
