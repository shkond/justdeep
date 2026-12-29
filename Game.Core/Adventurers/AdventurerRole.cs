namespace Game.Core.Adventurers;

public enum AdventurerRole
{
    Vanguard,   // 前衛: STR×3 + END×2
    Tank,       // 盾: END×3 + WIL×2 + STR
    Scout,      // 偵察: SEN×3 + DEX×2
    Archer,     // 弓: SEN×2 + DEX×2 + WIL
    Mage,       // 魔法使い: INT×3 + WIL×2
    Cleric,     // 聖職者: WIL×3 + INT×2
    Porter,     // 荷物持ち: STR×3 + END×2
    Crafter,    // 加工担当: DEX×3 + INT×2 + WIL
    Commander,  // 指揮: SEN×2 + WIL×2 + INT + STR
    Engineer,   // 工兵: STR×2 + DEX×2 + INT
}
