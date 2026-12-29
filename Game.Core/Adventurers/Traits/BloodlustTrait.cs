namespace Game.Core.Adventurers.Traits;

/// <summary>敵撃破時 HP1回復</summary>
public sealed class BloodlustTrait : ITrait
{
    public TraitType Type => TraitType.Bloodlust;
    public string DisplayName => "渇血";
    public string Description => "敵を倒すたびにHPが1回復する。";
    public const int HealOnKill = 1;
}
