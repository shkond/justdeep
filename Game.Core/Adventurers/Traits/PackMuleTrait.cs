namespace Game.Core.Adventurers.Traits;

/// <summary>運搬量 +10kg</summary>
public sealed class PackMuleTrait : ITrait
{
    public TraitType Type => TraitType.PackMule;
    public string DisplayName => "力持ち";
    public string Description => "最大運搬量が10kg増加する。";
    public const double CarryBonus = 10.0;
}
