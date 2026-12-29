namespace Game.Core.Adventurers.Traits;

/// <summary>被ダメージ -10%</summary>
public sealed class IronSkinTrait : ITrait
{
    public TraitType Type => TraitType.IronSkin;
    public string DisplayName => "鉄皮";
    public string Description => "受けるダメージが10%軽減される。";
    public const double IncomingDamageMultiplier = 0.90;
}
