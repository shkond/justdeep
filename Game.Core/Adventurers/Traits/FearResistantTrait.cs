namespace Game.Core.Adventurers.Traits;

/// <summary>恐怖デバフを受けない</summary>
public sealed class FearResistantTrait : ITrait
{
    public TraitType Type => TraitType.FearResistant;
    public string DisplayName => "恐怖耐性";
    public string Description => "恐怖デバフの影響を受けない。";
}
