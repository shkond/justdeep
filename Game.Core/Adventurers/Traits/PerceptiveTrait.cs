namespace Game.Core.Adventurers.Traits;

/// <summary>事前偵察距離 +1</summary>
public sealed class PerceptiveTrait : ITrait
{
    public TraitType Type => TraitType.Perceptive;
    public string DisplayName => "鋭敏";
    public string Description => "事前偵察距離が+1される。";
    public const int ScoutRangeBonus = 1;
}
