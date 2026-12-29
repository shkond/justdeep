namespace Game.Core.Adventurers;

/// <summary>
/// 冒険者の6コア能力値。初期値はランダム生成・レベルアップ時は派生計算で成長する。
/// 合計ポイントは固定(30pt)で、2得意・2普通・2苦手に偏らせる。
/// </summary>
public record AdventurerStats
{
    /// <summary>デフォルトの均等配分（各5pt、合計30pt）。互換用フォールバック。</summary>
    public static AdventurerStats Default { get; } = new()
    {
        STR = 5,
        DEX = 5,
        INT = 5,
        SEN = 5,
        END = 5,
        WIL = 5,
    };

    /// <summary>筋力: 近接攻撃力・運搬量・重装備適性</summary>
    public int STR { get; init; }

    /// <summary>器用: 命中・罠処理・加工速度・細工</summary>
    public int DEX { get; init; }

    /// <summary>知力: 魔法威力・鑑定・レシピ理解・研究効率</summary>
    public int INT { get; init; }

    /// <summary>感覚: 偵察距離・索敵・遠隔命中・危険察知</summary>
    public int SEN { get; init; }

    /// <summary>耐久: MaxHP・疲労耐性・負傷回復速度</summary>
    public int END { get; init; }

    /// <summary>意志: MaxMP・恐怖耐性・聖職系適性・集中</summary>
    public int WIL { get; init; }

    /// <summary>6基礎能力値の合計</summary>
    public int Total => STR + DEX + INT + SEN + END + WIL;

    // ── 派生値 ──────────────────────────────────────────────────

    /// <summary>基礎MaxHP = 50 + END×10</summary>
    public int BaseMaxHp => 50 + END * 10;

    /// <summary>基礎MaxMP = 10 + WIL×5</summary>
    public int BaseMaxMp => 10 + WIL * 5;

    /// <summary>基礎近接攻撃 = STR×2</summary>
    public int MeleeAttack => STR * 2;

    /// <summary>基礎防御 = END + STR/2 (端数切り捨て)</summary>
    public int BaseDefense => END + STR / 2;

    /// <summary>最大運搬重量 = 20.0 + STR×3.0</summary>
    public double CarryCapacity => 20.0 + STR * 3.0;

    /// <summary>命中率補正 = DEX×2</summary>
    public int HitBonus => DEX * 2;

    /// <summary>索敵半径タイル数 = 2 + SEN/2</summary>
    public int ScoutRange => 2 + SEN / 2;
}
