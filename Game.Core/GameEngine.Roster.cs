using Game.Core.Immortality;
using Game.Core.Items;
using Game.Core.States;

namespace Game.Core;

public partial class GameEngine
{
    // ══════════════════════════════════════════════
    //  Base: Hiring & Party Formation
    // ══════════════════════════════════════════════

    /// <summary>
    /// Hire a new adventurer into ReserveMembers. Valid only in InBase state.
    /// </summary>
    public bool HireMember(string name)
    {
        if (Session.CurrentStateId != GameState.InBase)
        {
            return false;
        }

        var trimmedName = name?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(trimmedName))
        {
            Session.AddToLog("雇用する冒険者の名前を入力してください。");
            return false;
        }

        if (!Session.Party.SpendGold(HireMemberGoldCost))
        {
            Session.AddToLog($"雇用費が足りません！（必要: {HireMemberGoldCost} ゴールド）");
            return false;
        }

        var recruit = new Player(trimmedName) { Gold = 0 };
        Session.ReserveMembers.Add(recruit);
        Session.AddToLog($"新たな冒険者 {trimmedName} を雇用した！（-{HireMemberGoldCost} ゴールド）");
        return true;
    }

    /// <summary>
    /// Move a reserve adventurer into the active expedition party. Valid only in InBase state.
    /// </summary>
    public bool AddToParty(Guid reservePlayerId)
    {
        if (Session.CurrentStateId != GameState.InBase)
        {
            return false;
        }

        var index = Session.ReserveMembers.FindIndex(p => p.Id == reservePlayerId);
        if (index < 0)
        {
            return false;
        }

        var member = Session.ReserveMembers[index];
        if (!Session.Party.AddMember(member))
        {
            Session.AddToLog($"パーティ上限（{Party.MaxMembers}人）に達しているため編成できません。");
            return false;
        }

        Session.ReserveMembers.RemoveAt(index);
        Session.AddToLog($"{member.Name}を遠征パーティに編入した。");
        return true;
    }

    /// <summary>
    /// Move an active party member back to ReserveMembers. Valid only in InBase state.
    /// Returns any carried personal inventory items to Stash while keeping equipment intact.
    /// </summary>
    public bool RemoveFromParty(Guid partyPlayerId)
    {
        if (Session.CurrentStateId != GameState.InBase)
        {
            return false;
        }

        if (!Session.Party.RemoveMember(partyPlayerId, out var removed) || removed is null)
        {
            Session.AddToLog("パーティを0人にすることはできません。");
            return false;
        }

        ReturnCarriedItemsToStash(removed);
        Session.ReserveMembers.Add(removed);
        Session.AddToLog($"{removed.Name}を待機メンバーへ移した。");
        return true;
    }

    /// <summary>
    /// Swap an active party member with a reserve member. Valid only in InBase state.
    /// Returns the outgoing member's carried personal inventory items to Stash while keeping equipment intact.
    /// </summary>
    public bool SwapPartyMember(Guid partyPlayerId, Guid reservePlayerId)
    {
        if (Session.CurrentStateId != GameState.InBase)
        {
            return false;
        }

        var reserveIndex = Session.ReserveMembers.FindIndex(p => p.Id == reservePlayerId);
        if (reserveIndex < 0)
        {
            return false;
        }

        var incoming = Session.ReserveMembers[reserveIndex];
        if (!Session.Party.SwapMember(partyPlayerId, incoming, out var outgoing) || outgoing is null)
        {
            return false;
        }

        ReturnCarriedItemsToStash(outgoing);
        Session.ReserveMembers[reserveIndex] = outgoing;
        Session.AddToLog($"{outgoing.Name}と{incoming.Name}を交代した。");
        return true;
    }

    /// <summary>
    /// Retire an adventurer at base, salvaging equipment/inventory and storing a cursed ring in Stash.
    /// </summary>
    public bool RetireAdventurer(Guid playerId)
        => RetireAdventurer(playerId, out _);

    /// <summary>
    /// Retire an adventurer at base and output the generated cursed ring instance.
    /// </summary>
    public bool RetireAdventurer(Guid playerId, out ItemInstance? createdRing)
    {
        createdRing = null;
        if (Session.CurrentStateId != GameState.InBase)
        {
            Session.AddToLog("冒険者の引退は拠点でのみ行えます。");
            return false;
        }

        var inParty = Session.Party.FindById(playerId) is not null;
        var player = inParty
            ? Session.Party.FindById(playerId)
            : Session.ReserveMembers.FirstOrDefault(p => p.Id == playerId);

        if (player is null)
        {
            Session.AddToLog("対象の冒険者が見つかりません。");
            return false;
        }

        if (player.IsImmortal)
        {
            Session.AddToLog($"{player.Name}は不死者のため引退できません。");
            return false;
        }

        if (inParty && Session.Party.Members.Count == 1 && Session.ReserveMembers.Count == 0)
        {
            Session.AddToLog("他に冒険者がいないため引退できません。先に新しい冒険者を雇用してください。");
            return false;
        }

        createdRing = CursedRingFactory.CreateFrom(player, InheritanceOrigin.Retirement);
        SalvagePlayerItemsToStash(player);

        if (!inParty)
        {
            Session.ReserveMembers.Remove(player);
            if (player.Gold > 0)
            {
                Session.Party.Members[0].AddGold(player.Gold);
                player.Gold = 0;
            }
        }
        else if (Session.Party.Members.Count > 1)
        {
            Session.Party.RemoveMember(player.Id, out _);
        }
        else
        {
            var successor = Session.ReserveMembers.FirstOrDefault(r => r.IsAlive)
                            ?? Session.ReserveMembers[0];
            Session.ReserveMembers.Remove(successor);
            Session.Party.SwapMember(player.Id, successor, out _);
            Session.AddToLog($"{successor.Name}が後継者として遠征パーティを引き継いだ。");
        }

        var stash = Session.GetSharedInventory(InventoryKind.Stash);
        InventoryService.AddInstance(stash, createdRing, ItemRegistry);

        var ringName = createdRing.GetDisplayName(ItemRegistry.Get(createdRing.DefinitionId));
        Session.AddToLog($"{player.Name}は引退し、『{ringName}』が倉庫に納められた。（{createdRing.CursedRing!.FormatShortEffects()}）");
        return true;
    }

    /// <summary>
    /// Handles an adventurer falling in combat: generates a cursed ring in Stash,
    /// salvages items when applicable, and either continues, promotes a reserve member, or ends the run.
    /// Returns true if the game transitioned to GameOver.
    /// </summary>
    internal bool HandleAdventurerDeathInCombat(Player fallen)
    {
        var stash = Session.GetSharedInventory(InventoryKind.Stash);
        if (fallen.IsImmortal)
        {
            // Soul annihilation: the soul is already fused with its ring, so no new ring is created.
            // The fused ring (generation preserved) and other gear return to the stash so the lineage continues.
            SalvagePlayerItemsToStash(fallen);
            Session.AddToLog($"不死者 {fallen.Name}の魂は消滅した…融合していた指輪と装備は倉庫へ還った。");
        }
        else
        {
            var createdRing = CursedRingFactory.CreateFrom(fallen, InheritanceOrigin.Death);
            InventoryService.AddInstance(stash, createdRing, ItemRegistry);

            var ringName = createdRing.GetDisplayName(ItemRegistry.Get(createdRing.DefinitionId));
            Session.AddToLog($"{fallen.Name}は戦死した…『{ringName}』が倉庫へ届けられた。（{createdRing.CursedRing!.FormatShortEffects()}）");
        }

        if (!Session.Party.AllDown)
        {
            SalvagePlayerItemsToStash(fallen);
            Session.Party.RemoveMember(fallen.Id, out _);
            return false;
        }

        var successor = Session.ReserveMembers.FirstOrDefault(r => r.IsAlive);
        if (successor is not null)
        {
            foreach (var member in Session.Party.Members.ToList())
            {
                SalvagePlayerItemsToStash(member);
            }

            Session.ReserveMembers.Remove(successor);
            var otherDead = Session.Party.Members.Where(m => m.Id != fallen.Id).Select(m => m.Id).ToList();
            Session.Party.SwapMember(fallen.Id, successor, out _);
            foreach (var deadId in otherDead)
            {
                Session.Party.RemoveMember(deadId, out _);
            }

            Session.AddToLog($"遠征パーティは全滅したが、待機メンバー {successor.Name} が遺志を継いで拠点から再起する！");
            TransitionTo(new InBaseMode());
            return false;
        }

        Session.CurrentStateId = GameState.GameOver;
        Session.AddToLog("パーティは力尽きた...");
        return true;
    }

    // ══════════════════════════════════════════════
    //  Immortality (Phase 3 Step 5)
    // ══════════════════════════════════════════════

    /// <summary>
    /// Evaluate immortality requirements and ritual affordability for a party or reserve member.
    /// Returns null when the adventurer is not found. Does not consume RNG.
    /// </summary>
    public ImmortalityEvaluation? GetImmortalityEvaluation(Guid playerId)
    {
        var player = Session.Party.FindById(playerId)
                     ?? Session.ReserveMembers.FirstOrDefault(p => p.Id == playerId);
        return player is null ? null : EvaluateImmortality(player);
    }

    /// <summary>
    /// Evaluate immortality requirements and ritual affordability for the given adventurer.
    /// </summary>
    public ImmortalityEvaluation EvaluateImmortality(Player player)
        => ImmortalityRules.Evaluate(
            player,
            Session.DeepestFloorReached,
            Session.Party.TotalGold,
            GetAvailableBaseItemCount(ImmortalityRules.RitualMaterialId));

    /// <summary>
    /// Perform the immortality ritual at base, consuming gold and materials.
    /// Fails without side effects when not in base, requirements are unmet, or cost cannot be paid.
    /// </summary>
    public bool PerformImmortalityRitual(Guid playerId)
    {
        if (Session.CurrentStateId != GameState.InBase)
        {
            Session.AddToLog("不死化の儀式は拠点でのみ行えます。");
            return false;
        }

        var player = Session.Party.FindById(playerId)
                     ?? Session.ReserveMembers.FirstOrDefault(p => p.Id == playerId);
        if (player is null)
        {
            Session.AddToLog("対象の冒険者が見つかりません。");
            return false;
        }

        var evaluation = EvaluateImmortality(player);
        if (evaluation.IsAlreadyImmortal)
        {
            Session.AddToLog($"{player.Name}は既に不死者です。");
            return false;
        }

        if (!evaluation.ConditionsMet)
        {
            Session.AddToLog($"{player.Name}は不死化の条件を満たしていません。（{evaluation.FormatSummary()}）");
            return false;
        }

        if (!evaluation.CanAffordMaterial)
        {
            Session.AddToLog($"儀式の素材が足りません！（必要: 鉄鉱石 x{ImmortalityRules.RitualMaterialCost}）");
            return false;
        }

        if (!evaluation.CanAffordGold)
        {
            Session.AddToLog($"儀式のゴールドが足りません！（必要: {ImmortalityRules.RitualGoldCost} ゴールド）");
            return false;
        }

        ConsumeBaseItems(ImmortalityRules.RitualMaterialId, ImmortalityRules.RitualMaterialCost);
        Session.Party.SpendGold(ImmortalityRules.RitualGoldCost);

        player.IsImmortal = true;
        player.ImmortalReviveAvailable = true;

        var ring = player.EquippedCursedRing;
        string ringText = ring is null ? "" : $"第{ring.Generation}代『{ring.PredecessorName}』の指輪と魂が融合し、";
        Session.AddToLog($"不死化の儀式が成功！ {ringText}{player.Name}は不死者となった。（-{ImmortalityRules.FormatCost()}）");
        Session.AddToLog("【不死者】不滅の加護（1遠征1回の復帰）を得た代わりに、引退・解呪が不可となり休息回復量が半減する。");
        return true;
    }

    // ── Private helpers ──

    private void SalvagePlayerItemsToStash(Player player)
    {
        var stash = Session.GetSharedInventory(InventoryKind.Stash);

        foreach (var slot in Enum.GetValues<EquipmentSlot>())
        {
            var removed = player.Unequip(slot, force: true);
            if (removed is not null)
            {
                InventoryService.AddInstance(stash, removed, ItemRegistry);
            }
        }

        ReturnCarriedItemsToStash(player);
    }

    private void ReturnCarriedItemsToStash(Player player)
    {
        var stash = Session.GetSharedInventory(InventoryKind.Stash);
        var entriesCopy = player.PersonalInventory.Entries.ToList();
        foreach (var entry in entriesCopy)
        {
            if (entry.Quantity <= 0) continue;

            var result = InventoryService.AddInstance(stash, entry.Item, ItemRegistry);
            if (result.Success)
            {
                player.PersonalInventory.Entries.Remove(entry);
            }
        }
    }
}
