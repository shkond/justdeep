using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Game.Core;

namespace Game.App.Panels;

/// <summary>
/// Main menu panel — visible before game start and on game over.
/// Handles game start and load commands.
/// </summary>
public partial class MainMenuPanelViewModel : PanelViewModelBase
{
    public override string PanelId => "MainMenu";
    public override string Title => "メインメニュー";

    [ObservableProperty]
    private bool _canLoadGame;

    public MainMenuPanelViewModel(IUiStateStore store, IGameCommands commands)
        : base(store, commands)
    {
    }

    protected override void OnStateChanged(UiState state)
    {
        IsVisible = state.Mode == GameState.MainMenu
                 || state.Mode == GameState.GameOver;
        CanLoadGame = state.HasSaveData;
    }

    [RelayCommand]
    private void StartGame()
    {
        Commands.StartGame();
    }

    [RelayCommand]
    private void LoadGame()
    {
        Commands.LoadGame();
    }
}
