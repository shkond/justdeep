namespace Game.Core.Dungeon;

/// <summary>
/// Helpers for dungeon floor checkpoints and start floor selection.
/// </summary>
public static class DungeonProgression
{
    public const int StartFloorInterval = 5;

    public static bool IsCheckpointFloor(int floor)
        => floor >= 1 && (floor - 1) % StartFloorInterval == 0;

    public static IReadOnlyList<int> GetUnlockedStartFloors(int deepestFloorReached)
    {
        int deepest = Math.Max(1, deepestFloorReached);
        var floors = new List<int>();
        for (int floor = 1; floor <= deepest; floor += StartFloorInterval)
        {
            floors.Add(floor);
        }

        return floors;
    }

    public static bool IsValidStartFloor(int floor, int deepestFloorReached)
        => IsCheckpointFloor(floor) && floor <= Math.Max(1, deepestFloorReached);

    public static int NormalizeStartFloor(int floor, int deepestFloorReached)
    {
        int deepest = Math.Max(1, deepestFloorReached);
        if (IsValidStartFloor(floor, deepest))
        {
            return floor;
        }

        int clamped = Math.Clamp(floor, 1, deepest);
        return ((clamped - 1) / StartFloorInterval) * StartFloorInterval + 1;
    }

    public static string FormatStartFloorLabel(int floor, EnemyTableRegistry? registry = null)
    {
        var tier = (registry ?? EnemyTableRegistry.Default).GetTier(floor);
        return $"第{floor}階（{tier.TierName}）";
    }
}
