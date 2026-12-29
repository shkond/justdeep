namespace Game.Core.Adventurers;

/// <summary>
/// 冒険者の熟練度（営み）記録。
/// 行動するたびに経験値を積み、閾値に達するとレベルが上がる。
/// </summary>
public sealed class ProficiencyRecord
{
    public const int XpPerLevel = 20;

    private static readonly ProficiencyKind[] AllKinds = Enum.GetValues<ProficiencyKind>();

    private readonly Dictionary<ProficiencyKind, int> _xp = new();
    private readonly Dictionary<ProficiencyKind, int> _level = new();

    /// <summary>熟練度レベルが変化した際に発火するイベント。</summary>
    public event Action<ProficiencyKind, int>? LevelChanged;

    public int GetXp(ProficiencyKind kind)
        => _xp.GetValueOrDefault(kind, 0);

    public int GetLevel(ProficiencyKind kind)
        => _level.GetValueOrDefault(kind, 0);

    /// <summary>
    /// 経験値を加算し、閾値に達するとレベルを上げる。
    /// </summary>
    /// <returns>レベルアップした回数</returns>
    public int AddXp(ProficiencyKind kind, int amount)
    {
        if (amount <= 0) return 0;

        _xp.TryAdd(kind, 0);
        _level.TryAdd(kind, 0);

        _xp[kind] += amount;
        int levelUps = 0;

        while (_xp[kind] >= XpPerLevel)
        {
            _xp[kind] -= XpPerLevel;
            _level[kind]++;
            levelUps++;
        }

        if (levelUps > 0)
        {
            LevelChanged?.Invoke(kind, _level[kind]);
        }

        return levelUps;
    }

    /// <summary>
    /// セーブデータ復元用。レベルと経験値を直接設定する（負値は0に丸め、閾値超過XPは繰り上げる）。
    /// </summary>
    public void SetEntry(ProficiencyKind kind, int level, int xp)
    {
        int previousLevel = GetLevel(kind);
        int safeLevel = Math.Max(0, level);
        int safeXp = Math.Max(0, xp);

        while (safeXp >= XpPerLevel)
        {
            safeXp -= XpPerLevel;
            safeLevel++;
        }

        _level[kind] = safeLevel;
        _xp[kind] = safeXp;

        if (safeLevel != previousLevel)
        {
            LevelChanged?.Invoke(kind, safeLevel);
        }
    }

    /// <summary>
    /// レベルまたは経験値が1以上ある項目を列挙順で返す（シリアライズ用）。
    /// </summary>
    public IReadOnlyList<(ProficiencyKind Kind, int Level, int Xp)> GetNonZeroEntries()
    {
        var result = new List<(ProficiencyKind Kind, int Level, int Xp)>();
        foreach (var kind in AllKinds)
        {
            int level = GetLevel(kind);
            int xp = GetXp(kind);
            if (level > 0 || xp > 0)
            {
                result.Add((kind, level, xp));
            }
        }
        return result;
    }

    /// <summary>加工品質ボーナス（Lv1ごとに+5%）。</summary>
    public static double GetCraftingBonus(int craftingLevel)
        => Math.Max(0, craftingLevel) * 0.05;

    /// <summary>運搬量ボーナス（Lv1ごとに+2kg）。</summary>
    public static double GetCarryBonus(int carryingLevel)
        => Math.Max(0, carryingLevel) * 2.0;

    /// <summary>回復量ボーナス（Lv1ごとに+5%）。</summary>
    public static double GetHealBonus(int healLevel)
        => Math.Max(0, healLevel) * 0.05;

    /// <summary>近接攻撃ボーナス（Lv1ごとに+5%）。</summary>
    public static double GetMeleeBonus(int meleeLevel)
        => Math.Max(0, meleeLevel) * 0.05;

    /// <summary>熟練度種別の日本語表示名を返す。</summary>
    public static string GetDisplayName(ProficiencyKind kind) => kind switch
    {
        ProficiencyKind.MeleeCombat     => "近接戦闘",
        ProficiencyKind.RangedCombat    => "遠隔戦闘",
        ProficiencyKind.MagicCast       => "魔法",
        ProficiencyKind.Scouting        => "偵察",
        ProficiencyKind.TrapDisarm      => "罠解除",
        ProficiencyKind.ItemCrafting    => "加工",
        ProficiencyKind.Carrying        => "運搬",
        ProficiencyKind.HealingProvided => "回復",
        ProficiencyKind.AlchemyUsed     => "錬金",
        _ => kind.ToString()
    };
}
