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
    {
        double bonus = player.GetHealBonus();
        int effectiveAmount = bonus > 0
            ? Math.Max(1, (int)Math.Round(Amount * (1.0 + bonus), MidpointRounding.AwayFromZero))
            : Amount;
        player.Heal(effectiveAmount);
    }
}
