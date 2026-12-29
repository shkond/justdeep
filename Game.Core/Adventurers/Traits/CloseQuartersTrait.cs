namespace Game.Core.Adventurers.Traits;

/// <summary>坑内地図開拓率 +15%</summary>
public sealed class CloseQuartersTrait : ITrait
{
    public TraitType Type => TraitType.CloseQuarters;
    public string DisplayName => "閉所適性";
    public string Description => "坑内地図の開拓率が15%上昇する。";
    public const double MapDiscoveryBonus = 0.15;
}
