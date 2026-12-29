using System.Collections.Generic;
using System.Linq;
using Game.Core;
using Game.Core.Items;
using Game.Core.States;

namespace Game.App.Panels;

/// <summary>
/// Projects a live GameEngine into an immutable UiState snapshot.
/// Copies collections so UiStateStore equality checks detect changes accurately.
/// </summary>
public static class UiStateProjection
{
    public static UiState FromEngine(GameEngine engine)
    {
        var s = engine.Session;
        var e = s.CurrentEnemy;
        var registry = engine.ItemRegistry;

        var players = s.Party.Members
            .Select(p => new PlayerSnapshot(
                PlayerId: p.Id,
                Name: p.Name,
                Level: p.Level,
                CurrentHp: p.CurrentHp,
                MaxHp: p.MaxHp,
                Attack: p.Attack,
                Defense: p.Defense,
                Experience: p.Experience,
                Gold: p.Gold))
            .ToArray();

        double returnRemainingTime = engine.CurrentMode is ReturningMode returning
            ? returning.RemainingTime
            : 0;

        var carriedEntries = s.Party.Members.SelectMany(m => m.PersonalInventory.Entries);
        var carriedItemsSummary = FormatEntriesSummary(carriedEntries, registry);

        var stashSummary = s.SharedInventories.TryGetValue(InventoryKind.Stash, out var stash)
            ? FormatEntriesSummary(stash.Entries, registry)
            : "";

        return new UiState(
            Mode: s.CurrentStateId,
            Players: players,
            CurrentFloor: s.CurrentFloor,
            RoomsExplored: s.RoomsExplored,
            EnemyName: e?.Name,
            EnemyCurrentHp: e?.CurrentHp,
            EnemyMaxHp: e?.MaxHp,
            EnemyAttack: e?.Attack,
            EnemyDefense: e?.Defense,
            GameLog: s.GameLog.ToArray(),
            ReturnRemainingTime: returnRemainingTime,
            ExpeditionCount: s.ExpeditionCount,
            PartyCarriedWeight: s.Party.GetTotalCarriedWeight(registry),
            PartyCarryCapacity: s.Party.GetTotalCarryCapacity(),
            CarriedItemsSummary: carriedItemsSummary,
            StashSummary: stashSummary,
            LastSettlementSummary: s.LastSettlementSummary
        );
    }

    private static string FormatEntriesSummary(IEnumerable<InventoryEntry> entries, ItemRegistry registry)
    {
        var grouped = entries
            .GroupBy(e => e.DefinitionId)
            .Select(g => (DefinitionId: g.Key, Quantity: g.Sum(x => x.Quantity)))
            .Where(x => x.Quantity > 0)
            .ToList();

        if (grouped.Count == 0) return "";

        return string.Join("、", grouped.Select(x =>
            $"{registry.Get(x.DefinitionId)?.Name ?? x.DefinitionId} x{x.Quantity}"));
    }
}
