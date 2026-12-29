namespace Game.Core.Items;

/// <summary>
/// Quality tier of an <see cref="ItemInstance"/>.
/// Explicit values start at 1 so default(0) safely normalizes to <see cref="Normal"/>.
/// </summary>
public enum ItemQuality
{
    Poor = 1,
    Normal = 2,
    Fine = 3,
    Superior = 4,
    Masterwork = 5,
}

/// <summary>
/// Optional specialization conferred by specialized crafting.
/// </summary>
public enum CraftingSpecialization
{
    None = 0,
    Attack = 1,
    Defense = 2,
    Mobility = 3,
    Vitality = 4,
    Potency = 5,
}

/// <summary>
/// Helper functions for item quality scoring, scaling, formatting, and drop rolling.
/// </summary>
public static class ItemQualityHelper
{
    public static ItemQuality Normalize(ItemQuality quality)
        => Enum.IsDefined(quality) ? quality : ItemQuality.Normal;

    public static CraftingSpecialization Normalize(CraftingSpecialization specialization)
        => Enum.IsDefined(specialization) ? specialization : CraftingSpecialization.None;

    public static int GetBaseScore(ItemQuality quality) => Normalize(quality) switch
    {
        ItemQuality.Poor => 25,
        ItemQuality.Normal => 50,
        ItemQuality.Fine => 70,
        ItemQuality.Superior => 85,
        ItemQuality.Masterwork => 100,
        _ => 50,
    };

    public static double GetPerformanceMultiplier(ItemQuality quality) => Normalize(quality) switch
    {
        ItemQuality.Poor => 0.85,
        ItemQuality.Normal => 1.00,
        ItemQuality.Fine => 1.15,
        ItemQuality.Superior => 1.30,
        ItemQuality.Masterwork => 1.50,
        _ => 1.00,
    };

    public static ItemQuality FromScore(int score) => score switch
    {
        < 35 => ItemQuality.Poor,
        < 60 => ItemQuality.Normal,
        < 77 => ItemQuality.Fine,
        < 92 => ItemQuality.Superior,
        _ => ItemQuality.Masterwork,
    };

    public static string GetDisplayName(ItemQuality quality) => Normalize(quality) switch
    {
        ItemQuality.Poor => "粗悪",
        ItemQuality.Normal => "普通",
        ItemQuality.Fine => "上質",
        ItemQuality.Superior => "高品質",
        ItemQuality.Masterwork => "逸品",
        _ => "普通",
    };

    public static string GetDisplayName(CraftingSpecialization specialization) => Normalize(specialization) switch
    {
        CraftingSpecialization.None => "",
        CraftingSpecialization.Attack => "攻撃特化",
        CraftingSpecialization.Defense => "防御特化",
        CraftingSpecialization.Mobility => "機動特化",
        CraftingSpecialization.Vitality => "活力特化",
        CraftingSpecialization.Potency => "濃縮特化",
        _ => "",
    };

    public static string FormatItemName(
        string baseName,
        ItemQuality quality,
        int upgradeLevel = 0,
        CraftingSpecialization specialization = CraftingSpecialization.None)
    {
        var normalizedQuality = Normalize(quality);
        var normalizedSpec = Normalize(specialization);

        var name = normalizedQuality == ItemQuality.Normal
            ? baseName
            : $"[{GetDisplayName(normalizedQuality)}]{baseName}";

        if (normalizedSpec != CraftingSpecialization.None)
        {
            name += $"({GetDisplayName(normalizedSpec)})";
        }

        if (upgradeLevel > 0)
        {
            name += $" +{upgradeLevel}";
        }

        return name;
    }

    public static string FormatItemName(string baseName, ItemInstance item)
        => FormatItemName(baseName, item.Quality, item.UpgradeLevel, item.Specialization);

    public static ItemQuality RollDropQuality(
        XoshiroRng rng,
        int floor,
        bool isBossOrTreasure = false,
        int extraBonusShift = 0)
    {
        ArgumentNullException.ThrowIfNull(rng);

        int floorShift = Math.Clamp((Math.Max(1, floor) - 1) * 3, 0, 18);
        int sourceShift = isBossOrTreasure ? 6 : 0;
        int r = rng.Next(100) + floorShift + sourceShift + extraBonusShift;

        return r switch
        {
            < 22 => ItemQuality.Poor,
            < 68 => ItemQuality.Normal,
            < 89 => ItemQuality.Fine,
            < 98 => ItemQuality.Superior,
            _ => ItemQuality.Masterwork,
        };
    }
}
