namespace Game.Core.Adventurers.Traits;

/// <summary>近接ダメージ +10%</summary>
public sealed class BrawlerTrait : ITrait
{
    public TraitType Type => TraitType.Brawler;
    public string DisplayName => "剛腕";
    public string Description => "近接攻撃のダメージが10%増加する。";
    public const double DamageMultiplier = 1.10;
}
