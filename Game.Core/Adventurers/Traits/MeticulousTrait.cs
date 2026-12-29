namespace Game.Core.Adventurers.Traits;

/// <summary>加工品質 +20%</summary>
public sealed class MeticulousTrait : ITrait
{
    public TraitType Type => TraitType.Meticulous;
    public string DisplayName => "丁寧";
    public string Description => "アイテム加工時の品質ボーナスが+20%される。";
    public const double CraftingBonus = 0.20;
}
