using System;

namespace Game.App.Panels;

/// <summary>
/// Thin command interface for panels to invoke game actions.
/// Panels depend on this interface instead of the parent ViewModel,
/// keeping the dependency direction consistent.
/// </summary>
public interface IGameCommands
{
    void StartGame();
    void UsePotion(Guid playerId);
    void LaunchExpedition();
    void SaveGame();
    void LoadGame();
    void SetRetreatHpThreshold(double threshold);
    void SetAutoReturnEnabled(bool enabled);
    void SetAutoReexpeditionEnabled(bool enabled);
}
