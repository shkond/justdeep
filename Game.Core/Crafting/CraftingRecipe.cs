namespace Game.Core.Crafting;

/// <summary>
/// A required material ingredient for a crafting recipe.
/// </summary>
public record CraftingIngredient(string DefinitionId, int Quantity);

/// <summary>
/// Immutable definition of a crafting recipe executed at base.
/// </summary>
public class CraftingRecipe
{
    public string Id { get; }
    public string Name { get; }
    public string OutputDefinitionId { get; }
    public int OutputQuantity { get; }
    public IReadOnlyList<CraftingIngredient> Ingredients { get; }
    public int GoldCost { get; }

    public CraftingRecipe(
        string id,
        string name,
        string outputDefinitionId,
        int outputQuantity,
        IReadOnlyList<CraftingIngredient> ingredients,
        int goldCost = 0)
    {
        Id = id;
        Name = name;
        OutputDefinitionId = outputDefinitionId;
        OutputQuantity = outputQuantity;
        Ingredients = ingredients;
        GoldCost = goldCost;
    }
}
