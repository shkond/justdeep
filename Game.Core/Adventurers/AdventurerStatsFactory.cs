namespace Game.Core.Adventurers;

/// <summary>
/// <see cref="XoshiroRng"/> を使って初期能力値を決定的にランダム生成する。
/// 合計30pt固定。6値のうち2つが高め(6-9)・2つが普通(4-6)・2つが低め(1-4)に偏る。
/// </summary>
public static class AdventurerStatsFactory
{
    public const int TotalPoints = 30;

    public static AdventurerStats Generate(XoshiroRng rng)
    {
        ArgumentNullException.ThrowIfNull(rng);

        // Fisher-Yatesシャッフルで6能力値を高/中/低グループにランダム割り当て
        int[] indices = [0, 1, 2, 3, 4, 5];
        for (int i = indices.Length - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (indices[i], indices[j]) = (indices[j], indices[i]);
        }

        int[] values = new int[6];

        // 高グループ(2個): 6〜8
        values[indices[0]] = rng.Next(6, 9);
        values[indices[1]] = rng.Next(6, 9);

        // 中グループ(2個): 4〜6
        values[indices[2]] = rng.Next(4, 7);
        values[indices[3]] = rng.Next(4, 7);

        // 低グループ(2個): 2〜4
        values[indices[4]] = rng.Next(2, 5);
        values[indices[5]] = rng.Next(2, 5);

        // 合計がちょうど TotalPoints(30) になるように正規化
        int sum = values.Sum();
        while (sum < TotalPoints)
        {
            int target = values[indices[0]] <= values[indices[1]] ? indices[0] : indices[1];
            values[target]++;
            sum++;
        }

        while (sum > TotalPoints)
        {
            int target = values[indices[4]] >= values[indices[5]] ? indices[4] : indices[5];
            if (values[target] <= 1)
            {
                break;
            }
            values[target]--;
            sum--;
        }

        return new AdventurerStats
        {
            STR = values[0],
            DEX = values[1],
            INT = values[2],
            SEN = values[3],
            END = values[4],
            WIL = values[5],
        };
    }
}
