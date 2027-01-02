using AEAssist4.CombatRoutine.Contracts;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;

namespace AEAssist4.CombatRoutine;

// 优先级请求与命名命令的门面：持有队列、命令名集合、宿主 utility 待提交项与会话身份。
//
// 分工：队列本身（存储、排序、过期）是 PriorityRequestQueue 的事；会话校验与"谁能进场"是这里的事；
// 而**帧内编排**（决定本帧选谁、提交后怎么反馈）留在 CombatScheduler——那要碰帧管线，不是门面。
internal sealed class PriorityRequestFacade
{
    public const int HistoryCapacity = 256;

    private readonly PriorityRequestQueue _priority = new(HistoryCapacity);
    private readonly HashSet<string> _namedCommands = new(StringComparer.Ordinal);
    private ActionIntent? _pendingUtility;
    private SprintScheduleRequest? _pendingSprint;
    private MechanicActionScheduleRequest? _pendingMechanicAction;

    // 给 CombatScheduler 的帧内操作（Select / Expire / 提交后反馈 / 结算反馈）。
    // 这些是队列自己的 API，门面只是把它挂在自己名下，好让队列的所有权只有一处。
    public PriorityRequestQueue Queue => _priority;

    public PriorityRequestHistory History => _priority.Snapshot();

    // 当前 publication 的会话身份；被拒请求据此判断是不是过期会话发来的。
    public PackageSessionKey Session { get; set; }

    // 宿主 utility（冲刺/药水/物品）的待提交项：一次只允许一个，提交或换 scope 后清空。
    public ActionIntent? PendingUtility
    {
        get => _pendingUtility;
        set => _pendingUtility = value;
    }

    // 非阻塞疾跑预约项：按窗口与职业护栏异步织入，绝不阻塞下游减伤/防击退/GCD；提交、过期或换 scope 后清空。
    public SprintScheduleRequest? PendingSprint
    {
        get => _pendingSprint;
        set => _pendingSprint = value;
    }

    // 机制副本特殊技能非阻塞预约项：支持瞬发 oGCD、GCD、读条与地面目标技能；提交、过期或换 scope 后清空。
    public MechanicActionScheduleRequest? PendingMechanicAction
    {
        get => _pendingMechanicAction;
        set => _pendingMechanicAction = value;
    }

    public bool HasCommand(string name) => _namedCommands.Contains(name);

    public void InstallCommands(IEnumerable<string> names)
    {
        foreach (var name in names)
            _namedCommands.Add(name);
    }

    // 作废队列里的在途请求（换 scope / 停止时用）。
    //
    // **不动命令名集合。** 那个只在卸载 publication 时才该清——换分区、换职业、Stop→Resume 都不换包，
    // 作者声明的命名命令仍然有效。把两者合成一个 Clear 会让这些路径静默清空命令名，
    // 之后绑到热键的命名命令全部变成 no-op（`HasCommand` 返回 false，且全链路不报任何日志）。
    public void ClearQueue(PriorityRequestHistoryState state, ContractErrorCode code, long nowMs)
        => _priority.Clear(state, code, nowMs);

    public int CancelBySourceKind(InvocationKind sourceKind, long nowMs, long createdBeforeMs = long.MaxValue)
        => _priority.CancelBySourceKind(sourceKind, nowMs, createdBeforeMs);

    // 卸载 publication：队列、命令名、待提交的 utility 一起清——旧包的东西一个都不留。
    public void UnloadPublication(PriorityRequestHistoryState state, ContractErrorCode code, long nowMs)
    {
        _namedCommands.Clear();
        _pendingUtility = null;
        _pendingSprint = null;
        _pendingMechanicAction = null;
        _priority.Clear(state, code, nowMs);
    }

    // 提交核心：会话/模板/目录/容量校验，全部过了才入队。返回结构化结果，日志由调用方记。
    public PriorityRequestResult SubmitCore(PriorityRequestTemplate template, PackageSessionKey ownerSession, long epoch, InvocationIdentity source, CombatFrame frame, IActionExecutionHost host, IRotationCallbackHost rotation, bool allowIdleOgcd, bool prePull = false, bool allowExplicitBurst = false)
    {
        // 调用方（CombatScheduler）已在进来前判过 `_stopped` 与 epoch；这里只管会话与模板。
        if (ownerSession != rotation.SessionKey || ownerSession != Session || source.Rotation.PackageId.Value is null || source.Kind is not (InvocationKind.Resolver or InvocationKind.NamedCommand or InvocationKind.Hotkey or InvocationKind.Timeline or InvocationKind.PriorityRequestSource))
            return new(PriorityRequestSubmitOutcome.Rejected, null, PriorityRequestReason.StaleSession);
        if (string.IsNullOrWhiteSpace(template.SourceKey) || template.TtlMs <= 0 || template.DeadlineMs is < 0 || !Enum.IsDefined(template.Lane) || !Enum.IsDefined(template.Weave) || !Enum.IsDefined(template.PriorityClass) || !Enum.IsDefined(template.InterruptionPolicy))
            return new(PriorityRequestSubmitOutcome.Rejected, null, PriorityRequestReason.InvalidTemplate);
        ActionCatalogEntry catalog = default;
        var entries = rotation.ActionCatalog.Entries;
        for (var index = 0; index < entries.Count; index++)
        {
            if (entries[index].Key == template.ActionKey)
            {
                catalog = entries[index];
                break;
            }
        }
        if (string.IsNullOrWhiteSpace(catalog.Key.Value))
            return new(PriorityRequestSubmitOutcome.Rejected, null, PriorityRequestReason.UnknownAction);
        var requiresBurst = CombatActionToggleGate.RequiresBurst(catalog);
        var bypassBurstHold = allowExplicitBurst && template.PriorityClass == PriorityClass.Forced;
        if (frame.BurstDisabled && !bypassBurstHold && requiresBurst)
            return new(PriorityRequestSubmitOutcome.Rejected, null, PriorityRequestReason.BurstDisabled);
        if (frame.AoeDisabled && catalog.HasOffensiveAoe(FrameQuery.Action(frame, catalog.Key)?.ResolvedId))
            return new(PriorityRequestSubmitOutcome.Rejected, null, PriorityRequestReason.AoeDisabled);
        var intent = new ActionIntent(template.ActionKey, catalog.Kind, template.Lane, template.Target, template.Weave, template.DeadlineMs, Source: template.SourceKey, ConfirmPolicy: template.ConfirmPolicy)
        {
            OgcdWeavePolicy = allowIdleOgcd
                && source.Kind is InvocationKind.NamedCommand or InvocationKind.Timeline
                && template.Lane == ActionLane.Ogcd
                ? OgcdWeavePolicy.AllowIdle
                : OgcdWeavePolicy.Standard,
            PrePull = prePull,
        };
        var frozen = host.Freeze(intent, frame);
        if (frozen.ErrorCode != ContractErrorCode.None || frozen.Target is null)
            return new(PriorityRequestSubmitOutcome.Rejected, null, frozen.ErrorCode == ContractErrorCode.SourceUnavailable ? PriorityRequestReason.SourceUnavailable : PriorityRequestReason.InvalidTarget);
        var offensiveAoe = catalog.HasOffensiveAoe(frozen.ActualId);
        if (frame.AoeDisabled && offensiveAoe)
            return new(PriorityRequestSubmitOutcome.Rejected, null, PriorityRequestReason.AoeDisabled);
        if (_priority.IsFull && string.IsNullOrEmpty(template.ReplacementKey))
            return new(PriorityRequestSubmitOutcome.Unavailable, null, PriorityRequestReason.Capacity);

        var nowMs = frame.Header.SampledAtMs;
        var id = new RequestId(_priority.NextRequestSequence());
        if (!string.IsNullOrEmpty(template.ReplacementKey))
        {
            var replaced = _priority.FindReplacement(ownerSession, template.ReplacementKey);
            if (replaced >= 0) _priority.TerminalAt(replaced, PriorityRequestHistoryState.Replaced, ContractErrorCode.None, nowMs);
        }
        if (_priority.IsFull)
            return new(PriorityRequestSubmitOutcome.Unavailable, null, PriorityRequestReason.Capacity);
        _priority.Enqueue(new(id, ownerSession, epoch, _priority.NextCreationSequence(), template, intent, frozen, nowMs, AddMsSaturating(nowMs, template.TtlMs))
        { RequiresBurst = requiresBurst, IsOffensiveAoe = offensiveAoe, SourceKind = source.Kind });
        return new(PriorityRequestSubmitOutcome.Accepted, id, PriorityRequestReason.None);
    }

    // 自定义热键直通提交：跳过 ACR 目录校验，直接按已冻结动作与目标入队等待调度窗口。
    public PriorityRequestResult SubmitCustomAction(
        PriorityRequestTemplate template,
        PackageSessionKey ownerSession,
        long epoch,
        InvocationIdentity source,
        CombatFrame frame,
        IRotationCallbackHost rotation,
        ActionIntent intent,
        FrozenSubmission frozen,
        bool requiresDeadTarget,
        bool isFriendlyTarget = false)
    {
        if (ownerSession != rotation.SessionKey || ownerSession != Session || source.Rotation.PackageId.Value is null || source.Kind != InvocationKind.Hotkey)
            return new(PriorityRequestSubmitOutcome.Rejected, null, PriorityRequestReason.StaleSession);
        if (string.IsNullOrWhiteSpace(template.SourceKey) || template.TtlMs <= 0 || template.DeadlineMs is < 0
            || !Enum.IsDefined(template.Lane) || !Enum.IsDefined(template.Weave)
            || !Enum.IsDefined(template.PriorityClass) || !Enum.IsDefined(template.InterruptionPolicy))
            return new(PriorityRequestSubmitOutcome.Rejected, null, PriorityRequestReason.InvalidTemplate);
        if (frozen.ErrorCode != ContractErrorCode.None || frozen.Target is null || frozen.ActualId == 0)
            return new(PriorityRequestSubmitOutcome.Rejected, null, PriorityRequestReason.InvalidTarget);
        if (_priority.IsFull && string.IsNullOrEmpty(template.ReplacementKey))
            return new(PriorityRequestSubmitOutcome.Unavailable, null, PriorityRequestReason.Capacity);

        var nowMs = frame.Header.SampledAtMs;
        var id = new RequestId(_priority.NextRequestSequence());
        if (!string.IsNullOrEmpty(template.ReplacementKey))
        {
            var replaced = _priority.FindReplacement(ownerSession, template.ReplacementKey);
            if (replaced >= 0) _priority.TerminalAt(replaced, PriorityRequestHistoryState.Replaced, ContractErrorCode.None, nowMs);
        }
        if (_priority.IsFull)
            return new(PriorityRequestSubmitOutcome.Unavailable, null, PriorityRequestReason.Capacity);

        _priority.Enqueue(new(id, ownerSession, epoch, _priority.NextCreationSequence(), template, intent, frozen, nowMs, AddMsSaturating(nowMs, template.TtlMs))
        {
            IsCustomHotkey = true,
            RequiresDeadTarget = requiresDeadTarget,
            IsFriendlyCustomTarget = isFriendlyTarget,
            SourceKind = source.Kind,
        });
        return new(PriorityRequestSubmitOutcome.Accepted, id, PriorityRequestReason.None);
    }

    private static long AddMsSaturating(long nowMs, long ttlMs)
        => ttlMs <= 0 ? nowMs : (nowMs > long.MaxValue - ttlMs ? long.MaxValue : nowMs + ttlMs);

    // 宿主共通动作直通提交（如 host.potion）：跳过 ACR 目录校验，但仍保留爆发门控与实时道具校验。
    public PriorityRequestResult SubmitHostAction(
        PriorityRequestTemplate template,
        PackageSessionKey ownerSession,
        long epoch,
        InvocationIdentity source,
        CombatFrame frame,
        IRotationCallbackHost rotation,
        ActionIntent intent,
        FrozenSubmission frozen,
        bool allowExplicitBurst = false)
    {
        if (ownerSession != rotation.SessionKey || ownerSession != Session || source.Rotation.PackageId.Value is null
            || source.Kind is not (InvocationKind.Timeline or InvocationKind.NamedCommand or InvocationKind.Hotkey))
            return new(PriorityRequestSubmitOutcome.Rejected, null, PriorityRequestReason.StaleSession);
        if (string.IsNullOrWhiteSpace(template.SourceKey) || template.TtlMs <= 0 || template.DeadlineMs is < 0
            || !Enum.IsDefined(template.Lane) || !Enum.IsDefined(template.Weave)
            || !Enum.IsDefined(template.PriorityClass) || !Enum.IsDefined(template.InterruptionPolicy))
            return new(PriorityRequestSubmitOutcome.Rejected, null, PriorityRequestReason.InvalidTemplate);
        var requiresBurst = intent.Kind == ActionKind.Potion;
        var bypassBurstHold = allowExplicitBurst && template.PriorityClass == PriorityClass.Forced;
        if (frame.BurstDisabled && !bypassBurstHold && requiresBurst)
            return new(PriorityRequestSubmitOutcome.Rejected, null, PriorityRequestReason.BurstDisabled);
        if (frozen.ErrorCode != ContractErrorCode.None || frozen.Target is null || frozen.ActualId == 0)
            return new(PriorityRequestSubmitOutcome.Rejected, null, PriorityRequestReason.InvalidTarget);
        if (_priority.IsFull && string.IsNullOrEmpty(template.ReplacementKey))
            return new(PriorityRequestSubmitOutcome.Unavailable, null, PriorityRequestReason.Capacity);

        var nowMs = frame.Header.SampledAtMs;
        var id = new RequestId(_priority.NextRequestSequence());
        if (!string.IsNullOrEmpty(template.ReplacementKey))
        {
            var replaced = _priority.FindReplacement(ownerSession, template.ReplacementKey);
            if (replaced >= 0) _priority.TerminalAt(replaced, PriorityRequestHistoryState.Replaced, ContractErrorCode.None, nowMs);
        }
        if (_priority.IsFull)
            return new(PriorityRequestSubmitOutcome.Unavailable, null, PriorityRequestReason.Capacity);

        _priority.Enqueue(new(id, ownerSession, epoch, _priority.NextCreationSequence(), template, intent, frozen, nowMs, AddMsSaturating(nowMs, template.TtlMs))
        {
            RequiresBurst = requiresBurst,
            SourceKind = source.Kind,
        });
        return new(PriorityRequestSubmitOutcome.Accepted, id, PriorityRequestReason.None);
    }

    public PriorityRequestResult Cancel(RequestId requestId, PackageSessionKey ownerSession, long nowMs)
    {
        var index = _priority.IndexOf(requestId);
        if (index < 0) return new(PriorityRequestSubmitOutcome.Rejected, requestId, PriorityRequestReason.AlreadyTerminal);
        if (_priority.OwnerSessionAt(index) != ownerSession) return new(PriorityRequestSubmitOutcome.Rejected, requestId, PriorityRequestReason.NotOwner);
        _priority.TerminalAt(index, PriorityRequestHistoryState.Cancelled, ContractErrorCode.None, nowMs);
        return new(PriorityRequestSubmitOutcome.Accepted, requestId, PriorityRequestReason.None);
    }
}
