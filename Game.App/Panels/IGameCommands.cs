using System;
using Game.Core.Base;
using Game.Core.Crafting;
using Game.Core.Items;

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
    void SetStartFloor(int floor);
    void Retreat();

    void EquipItem(Guid playerId, string definitionId);
    void EquipItemInstance(Guid playerId, Guid instanceId);
    void UnequipItem(Guid playerId, EquipmentSlot slot);
    void PurifyCursedRing(Guid playerId);

    void BuyShopItem(string definitionId, int quantity = 1);
    void LeaveShop();

    void SetCraftingPolicy(CraftingPolicy policy, CraftingSpecialization specialization = CraftingSpecialization.Auto);
    void CraftItem(string recipeId);
    void EnhanceEquippedItem(Guid playerId, EquipmentSlot slot);

    void HireMember(string name);
    void AddToParty(Guid reservePlayerId);
    void RemoveFromParty(Guid partyPlayerId);
    void SwapPartyMember(Guid partyPlayerId, Guid reservePlayerId);
    void RetireAdventurer(Guid playerId);

    void UpgradeFacility(FacilityType facilityType);
    void SetAutoRelaunchInBase(bool enabled);

    void SaveGame();
    void LoadGame();
    void SetRetreatHpThreshold(double threshold);
    void SetAutoReturnEnabled(bool enabled);
    void SetAutoReexpeditionEnabled(bool enabled);
}
