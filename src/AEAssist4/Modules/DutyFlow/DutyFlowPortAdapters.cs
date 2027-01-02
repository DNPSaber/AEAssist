using AEAssist4.CombatRoutine;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using DutyQueueOpts = AEAssist4.DutyFlow.DutyQueueOptions;
using DutyQueueSt = AEAssist4.DutyFlow.DutyQueueState;
using MemApiQueueOpts = AEAssist4.Framework.MemApi.DutyQueueOptions;
using MemApiQueueSt = AEAssist4.Framework.MemApi.DutyQueueState;

namespace AEAssist4.DutyFlow;

/// <summary>单次端口调用的最近结果快照（零分配值类型）。</summary>
public readonly record struct DutyFlowPortCallRecord(
    string OpName,
    DutyFlowPortStatus Status,
    string Reason,
    ulong TargetGameObjectId,
    uint DataId,
    float AtSec);

/// <summary>把 <see cref="DutyFlowEngine"/> 接到真实游戏接口；未完成的操作一律返回等待，不假报成功。</summary>
internal sealed class HostDutyFlowPort : IDutyFlowPort
{
    private readonly IMemApiWorldInteraction _worldInteraction;
    private readonly IMemApiDutyControl _dutyControl;
    private readonly IMemApiEventDialog _dialog;
    private readonly IMemApiReturn _return;
    private readonly DutyFlowTraceBuffer? _trace;
    private readonly IClock? _clock;
    private readonly Func<bool>? _isDirectTeleportEnabled;
    private Action<bool>? _onSuspendAutoTargetChanged;
    private Action<bool>? _onCombatSuppressedChanged;
    private bool _dialogAnswered;
    private ulong _dialogIgnoredForObjectId;
    private int _lastObservedNodeIndex = -1;

    /// <summary>Constructs the host duty-flow port.</summary>
    public HostDutyFlowPort(
        IMemApiWorldInteraction worldInteraction,
        IMemApiDutyControl dutyControl,
        IMemApiEventDialog dialog,
        IMemApiReturn returnAction,
        DutyFlowTraceBuffer? trace = null,
        IClock? clock = null,
        Action<bool>? onSuspendAutoTargetChanged = null,
        Action<bool>? onCombatSuppressedChanged = null,
        Func<bool>? isDirectTeleportEnabled = null)
    {
        _worldInteraction = worldInteraction;
        _dutyControl = dutyControl;
        _dialog = dialog;
        _return = returnAction;
        _trace = trace;
        _clock = clock;
        _onSuspendAutoTargetChanged = onSuspendAutoTargetChanged;
        _onCombatSuppressedChanged = onCombatSuppressedChanged;
        _isDirectTeleportEnabled = isDirectTeleportEnabled;
    }

    /// <summary>挂载或替换自动选敌挂起状态回调（供集成层衔接 TargetSelectorService）。</summary>
    public void SetSuspendAutoTargetCallback(Action<bool>? callback) =>
        _onSuspendAutoTargetChanged = callback;

    /// <summary>挂载或替换外部战斗输出抑制回调（供集成层衔接 CombatRoutineService）。</summary>
    public void SetCombatSuppressedCallback(Action<bool>? callback) =>
        _onCombatSuppressedChanged = callback;

    /// <summary>在流程暂停、中止、结束或释放时统一解除自动选敌挂起、战斗输出抑制及残留弹窗状态。</summary>
    public void ReleaseExternalCombatControls()
    {
        _dialogIgnoredForObjectId = 0UL;
        _dialogAnswered = false;
        _onSuspendAutoTargetChanged?.Invoke(false);
        _onCombatSuppressedChanged?.Invoke(false);
    }

    /// <summary>最近一次流程端口调用快照。</summary>
    public DutyFlowPortCallRecord LastCall { get; private set; }

    /// <inheritdoc />
    public DutyFlowCapabilities Capabilities =>
        DutyFlowCapabilities.ConfirmYesNo
        | DutyFlowCapabilities.UseReturn
        | DutyFlowCapabilities.RunScripts
        | (_isDirectTeleportEnabled?.Invoke() == true ? DutyFlowCapabilities.DirectTeleport : DutyFlowCapabilities.None);

    /// <inheritdoc />
    public DutyFlowPortResult TryInteract(ulong gameObjectId, uint dataId, DutyInteractableKind kind)
    {
        if (gameObjectId == 0)
            return Record("TryInteract", DutyFlowPortResult.Failed("InvalidGameObjectId"), gameObjectId, dataId);

        // 仅在首次与该物件交互时屏蔽交互前已存在的无关确认框；后续重试绝不再次屏蔽，避免拉黑正在弹出的目标确认框。
        if (gameObjectId != _dialogIgnoredForObjectId)
        {
            _dialog.IgnoreOpenDialogs();
            _dialogIgnoredForObjectId = gameObjectId;
            _dialogAnswered = false;
        }
        else if (!_dialog.IsOpen())
        {
            // 同节点同物件重入发起新交互时若当前无确认框打开，复位上次残余确认标记，防止假成功跳过新弹窗。
            _dialogAnswered = false;
        }

        // DutyFlow 已先导航靠近至交互半径内，禁用原生视线射线避免台座/底座/视角偏斜导致静默无反应。
        var interacted = _worldInteraction.TryInteract(gameObjectId, checkLineOfSight: false);
        if (interacted && !_dialog.IsOpen())
            _dialogAnswered = false;

        var res = interacted
            ? DutyFlowPortResult.Succeeded
            : DutyFlowPortResult.Waiting("InteractRetry");
        return Record("TryInteract", res, gameObjectId, dataId);
    }

    /// <inheritdoc />
    public DutyFlowPortResult TryConfirmSelectYesNo(bool accept)
    {
        if (_dialog.IsOpen())
        {
            _dialogAnswered |= _dialog.TryAnswer(accept);
            return Record("TryConfirmSelectYesNo", DutyFlowPortResult.Waiting("DialogClosing"));
        }

        // 点击之后确认框真正消失才算完成。
        if (!_dialogAnswered)
            return Record("TryConfirmSelectYesNo", DutyFlowPortResult.Waiting("DialogNotOpen"));

        _dialogAnswered = false;
        return Record("TryConfirmSelectYesNo", DutyFlowPortResult.Succeeded);
    }

    /// <inheritdoc />
    public DutyFlowPortResult TryUseReturn() =>
        Record("TryUseReturn", _return.TryAdvance()
            ? DutyFlowPortResult.Succeeded
            : DutyFlowPortResult.Waiting("return is unavailable or its dialog is not confirmed yet"));

    /// <inheritdoc />
    public DutyFlowPortResult TryConfirmRevive()
    {
        if (!_dutyControl.IsRevivePromptOpen())
            return Record("TryConfirmRevive", DutyFlowPortResult.Waiting("RevivePromptNotOpen"));

        return Record("TryConfirmRevive", _dutyControl.TryConfirmRevive()
            ? DutyFlowPortResult.Succeeded
            : DutyFlowPortResult.Waiting("ReviveConfirmPending"));
    }

    /// <inheritdoc />
    public void SetCombatActive(bool active, bool suspendAutoTarget)
    {
        var suppressCombat = !active && suspendAutoTarget;
        _onSuspendAutoTargetChanged?.Invoke(suspendAutoTarget);
        _onCombatSuppressedChanged?.Invoke(suppressCombat);
        CoreLogger.Info($"[DutyFlow] CombatState: active={active}, suspendAutoTarget={suspendAutoTarget}, suppressCombat={suppressCombat}");
    }

    /// <inheritdoc />
    public DutyFlowPortResult TryLeaveDuty(bool forced)
        => Record("TryLeaveDuty", _dutyControl.TryLeaveDuty(forced)
            ? DutyFlowPortResult.Succeeded
            : DutyFlowPortResult.Waiting("LeaveDutyRetry"));

    /// <inheritdoc />
    public void OnNodeChanged(int nodeIndex, string nodeId, DutyFlowNodeKind kind, DutyFlowState state)
    {
        var isTerminal = state is DutyFlowState.Idle or DutyFlowState.Completed or DutyFlowState.Failed;
        if (nodeIndex != _lastObservedNodeIndex || isTerminal)
        {
            _lastObservedNodeIndex = nodeIndex;
            _dialogIgnoredForObjectId = 0UL;
            _dialogAnswered = false;
        }

        if (isTerminal)
        {
            _onSuspendAutoTargetChanged?.Invoke(false);
            _onCombatSuppressedChanged?.Invoke(false);
        }

        // 脱战跑图/交互/转场同样写入内存环形缓冲与运行日志，避免仅战斗内落盘的 CombatLog 丢失节点记录。
        _trace?.Push(
            NowSec(),
            DutyCycleState.RunningDuty,
            state,
            nodeIndex,
            nodeId,
            kind,
            DutyFlowTraceEventKind.Node,
            state.ToString());

        CoreLogger.Info($"[DutyFlow] Node [{nodeIndex}] {nodeId} ({kind}) -> {state}");

        CombatLog.TrustFlowNode(
            nodeId,
            kind.ToString(),
            state.ToString(),
            src: nameof(HostDutyFlowPort));
    }

    /// <inheritdoc />
    public void OnNodeSkipped(int nodeIndex, string nodeId, DutyFlowNodeKind kind, string reason)
    {
        _trace?.Push(
            NowSec(),
            DutyCycleState.RunningDuty,
            DutyFlowState.RunningNode,
            nodeIndex,
            nodeId,
            kind,
            DutyFlowTraceEventKind.Node,
            $"Skipped: {reason}");

        CoreLogger.Warning($"[DutyFlow] Skipped node [{nodeIndex}] {nodeId} ({kind}): {reason}");
    }

    private DutyFlowPortResult Record(string op, DutyFlowPortResult result, ulong objId = 0UL, uint dataId = 0u)
    {
        LastCall = new DutyFlowPortCallRecord(op, result.Status, result.Reason, objId, dataId, NowSec());
        return result;
    }

    private float NowSec() => _clock is not null ? _clock.ElapsedMs / 1000f : 0f;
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
        => EquipRecommendedGear(false, out _);

    /// <inheritdoc />
    public DutyFlowPortResult EquipRecommendedGear(bool fromBags, out bool equipped)
    {
        equipped = _dutyControl.TryEquipRecommendedGear(fromBags);
        if (_dutyControl.RecommendedGearPending)
            return DutyFlowPortResult.Waiting("EquipRecommendedPending");
        if (fromBags && _dutyControl.RecommendedGearFailure is { } failure)
            return DutyFlowPortResult.Failed(failure);
        return equipped || fromBags ? DutyFlowPortResult.Succeeded : DutyFlowPortResult.Failed("EquipRecommendedUnavailable");
    }

    /// <inheritdoc />
    public bool HasUnconfirmedGearChange => _dutyControl.RecommendedGearSubmitted;

    /// <inheritdoc />
    public DutyFlowPortResult RequestSelfRepair()
        => _dutyControl.TrySelfRepairEquipped()
            ? DutyFlowPortResult.Succeeded
            : _dutyControl.SelfRepairPending || _dutyControl.SelfRepairCancelling
                ? DutyFlowPortResult.Waiting("SelfRepairPending")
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

        // 与 P5/P10 共享本次 Update 配额：战斗已尝试请求时等待下次复核，不重复发第二发也不假报消耗成功。
        if (!FrameworkUpdateScope.TryConsumeActionRequest(ActionRequestSource.DutyFlowConsumable))
            return DutyFlowPortResult.Waiting("ConsumableBusy");

        return _action.TryUseAction(itemId, NativeActionKind.Item, ResolvedActionTarget.ForObjectId(playerGameObjectId)).Succeeded
            ? DutyFlowPortResult.Succeeded
            : DutyFlowPortResult.Waiting("ConsumableRetry");
    }
}

/// <summary>Host port bridging <see cref="DutyCycleOrchestrator"/> to <see cref="IMemApiDutyControl"/>.</summary>
internal sealed class HostDutyCyclePort : IDutyCyclePort
{
    private readonly IMemApiDutyControl _dutyControl;
    private readonly IClock? _clock;
    private readonly PendingLootItem[] _lootScratch = new PendingLootItem[16];

    /// <summary>Constructs the host duty-cycle port.</summary>
    public HostDutyCyclePort(IMemApiDutyControl dutyControl, IClock? clock = null)
    {
        _dutyControl = dutyControl;
        _clock = clock;
    }

    /// <summary>最近一次外层循环端口调用快照。</summary>
    public DutyFlowPortCallRecord LastCall { get; private set; }

    /// <inheritdoc />
    public DutyFlowPortResult OpenDutyPanel(DutyEntryMode entryMode)
    {
        // MemApiDutyControl handles safe AgentDawn / AgentDawnStory opening and returns false for retry.
        return Record("OpenDutyPanel", DutyFlowPortResult.Succeeded);
    }

    /// <inheritdoc />
    public bool IsLevelingDungeon(uint contentFinderConditionId) => _dutyControl.IsLevelingDungeon(contentFinderConditionId);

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

        return Record("QueueDuty", ok ? DutyFlowPortResult.Succeeded : DutyFlowPortResult.Waiting("QueuePanelNotReady"), dataId: contentFinderConditionId);
    }

    /// <inheritdoc />
    public int? ReadJobLevel(byte jobId) => _dutyControl.ReadJobLevel(jobId);

    /// <inheritdoc />
    public DutyLevelJobIssue CheckLevelJobGearset(byte jobId) => _dutyControl.CheckLevelJobGearset(jobId);

    /// <inheritdoc />
    public DutyFlowPortResult EquipLevelJob(byte jobId) => _dutyControl.EquipLevelJob(jobId) switch
    {
        true => DutyFlowPortResult.Succeeded,
        false => DutyFlowPortResult.Failed("Game rejected the gear set change."),
        null => DutyFlowPortResult.Waiting("Not ready to change jobs")
    };

    /// <inheritdoc />
    public DutyQueueSt GetQueueState() => _dutyControl.GetQueueState() switch
    {
        MemApiQueueSt.Queued => DutyQueueSt.Queued,
        MemApiQueueSt.ConfirmReady => DutyQueueSt.ConfirmOpen,
        MemApiQueueSt.Entering => DutyQueueSt.Entering,
        _ => DutyQueueSt.Idle
    };

    /// <inheritdoc />
    public void CancelQueue()
    {
        var ok = _dutyControl.TryCancelDutyQueue();
        Record("CancelQueue", ok ? DutyFlowPortResult.Succeeded : DutyFlowPortResult.Waiting("CancelQueueUnavailable"));
    }

    /// <inheritdoc />
    public DutyFlowPortResult ConfirmDutyEntry()
    {
        if (!_dutyControl.IsDutyConfirmOpen())
            return Record("ConfirmDutyEntry", DutyFlowPortResult.Waiting("ConfirmWindowNotOpen"));

        return Record("ConfirmDutyEntry", _dutyControl.TryConfirmDuty()
            ? DutyFlowPortResult.Succeeded
            : DutyFlowPortResult.Waiting("ConfirmDutyRetry"));
    }

    /// <inheritdoc />
    public DutyFlowPortResult LeaveDuty(bool forced)
        => Record("LeaveDuty", _dutyControl.TryLeaveDuty(forced)
            ? DutyFlowPortResult.Succeeded
            : DutyFlowPortResult.Waiting("LeaveDutyRetry"));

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
        return Record("RollLoot", _dutyControl.TryRollLoot(slotIndex, memAction)
            ? DutyFlowPortResult.Succeeded
            : DutyFlowPortResult.Failed("RollLootFailed"), dataId: (uint)slotIndex);
    }

    private DutyFlowPortResult Record(string op, DutyFlowPortResult result, ulong objId = 0UL, uint dataId = 0u)
    {
        var nowSec = _clock is not null ? _clock.ElapsedMs / 1000f : 0f;
        LastCall = new DutyFlowPortCallRecord(op, result.Status, result.Reason, objId, dataId, nowSec);
        return result;
    }
}
