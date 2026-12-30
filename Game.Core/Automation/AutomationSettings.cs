using Game.Core.Items;
using Game.Core.Save;

namespace Game.Core.Automation;

/// <summary>
/// Domain configuration for expedition and base automation rules.
/// Newly added Step 4 rules default to disabled to preserve backwards compatibility
/// with existing saves and tests.
/// </summary>
public class AutomationSettings
{
    public const int MaxRestockPotionCount = 20;
    public const int MaxTargetFloor = 999;

    // ── Expedition: Auto Retreat ──
    public bool AutoReturnEnabled { get; set; } = true;
    public double RetreatHpThreshold { get; set; } = 0.3;
    public bool TargetFloorRetreatEnabled { get; set; } = false;
    public int TargetFloor { get; set; } = 5;

    // ── Expedition: Auto Potion ──
    public bool AutoPotionEnabled { get; set; } = false;
    public double AutoPotionHpThreshold { get; set; } = 0.5;

    // ── Expedition: Loot Quality Filter & Shop ──
    public bool LootQualityFilterEnabled { get; set; } = false;
    public ItemQuality MinimumLootQuality { get; set; } = ItemQuality.Normal;
    public bool AutoLeaveShopEnabled { get; set; } = false;

    // ── Base: Auto Sell ──
    public bool AutoSellEnabled { get; set; } = false;
    public ItemQuality AutoSellMaxQuality { get; set; } = ItemQuality.Poor;

    // ── Base: Auto Potion Restock ──
    public bool AutoRestockPotionEnabled { get; set; } = false;
    public int AutoRestockPotionCount { get; set; } = 3;

    // ── Base: Auto Reexpedition & Start Floor ──
    public bool AutoReexpeditionEnabled { get; set; } = true;
    public bool RequirePotionRestockForReexpedition { get; set; } = false;
    public bool AutoSelectStartFloorEnabled { get; set; } = false;

    // ── Scheduler compatibility ──
    public List<string> TaskQueue { get; set; } = [];

    /// <summary>
    /// Clamp numeric thresholds and sanitize enum values to safe ranges.
    /// </summary>
    public void Normalize()
    {
        RetreatHpThreshold = Math.Clamp(RetreatHpThreshold, 0.0, 1.0);
        AutoPotionHpThreshold = Math.Clamp(AutoPotionHpThreshold, 0.0, 1.0);
        TargetFloor = Math.Clamp(TargetFloor, 1, MaxTargetFloor);
        AutoRestockPotionCount = Math.Clamp(AutoRestockPotionCount, 0, MaxRestockPotionCount);

        if (!Enum.IsDefined(MinimumLootQuality))
        {
            MinimumLootQuality = ItemQuality.Normal;
        }

        if (!Enum.IsDefined(AutoSellMaxQuality))
        {
            AutoSellMaxQuality = ItemQuality.Poor;
        }
    }

    /// <summary>Convert domain settings into a serializable DTO.</summary>
    public AutomationStateData ToSaveData()
    {
        Normalize();
        return new AutomationStateData
        {
            RetreatHpThreshold = RetreatHpThreshold,
            AutoReturnEnabled = AutoReturnEnabled,
            AutoReexpeditionEnabled = AutoReexpeditionEnabled,
            TaskQueue = new List<string>(TaskQueue),
            TargetFloorRetreatEnabled = TargetFloorRetreatEnabled,
            TargetFloor = TargetFloor,
            AutoPotionEnabled = AutoPotionEnabled,
            AutoPotionHpThreshold = AutoPotionHpThreshold,
            LootQualityFilterEnabled = LootQualityFilterEnabled,
            MinimumLootQuality = MinimumLootQuality,
            AutoLeaveShopEnabled = AutoLeaveShopEnabled,
            AutoSellEnabled = AutoSellEnabled,
            AutoSellMaxQuality = AutoSellMaxQuality,
            AutoRestockPotionEnabled = AutoRestockPotionEnabled,
            AutoRestockPotionCount = AutoRestockPotionCount,
            RequirePotionRestockForReexpedition = RequirePotionRestockForReexpedition,
            AutoSelectStartFloorEnabled = AutoSelectStartFloorEnabled
        };
    }

    /// <summary>Restore settings from a save DTO, filling missing legacy fields with defaults.</summary>
    public static AutomationSettings FromSaveData(AutomationStateData? data)
    {
        if (data is null)
        {
            return new AutomationSettings();
        }

        var settings = new AutomationSettings
        {
            RetreatHpThreshold = data.RetreatHpThreshold,
            AutoReturnEnabled = data.AutoReturnEnabled,
            AutoReexpeditionEnabled = data.AutoReexpeditionEnabled,
            TaskQueue = new List<string>(data.TaskQueue ?? []),
            TargetFloorRetreatEnabled = data.TargetFloorRetreatEnabled ?? false,
            TargetFloor = data.TargetFloor ?? 5,
            AutoPotionEnabled = data.AutoPotionEnabled ?? false,
            AutoPotionHpThreshold = data.AutoPotionHpThreshold ?? 0.5,
            LootQualityFilterEnabled = data.LootQualityFilterEnabled ?? false,
            MinimumLootQuality = data.MinimumLootQuality ?? ItemQuality.Normal,
            AutoLeaveShopEnabled = data.AutoLeaveShopEnabled ?? false,
            AutoSellEnabled = data.AutoSellEnabled ?? false,
            AutoSellMaxQuality = data.AutoSellMaxQuality ?? ItemQuality.Poor,
            AutoRestockPotionEnabled = data.AutoRestockPotionEnabled ?? false,
            AutoRestockPotionCount = data.AutoRestockPotionCount ?? 3,
            RequirePotionRestockForReexpedition = data.RequirePotionRestockForReexpedition ?? false,
            AutoSelectStartFloorEnabled = data.AutoSelectStartFloorEnabled ?? false
        };

        settings.Normalize();
        return settings;
    }
}
