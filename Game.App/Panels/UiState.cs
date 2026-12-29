using System;
using System.Collections.Generic;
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
    // Automation
    double RetreatHpThreshold = 0.3,
    bool AutoReturnEnabled = true,
    bool AutoReexpeditionEnabled = true,
    // Save state
    bool HasSaveData = false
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
}
