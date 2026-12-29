namespace Game.Core.Adventurers;

public enum ProficiencyKind
{
    // 戦闘系
    MeleeCombat,      // 近接戦闘回数
    RangedCombat,     // 遠隔戦闘回数
    MagicCast,        // 魔法発動回数

    // 探索系
    Scouting,         // 偵察回数
    TrapDisarm,       // 罠解除成功回数

    // 拠点系
    ItemCrafting,     // 加工完了件数
    Carrying,         // 運搬完了回数 (遠征から帰還した回数)

    // 支援系
    HealingProvided,  // 回復提供量
    AlchemyUsed,      // 錬金術・調合術使用回数
}
