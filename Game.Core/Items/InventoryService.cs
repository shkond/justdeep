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
    /// Add items to a container. Merges into existing stacks where possible
    /// (matching upgrade level 0, quality, and specialization),
    /// respecting <see cref="ItemDefinition.MaxStack"/>.
    /// Returns <see cref="TransferResult.Fail"/> if weight would be exceeded.
    /// </summary>
    public static TransferResult AddItem(
        InventoryContainer container,
        string definitionId,
        int quantity,
        ItemRegistry registry,
        ItemQuality quality = ItemQuality.Normal,
        CraftingSpecialization specialization = CraftingSpecialization.None)
    {
        if (quantity <= 0)
            return TransferResult.Fail("Quantity must be positive.");

        var def = registry.Get(definitionId);
        if (def is null)
            return TransferResult.Fail($"Unknown item: {definitionId}");

        if (!CanAdd(container, definitionId, quantity, registry))
            return TransferResult.Fail("Weight limit exceeded.");

        var normalizedQuality = ItemQualityHelper.Normalize(quality);
        var normalizedSpec = ItemQualityHelper.Normalize(specialization);
        int remaining = quantity;

        // Try to fill existing matching base-level stacks first
        foreach (var entry in container.Entries)
        {
            if (remaining <= 0) break;
            if (entry.DefinitionId != definitionId) continue;
            if (entry.Item.UpgradeLevel != 0) continue;
            if (entry.Item.Quality != normalizedQuality) continue;
            if (entry.Item.Specialization != normalizedSpec) continue;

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
            container.Entries.Add(new InventoryEntry(
                new ItemInstance(definitionId, stackSize, 0, normalizedQuality, normalizedSpec)));
            remaining -= stackSize;
        }

        return TransferResult.Ok();
    }

    /// <summary>
    /// Add an <see cref="ItemInstance"/> to a container while preserving its UpgradeLevel, Quality, and Specialization.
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

        if (instance.UpgradeLevel == 0 && def.MaxStack > 1)
        {
            return AddItem(container, instance.DefinitionId, instance.Quantity, registry, instance.Quality, instance.Specialization);
        }

        for (int i = 0; i < instance.Quantity; i++)
        {
            container.Entries.Add(new InventoryEntry(
                new ItemInstance(instance.DefinitionId, 1, instance.UpgradeLevel, instance.Quality, instance.Specialization)));
        }

        return TransferResult.Ok();
    }

    /// <summary>
    /// Remove and return a single item instance (preferring highest UpgradeLevel, then Quality, then specialized).
    /// </summary>
    public static bool TryTakeOneInstance(
        InventoryContainer container, string definitionId, out ItemInstance? taken)
    {
        int bestIndex = -1;
        int bestUpgrade = int.MinValue;
        int bestQuality = int.MinValue;
        int bestSpecRank = -1;

        for (int i = 0; i < container.Entries.Count; i++)
        {
            var entry = container.Entries[i];
            if (entry.DefinitionId != definitionId || entry.Quantity <= 0) continue;

            int upgrade = entry.Item.UpgradeLevel;
            int quality = (int)ItemQualityHelper.Normalize(entry.Item.Quality);
            int specRank = entry.Item.Specialization != CraftingSpecialization.None ? 1 : 0;

            bool isBetter = upgrade > bestUpgrade
                            || (upgrade == bestUpgrade && quality > bestQuality)
                            || (upgrade == bestUpgrade && quality == bestQuality && specRank > bestSpecRank);

            if (isBetter)
            {
                bestUpgrade = upgrade;
                bestQuality = quality;
                bestSpecRank = specRank;
                bestIndex = i;
            }
        }

        if (bestIndex < 0)
        {
            taken = null;
            return false;
        }

        var selected = container.Entries[bestIndex];
        taken = new ItemInstance(
            selected.DefinitionId,
            1,
            selected.Item.UpgradeLevel,
            selected.Item.Quality,
            selected.Item.Specialization);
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

    /// <summary>
    /// Remove items while selecting highest- or lowest-quality stacks first and returning
    /// the quality of every single consumed unit. Leaves the container unchanged if short.
    /// </summary>
    public static bool TryRemoveItemsWithQuality(
        InventoryContainer container,
        string definitionId,
        int quantity,
        bool preferHighQuality,
        out List<ItemQuality> consumedQualities)
    {
        consumedQualities = [];
        if (quantity <= 0)
            return false;

        int available = CountItem(container, definitionId);
        if (available < quantity)
            return false;

        var candidateEntries = container.Entries
            .Select((entry, index) => (Entry: entry, Index: index))
            .Where(x => x.Entry.DefinitionId == definitionId && x.Entry.Quantity > 0);

        var ordered = preferHighQuality
            ? candidateEntries
                .OrderByDescending(x => (int)ItemQualityHelper.Normalize(x.Entry.Item.Quality))
                .ThenByDescending(x => x.Index)
                .ToList()
            : candidateEntries
                .OrderBy(x => (int)ItemQualityHelper.Normalize(x.Entry.Item.Quality))
                .ThenByDescending(x => x.Index)
                .ToList();

        int remaining = quantity;
        var indicesToRemove = new List<int>();

        foreach (var (entry, index) in ordered)
        {
            if (remaining <= 0) break;

            int take = Math.Min(entry.Quantity, remaining);
            var quality = ItemQualityHelper.Normalize(entry.Item.Quality);
            for (int q = 0; q < take; q++)
            {
                consumedQualities.Add(quality);
            }

            entry.Quantity -= take;
            remaining -= take;

            if (entry.Quantity <= 0)
            {
                indicesToRemove.Add(index);
            }
        }

        foreach (var index in indicesToRemove.OrderByDescending(i => i))
        {
            container.Entries.RemoveAt(index);
        }

        return true;
    }

    // ══════════════════════════════════════════════
    //  Move (container-to-container)
    // ══════════════════════════════════════════════

    /// <summary>
    /// Move items between containers while preserving UpgradeLevel, Quality, and Specialization.
    /// Atomic — if adding to the destination fails, the source is restored unchanged.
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

        // Extract slices from the tail so metadata (UpgradeLevel/Quality/Specialization) is preserved
        var extractedSlices = new List<ItemInstance>();
        int remaining = quantity;
        for (int i = source.Entries.Count - 1; i >= 0 && remaining > 0; i--)
        {
            var entry = source.Entries[i];
            if (entry.DefinitionId != definitionId || entry.Quantity <= 0) continue;

            int toMove = Math.Min(entry.Quantity, remaining);
            extractedSlices.Add(new ItemInstance(
                entry.DefinitionId,
                toMove,
                entry.Item.UpgradeLevel,
                entry.Item.Quality,
                entry.Item.Specialization));
            entry.Quantity -= toMove;
            remaining -= toMove;

            if (entry.Quantity <= 0)
            {
                source.Entries.RemoveAt(i);
            }
        }

        var addedSlices = new List<ItemInstance>();
        foreach (var slice in extractedSlices)
        {
            var addResult = AddInstance(destination, slice, registry);
            if (!addResult.Success)
            {
                // Rollback destination slices that already succeeded
                foreach (var added in addedSlices)
                {
                    RemoveMatchingSlice(destination, added);
                }

                // Rollback source slices
                foreach (var restore in extractedSlices)
                {
                    AddInstance(source, restore, registry);
                }

                return addResult;
            }

            addedSlices.Add(slice);
        }

        return TransferResult.Ok();
    }

    private static void RemoveMatchingSlice(InventoryContainer container, ItemInstance slice)
    {
        int remaining = slice.Quantity;
        for (int i = container.Entries.Count - 1; i >= 0 && remaining > 0; i--)
        {
            var entry = container.Entries[i];
            if (!entry.Item.CanStackWith(slice)) continue;

            int toRemove = Math.Min(entry.Quantity, remaining);
            entry.Quantity -= toRemove;
            remaining -= toRemove;

            if (entry.Quantity <= 0)
            {
                container.Entries.RemoveAt(i);
            }
        }
    }
}
