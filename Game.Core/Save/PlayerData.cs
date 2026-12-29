using Game.Core.Adventurers;
using Game.Core.Items;

namespace Game.Core.Save;

public class PlayerData
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public int Level { get; set; }
    public int MaxHp { get; set; }
    public int CurrentHp { get; set; }
    public int Attack { get; set; }
    public int Defense { get; set; }
    public int Experience { get; set; }
    public int Gold { get; set; }
    public double CarryCapacity { get; set; }
    public AdventurerStatsData? Stats { get; set; }
    public AdventurerRole? AssignedRole { get; set; }
    public List<TraitType> Traits { get; set; } = [];
    public List<ProficiencyEntryData> Proficiencies { get; set; } = [];
    public InventoryContainerData? PersonalInventory { get; set; }
    public List<EquippedItemData> EquippedItems { get; set; } = [];
}

public class ProficiencyEntryData
{
    public ProficiencyKind Kind { get; set; }
    public int Level { get; set; }
    public int Xp { get; set; }
}

public class AdventurerStatsData
{
    public int STR { get; set; } = 5;
    public int DEX { get; set; } = 5;
    public int INT { get; set; } = 5;
    public int SEN { get; set; } = 5;
    public int END { get; set; } = 5;
    public int WIL { get; set; } = 5;
}

public class EquippedItemData
{
    public EquipmentSlot Slot { get; set; }
    public string DefinitionId { get; set; } = "";
    public int UpgradeLevel { get; set; }
    public ItemQuality Quality { get; set; } = ItemQuality.Normal;
    public CraftingSpecialization Specialization { get; set; } = CraftingSpecialization.None;
}
