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

        registry.Register(new CraftingRecipe(
            id: "craft_leather_armor",
            name: "革の鎧の製作",
            outputDefinitionId: "leather_armor",
            outputQuantity: 1,
            ingredients: [new CraftingIngredient("iron_ore", 3)],
            goldCost: 20));

        registry.Register(new CraftingRecipe(
            id: "craft_iron_shield",
            name: "鉄の盾の鍛造",
            outputDefinitionId: "iron_shield",
            outputQuantity: 1,
            ingredients: [new CraftingIngredient("iron_ore", 2)],
            goldCost: 15));

        registry.Register(new CraftingRecipe(
            id: "craft_swift_boots",
            name: "韋駄天のブーツの製作",
            outputDefinitionId: "swift_boots",
            outputQuantity: 1,
            ingredients: [new CraftingIngredient("iron_ore", 2)],
            goldCost: 15));

        registry.Register(new CraftingRecipe(
            id: "craft_artisan_charm",
            name: "職人の護符の細工",
            outputDefinitionId: "artisan_charm",
            outputQuantity: 1,
            ingredients: [new CraftingIngredient("iron_ore", 2)],
            goldCost: 25));

        return registry;
    }
}
