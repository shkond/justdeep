using Game.Core.Items;

namespace Game.Core;

public class Player
{
    public Guid Id { get; }
    public string Name { get; private set; }
    public int MaxHp { get; set; }
    public int CurrentHp { get; set; }
    public int Attack { get; set; }
    public int Defense { get; set; }
    public int Level { get; set; }
    public int Experience { get; set; }
    public int Gold { get; set; }
    public int CombatProficiency { get; set; }
    public AdventurerTrait Trait { get; set; }

    // ── Immortality (Phase 3 Step 5) ──
    /// <summary>Whether this adventurer has undergone the immortality ritual.</summary>
    public bool IsImmortal { get; set; }

    /// <summary>Whether the once-per-expedition undying blessing is still available.</summary>
    public bool ImmortalReviveAvailable { get; set; }

    // ── Inventory capacity ──
    /// <summary>Maximum total weight the player can carry.</summary>
    public double CarryCapacity { get; set; } = 50.0;

    /// <summary>
    /// Player-owned personal inventory container.
    /// Inventory mutations are performed via <see cref="InventoryService"/>.
    /// </summary>
    public InventoryContainer PersonalInventory { get; set; }

    // ── Equipment ──
    public Dictionary<EquipmentSlot, ItemInstance?> Equipment { get; } = new()
    {
        [EquipmentSlot.Weapon] = null,
        [EquipmentSlot.Armor] = null,
        [EquipmentSlot.Accessory] = null,
    };

    public Player(string name)
        : this(Guid.NewGuid(), name)
    {
    }

    public Player(Guid id, string name)
    {
        Id = id;
        Name = name;
        Level = 1;
        MaxHp = 100;
        CurrentHp = MaxHp;
        Attack = 10;
        Defense = 5;
        Experience = 0;
        Gold = 50;
        CombatProficiency = 0;
        Trait = AdventurerTraitHelper.GetDefaultTrait(name);
        PersonalInventory = InventoryContainer.Create(InventoryKind.Personal, CarryCapacity);
    }

    public bool IsAlive => CurrentHp > 0;

    /// <summary>Current HP as a percentage (0–100).</summary>
    public double HpPercent => TotalMaxHp > 0 ? (double)CurrentHp / TotalMaxHp * 100 : 0;

    /// <summary>True when HP falls to or below the specified ratio (0.0–1.0) while alive.</summary>
    public bool ShouldRetreatAt(double hpThresholdRatio)
    {
        if (!IsAlive || TotalMaxHp <= 0 || hpThresholdRatio <= 0.0)
            return false;

        return (double)CurrentHp / TotalMaxHp <= hpThresholdRatio + 1e-9;
    }

    /// <summary>True when HP falls to 30% or below — signals retreat.</summary>
    public bool ShouldRetreat => ShouldRetreatAt(0.3);

    // ── Cursed ring / proficiency bonuses ──

    public CursedRingData? EquippedCursedRing
        => Equipment.TryGetValue(EquipmentSlot.Accessory, out var item) ? item?.CursedRing : null;

    public bool HasCursedRingEquipped => EquippedCursedRing is not null;

    public int InheritedProficiencyBonus => EquippedCursedRing?.ProficiencyBonus ?? 0;

    public int EffectiveProficiency => CombatProficiency + InheritedProficiencyBonus;

    public int ProficiencyAttackBonus => EffectiveProficiency / 5;

    public int ExpGainBonusPercent => EquippedCursedRing?.ExpGainBonusPercent ?? 0;

    public int CursedRecoveryPenalty => EquippedCursedRing?.BaseRecoveryPenalty ?? 0;

    public int CursedCombatRecoil => EquippedCursedRing is { } ring
        ? ring.CombatCurseRecoil + (IsImmortal ? Immortality.ImmortalityRules.ExtraCombatRecoil : 0)
        : 0;

    /// <summary>
    /// If this adventurer is immortal, has fallen, and still has the undying blessing,
    /// restores HP to <see cref="Immortality.ImmortalityRules.ReviveHpRatio"/> of TotalMaxHp and consumes the blessing.
    /// </summary>
    public bool TryImmortalRevive()
    {
        if (!IsImmortal || IsAlive || !ImmortalReviveAvailable)
            return false;

        ImmortalReviveAvailable = false;
        CurrentHp = Math.Max(1, (int)Math.Floor(TotalMaxHp * Immortality.ImmortalityRules.ReviveHpRatio));
        return true;
    }

    public bool IsSlotCurseBound(EquipmentSlot slot)
        => Equipment.TryGetValue(slot, out var item) && item is not null && item.IsCurseBound;

    public void GainProficiency(int amount)
    {
        if (amount > 0)
        {
            CombatProficiency += amount;
        }
    }

    // ── Equipment stat bonuses ──

    /// <summary>Sum of AttackBonus from all equipped items (including upgrade level, quality, specialization, and cursed ring bonuses).</summary>
    public int EquipmentAttackBonus => ComputeEquipmentBonus((data, item) =>
        data.GetEffectiveAttackBonus(item.UpgradeLevel, item.Quality)
        + item.SpecializationBonus.AttackBonus
        + (item.CursedRing?.AttackBonus ?? 0));

    /// <summary>Sum of DefenseBonus from all equipped items (including upgrade level, quality, specialization, and cursed ring bonuses).</summary>
    public int EquipmentDefenseBonus => ComputeEquipmentBonus((data, item) =>
        data.GetEffectiveDefenseBonus(item.UpgradeLevel, item.Quality)
        + item.SpecializationBonus.DefenseBonus
        + (item.CursedRing?.DefenseBonus ?? 0));

    /// <summary>Sum of HpBonus from all equipped items (including upgrade level, quality, specialization, and cursed ring bonuses).</summary>
    public int EquipmentHpBonus => ComputeEquipmentBonus((data, item) =>
        data.GetEffectiveHpBonus(item.UpgradeLevel, item.Quality)
        + item.SpecializationBonus.HpBonus
        + (item.CursedRing?.MaxHpBonus ?? 0));

    /// <summary>Base MaxHp + equipment HP bonus.</summary>
    public int TotalMaxHp => MaxHp + EquipmentHpBonus;

    /// <summary>Base Attack + equipment bonus.</summary>
    public int TotalAttack => Attack + EquipmentAttackBonus;

    /// <summary>Base Defense + equipment bonus.</summary>
    public int TotalDefense => Defense + EquipmentDefenseBonus;

    private int ComputeEquipmentBonus(Func<EquipmentData, ItemInstance, int> selector)
    {
        int total = 0;
        foreach (var (slot, data) in _resolvedEquipment)
        {
            if (data is null) continue;
            if (!Equipment.TryGetValue(slot, out var item) || item is null) continue;
            total += selector(data, item);
        }
        return total;
    }

    // Parallel cache of resolved EquipmentData per slot
    private readonly Dictionary<EquipmentSlot, EquipmentData?> _resolvedEquipment = new()
    {
        [EquipmentSlot.Weapon] = null,
        [EquipmentSlot.Armor] = null,
        [EquipmentSlot.Accessory] = null,
    };

    // ── Combat ──

    public void TakeDamage(int damage)
    {
        int actualDamage = Math.Max(1, damage - TotalDefense);
        CurrentHp = Math.Max(0, CurrentHp - actualDamage);
    }

    public void Heal(int amount)
    {
        CurrentHp = Math.Min(TotalMaxHp, CurrentHp + amount);
    }

    // ── Experience / Gold ──

    public void GainExperience(int exp)
    {
        if (exp <= 0) return;

        int bonus = ExpGainBonusPercent > 0
            ? Math.Max(1, (int)Math.Floor(exp * (ExpGainBonusPercent / 100.0)))
            : 0;
        Experience += exp + bonus;
        CheckLevelUp();
    }

    private void CheckLevelUp()
    {
        int expNeeded = Level * 100;
        while (Experience >= expNeeded)
        {
            Experience -= expNeeded;
            Level++;
            MaxHp += 20;
            CurrentHp = TotalMaxHp;
            Attack += 3;
            Defense += 2;
            CombatProficiency += 2;
            CarryCapacity += 5;
            if (PersonalInventory.Rules.MaxWeight > 0)
            {
                PersonalInventory.Rules.MaxWeight += 5;
            }
            expNeeded = Level * 100;
        }
    }

    public void AddGold(int amount)
    {
        Gold += amount;
    }

    public bool SpendGold(int amount)
    {
        if (Gold >= amount)
        {
            Gold -= amount;
            return true;
        }
        return false;
    }

    // ══════════════════════════════════════════════
    //  Equipment API
    // ══════════════════════════════════════════════

    /// <summary>
    /// Whether the player meets the requirements to equip this item.
    /// </summary>
    public bool CanEquip(ItemDefinition definition)
    {
        if (definition.Category != ItemCategory.Equipment) return false;
        if (definition.EquipmentData is null) return false;
        return Level >= definition.EquipmentData.RequiredLevel;
    }

    /// <summary>
    /// Whether the player can equip this specific item instance (including curse-binding check).
    /// </summary>
    public bool CanEquip(ItemInstance item, ItemRegistry registry)
    {
        var def = registry.Get(item.DefinitionId);
        if (def is null || !CanEquip(def)) return false;
        return !IsSlotCurseBound(def.EquipmentData!.Slot);
    }

    /// <summary>
    /// Equip an item. Returns the previously equipped item in that slot
    /// (null if slot was empty). Returns null and does nothing if the
    /// item cannot be equipped or the slot is curse-bound.
    /// </summary>
    public ItemInstance? Equip(ItemInstance item, ItemRegistry registry)
    {
        var def = registry.Get(item.DefinitionId);
        if (def is null || !CanEquip(def)) return null;

        var slot = def.EquipmentData!.Slot;
        if (IsSlotCurseBound(slot)) return null;

        var previous = Equipment[slot];

        Equipment[slot] = item;
        _resolvedEquipment[slot] = def.EquipmentData;

        if (previous is not null && CurrentHp > TotalMaxHp)
        {
            CurrentHp = TotalMaxHp;
        }

        return previous;
    }

    /// <summary>
    /// Remove the item in the given slot. Returns the removed item, or null.
    /// When <paramref name="force"/> is false, curse-bound items cannot be removed.
    /// </summary>
    public ItemInstance? Unequip(EquipmentSlot slot, bool force = false)
    {
        var previous = Equipment[slot];
        if (previous is null) return null;
        if (!force && previous.IsCurseBound) return null;

        Equipment[slot] = null;
        _resolvedEquipment[slot] = null;
        if (CurrentHp > TotalMaxHp)
        {
            CurrentHp = TotalMaxHp;
        }
        return previous;
    }

    // ══════════════════════════════════════════════
    //  Item Use API
    // ══════════════════════════════════════════════

    /// <summary>
    /// Use a consumable item. Returns true if the item was used
    /// (effect applied and quantity decremented).
    /// </summary>
    public bool UseItem(ItemInstance item, ItemRegistry registry)
    {
        var def = registry.Get(item.DefinitionId);
        if (def is null) return false;
        if (def.Category != ItemCategory.Consumable) return false;
        if (def.ConsumableData?.Effect is null) return false;
        if (item.Quantity <= 0) return false;

        var effect = def.ConsumableData.Effect;
        if (!effect.CanApply(this)) return false;

        effect.Apply(this);
        item.Quantity--;
        return true;
    }
}
