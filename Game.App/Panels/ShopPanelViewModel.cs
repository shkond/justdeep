using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Game.Core;

namespace Game.App.Panels;

public sealed partial class ShopItemRowViewModel : ObservableObject
{
    public string DefinitionId { get; }
    public string DisplayText { get; }
    public string Description { get; }
    public bool CanBuy { get; }
    public IRelayCommand BuyCommand { get; }

    public ShopItemRowViewModel(ShopItemSnapshot item, IGameCommands commands)
    {
        DefinitionId = item.DefinitionId;
        DisplayText = $"{item.Name}  {item.Price}G  (在庫: {item.Stock})";
        Description = item.Description;
        CanBuy = item.CanBuy;
        BuyCommand = new RelayCommand(() => commands.BuyShopItem(item.DefinitionId), () => item.CanBuy);
    }
}

/// <summary>
/// Dungeon shop panel — visible only during Shopping mode.
/// </summary>
public partial class ShopPanelViewModel : PanelViewModelBase
{
    public override string PanelId => "Shop";
    public override string Title => "ショップ";

    [ObservableProperty]
    private string _goldText = "所持ゴールド: 0G";

    public ObservableCollection<ShopItemRowViewModel> Items { get; } = [];

    public ShopPanelViewModel(IUiStateStore store, IGameCommands commands)
        : base(store, commands)
    {
    }

    protected override void OnStateChanged(UiState state)
    {
        IsVisible = state.Mode == GameState.Shopping;

        if (!IsVisible) return;

        GoldText = $"所持ゴールド: {state.PartyTotalGold}G";

        Items.Clear();
        if (state.ShopItems is not null)
        {
            foreach (var item in state.ShopItems)
            {
                Items.Add(new ShopItemRowViewModel(item, Commands));
            }
        }
    }

    [RelayCommand]
    private void LeaveShop()
    {
        Commands.LeaveShop();
    }
}
