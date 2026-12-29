namespace Game.Core.Items;

/// <summary>
/// Restores HP when used. The first concrete <see cref="IItemEffect"/>.
/// </summary>
public class HealEffect : IItemEffect
{
    public string EffectId => "heal";
    public int Amount { get; }

    public HealEffect(int amount)
    {
        Amount = amount;
    }

    public bool CanApply(Player player)
        => player.IsAlive && player.CurrentHp < player.TotalMaxHp;

    public void Apply(Player player)
        => ApplyCore(player, ItemQuality.Normal, CraftingSpecialization.None);

    public void Apply(Player player, ItemInstance item)
    {
        ArgumentNullException.ThrowIfNull(item);
        ApplyCore(player, item.Quality, item.Specialization);
    }

    private void ApplyCore(Player player, ItemQuality quality, CraftingSpecialization specialization)
    {
        double qualityMult = ItemQualityHelper.GetPerformanceMultiplier(quality);
        double specMult = specialization == CraftingSpecialization.Potency ? 1.20 : 1.0;
        double bonus = player.GetHealBonus();
        int effectiveAmount = Math.Max(
            1,
            (int)Math.Round(Amount * qualityMult * specMult * (1.0 + bonus), MidpointRounding.AwayFromZero));
        player.Heal(effectiveAmount);
    }
}
