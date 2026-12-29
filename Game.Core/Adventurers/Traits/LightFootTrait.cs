namespace Game.Core.Adventurers.Traits;

/// <summary>罠にかかる確率 -15%</summary>
public sealed class LightFootTrait : ITrait
{
    public TraitType Type => TraitType.LightFoot;
    public string DisplayName => "軽足";
    public string Description => "罠にかかる確率が15%減少する。";
    public const double TrapAvoidanceBonus = 0.15;
}
