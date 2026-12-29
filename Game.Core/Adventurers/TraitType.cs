namespace Game.Core.Adventurers;

public enum TraitType
{
    // 戦闘系
    Brawler,          // 剛腕: 近接ダメージ +10%
    IronSkin,         // 鉄皮: 被ダメージ -10%
    Bloodlust,        // 渇血: 敵を倒すたびにHP1回復

    // 探索系
    Perceptive,       // 鋭敏: 事前偵察距離 +1
    CloseQuarters,    // 閉所適性: 坑内地図開拓率 +15%
    LightFoot,        // 軽足: 罠にかかる確率 -15%

    // 拠点系
    Meticulous,       // 丁寧: 加工品質 +20%
    PackMule,         // 力持ち: 運搬量 +10kg
    OreKnowledge,     // 鉱石知識: 鉱石系アイテムの鑑定成功率 +100%

    // 精神系
    FearResistant,    // 恐怖耐性: 恐怖デバフを受けない
    Curious,          // 好奇心: リ・トリガー時にスキルアップ率 +10%
}
