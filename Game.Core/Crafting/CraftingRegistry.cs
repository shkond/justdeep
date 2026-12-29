namespace Game.Core.Crafting;

/// <summary>
/// Central registry of crafting recipes available at base.
/// </summary>
public class CraftingRegistry
{
    private readonly Dictionary<string, CraftingRecipe> _recipes = new();

    public void Register(CraftingRecipe recipe)
    {
        _recipes[recipe.Id] = recipe;
    }

    public CraftingRecipe? Get(string id) => _recipes.GetValueOrDefault(id);

    public IReadOnlyCollection<CraftingRecipe> GetAll() => _recipes.Values;

    public static CraftingRegistry CreateDefault()
    {
        var registry = new CraftingRegistry();

        registry.Register(new CraftingRecipe(
            id: "craft_iron_sword",
            name: "鉄の剣の鍛造",
            outputDefinitionId: "iron_sword",
            outputQuantity: 1,
            ingredients: [new CraftingIngredient("iron_ore", 3)],
            goldCost: 20));

        registry.Register(new CraftingRecipe(
            id: "craft_healing_potion",
            name: "回復ポーション調合",
            outputDefinitionId: "healing_potion",
            outputQuantity: 1,
            ingredients: [new CraftingIngredient("iron_ore", 1)],
            goldCost: 10));

        return registry;
    }
}
