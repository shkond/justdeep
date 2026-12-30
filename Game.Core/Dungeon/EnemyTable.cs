namespace Game.Core.Dungeon;

/// <summary>
/// Data-driven definition of an enemy archetype with linear floor scaling
/// and gentle endless scaling beyond floor 15.
/// </summary>
public sealed record EnemyArchetype(
    string Id,
    string Name,
    int BaseHp,
    int HpPerFloor,
    int BaseAttack,
    int AttackPerFloor,
    int BaseDefense,
    int DefensePerFloor,
    int BaseExpReward,
    int ExpPerFloor,
    int BaseGoldReward,
    int GoldPerFloor,
    bool IsBoss = false)
{
    public Enemy Create(int floor)
    {
        int clampedFloor = Math.Max(1, floor);
        double endlessScale = clampedFloor > 15 ? 1.0 + (clampedFloor - 15) * 0.04 : 1.0;

        int Scale(int baseVal, int perFloor)
            => Math.Max(1, (int)Math.Round((baseVal + clampedFloor * perFloor) * endlessScale));

        return new Enemy(
            Name,
            Scale(BaseHp, HpPerFloor),
            Scale(BaseAttack, AttackPerFloor),
            Scale(BaseDefense, DefensePerFloor),
            Scale(BaseExpReward, ExpPerFloor),
            Scale(BaseGoldReward, GoldPerFloor));
    }
}

/// <summary>
/// Weighted spawn table entry for an <see cref="EnemyArchetype"/>.
/// </summary>
public sealed record EnemySpawnEntry(EnemyArchetype Archetype, int Weight);

/// <summary>
/// Floor range band mapping to regular and boss enemy spawn tables.
/// </summary>
public sealed record FloorEnemyTier(
    string TierId,
    string TierName,
    int MinFloor,
    int? MaxFloor,
    IReadOnlyList<EnemySpawnEntry> RegularEnemies,
    IReadOnlyList<EnemySpawnEntry> Bosses)
{
    public bool MatchesFloor(int floor)
        => floor >= MinFloor && (!MaxFloor.HasValue || floor <= MaxFloor.Value);
}

/// <summary>
/// Registry of floor-banded enemy spawn tables using deterministic <see cref="XoshiroRng"/> rolls.
/// </summary>
public class EnemyTableRegistry
{
    public static EnemyTableRegistry Default { get; } = CreateDefault();

    public IReadOnlyList<FloorEnemyTier> Tiers { get; }

    public EnemyTableRegistry(IReadOnlyList<FloorEnemyTier> tiers)
    {
        ArgumentNullException.ThrowIfNull(tiers);
        if (tiers.Count == 0)
        {
            throw new ArgumentException("At least one floor enemy tier is required.", nameof(tiers));
        }

        Tiers = tiers;
    }

    public FloorEnemyTier GetTier(int floor)
    {
        int clampedFloor = Math.Max(1, floor);
        return Tiers.FirstOrDefault(t => t.MatchesFloor(clampedFloor)) ?? Tiers[^1];
    }

    public Enemy CreateRegularEnemy(int floor, XoshiroRng rng)
    {
        ArgumentNullException.ThrowIfNull(rng);
        var tier = GetTier(floor);
        var archetype = RollArchetype(tier.RegularEnemies, rng);
        return archetype.Create(floor);
    }

    public Enemy CreateBoss(int floor, XoshiroRng rng)
    {
        ArgumentNullException.ThrowIfNull(rng);
        var tier = GetTier(floor);
        if (tier.Bosses.Count == 1)
        {
            return tier.Bosses[0].Archetype.Create(floor);
        }

        var archetype = RollArchetype(tier.Bosses, rng);
        return archetype.Create(floor);
    }

    public Enemy CreateEnemy(int floor, bool isBoss, XoshiroRng rng)
        => isBoss ? CreateBoss(floor, rng) : CreateRegularEnemy(floor, rng);

    public static EnemyTableRegistry CreateDefault()
    {
        var shallow = new FloorEnemyTier(
            TierId: "shallow",
            TierName: "浅層",
            MinFloor: 1,
            MaxFloor: 5,
            RegularEnemies:
            [
                new(new EnemyArchetype("slime", "スライム", 30, 10, 5, 2, 2, 1, 10, 5, 10, 5), 35),
                new(new EnemyArchetype("goblin", "ゴブリン", 50, 15, 8, 3, 3, 1, 20, 8, 15, 7), 35),
                new(new EnemyArchetype("orc", "オーク", 80, 20, 12, 4, 5, 2, 35, 12, 25, 10), 30),
            ],
            Bosses:
            [
                new(new EnemyArchetype("dragon", "ドラゴン", 150, 30, 20, 5, 8, 2, 100, 20, 50, 15, IsBoss: true), 100),
            ]);

        var mid = new FloorEnemyTier(
            TierId: "mid",
            TierName: "中層",
            MinFloor: 6,
            MaxFloor: 10,
            RegularEnemies:
            [
                new(new EnemyArchetype("skeleton_knight", "スケルトンナイト", 120, 24, 18, 4, 8, 2, 55, 14, 40, 12), 35),
                new(new EnemyArchetype("gargoyle", "ガーゴイル", 140, 26, 16, 4, 11, 2, 60, 15, 45, 13), 35),
                new(new EnemyArchetype("dark_mage", "ダークメイジ", 100, 20, 22, 5, 6, 1, 65, 16, 50, 14), 30),
            ],
            Bosses:
            [
                new(new EnemyArchetype("crimson_wyvern", "紅蓮のワイバーン", 240, 40, 28, 6, 12, 3, 160, 28, 90, 22, IsBoss: true), 100),
            ]);

        var deep = new FloorEnemyTier(
            TierId: "deep",
            TierName: "深層",
            MinFloor: 11,
            MaxFloor: null,
            RegularEnemies:
            [
                new(new EnemyArchetype("abyss_stalker", "深淵の追跡者", 190, 32, 28, 6, 12, 2, 95, 22, 75, 18), 35),
                new(new EnemyArchetype("obsidian_golem", "黒曜石のゴーレム", 250, 38, 24, 5, 18, 3, 105, 24, 85, 20), 35),
                new(new EnemyArchetype("shadow_reaper", "影の死神", 170, 28, 34, 7, 10, 2, 115, 26, 95, 22), 30),
            ],
            Bosses:
            [
                new(new EnemyArchetype("abyssal_lord", "深淵の覇王", 380, 55, 40, 8, 18, 3, 260, 42, 160, 32, IsBoss: true), 100),
            ]);

        return new EnemyTableRegistry([shallow, mid, deep]);
    }

    private static EnemyArchetype RollArchetype(IReadOnlyList<EnemySpawnEntry> entries, XoshiroRng rng)
    {
        if (entries.Count == 0)
        {
            throw new InvalidOperationException("Enemy spawn table must contain at least one entry.");
        }

        int totalWeight = 0;
        foreach (var entry in entries)
        {
            if (entry.Weight > 0)
            {
                totalWeight += entry.Weight;
            }
        }

        if (totalWeight <= 0)
        {
            throw new InvalidOperationException("Enemy spawn table must have positive total weight.");
        }

        int roll = rng.Next(totalWeight);
        foreach (var entry in entries)
        {
            if (entry.Weight <= 0) continue;
            if (roll < entry.Weight)
            {
                return entry.Archetype;
            }

            roll -= entry.Weight;
        }

        return entries[^1].Archetype;
    }
}
