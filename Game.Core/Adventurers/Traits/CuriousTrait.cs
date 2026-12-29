namespace Game.Core.Adventurers.Traits;

/// <summary>リ・トリガー時にスキルアップ率 +10%</summary>
public sealed class CuriousTrait : ITrait
{
    public TraitType Type => TraitType.Curious;
    public string DisplayName => "好奇心";
    public string Description => "リ・トリガー時のスキルアップ率が10%上昇する。";
    public const double SkillUpBonus = 0.10;
}
