namespace Game.Core.Immortality;

/// <summary>
/// One immortality requirement and whether it is currently satisfied.
/// </summary>
public sealed record ImmortalityConditionStatus(
    string Label,
    int Current,
    int Required,
    bool IsMet)
{
    public string Format() => $"{Label}{Current}/{Required}{(IsMet ? "✓" : "✗")}";
}

/// <summary>
/// Result of evaluating an adventurer against the immortality requirements and ritual cost.
/// </summary>
public sealed record ImmortalityEvaluation(
    IReadOnlyList<ImmortalityConditionStatus> Conditions,
    bool IsAlreadyImmortal,
    bool IsAlive,
    bool CanAffordGold,
    bool CanAffordMaterial)
{
    /// <summary>All requirements (level, proficiency, floor, ring generation) are met and the adventurer is eligible.</summary>
    public bool ConditionsMet => !IsAlreadyImmortal && IsAlive && Conditions.All(c => c.IsMet);

    /// <summary>Conditions are met and the ritual cost can be paid.</summary>
    public bool CanPerformRitual => ConditionsMet && CanAffordGold && CanAffordMaterial;

    public string FormatSummary()
    {
        if (IsAlreadyImmortal) return "不死化済み";
        var parts = string.Join(" ", Conditions.Select(c => c.Format()));
        return $"不死化条件 {parts}";
    }
}

/// <summary>
/// Deterministic (RNG-free) immortality rules. See docs/IMMORTALITY_DESIGN.md.
/// All balance values are constants so they can be tuned without affecting save data.
/// </summary>
public static class ImmortalityRules
{
    // ── Requirements ──
    public const int RequiredLevel = 10;
    public const int RequiredProficiency = 30;
    public const int RequiredDeepestFloor = 11;
    public const int RequiredRingGeneration = 2;

    // ── Ritual cost ──
    public const int RitualGoldCost = 500;
    public const string RitualMaterialId = "iron_ore";
    public const int RitualMaterialCost = 10;

    // ── Benefits ──
    /// <summary>Fraction of TotalMaxHp restored when the undying blessing triggers.</summary>
    public const double ReviveHpRatio = 0.30;

    // ── Drawbacks ──
    /// <summary>Multiplier applied to per-tick base rest recovery for immortals.</summary>
    public const double RecoveryRate = 0.5;

    /// <summary>Additional cursed-ring combat recoil for immortals.</summary>
    public const int ExtraCombatRecoil = 1;

    public static ImmortalityEvaluation Evaluate(
        Player player,
        int deepestFloorReached,
        int availableGold,
        int availableMaterial)
    {
        ArgumentNullException.ThrowIfNull(player);

        int ringGeneration = player.EquippedCursedRing?.Generation ?? 0;
        var conditions = new List<ImmortalityConditionStatus>
        {
            new("Lv", player.Level, RequiredLevel, player.Level >= RequiredLevel),
            new("熟練", player.CombatProficiency, RequiredProficiency, player.CombatProficiency >= RequiredProficiency),
            new("最深", deepestFloorReached, RequiredDeepestFloor, deepestFloorReached >= RequiredDeepestFloor),
            new("指輪世代", ringGeneration, RequiredRingGeneration, ringGeneration >= RequiredRingGeneration),
        };

        return new ImmortalityEvaluation(
            conditions,
            IsAlreadyImmortal: player.IsImmortal,
            IsAlive: player.IsAlive,
            CanAffordGold: availableGold >= RitualGoldCost,
            CanAffordMaterial: availableMaterial >= RitualMaterialCost);
    }

    /// <summary>
    /// Applies the immortal recovery penalty to a per-tick base heal amount (minimum 1).
    /// </summary>
    public static int ApplyRecoveryPenalty(Player player, int baseHeal)
    {
        if (!player.IsImmortal) return baseHeal;
        return Math.Max(1, (int)Math.Floor(baseHeal * RecoveryRate));
    }

    public static string FormatCost()
        => $"{RitualGoldCost}G, 鉄鉱石x{RitualMaterialCost}";
}
