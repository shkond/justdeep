using Game.Core.Adventurers;
using Game.Core.Adventurers.Traits;
using Game.Core.Items;

namespace Game.Core;

public class Player
{
    private int _level = 1;

    public Guid Id { get; }
    public string Name { get; private set; }
    public AdventurerStats Stats { get; private set; }
    public AdventurerRole? AssignedRole { get; set; }

    /// <summary>冒険者が保有する特性一覧。</summary>
    public IReadOnlyList<TraitType> Traits { get; private set; } = [];

    /// <summary>熟練度（営み）記録。拠点および戦闘から経験値を積む。</summary>
    public ProficiencyRecord Proficiency { get; } = new();

    /// <summary>スタッツから自動計算される適性スコア。</summary>
    public RoleAptitude Aptitude => new(Stats);

    public int Level
    {
        get => _level;
        set
        {
            _level = Math.Max(1, value);
            SyncInventoryCarryCapacity();
        }
    }

    public int MaxHp => Stats.BaseMaxHp + (Level - 1) * 20;
    public int CurrentHp { get; set; }
    public int Attack => Stats.MeleeAttack + (Level - 1) * 3;
    public int Defense => Stats.BaseDefense + (Level - 1) * 2;
    public int Experience { get; set; }
    public int Gold { get; set; }

    // ── Inventory capacity ──
    /// <summary>Maximum total weight the player can carry (including equipment STR bonuses).</summary>
    public double CarryCapacity =>
        EffectiveStats.CarryCapacity
        + (Level - 1) * 5.0
        + (HasTrait(TraitType.PackMule) ? PackMuleTrait.CarryBonus : 0.0)
        + ProficiencyRecord.GetCarryBonus(Proficiency.GetLevel(ProficiencyKind.Carrying));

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
        [EquipmentSlot.Shield] = null,
        [EquipmentSlot.Legs] = null,
        [EquipmentSlot.Accessory] = null,
    };

    public Player(
        string name,
        AdventurerStats? stats = null,
        AdventurerRole? assignedRole = null,
        IReadOnlyList<TraitType>? traits = null)
        : this(Guid.NewGuid(), name, stats, assignedRole, traits)
    {
    }

    public Player(
        Guid id,
        string name,
        AdventurerStats? stats = null,
        AdventurerRole? assignedRole = null,
        IReadOnlyList<TraitType>? traits = null)
    {
        Id = id;
        Name = name;
        Stats = stats ?? AdventurerStats.Default;
        AssignedRole = assignedRole;
        Traits = traits is not null ? traits.Distinct().ToList().AsReadOnly() : [];
        _level = 1;
        CurrentHp = MaxHp;
        Experience = 0;
        Gold = 50;
        PersonalInventory = InventoryContainer.Create(InventoryKind.Personal, CarryCapacity);
        Proficiency.LevelChanged += OnProficiencyLevelChanged;
    }

    /// <summary>特性を冒険者に付与する。2回呼び出しは上書き。</summary>
    public void SetTraits(IReadOnlyList<TraitType> traits)
    {
        ArgumentNullException.ThrowIfNull(traits);
        Traits = traits.Distinct().ToList().AsReadOnly();
        SyncInventoryCarryCapacity();
    }

    /// <summary>指定特性を持つか判定する。</summary>
    public bool HasTrait(TraitType t) => Traits.Contains(t);

    /// <summary>加工ボーナス（熟練度 + Meticulous 特性）。</summary>
    public double GetCraftingBonus()
        => ProficiencyRecord.GetCraftingBonus(Proficiency.GetLevel(ProficiencyKind.ItemCrafting))
           + (HasTrait(TraitType.Meticulous) ? MeticulousTrait.CraftingBonus : 0.0);

    /// <summary>回復量ボーナス（熟練度）。</summary>
    public double GetHealBonus()
        => ProficiencyRecord.GetHealBonus(Proficiency.GetLevel(ProficiencyKind.HealingProvided));

    /// <summary>近接攻撃ダメージ倍率（Brawler 特性 + 近接熟練度）。</summary>
    public double GetMeleeDamageMultiplier()
        => 1.0
           + (HasTrait(TraitType.Brawler) ? (BrawlerTrait.DamageMultiplier - 1.0) : 0.0)
           + ProficiencyRecord.GetMeleeBonus(Proficiency.GetLevel(ProficiencyKind.MeleeCombat));

    private void OnProficiencyLevelChanged(ProficiencyKind kind, int newLevel)
    {
        if (kind == ProficiencyKind.Carrying)
        {
            SyncInventoryCarryCapacity();
        }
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

    // ── Equipment stat bonuses ──

    /// <summary>Sum of AttackBonus from all equipped items (including upgrade level, quality, specialization).</summary>
    public int EquipmentAttackBonus => ComputeEquipmentBonus((data, item) => data.GetEffectiveAttackBonus(item.UpgradeLevel, item.Quality, item.Specialization));

    /// <summary>Sum of DefenseBonus from all equipped items (including upgrade level, quality, specialization).</summary>
    public int EquipmentDefenseBonus => ComputeEquipmentBonus((data, item) => data.GetEffectiveDefenseBonus(item.UpgradeLevel, item.Quality, item.Specialization));

    /// <summary>Sum of HpBonus from all equipped items (including upgrade level, quality, specialization).</summary>
    public int EquipmentHpBonus => ComputeEquipmentBonus((data, item) => data.GetEffectiveHpBonus(item.UpgradeLevel, item.Quality, item.Specialization));

    public int EquipmentStrBonus => ComputeEquipmentBonus((data, item) => data.GetEffectiveStrBonus(item.Quality, item.Specialization));
    public int EquipmentDexBonus => ComputeEquipmentBonus((data, item) => data.GetEffectiveDexBonus(item.Quality, item.Specialization));
    public int EquipmentIntBonus => ComputeEquipmentBonus((data, item) => data.GetEffectiveIntBonus(item.Quality, item.Specialization));
    public int EquipmentSenBonus => ComputeEquipmentBonus((data, item) => data.GetEffectiveSenBonus(item.Quality, item.Specialization));
    public int EquipmentEndBonus => ComputeEquipmentBonus((data, item) => data.GetEffectiveEndBonus(item.Quality, item.Specialization));
    public int EquipmentWilBonus => ComputeEquipmentBonus((data, item) => data.GetEffectiveWilBonus(item.Quality, item.Specialization));

    /// <summary>6 core stats including equipment bonuses.</summary>
    public AdventurerStats EffectiveStats => new()
    {
        STR = Stats.STR + EquipmentStrBonus,
        DEX = Stats.DEX + EquipmentDexBonus,
        INT = Stats.INT + EquipmentIntBonus,
        SEN = Stats.SEN + EquipmentSenBonus,
        END = Stats.END + EquipmentEndBonus,
        WIL = Stats.WIL + EquipmentWilBonus,
    };

    /// <summary>Role aptitude calculated from equipment-adjusted stats.</summary>
    public RoleAptitude EffectiveAptitude => new(EffectiveStats);

    public int TotalStr => EffectiveStats.STR;
    public int TotalDex => EffectiveStats.DEX;
    public int TotalInt => EffectiveStats.INT;
    public int TotalSen => EffectiveStats.SEN;
    public int TotalEnd => EffectiveStats.END;
    public int TotalWil => EffectiveStats.WIL;

    public int TotalMaxMp => EffectiveStats.BaseMaxMp;
    public int TotalHitBonus => EffectiveStats.HitBonus;
    public int TotalScoutRange => EffectiveStats.ScoutRange;

    /// <summary>Effective MaxHp including equipment END and HP bonuses.</summary>
    public int TotalMaxHp => EffectiveStats.BaseMaxHp + (Level - 1) * 20 + EquipmentHpBonus;

    /// <summary>Effective Attack including equipment STR and attack bonuses.</summary>
    public int TotalAttack => EffectiveStats.MeleeAttack + (Level - 1) * 3 + EquipmentAttackBonus;

    /// <summary>Effective Defense including equipment END/STR and defense bonuses.</summary>
    public int TotalDefense => EffectiveStats.BaseDefense + (Level - 1) * 2 + EquipmentDefenseBonus;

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
        [EquipmentSlot.Shield] = null,
        [EquipmentSlot.Legs] = null,
        [EquipmentSlot.Accessory] = null,
    };

    // ── Combat ──

    public void TakeDamage(int damage)
    {
        int actualDamage = Math.Max(1, damage - TotalDefense);
        if (HasTrait(TraitType.IronSkin))
        {
            actualDamage = Math.Max(1, (int)Math.Floor(actualDamage * IronSkinTrait.IncomingDamageMultiplier + 1e-9));
        }
        CurrentHp = Math.Max(0, CurrentHp - actualDamage);
    }

    public void Heal(int amount)
    {
        CurrentHp = Math.Min(TotalMaxHp, CurrentHp + amount);
    }

    // ── Experience / Gold ──

    public void GainExperience(int exp)
    {
        Experience += exp;
        CheckLevelUp();
    }

    private void CheckLevelUp()
    {
        int expNeeded = Level * 100;
        while (Experience >= expNeeded)
        {
            Experience -= expNeeded;
            Level++;
            CurrentHp = TotalMaxHp;
            expNeeded = Level * 100;
        }
    }

    internal void SyncInventoryCarryCapacity()
    {
        if (PersonalInventory is not null && PersonalInventory.Kind == InventoryKind.Personal)
        {
            PersonalInventory.UpdateRules(new InventoryRules(CarryCapacity));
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
    /// Equip an item. Returns the previously equipped item in that slot
    /// (null if slot was empty). Returns null and does nothing if the
    /// item cannot be equipped.
    /// </summary>
    public ItemInstance? Equip(ItemInstance item, ItemRegistry registry)
    {
        var def = registry.Get(item.DefinitionId);
        if (def is null || !CanEquip(def)) return null;

        var slot = def.EquipmentData!.Slot;
        var previous = Equipment[slot];

        Equipment[slot] = item;
        _resolvedEquipment[slot] = def.EquipmentData;
        SyncInventoryCarryCapacity();
        if (CurrentHp > TotalMaxHp)
        {
            CurrentHp = TotalMaxHp;
        }

        return previous;
    }

    /// <summary>
    /// Remove the item in the given slot. Returns the removed item, or null.
    /// </summary>
    public ItemInstance? Unequip(EquipmentSlot slot)
    {
        var previous = Equipment[slot];
        Equipment[slot] = null;
        _resolvedEquipment[slot] = null;
        SyncInventoryCarryCapacity();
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

        effect.Apply(this, item);
        item.Quantity--;
        return true;
    }
}
