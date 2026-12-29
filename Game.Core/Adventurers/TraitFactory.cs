using Game.Core.Adventurers.Traits;

namespace Game.Core.Adventurers;

public static class TraitFactory
{
    private static readonly TraitType[] AllTraits = Enum.GetValues<TraitType>();

    /// <summary>
    /// 雇用・開始時に <see cref="XoshiroRng"/> によりランダムに 1〜2 個の重複しない特性を選ぶ。
    /// </summary>
    public static IReadOnlyList<TraitType> GenerateTraits(XoshiroRng rng)
    {
        ArgumentNullException.ThrowIfNull(rng);
        int count = rng.Next(1, 3);
        return GenerateTraits(rng, count);
    }

    /// <summary>
    /// <see cref="XoshiroRng"/> により指定個数の重複しない特性を選ぶ。
    /// </summary>
    public static IReadOnlyList<TraitType> GenerateTraits(XoshiroRng rng, int count)
    {
        ArgumentNullException.ThrowIfNull(rng);

        int clamped = Math.Clamp(count, 0, AllTraits.Length);
        if (clamped == 0)
        {
            return [];
        }

        var pool = (TraitType[])AllTraits.Clone();
        for (int i = 0; i < clamped; i++)
        {
            int j = rng.Next(i, pool.Length);
            (pool[i], pool[j]) = (pool[j], pool[i]);
        }

        return Array.AsReadOnly(pool[..clamped]);
    }

    /// <summary>特性型から <see cref="ITrait"/> インスタンスを生成する。</summary>
    public static ITrait Create(TraitType type) => type switch
    {
        TraitType.Brawler       => new BrawlerTrait(),
        TraitType.IronSkin      => new IronSkinTrait(),
        TraitType.Bloodlust     => new BloodlustTrait(),
        TraitType.Perceptive    => new PerceptiveTrait(),
        TraitType.CloseQuarters => new CloseQuartersTrait(),
        TraitType.LightFoot     => new LightFootTrait(),
        TraitType.Meticulous    => new MeticulousTrait(),
        TraitType.PackMule      => new PackMuleTrait(),
        TraitType.OreKnowledge  => new OreKnowledgeTrait(),
        TraitType.FearResistant => new FearResistantTrait(),
        TraitType.Curious       => new CuriousTrait(),
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown TraitType.")
    };

    /// <summary>特性の日本語表示名を返す。</summary>
    public static string GetDisplayName(TraitType type) => Create(type).DisplayName;
}
