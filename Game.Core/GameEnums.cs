namespace Game.Core;

public enum GameState
{
    MainMenu,
    InDungeon,
    InCombat,
    Shopping,
    GameOver,
    Victory, // 現状維持（深層進行は階層上限なしのエンドレスで継続する方針）
    Returning,
    InBase
}

public enum DungeonRoom
{
    Empty,
    Enemy,
    Treasure,
    Shop,
    Boss,
    Event
}

public enum DungeonEventType
{
    HealingSpring,
    Trap,
    MiningPoint
}

public class CombatResult
{
    public bool PlayerWon { get; set; }
    public int DamageDealt { get; set; }
    public int DamageTaken { get; set; }
    public string Message { get; set; } = string.Empty;
}
