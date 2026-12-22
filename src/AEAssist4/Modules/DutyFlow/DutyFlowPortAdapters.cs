using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using DutyQueueOpts = AEAssist4.DutyFlow.DutyQueueOptions;
using DutyQueueSt = AEAssist4.DutyFlow.DutyQueueState;
using MemApiQueueOpts = AEAssist4.Framework.MemApi.DutyQueueOptions;
using MemApiQueueSt = AEAssist4.Framework.MemApi.DutyQueueState;

namespace AEAssist4.DutyFlow;

/// <summary>把 <see cref="DutyFlowEngine"/> 接到真实游戏接口；未完成的操作一律返回等待，不假报成功。</summary>
internal sealed class HostDutyFlowPort : IDutyFlowPort
{
    private readonly IMemApiWorldInteraction _worldInteraction;
    private readonly IMemApiDutyControl _dutyControl;
    private readonly IMemApiEventDialog _dialog;
    private readonly IMemApiReturn _return;
    private bool _dialogAnswered;

    /// <summary>Constructs the host duty-flow port.</summary>
    public HostDutyFlowPort(
        IMemApiWorldInteraction worldInteraction,
        IMemApiDutyControl dutyControl,
        IMemApiEventDialog dialog,
        IMemApiReturn returnAction)
    {
        _worldInteraction = worldInteraction;
        _dutyControl = dutyControl;
        _dialog = dialog;
        _return = returnAction;
    }

    /// <inheritdoc />
    public DutyFlowCapabilities Capabilities => DutyFlowCapabilities.ConfirmYesNo | DutyFlowCapabilities.UseReturn;

    /// <inheritdoc />
    public DutyFlowPortResult TryInteract(ulong gameObjectId, uint dataId, DutyInteractableKind kind)
    {
        if (gameObjectId == 0)
            return DutyFlowPortResult.Failed("InvalidGameObjectId");

        _dialog.IgnoreOpenDialogs();
        _dialogAnswered = false;
        return _worldInteraction.TryInteract(gameObjectId, checkLineOfSight: true)
            ? DutyFlowPortResult.Succeeded
            : DutyFlowPortResult.Waiting("InteractRetry");
    }

    /// <inheritdoc />
    public DutyFlowPortResult TryConfirmSelectYesNo(bool accept)
    {
        if (_dialog.IsOpen())
        {
            _dialogAnswered |= _dialog.TryAnswer(accept);
            return DutyFlowPortResult.Waiting("DialogClosing");
        }

        // 点击之后确认框真正消失才算完成。
        if (!_dialogAnswered)
            return DutyFlowPortResult.Waiting("DialogNotOpen");

        _dialogAnswered = false;
        return DutyFlowPortResult.Succeeded;
    }

    /// <inheritdoc />
    public DutyFlowPortResult TryUseReturn() =>
        _return.TryAdvance()
            ? DutyFlowPortResult.Succeeded
            : DutyFlowPortResult.Waiting("return is unavailable or its dialog is not confirmed yet");

    /// <inheritdoc />
    public DutyFlowPortResult TryConfirmRevive()
    {
        if (!_dutyControl.IsRevivePromptOpen())
            return DutyFlowPortResult.Waiting("RevivePromptNotOpen");

        return _dutyControl.TryConfirmRevive()
            ? DutyFlowPortResult.Succeeded
            : DutyFlowPortResult.Waiting("ReviveConfirmPending");
    }

    /// <inheritdoc />
    public void SetCombatActive(bool active, bool suspendAutoTarget)
    {
        // Combat routine scheduling remains controlled by the host; this hook is kept side-effect free by default.
    }

    /// <inheritdoc />
    public DutyFlowPortResult TryLeaveDuty(bool forced)
        => _dutyControl.TryLeaveDuty(forced)
            ? DutyFlowPortResult.Succeeded
            : DutyFlowPortResult.Waiting("LeaveDutyRetry");

    /// <inheritdoc />
    public void OnNodeChanged(int nodeIndex, string nodeId, DutyFlowNodeKind kind, DutyFlowState state)
    {
        CombatLog.TrustFlowNode(
            nodeId,
            kind.ToString(),
            state.ToString(),
            src: nameof(HostDutyFlowPort));
    }
}

/// <summary>
/// Host port bridging <see cref="PrepAndRecoveryPlanner"/> to real durability/repair MemApi services.
/// Never assumes interaction implies repair or materia extraction completion.
/// </summary>
internal sealed class HostDutyPrepPort : IDutyPrepPort
{
    private readonly IMemApiDutyControl _dutyControl;
    private readonly IMemApiNpcRepair _npcRepair;
    private readonly IMemApiAction _action;

    /// <summary>Constructs the host preparation port.</summary>
    public HostDutyPrepPort(IMemApiDutyControl dutyControl, IMemApiNpcRepair npcRepair, IMemApiAction action)
    {
        _dutyControl = dutyControl;
        _npcRepair = npcRepair;
        _action = action;
    }

    /// <inheritdoc />
    public DutyDurabilitySnapshot ReadDurability(int thresholdPercent)
    {
        var summary = _dutyControl.ReadEquippedDurability(thresholdPercent);
        return new DutyDurabilitySnapshot(
            summary.EquippedItemCount,
            summary.LowestConditionPercent,
            summary.ItemsBelowThresholdCount,
            summary.HasBrokenItem);
    }

    /// <inheritdoc />
    public DutyFlowPortResult EquipRecommendedGear()
        => _dutyControl.TryEquipRecommendedGear()
            ? DutyFlowPortResult.Succeeded
            : DutyFlowPortResult.Failed("EquipRecommendedUnavailable");

    /// <inheritdoc />
    public DutyFlowPortResult RequestSelfRepair()
        => _dutyControl.TrySelfRepairEquipped()
            ? DutyFlowPortResult.Succeeded
            : DutyFlowPortResult.Failed("SelfRepairUnavailable");

    /// <inheritdoc />
    public DutyFlowPortResult AdvanceNpcRepair(ulong npcGameObjectId)
        => _npcRepair.TryAdvance(npcGameObjectId)
            ? DutyFlowPortResult.Succeeded
            : DutyFlowPortResult.Waiting("RepairNpcWindowPending");

    /// <inheritdoc />
    public DutyFlowPortResult CloseNpcRepair()
        => _npcRepair.TryClose()
            ? DutyFlowPortResult.Succeeded
            : DutyFlowPortResult.Waiting("RepairNpcWindowClosing");

    /// <inheritdoc />
    public bool IsRepairConfirmed(in DutyDurabilitySnapshot before, in DutyDurabilitySnapshot after)
    {
        if (after.EquippedItemCount <= 0)
            return false;

        return !after.HasBrokenItem
            && (after.LowestConditionPercent > before.LowestConditionPercent
                || after.ItemsBelowThresholdCount < before.ItemsBelowThresholdCount
                || after.LowestConditionPercent >= 99);
    }

    /// <inheritdoc />
    public bool HasExtractableMateria() => false;

    /// <inheritdoc />
    public DutyFlowPortResult RequestExtractMateria() => DutyFlowPortResult.Failed("MateriaExtractionUnavailable");

    /// <inheritdoc />
    public bool IsMateriaExtractionConfirmed() => false;

    /// <inheritdoc />
    public DutyFlowPortResult TryUseConsumable(uint itemId, ulong playerGameObjectId)
    {
        var item = _action.ReadItemState(itemId);
        if (!item.Owned)
            return DutyFlowPortResult.Failed("ConsumableNotOwned");
        if (item.RecastActive)
            return DutyFlowPortResult.Waiting("ConsumableRecast");

        return _action.TryUseAction(itemId, NativeActionKind.Item, ResolvedActionTarget.ForObjectId(playerGameObjectId)).Succeeded
            ? DutyFlowPortResult.Succeeded
            : DutyFlowPortResult.Waiting("ConsumableRetry");
    }
}

/// <summary>Host port bridging <see cref="DutyCycleOrchestrator"/> to <see cref="IMemApiDutyControl"/>.</summary>
internal sealed class HostDutyCyclePort : IDutyCyclePort
{
    private readonly IMemApiDutyControl _dutyControl;
    private readonly PendingLootItem[] _lootScratch = new PendingLootItem[16];

    /// <summary>Constructs the host duty-cycle port.</summary>
    public HostDutyCyclePort(IMemApiDutyControl dutyControl) => _dutyControl = dutyControl;

    /// <inheritdoc />
    public DutyFlowPortResult OpenDutyPanel(DutyEntryMode entryMode)
    {
        // MemApiDutyControl handles safe AgentDawn / AgentDawnStory opening and returns false for retry.
        return DutyFlowPortResult.Succeeded;
    }

    /// <inheritdoc />
    public DutyFlowPortResult QueueDuty(
        DutyEntryMode entryMode,
        uint contentFinderConditionId,
        ReadOnlySpan<byte> trustMemberIds,
        in DutyQueueOpts options)
    {
        var ok = entryMode switch
        {
            DutyEntryMode.Trust => _dutyControl.TryQueueTrustDuty(contentFinderConditionId, trustMemberIds),
            DutyEntryMode.DutySupport => _dutyControl.TryQueueDutySupport(contentFinderConditionId),
            _ => _dutyControl.TryQueueRegularDuty(contentFinderConditionId, new MemApiQueueOpts(
                UnrestrictedParty: options.Unsynced,
                MinimalItemLevel: options.MinimumItemLevel,
                SilenceEcho: options.NoEcho,
                LevelSync: options.LevelSync))
        };

        return ok ? DutyFlowPortResult.Succeeded : DutyFlowPortResult.Waiting("QueuePanelNotReady");
    }

    /// <inheritdoc />
    public DutyQueueSt GetQueueState() => _dutyControl.GetQueueState() switch
    {
        MemApiQueueSt.Queued => DutyQueueSt.Queued,
        MemApiQueueSt.ConfirmReady => DutyQueueSt.ConfirmOpen,
        MemApiQueueSt.Entering => DutyQueueSt.Entering,
        _ => DutyQueueSt.Idle
    };

    /// <inheritdoc />
    public void CancelQueue() => _dutyControl.TryCancelDutyQueue();

    /// <inheritdoc />
    public DutyFlowPortResult ConfirmDutyEntry()
    {
        if (!_dutyControl.IsDutyConfirmOpen())
            return DutyFlowPortResult.Waiting("ConfirmWindowNotOpen");

        return _dutyControl.TryConfirmDuty()
            ? DutyFlowPortResult.Succeeded
            : DutyFlowPortResult.Waiting("ConfirmDutyRetry");
    }

    /// <inheritdoc />
    public DutyFlowPortResult LeaveDuty(bool forced)
        => _dutyControl.TryLeaveDuty(forced)
            ? DutyFlowPortResult.Succeeded
            : DutyFlowPortResult.Waiting("LeaveDutyRetry");

    /// <inheritdoc />
    public int CopyPendingLoot(Span<DutyPendingLootItem> destination)
    {
        var max = Math.Min(destination.Length, _lootScratch.Length);
        if (max <= 0)
            return 0;

        var count = _dutyControl.CopyPendingLoot(_lootScratch.AsSpan(0, max));
        for (var i = 0; i < count; i++)
        {
            ref readonly var item = ref _lootScratch[i];
            destination[i] = new DutyPendingLootItem(
                item.Index,
                item.CanNeed,
                item.CanGreed,
                item.CanPass,
                item.AlreadyRolled);
        }

        return count;
    }

    /// <inheritdoc />
    public DutyFlowPortResult RollLoot(int slotIndex, DutyLootAction action)
    {
        var memAction = action switch
        {
            DutyLootAction.Need => LootRollAction.Need,
            DutyLootAction.Greed => LootRollAction.Greed,
            _ => LootRollAction.Pass
        };
        return _dutyControl.TryRollLoot(slotIndex, memAction)
            ? DutyFlowPortResult.Succeeded
            : DutyFlowPortResult.Failed("RollLootFailed");
    }
}
