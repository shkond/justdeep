namespace Game.Core.Shop;

/// <summary>
/// Represents a single item entry available in the dungeon shop.
/// </summary>
public class ShopStockItem
{
    public string DefinitionId { get; set; }
    public int Price { get; set; }
    public int Stock { get; set; }

    public ShopStockItem(string definitionId, int price, int stock)
    {
        DefinitionId = definitionId;
        Price = price;
        Stock = stock;
    }
}
