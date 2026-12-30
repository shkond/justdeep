using Game.Core.Items;
using Game.Core.Save;
using Game.Core.Shop;

namespace Game.Core.States;

/// <summary>
/// Shopping mode — pauses dungeon progression while the party buys items.
/// </summary>
public class ShoppingMode : IGameMode
{
    public GameState ModeId => GameState.Shopping;
    public double ActionInterval => 1.0;
    public double ActionTimer { get; set; }

    private List<ShopStockItem> _stockSnapshot = [];

    public ShoppingMode(IEnumerable<ShopStockItem>? initialStock = null)
    {
        if (initialStock is not null)
        {
            _stockSnapshot = initialStock
                .Select(s => new ShopStockItem(s.DefinitionId, s.Price, s.Stock))
                .ToList();
        }
    }

    public void Enter(GameSession session, GameEngine engine)
    {
        ActionTimer = 0;

        if (session.CurrentShopStock.Count == 0)
        {
            var generated = engine.ItemRegistry.GetAll()
                .Where(d => d.BasePrice > 0)
                .OrderBy(d => d.Category)
                .ThenBy(d => d.Id, StringComparer.Ordinal)
                .Select(d => new ShopStockItem(
                    definitionId: d.Id,
                    price: d.BasePrice,
                    stock: d.Category == ItemCategory.Equipment ? 1 : 5))
                .ToList();

            session.CurrentShopStock = generated;
        }

        SyncSnapshot(session);
        session.AddToLog("ショップに入った。商品を選んで購入できる。");
    }

    public void ExecuteAction(GameSession session, GameEngine engine)
    {
        // Progression is paused while shopping; keep snapshot in sync for save/load.
        SyncSnapshot(session);

        if (engine.Automation.AutoLeaveShopEnabled)
        {
            engine.LeaveShop();
        }
    }

    public void Exit(GameSession session, GameEngine engine)
    {
        session.CurrentShopStock.Clear();
        _stockSnapshot = [];
    }

    public ModeStateData ToSaveData() => new ShoppingModeData
    {
        ActionTimer = ActionTimer,
        Stock = _stockSnapshot
            .Select(s => new ShopStockSaveData
            {
                DefinitionId = s.DefinitionId,
                Price = s.Price,
                Stock = s.Stock
            })
            .ToList()
    };

    internal void SyncSnapshot(GameSession session)
    {
        _stockSnapshot = session.CurrentShopStock
            .Select(s => new ShopStockItem(s.DefinitionId, s.Price, s.Stock))
            .ToList();
    }
}
