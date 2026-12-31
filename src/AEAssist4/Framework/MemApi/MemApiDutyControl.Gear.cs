using System.Globalization;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Log;
using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel.Sheets;

namespace AEAssist4.Framework.MemApi;

internal sealed unsafe partial class MemApiDutyControl
{
    private bool _gearFromBags;
    private int _gearMoves;
    public string? RecommendedGearFailure { get; private set; }

    private bool GearUnavailable(string reason)
    {
        RecommendedGearFailure = reason;
        return SkipGearCheck(reason);
    }

    // CrossSort 只读查询。每次只提交一件，等待穿戴栏实际变化后重新扫描，不跨帧保存指针或来源格。
    private bool TryEquipFromBags(long now, bool timedOut)
    {
        if (!RecommendedGearPending)
        {
            _gearOwner = playerState.ContentId;
            _gearJob = playerState.ClassJob.RowId;
            _gearMoves = 0;
            _gearTimer.Start(now);
            RecommendedGearPending = true;
        }
        if (condition[ConditionFlag.LoggingOut] || condition[ConditionFlag.TradeOpen])
            return GearUnavailable("Character unavailable for gear changes.");

        var inventory = InventoryManager.Instance();
        if (inventory == null || InventoryManager.MemberFunctionPointers.MoveItemSlot == null)
            return GearUnavailable("Inventory unavailable.");
        foreach (ref var operation in inventory->PendingOperations)
            if (!operation.IsEmpty)
                return timedOut ? GearUnavailable("Inventory operation timed out.") : false;

        Span<GearPiece> current = stackalloc GearPiece[RecommendedGearUpgrade.Slots];
        if (!ReadGearPieces(current, null))
            return timedOut ? GearUnavailable("Equipped items unavailable.") : false;
        if (RecommendedGearSubmitted)
        {
            if (!RecommendedGearUpgrade.Matches(_gearExpected, current))
                return timedOut ? GearUnavailable("Gear change not confirmed.") : false;
            RecommendedGearSubmitted = false;
            _averageItemLevelCache = 0;
            _gearTimer.Start(now);
            _gearNext = now + 400;
            current.CopyTo(_gearBefore);
            CoreLogger.Info($"[DutyFlow] Verified gear upgrade #{_gearMoves} for job {_gearJob}");
            return false;
        }
        if (_gearMoves > 0 && !current.SequenceEqual(_gearBefore))
            return GearUnavailable("Equipped items changed between upgrades.");

        string reply;
        try
        {
            var gate = pluginInterface.GetIpcSubscriber<string, string>(MemApiDutyLoop.GearRecommendation);
            if (gate is not { HasFunction: true })
                return GearUnavailable("CrossSort gear recommendations unavailable.");
            reply = gate.InvokeFunc(string.Create(CultureInfo.InvariantCulture, $"{_gearOwner}|{_gearJob}"));
        }
        catch (Exception ex)
        {
            CoreLogger.Info($"[DutyFlow] CrossSort gear lookup failed: {ex.GetType().Name}");
            return GearUnavailable("CrossSort gear lookup failed.");
        }
        if (reply == "busy") return false;
        if (reply == "none")
        {
            var changed = _gearMoves != 0;
            CancelRecommendedGear();
            return changed;
        }
        if (_gearMoves >= 12 || !DutyGearCandidate.TryParse(reply, out var candidate))
            return GearUnavailable("CrossSort gear recommendation unavailable or invalid.");

        // IPC 返回的位置只作为候选，提交前重读实物、职业、部位和当前装等。
        inventory = InventoryManager.Instance();
        if (inventory == null || !playerState.IsLoaded || _gearOwner != playerState.ContentId ||
            _gearJob != playerState.ClassJob.RowId || !CanOpenDutyAgent() || condition[ConditionFlag.InCombat] ||
            condition[ConditionFlag.InDutyQueue] || condition[ConditionFlag.Occupied] ||
            !ReadGearPieces(_gearBefore, null) || !current.SequenceEqual(_gearBefore) ||
            !ValidateGearSource(inventory, candidate, current))
            return GearUnavailable("Gear or inventory changed before equipping.");
        foreach (ref var operation in inventory->PendingOperations)
            if (!operation.IsEmpty) return false;

        RecommendedGearSubmitted = true;
        _gearMoves++;
        _gearTimer.Start(now);
        _averageItemLevelCache = 0;
        var result = inventory->MoveItemSlot(candidate.Source, candidate.Slot, InventoryType.EquippedItems,
            candidate.Target, true);
        CoreLogger.Info($"[DutyFlow] Submitted gear slot {candidate.Target}, item level {candidate.OldLevel} -> {candidate.NewLevel}, result={result}");
        return false;
    }

    private bool ValidateGearSource(InventoryManager* inventory, DutyGearCandidate candidate, ReadOnlySpan<GearPiece> current)
    {
        var page = inventory->GetInventoryContainer(candidate.Source);
        if (page == null || page->Type != candidate.Source || !page->IsLoaded || page->Items == null ||
            page->Size > 140 || candidate.Slot >= page->Size)
            return false;
        var item = &page->Items[candidate.Slot];
        var state = PlayerState.Instance();
        if (state == null || !state->IsLoaded || state->ContentId != _gearOwner || state->CurrentClassJobId != _gearJob ||
            state->CurrentLevel != playerState.Level || state->IsLevelSynced ||
            InventoryManager.MemberFunctionPointers.CanEquip == null ||
            item->IsSymbolic || item->Condition == 0 || item->Container != candidate.Source || item->Slot != candidate.Slot ||
            (item->Flags & ~(InventoryItem.ItemFlags.HighQuality | InventoryItem.ItemFlags.CompanyCrestApplied)) != 0 ||
            item->Quantity != 1 || item->ItemId != candidate.Item % 1000000 || item->GetItemId() != candidate.Item ||
            dataManager.GameData?.GetExcelSheet<Item>() is not { } sheet || !sheet.TryGetRow(item->ItemId, out var row) ||
            row.LevelEquip > playerState.Level || !row.ClassJobCategory.TryGetValue(out var jobs) ||
            !MemApiData.MatchesJobCategory(jobs, (JobId)_gearJob) ||
            !candidate.Fits(row.EquipSlotCategory.RowId, current, row.IsUnique) ||
            InventoryManager.CanEquip(item->ItemId, state->Race, state->Sex, (ushort)playerState.Level,
                (byte)_gearJob, state->GrandCompany, 0, null) != 0)
            return false;
        if (candidate.Target <= 1 && (!sheet.TryGetRow(current[0].ItemId, out var weapon) ||
            weapon.EquipSlotCategory.RowId == 13 && row.EquipSlotCategory.RowId != 13))
            return false;
        // 头、手、腿、脚的空格可能由躯干装占用，脚还可能由腿甲占用。换装前须核对原装备。
        if (candidate.Target is 2 or 4 or 6 or 7 && !CanKeepArmor(3, current[3].ItemId))
            return false;
        if (candidate.Target == 7 && !CanKeepArmor(6, current[6].ItemId))
            return false;
        if (candidate.Target == 0 && (dataManager.GameData.GetExcelSheet<ClassJob>() is not { } jobsSheet ||
            !jobsSheet.TryGetRow(_gearJob, out var job) ||
            row.ClassJobUse.RowId == 0 || row.ClassJobUse.RowId != _gearJob && row.ClassJobUse.RowId != job.ClassJobParent.RowId))
            return false;
        var level = (int)row.LevelItem.RowId;
        if (IsScalingItem(row))
        {
            var cap = dataManager.GameData.GetExcelSheet<ParamGrow>()?.GetRowOrDefault((uint)playerState.Level)?.ItemLevelSync ?? 0;
            if (cap == 0) return false;
            level = Math.Min(level, cap);
        }
        return candidate.Propose(current,
            new GearPiece(item->ItemId, level, (item->Flags & InventoryItem.ItemFlags.HighQuality) != 0), _gearExpected);

        bool CanKeepArmor(int slot, uint id) =>
            id == 0 || sheet.TryGetRow(id, out var worn) && worn.EquipSlotCategory.TryGetValue(out var slots) &&
            candidate.CanKeepArmor(slot, slots.Head, slots.Body, slots.Gloves, slots.Legs, slots.Feet);
    }
}
