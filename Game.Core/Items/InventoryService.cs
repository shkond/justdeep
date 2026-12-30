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
    /// Return the total quantity of items with the given definition ID and quality.
    /// </summary>
    public static int CountItem(InventoryContainer container, string definitionId, ItemQuality quality)
        => container.Entries
            .Where(e => e.DefinitionId == definitionId && e.Item.Quality == quality)
            .Sum(e => e.Quantity);

    /// <summary>
    /// Add items to a container. Merges into existing stacks with matching quality where possible,
    /// respecting <see cref="ItemDefinition.MaxStack"/>.
    /// Returns <see cref="TransferResult.Fail"/> if weight would be exceeded.
    /// </summary>
    public static TransferResult AddItem(
        InventoryContainer container,
        string definitionId,
        int quantity,
        ItemRegistry registry,
        ItemQuality quality = ItemQuality.Normal)
    {
        if (quantity <= 0)
            return TransferResult.Fail("Quantity must be positive.");

        var def = registry.Get(definitionId);
        if (def is null)
            return TransferResult.Fail($"Unknown item: {definitionId}");

        if (!CanAdd(container, definitionId, quantity, registry))
            return TransferResult.Fail("Weight limit exceeded.");

        int remaining = quantity;

        // Try to fill existing base-level stacks of matching quality first
        foreach (var entry in container.Entries)
        {
            if (remaining <= 0) break;
            if (entry.DefinitionId != definitionId) continue;
            if (entry.Item.UpgradeLevel != 0) continue;
            if (entry.Item.Quality != quality) continue;
            if (entry.Item.HasSpecialization) continue;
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
            container.Entries.Add(InventoryEntry.Of(definitionId, stackSize, quality));
            remaining -= stackSize;
        }

        return TransferResult.Ok();
    }

    /// <summary>
    /// Add an <see cref="ItemInstance"/> to a container while preserving its UpgradeLevel, Quality, SpecializationBonus, InstanceId, and CursedRing.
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

        if (instance.UpgradeLevel == 0 && !instance.IsCursedRing && !instance.HasSpecialization && def.MaxStack > 1)
        {
            return AddItem(container, instance.DefinitionId, instance.Quantity, registry, instance.Quality);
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
                    new ItemInstance(
                        instance.DefinitionId,
                        1,
                        instance.UpgradeLevel,
                        instance.CursedRing,
                        quality: instance.Quality,
                        specializationBonus: instance.SpecializationBonus)));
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
    /// Remove and return a single item instance (preferring highest UpgradeLevel, then Quality, then SpecializationBonus, then strongest cursed ring).
    /// </summary>
    public static bool TryTakeOneInstance(
        InventoryContainer container, string definitionId, out ItemInstance? taken)
    {
        int bestIndex = -1;
        int bestUpgrade = int.MinValue;
        int bestQuality = int.MinValue;
        int bestSpecScore = int.MinValue;
        int bestRingScore = int.MinValue;

        for (int i = 0; i < container.Entries.Count; i++)
        {
            var entry = container.Entries[i];
            if (entry.DefinitionId != definitionId || entry.Quantity <= 0) continue;

            int qualityScore = (int)entry.Item.Quality;
            int specScore = entry.Item.SpecializationBonus.AttackBonus
                + entry.Item.SpecializationBonus.DefenseBonus
                + entry.Item.SpecializationBonus.HpBonus / 5;
            int ringScore = entry.Item.CursedRing is { } r
                ? r.AttackBonus + r.DefenseBonus + r.MaxHpBonus / 10
                : -1;

            if (entry.Item.UpgradeLevel > bestUpgrade
                || (entry.Item.UpgradeLevel == bestUpgrade && qualityScore > bestQuality)
                || (entry.Item.UpgradeLevel == bestUpgrade && qualityScore == bestQuality && specScore > bestSpecScore)
                || (entry.Item.UpgradeLevel == bestUpgrade && qualityScore == bestQuality && specScore == bestSpecScore && ringScore > bestRingScore))
            {
                bestUpgrade = entry.Item.UpgradeLevel;
                bestQuality = qualityScore;
                bestSpecScore = specScore;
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
        => RemoveItemCore(container, definitionId, quantity, qualityFilter: null);

    /// <summary>
    /// Remove items of a specific quality from a container. Removes from last matching stacks first.
    /// Entries whose quantity reaches 0 are pruned.
    /// </summary>
    public static TransferResult RemoveItem(
        InventoryContainer container, string definitionId, int quantity, ItemQuality quality)
        => RemoveItemCore(container, definitionId, quantity, qualityFilter: quality);

    private static TransferResult RemoveItemCore(
        InventoryContainer container, string definitionId, int quantity, ItemQuality? qualityFilter)
    {
        if (quantity <= 0)
            return TransferResult.Fail("Quantity must be positive.");

        int available = container.Entries
            .Where(e => Matches(e, definitionId, qualityFilter))
            .Sum(e => e.Quantity);

        if (available < quantity)
            return TransferResult.Fail("Not enough items.");

        int remaining = quantity;

        // Remove from the tail so we drain newest stacks first
        for (int i = container.Entries.Count - 1; i >= 0 && remaining > 0; i--)
        {
            var entry = container.Entries[i];
            if (!Matches(entry, definitionId, qualityFilter)) continue;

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
    /// Move items between containers while preserving instance metadata (Quality, UpgradeLevel, CursedRing).
    /// Atomic — if adding to the destination fails, both containers are left unchanged.
    /// </summary>
    public static TransferResult MoveItem(
        InventoryContainer source,
        InventoryContainer destination,
        string definitionId,
        int quantity,
        ItemRegistry registry)
        => MoveItemCore(source, destination, definitionId, quantity, registry, qualityFilter: null);

    /// <summary>
    /// Move items of a specific quality between containers while preserving instance metadata.
    /// Atomic — if adding to the destination fails, both containers are left unchanged.
    /// </summary>
    public static TransferResult MoveItem(
        InventoryContainer source,
        InventoryContainer destination,
        string definitionId,
        int quantity,
        ItemRegistry registry,
        ItemQuality quality)
        => MoveItemCore(source, destination, definitionId, quantity, registry, qualityFilter: quality);

    private static TransferResult MoveItemCore(
        InventoryContainer source,
        InventoryContainer destination,
        string definitionId,
        int quantity,
        ItemRegistry registry,
        ItemQuality? qualityFilter)
    {
        if (quantity <= 0)
            return TransferResult.Fail("Quantity must be positive.");

        if (registry.Get(definitionId) is null)
            return TransferResult.Fail($"Unknown item: {definitionId}");

        // Verify source has enough
        int available = source.Entries
            .Where(e => Matches(e, definitionId, qualityFilter))
            .Sum(e => e.Quantity);

        if (available < quantity)
            return TransferResult.Fail("Not enough items in source.");

        // Check destination weight
        if (!CanAdd(destination, definitionId, quantity, registry))
            return TransferResult.Fail("Destination weight limit exceeded.");

        // Snapshot source and destination for exact atomic rollback if any chunk fails
        var sourceSnapshot = source.Entries.Select(e => (Entry: e, Quantity: e.Quantity)).ToList();
        var destSnapshot = destination.Entries.Select(e => (Entry: e, Quantity: e.Quantity)).ToList();

        var chunks = new List<ItemInstance>();
        int remaining = quantity;

        for (int i = source.Entries.Count - 1; i >= 0 && remaining > 0; i--)
        {
            var entry = source.Entries[i];
            if (!Matches(entry, definitionId, qualityFilter)) continue;

            int toTake = Math.Min(entry.Quantity, remaining);
            var chunk = entry.Quantity == 1 && toTake == 1
                ? entry.Item.CloneSingle()
                : new ItemInstance(
                    entry.DefinitionId,
                    toTake,
                    entry.Item.UpgradeLevel,
                    entry.Item.CursedRing,
                    quality: entry.Item.Quality,
                    specializationBonus: entry.Item.SpecializationBonus);

            chunks.Add(chunk);
            entry.Quantity -= toTake;
            remaining -= toTake;

            if (entry.Quantity <= 0)
                source.Entries.RemoveAt(i);
        }

        foreach (var chunk in chunks)
        {
            var addResult = AddInstance(destination, chunk, registry);
            if (!addResult.Success)
            {
                RestoreSnapshot(source, sourceSnapshot);
                RestoreSnapshot(destination, destSnapshot);
                return addResult;
            }
        }

        return TransferResult.Ok();
    }

    private static bool Matches(InventoryEntry entry, string definitionId, ItemQuality? qualityFilter)
        => entry.DefinitionId == definitionId
           && (!qualityFilter.HasValue || entry.Item.Quality == qualityFilter.Value);

    private static void RestoreSnapshot(InventoryContainer container, List<(InventoryEntry Entry, int Quantity)> snapshot)
    {
        container.Entries.Clear();
        foreach (var (entry, qty) in snapshot)
        {
            entry.Quantity = qty;
            container.Entries.Add(entry);
        }
    }
}
