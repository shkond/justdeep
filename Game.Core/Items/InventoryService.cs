namespace Game.Core.Items;

/// <summary>
/// Stateless service that performs inventory operations —
/// add, remove, move, and weight calculations.
/// <para>
/// All methods take the containers and <see cref="ItemRegistry"/> as
/// parameters so the service itself holds no state.
/// </para>
/// </summary>
public static class InventoryService
{
    // ══════════════════════════════════════════════
    //  Weight
    // ══════════════════════════════════════════════

    /// <summary>
    /// Compute the total weight of all items in a container.
    /// </summary>
    public static double ComputeWeight(InventoryContainer container, ItemRegistry registry)
    {
        double total = 0;
        foreach (var entry in container.Entries)
        {
            var def = registry.Get(entry.DefinitionId);
            if (def is not null)
                total += def.UnitWeight * entry.Quantity;
        }
        return total;
    }

    /// <summary>
    /// Check whether adding <paramref name="quantity"/> units of the given
    /// item would exceed the container's weight limit.
    /// </summary>
    public static bool CanAdd(
        InventoryContainer container, string definitionId, int quantity, ItemRegistry registry)
    {
        if (container.Rules.MaxWeight <= 0) return true; // unlimited

        var def = registry.Get(definitionId);
        if (def is null) return false;

        double currentWeight = ComputeWeight(container, registry);
        double additionalWeight = def.UnitWeight * quantity;
        return currentWeight + additionalWeight <= container.Rules.MaxWeight;
    }

    // ══════════════════════════════════════════════
    //  Add
    // ══════════════════════════════════════════════

    /// <summary>
    /// Return the total quantity of items with the given definition ID.
    /// </summary>
    public static int CountItem(InventoryContainer container, string definitionId)
        => container.Entries
            .Where(e => e.DefinitionId == definitionId)
            .Sum(e => e.Quantity);

    /// <summary>
    /// Add items to a container. Merges into existing stacks where possible,
    /// respecting <see cref="ItemDefinition.MaxStack"/>.
    /// Returns <see cref="TransferResult.Fail"/> if weight would be exceeded.
    /// </summary>
    public static TransferResult AddItem(
        InventoryContainer container, string definitionId, int quantity, ItemRegistry registry)
    {
        if (quantity <= 0)
            return TransferResult.Fail("Quantity must be positive.");

        var def = registry.Get(definitionId);
        if (def is null)
            return TransferResult.Fail($"Unknown item: {definitionId}");

        if (!CanAdd(container, definitionId, quantity, registry))
            return TransferResult.Fail("Weight limit exceeded.");

        int remaining = quantity;

        // Try to fill existing base-level stacks first
        foreach (var entry in container.Entries)
        {
            if (remaining <= 0) break;
            if (entry.DefinitionId != definitionId) continue;
            if (entry.Item.UpgradeLevel != 0) continue;
            if (entry.Item.CursedRing is not null) continue;

            int space = def.MaxStack - entry.Quantity;
            if (space <= 0) continue;

            int toAdd = Math.Min(space, remaining);
            entry.Quantity += toAdd;
            remaining -= toAdd;
        }

        // Create new stacks for the remainder
        while (remaining > 0)
        {
            int stackSize = Math.Min(def.MaxStack, remaining);
            container.Entries.Add(InventoryEntry.Of(definitionId, stackSize));
            remaining -= stackSize;
        }

        return TransferResult.Ok();
    }

    /// <summary>
    /// Add an <see cref="ItemInstance"/> to a container while preserving its UpgradeLevel, InstanceId, and CursedRing.
    /// </summary>
    public static TransferResult AddInstance(
        InventoryContainer container, ItemInstance instance, ItemRegistry registry)
    {
        if (instance.Quantity <= 0)
            return TransferResult.Fail("Quantity must be positive.");

        var def = registry.Get(instance.DefinitionId);
        if (def is null)
            return TransferResult.Fail($"Unknown item: {instance.DefinitionId}");

        if (!CanAdd(container, instance.DefinitionId, instance.Quantity, registry))
            return TransferResult.Fail("Weight limit exceeded.");

        if (instance.UpgradeLevel == 0 && !instance.IsCursedRing && def.MaxStack > 1)
        {
            return AddItem(container, instance.DefinitionId, instance.Quantity, registry);
        }

        if (instance.Quantity == 1)
        {
            container.Entries.Add(new InventoryEntry(instance.CloneSingle()));
        }
        else
        {
            for (int i = 0; i < instance.Quantity; i++)
            {
                container.Entries.Add(new InventoryEntry(
                    new ItemInstance(instance.DefinitionId, 1, instance.UpgradeLevel, instance.CursedRing)));
            }
        }

        return TransferResult.Ok();
    }

    /// <summary>
    /// Find an item instance in a container by its unique <see cref="ItemInstance.InstanceId"/>.
    /// </summary>
    public static ItemInstance? FindInstanceById(InventoryContainer container, Guid instanceId)
        => container.Entries
            .FirstOrDefault(e => e.Item.InstanceId == instanceId && e.Quantity > 0)
            ?.Item;

    /// <summary>
    /// Remove and return a single item instance matching <paramref name="instanceId"/>.
    /// </summary>
    public static bool TryTakeInstanceById(
        InventoryContainer container, Guid instanceId, out ItemInstance? taken)
    {
        int index = container.Entries.FindIndex(e => e.Item.InstanceId == instanceId && e.Quantity > 0);
        if (index < 0)
        {
            taken = null;
            return false;
        }

        var selected = container.Entries[index];
        taken = selected.Item.CloneSingle();
        selected.Quantity -= 1;
        if (selected.Quantity <= 0)
        {
            container.Entries.RemoveAt(index);
        }

        return true;
    }

    /// <summary>
    /// Remove and return a single item instance (preferring highest UpgradeLevel, then strongest cursed ring).
    /// </summary>
    public static bool TryTakeOneInstance(
        InventoryContainer container, string definitionId, out ItemInstance? taken)
    {
        int bestIndex = -1;
        int bestUpgrade = int.MinValue;
        int bestRingScore = int.MinValue;

        for (int i = 0; i < container.Entries.Count; i++)
        {
            var entry = container.Entries[i];
            if (entry.DefinitionId != definitionId || entry.Quantity <= 0) continue;

            int ringScore = entry.Item.CursedRing is { } r
                ? r.AttackBonus + r.DefenseBonus + r.MaxHpBonus / 10
                : -1;

            if (entry.Item.UpgradeLevel > bestUpgrade
                || (entry.Item.UpgradeLevel == bestUpgrade && ringScore > bestRingScore))
            {
                bestUpgrade = entry.Item.UpgradeLevel;
                bestRingScore = ringScore;
                bestIndex = i;
            }
        }

        if (bestIndex < 0)
        {
            taken = null;
            return false;
        }

        var selected = container.Entries[bestIndex];
        taken = selected.Item.CloneSingle();
        selected.Quantity -= 1;
        if (selected.Quantity <= 0)
        {
            container.Entries.RemoveAt(bestIndex);
        }

        return true;
    }

    // ══════════════════════════════════════════════
    //  Remove
    // ══════════════════════════════════════════════

    /// <summary>
    /// Remove items from a container. Removes from last stacks first.
    /// Entries whose quantity reaches 0 are pruned.
    /// </summary>
    public static TransferResult RemoveItem(
        InventoryContainer container, string definitionId, int quantity)
    {
        if (quantity <= 0)
            return TransferResult.Fail("Quantity must be positive.");

        int available = container.Entries
            .Where(e => e.DefinitionId == definitionId)
            .Sum(e => e.Quantity);

        if (available < quantity)
            return TransferResult.Fail("Not enough items.");

        int remaining = quantity;

        // Remove from the tail so we drain newest stacks first
        for (int i = container.Entries.Count - 1; i >= 0 && remaining > 0; i--)
        {
            var entry = container.Entries[i];
            if (entry.DefinitionId != definitionId) continue;

            int toRemove = Math.Min(entry.Quantity, remaining);
            entry.Quantity -= toRemove;
            remaining -= toRemove;

            if (entry.Quantity <= 0)
                container.Entries.RemoveAt(i);
        }

        return TransferResult.Ok();
    }

    // ══════════════════════════════════════════════
    //  Move (container-to-container)
    // ══════════════════════════════════════════════

    /// <summary>
    /// Move items between containers. Atomic — if adding to the
    /// destination fails, the source is left unchanged.
    /// </summary>
    public static TransferResult MoveItem(
        InventoryContainer source,
        InventoryContainer destination,
        string definitionId,
        int quantity,
        ItemRegistry registry)
    {
        if (quantity <= 0)
            return TransferResult.Fail("Quantity must be positive.");

        // Verify source has enough
        int available = source.Entries
            .Where(e => e.DefinitionId == definitionId)
            .Sum(e => e.Quantity);

        if (available < quantity)
            return TransferResult.Fail("Not enough items in source.");

        // Check destination weight
        if (!CanAdd(destination, definitionId, quantity, registry))
            return TransferResult.Fail("Destination weight limit exceeded.");

        // Perform the transfer (remove then add)
        var removeResult = RemoveItem(source, definitionId, quantity);
        if (!removeResult.Success)
            return removeResult;

        var addResult = AddItem(destination, definitionId, quantity, registry);
        if (!addResult.Success)
        {
            // Rollback: put items back into source
            AddItem(source, definitionId, quantity, registry);
            return addResult;
        }

        return TransferResult.Ok();
    }
}
