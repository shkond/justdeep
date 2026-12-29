namespace Game.Core.Adventurers;

/// <summary>
/// <see cref="AdventurerStats"/> から役職別の適性スコアを計算する。
/// スコアが高いほどその役職向き。プレイヤーはこれを参考に役職を自由に決められる。
/// </summary>
public sealed class RoleAptitude
{
    private readonly Dictionary<AdventurerRole, int> _scores;

    public RoleAptitude(AdventurerStats s)
    {
        ArgumentNullException.ThrowIfNull(s);

        _scores = new Dictionary<AdventurerRole, int>
        {
            [AdventurerRole.Vanguard]  = s.STR * 3 + s.END * 2,
            [AdventurerRole.Tank]      = s.END * 3 + s.WIL * 2 + s.STR,
            [AdventurerRole.Scout]     = s.SEN * 3 + s.DEX * 2,
            [AdventurerRole.Archer]    = s.SEN * 2 + s.DEX * 2 + s.WIL,
            [AdventurerRole.Mage]      = s.INT * 3 + s.WIL * 2,
            [AdventurerRole.Cleric]    = s.WIL * 3 + s.INT * 2,
            [AdventurerRole.Porter]    = s.STR * 3 + s.END * 2,
            [AdventurerRole.Crafter]   = s.DEX * 3 + s.INT * 2 + s.WIL,
            [AdventurerRole.Commander] = s.SEN * 2 + s.WIL * 2 + s.INT + s.STR,
            [AdventurerRole.Engineer]  = s.STR * 2 + s.DEX * 2 + s.INT,
        };
    }

    /// <summary>指定役職の適性スコアを取得する。</summary>
    public int GetScore(AdventurerRole role) => _scores.GetValueOrDefault(role, 0);

    /// <summary>役職を適性スコアの降順（同点は列挙順）に並べて返す。</summary>
    public IEnumerable<(AdventurerRole Role, int Score)> Ranked()
        => _scores.OrderByDescending(kv => kv.Value)
                  .ThenBy(kv => kv.Key)
                  .Select(kv => (kv.Key, kv.Value));

    /// <summary>上位 n 件のおすすめ役職を返す。UI表示用。</summary>
    public IEnumerable<AdventurerRole> TopRoles(int n = 3)
        => Ranked().Take(Math.Max(0, n)).Select(r => r.Role);

    /// <summary>役職の日本語表示名を返す。</summary>
    public static string GetDisplayName(AdventurerRole role) => role switch
    {
        AdventurerRole.Vanguard  => "前衛",
        AdventurerRole.Tank      => "盾",
        AdventurerRole.Scout     => "偵察",
        AdventurerRole.Archer    => "弓",
        AdventurerRole.Mage      => "魔法使い",
        AdventurerRole.Cleric    => "聖職者",
        AdventurerRole.Porter    => "荷物持ち",
        AdventurerRole.Crafter   => "加工担当",
        AdventurerRole.Commander => "指揮",
        AdventurerRole.Engineer  => "工兵",
        _ => role.ToString()
    };

    /// <summary>未任命を含む役職の日本語表示名を返す。</summary>
    public static string GetDisplayName(AdventurerRole? role)
        => role.HasValue ? GetDisplayName(role.Value) : "未任命";
}
