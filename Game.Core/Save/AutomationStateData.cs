using Game.Core.Items;

namespace Game.Core.Save;

/// <summary>
/// Automation/auto-play configuration DTO.
/// Step 4 fields are nullable so older saves deserialize cleanly to defaults.
/// </summary>
public class AutomationStateData
{
    /// <summary>HP threshold ratio (0.0–1.0) at or below which to retreat.</summary>
    public double RetreatHpThreshold { get; set; } = 0.3;

    /// <summary>Whether automatic retreat to base is enabled.</summary>
    public bool AutoReturnEnabled { get; set; } = true;

    /// <summary>Whether to automatically launch a new expedition after full recovery at base.</summary>
    public bool AutoReexpeditionEnabled { get; set; } = true;

    /// <summary>Task queue for automation scheduler (stub).</summary>
    public List<string> TaskQueue { get; set; } = [];

    // ── Phase 3 Step 4: Expedition rules ──
    public bool? TargetFloorRetreatEnabled { get; set; }
    public int? TargetFloor { get; set; }
    public bool? AutoPotionEnabled { get; set; }
    public double? AutoPotionHpThreshold { get; set; }
    public bool? LootQualityFilterEnabled { get; set; }
    public ItemQuality? MinimumLootQuality { get; set; }
    public bool? AutoLeaveShopEnabled { get; set; }

    // ── Phase 3 Step 4: Base rules ──
    public bool? AutoSellEnabled { get; set; }
    public ItemQuality? AutoSellMaxQuality { get; set; }
    public bool? AutoRestockPotionEnabled { get; set; }
    public int? AutoRestockPotionCount { get; set; }
    public bool? RequirePotionRestockForReexpedition { get; set; }
    public bool? AutoSelectStartFloorEnabled { get; set; }
}
