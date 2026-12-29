using System;
using System.Collections.Generic;
using System.Linq;
using Game.Core;

namespace Game.App.Panels;

/// <summary>
/// UI-focused immutable player snapshot.
/// Keeps UI decoupled from Core domain types.
/// </summary>
public record PlayerSnapshot(
    Guid PlayerId,
    string Name,
    int Level,
    int CurrentHp,
    int MaxHp,
    int Attack,
    int Defense,
    int Experience,
    int Gold
);

/// <summary>
/// Immutable snapshot of all UI-relevant state, projected from GameSession.
/// Record equality enables automatic diff detection in UiStateStore.
/// </summary>
public record UiState(
    GameState Mode,
    // Players (party order)
    IReadOnlyList<PlayerSnapshot> Players,
    // Dungeon
    int CurrentFloor,
    int RoomsExplored,
    // Enemy (scalar — avoids UI dependency on Game.Core.Enemy)
    string? EnemyName,
    int? EnemyCurrentHp,
    int? EnemyMaxHp,
    int? EnemyAttack,
    int? EnemyDefense,
    // Log
    IReadOnlyList<string> GameLog,
    // Phase 0 expedition / return / loot fields
    double ReturnRemainingTime = 0,
    int ExpeditionCount = 0,
    double PartyCarriedWeight = 0,
    double PartyCarryCapacity = 0,
    string CarriedItemsSummary = "",
    string StashSummary = "",
    string LastSettlementSummary = ""
)
{
    /// <summary>Sensible default state for MainMenu before game start.</summary>
    public static UiState Initial { get; } = new(
        Mode: GameState.MainMenu,
        Players: Array.Empty<PlayerSnapshot>(),
        CurrentFloor: 1,
        RoomsExplored: 0,
        EnemyName: null,
        EnemyCurrentHp: null,
        EnemyMaxHp: null,
        EnemyAttack: null,
        EnemyDefense: null,
        GameLog: Array.Empty<string>()
    );

    public virtual bool Equals(UiState? other)
    {
        if (ReferenceEquals(this, other)) return true;
        if (other is null || EqualityContract != other.EqualityContract) return false;

        return Mode == other.Mode
               && CurrentFloor == other.CurrentFloor
               && RoomsExplored == other.RoomsExplored
               && EnemyName == other.EnemyName
               && EnemyCurrentHp == other.EnemyCurrentHp
               && EnemyMaxHp == other.EnemyMaxHp
               && EnemyAttack == other.EnemyAttack
               && EnemyDefense == other.EnemyDefense
               && ReturnRemainingTime.Equals(other.ReturnRemainingTime)
               && ExpeditionCount == other.ExpeditionCount
               && PartyCarriedWeight.Equals(other.PartyCarriedWeight)
               && PartyCarryCapacity.Equals(other.PartyCarryCapacity)
               && CarriedItemsSummary == other.CarriedItemsSummary
               && StashSummary == other.StashSummary
               && LastSettlementSummary == other.LastSettlementSummary
               && Players.SequenceEqual(other.Players)
               && GameLog.SequenceEqual(other.GameLog);
    }

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(EqualityContract);
        hash.Add(Mode);
        hash.Add(CurrentFloor);
        hash.Add(RoomsExplored);
        hash.Add(EnemyName);
        hash.Add(EnemyCurrentHp);
        hash.Add(EnemyMaxHp);
        hash.Add(EnemyAttack);
        hash.Add(EnemyDefense);
        hash.Add(ReturnRemainingTime);
        hash.Add(ExpeditionCount);
        hash.Add(PartyCarriedWeight);
        hash.Add(PartyCarryCapacity);
        hash.Add(CarriedItemsSummary);
        hash.Add(StashSummary);
        hash.Add(LastSettlementSummary);

        foreach (var player in Players)
        {
            hash.Add(player);
        }

        foreach (var log in GameLog)
        {
            hash.Add(log);
        }

        return hash.ToHashCode();
    }
}
