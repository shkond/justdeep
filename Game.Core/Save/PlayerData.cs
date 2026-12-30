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
    public int CombatProficiency { get; set; }
    public AdventurerTrait Trait { get; set; }
    /// <summary>Phase 3 Step 5: immortality state. Missing in old saves → false.</summary>
    public bool IsImmortal { get; set; }
    /// <summary>Undying blessing availability. Missing (null) → same as <see cref="IsImmortal"/>.</summary>
    public bool? ImmortalReviveAvailable { get; set; }
    public double CarryCapacity { get; set; }
    public InventoryContainerData? PersonalInventory { get; set; }
    public List<EquippedItemData> EquippedItems { get; set; } = [];
}

public class EquippedItemData
{
    public EquipmentSlot Slot { get; set; }
    public Guid? InstanceId { get; set; }
    public string DefinitionId { get; set; } = "";
    public int UpgradeLevel { get; set; }
    public ItemQuality? Quality { get; set; }
    public SpecializationBonusSaveData? SpecializationBonus { get; set; }
    public CursedRingSaveData? CursedRing { get; set; }
}

public class SpecializationBonusSaveData
{
    public int AttackBonus { get; set; }
    public int DefenseBonus { get; set; }
    public int HpBonus { get; set; }
}
