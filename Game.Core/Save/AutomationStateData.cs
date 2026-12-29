namespace Game.Core.Save;

/// <summary>
/// Automation/auto-play configuration DTO.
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
}
