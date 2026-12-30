namespace Game.Core.Items;

/// <summary>
/// Quality tier (rarity / condition) for materials and equipment.
/// </summary>
public enum ItemQuality
{
    Poor = 0,
    Normal = 1,
    Fine = 2,
    Rare = 3,
    Legendary = 4
}

/// <summary>
/// Helpers for formatting, scaling, and deterministically rolling <see cref="ItemQuality"/>.
/// </summary>
public static class ItemQualityHelper
{
    public static string GetDisplayPrefix(ItemQuality quality) => quality switch
    {
        ItemQuality.Poor => "粗悪な",
        ItemQuality.Normal => "",
        ItemQuality.Fine => "上質な",
        ItemQuality.Rare => "希少な",
        ItemQuality.Legendary => "伝説の",
        _ => ""
    };

    public static string GetDisplayLabel(ItemQuality quality) => quality switch
    {
        ItemQuality.Poor => "粗悪",
        ItemQuality.Normal => "通常",
        ItemQuality.Fine => "上質",
        ItemQuality.Rare => "希少",
        ItemQuality.Legendary => "伝説",
        _ => "通常"
    };

    public static string FormatName(string baseName, ItemQuality quality)
    {
        var prefix = GetDisplayPrefix(quality);
        return string.IsNullOrEmpty(prefix) ? baseName : $"{prefix}{baseName}";
    }

    public static bool SupportsQuality(ItemDefinition? definition)
        => definition is not null
           && definition.Id != ItemRegistry.CursedRingDefinitionId
           && definition.Category is ItemCategory.Material or ItemCategory.Equipment;

    public static double GetStatMultiplier(ItemQuality quality) => quality switch
    {
        ItemQuality.Poor => 0.8,
        ItemQuality.Normal => 1.0,
        ItemQuality.Fine => 1.1,
        ItemQuality.Rare => 1.3,
        ItemQuality.Legendary => 1.5,
        _ => 1.0
    };

    /// <summary>
    /// Roll a quality tier using the engine RNG, weighted by dungeon depth.
    /// Deeper floors and boss drops shift weight toward higher qualities.
    /// </summary>
    public static ItemQuality RollQuality(int currentFloor, XoshiroRng rng, bool isBoss = false)
    {
        ArgumentNullException.ThrowIfNull(rng);

        int depth = Math.Max(0, currentFloor - 1) + (isBoss ? 2 : 0);

        int poorWeight = Math.Max(5, 20 - depth * 2);
        int normalWeight = Math.Max(20, 65 - depth * 3);
        int fineWeight = 12 + Math.Min(28, depth * 3);
        int rareWeight = 3 + Math.Min(25, depth * 2);
        int legendaryWeight = depth >= 2 ? Math.Min(15, 1 + (depth - 2)) : 0;

        int totalWeight = poorWeight + normalWeight + fineWeight + rareWeight + legendaryWeight;
        int roll = rng.Next(totalWeight);

        if (roll < poorWeight)
            return ItemQuality.Poor;
        roll -= poorWeight;

        if (roll < normalWeight)
            return ItemQuality.Normal;
        roll -= normalWeight;

        if (roll < fineWeight)
            return ItemQuality.Fine;
        roll -= fineWeight;

        if (roll < rareWeight)
            return ItemQuality.Rare;

        return ItemQuality.Legendary;
    }
}
