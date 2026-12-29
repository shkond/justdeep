namespace Game.Core.Adventurers.Traits;

/// <summary>鉱石系アイテムの鑑定成功率 +100%</summary>
public sealed class OreKnowledgeTrait : ITrait
{
    public TraitType Type => TraitType.OreKnowledge;
    public string DisplayName => "鉱石知識";
    public string Description => "鉱石系アイテムの鑑定成功率が100%上昇する。";
    public const double AppraisalBonus = 1.0;
}
