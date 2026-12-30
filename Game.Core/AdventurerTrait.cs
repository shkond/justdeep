namespace Game.Core;

public enum AdventurerTrait
{
    None = 0,
    Vanguard = 1, // 先陣の気概: 攻撃重視 (+ATK on inherited ring)
    Guardian = 2, // 不屈の守り: 防御重視 (+DEF on inherited ring)
    Vitality = 3, // 強靭な生命: 生命重視 (+MaxHP on inherited ring)
    Seeker = 4    // 探索者の勘: 経験重視 (+EXP% on inherited ring)
}

public static class AdventurerTraitHelper
{
    /// <summary>
    /// Deterministically assigns a default trait from the adventurer name using FNV-1a 32-bit hash.
    /// Does not consume GameEngine.Rng and produces identical results across processes.
    /// </summary>
    public static AdventurerTrait GetDefaultTrait(string? name)
    {
        var source = name ?? string.Empty;
        uint hash = 2166136261u;
        foreach (char c in source)
        {
            hash ^= c;
            hash *= 16777619u;
        }

        return (AdventurerTrait)(1 + (int)(hash % 4));
    }

    public static string GetDisplayName(AdventurerTrait trait) => trait switch
    {
        AdventurerTrait.Vanguard => "先陣の気概",
        AdventurerTrait.Guardian => "不屈の守り",
        AdventurerTrait.Vitality => "強靭な生命",
        AdventurerTrait.Seeker => "探索者の勘",
        _ => "なし"
    };

    public static string GetShortEffectDescription(AdventurerTrait trait) => trait switch
    {
        AdventurerTrait.Vanguard => "攻撃特化",
        AdventurerTrait.Guardian => "防御特化",
        AdventurerTrait.Vitality => "生命特化",
        AdventurerTrait.Seeker => "経験値特化",
        _ => string.Empty
    };
}
