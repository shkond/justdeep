using Game.Core.Items;

namespace Game.Core;

public class Party
{
    public const int MaxMembers = 4;

    private readonly List<Player> _members;

    public IReadOnlyList<Player> Members => _members;

    public Party(IEnumerable<Player> members)
    {
        _members = members?.ToList() ?? throw new ArgumentNullException(nameof(members));
        if (_members.Count == 0)
        {
            throw new ArgumentException("Party must contain at least one member.", nameof(members));
        }
    }

    public bool IsAlive => _members.Any(m => m.IsAlive);
    public bool ShouldRetreat => _members.Any(m => m.ShouldRetreat);
    public bool ShouldRetreatAt(double hpThresholdRatio) => _members.Any(m => m.ShouldRetreatAt(hpThresholdRatio));
    public bool IsFullyHealed => _members.All(m => m.CurrentHp >= m.TotalMaxHp);
    public bool AnyCritical => _members.Any(m => m.IsAlive && m.HpPercent <= 30);
    public bool AllDown => _members.All(m => !m.IsAlive);
    public bool NeedsRecovery => _members.Any(m => m.CurrentHp < m.TotalMaxHp);
    public int TotalGold => _members.Sum(m => m.Gold);
    public bool CanAddMember => _members.Count < MaxMembers;

    public IEnumerable<Player> AliveMembers => _members.Where(m => m.IsAlive);

    public Player? FindById(Guid id) => _members.FirstOrDefault(m => m.Id == id);

    public void ForEachAlive(Action<Player> action)
    {
        ArgumentNullException.ThrowIfNull(action);

        foreach (var member in AliveMembers)
        {
            action(member);
        }
    }

    public IReadOnlyList<Player> GetCombatants()
    {
        return AliveMembers.ToList();
    }

    public Player SelectIncomingTarget(XoshiroRng rng)
    {
        ArgumentNullException.ThrowIfNull(rng);

        var alive = AliveMembers.ToList();
        if (alive.Count == 0)
        {
            throw new InvalidOperationException("Cannot select incoming target: no alive party members.");
        }

        return alive[rng.Next(alive.Count)];
    }

    public void DistributeGold(int amount)
    {
        if (amount <= 0) return;
        _members[0].AddGold(amount);
    }

    public bool SpendGold(int amount)
    {
        if (amount < 0 || TotalGold < amount) return false;
        if (amount == 0) return true;

        int remaining = amount;
        foreach (var member in _members)
        {
            if (remaining <= 0) break;
            if (member.Gold <= 0) continue;

            int deduction = Math.Min(member.Gold, remaining);
            member.SpendGold(deduction);
            remaining -= deduction;
        }

        return remaining == 0;
    }

    public void DistributeExperience(int amount)
    {
        if (amount <= 0) return;
        _members[0].GainExperience(amount);
    }

    internal bool AddMember(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (_members.Count >= MaxMembers || _members.Any(m => m.Id == player.Id))
        {
            return false;
        }

        _members.Add(player);
        return true;
    }

    internal bool RemoveMember(Guid playerId, out Player? removed)
    {
        removed = null;
        if (_members.Count <= 1) return false;

        int index = _members.FindIndex(m => m.Id == playerId);
        if (index < 0) return false;

        removed = _members[index];
        _members.RemoveAt(index);

        if (removed.Gold > 0)
        {
            _members[0].AddGold(removed.Gold);
            removed.Gold = 0;
        }

        return true;
    }

    internal bool SwapMember(Guid partyPlayerId, Player incomingReserve, out Player? outgoing)
    {
        ArgumentNullException.ThrowIfNull(incomingReserve);
        outgoing = null;

        int index = _members.FindIndex(m => m.Id == partyPlayerId);
        if (index < 0 || _members.Any(m => m.Id == incomingReserve.Id))
        {
            return false;
        }

        outgoing = _members[index];
        _members[index] = incomingReserve;

        if (outgoing.Gold > 0)
        {
            _members[0].AddGold(outgoing.Gold);
            outgoing.Gold = 0;
        }

        return true;
    }

    public double GetTotalCarriedWeight(ItemRegistry registry)
    {
        return _members.Sum(m => InventoryService.ComputeWeight(m.PersonalInventory, registry));
    }

    public double GetTotalCarryCapacity()
    {
        return _members
            .Where(m => m.PersonalInventory.Rules.MaxWeight > 0)
            .Sum(m => m.PersonalInventory.Rules.MaxWeight);
    }

    public int GetTotalCarriedItemCount()
    {
        return _members.Sum(m => m.PersonalInventory.Entries.Sum(e => e.Quantity));
    }

    public bool IsInventoryFull(ItemRegistry registry, double fullRatioThreshold = 0.9)
    {
        double capacity = GetTotalCarryCapacity();
        if (capacity <= 0) return false;
        return GetTotalCarriedWeight(registry) >= capacity * fullRatioThreshold;
    }

    public int AddLoot(
        string definitionId,
        int quantity,
        ItemRegistry registry,
        ItemQuality quality = ItemQuality.Normal,
        CraftingSpecialization specialization = CraftingSpecialization.None)
    {
        if (quantity <= 0) return 0;

        int remaining = quantity;
        int added = 0;

        foreach (var member in _members)
        {
            if (remaining <= 0) break;

            if (InventoryService.AddItem(member.PersonalInventory, definitionId, remaining, registry, quality, specialization).Success)
            {
                added += remaining;
                remaining = 0;
                break;
            }

            while (remaining > 0 && InventoryService.CanAdd(member.PersonalInventory, definitionId, 1, registry))
            {
                if (!InventoryService.AddItem(member.PersonalInventory, definitionId, 1, registry, quality, specialization).Success)
                {
                    break;
                }

                added++;
                remaining--;
            }
        }

        return added;
    }
}
