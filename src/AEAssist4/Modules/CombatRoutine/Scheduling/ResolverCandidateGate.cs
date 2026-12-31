using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;
using ResolvedActionTargetKind = AEAssist4.Framework.MemApi.ResolvedActionTargetKind;

namespace AEAssist4.CombatRoutine;

// 候选被只读预检跳过的封闭原因；仅包含明确的环境冲突，资源/动画锁/窗口等待不在此列。
internal enum CandidateSkipReason : byte
{
    // 未跳过，进入唯一正式校验。
    None = 0,
    // 已知读条/位置锁放不下（同源运动预算或旧保守上限）。
    CastDoesNotFit = 1,
    // 预览目标明确超出射程。
    TargetOutOfRange = 2,
    // 预览目标明确被视线阻挡。
    LineOfSightBlocked = 3,
    // 已知目标面向动作将落入禁用朝向窗口。
    ForbiddenFacingArc = 4,
    // 已知位移路径/落点明确不安全。
    UnsafeMovementPath = 5
}

// 获选候选的关联信息：仅在本次提交事务中携带，不跨帧保存职业状态或计划。
internal readonly record struct ResolverCandidateSelection(
    // 附加候选能力的 Resolver 诊断键。
    string ResolverKey,
    // 获选候选的局部 ID。
    int LocalId,
    // 获选候选附带的后续计划；未声明时为 null。
    PlannedGcdPlan? Plan);

// 整批候选环境预检耗尽后携带的接敌证据；仅首选是唯一超距证据且无备选时有效。
internal readonly record struct CandidateEngageEvidence(
    // 接敌需求类型。
    CandidateEngageNeedKind Kind,
    // 明确超距的目标 ObjectId。
    ulong TargetObjectId)
{
    // 是否为可发布的只读接敌需求。
    public bool IsValid => Kind == CandidateEngageNeedKind.OutOfRange && TargetObjectId != 0;
}

// resolver 扫描结果：旧路径只填 Intent/StopFrame；候选路径额外携带获选关联与预检耗尽证据。
internal readonly record struct ResolverResolution(
    // 选定动作意图；无动作为 null。
    ActionIntent? Intent,
    // 是否结束本帧新动作选择。
    bool StopFrame,
    // 获选候选关联；旧 handler 路径为 null。
    ResolverCandidateSelection? Candidate = null,
    // 整批环境预检耗尽后的只读接敌证据。
    CandidateEngageEvidence EngageEvidence = default)
{
    // 无决策、无停帧。
    public static ResolverResolution None => default;

    // Materialize the plan only after a candidate passes all previews.
    public static ResolverResolution Selected(string key, in Candidate candidate) =>
        new(candidate.Intent, false, new ResolverCandidateSelection(key, candidate.LocalId, candidate.Plan));
}

// 候选批次校验与只读环境预检：不切目标、不冻结目标、不占配额、不写拒绝记忆/射程反馈/计划步数/资源或状态。
internal static class ResolverCandidateGate
{
    // 宿主侧补强批次校验（代理写入器已校验；动态/自定义宿主仍须整批拒绝非法内容，不执行部分结果）。
    public static CandidateWriteError ValidateBatch(in CandidateBatch batch, ResolverLane lane, ActionCatalog catalog)
    {
        if (batch.Count < 0 || batch.Count > CandidateWriter.MaxCandidates)
            return CandidateWriteError.CapacityExceeded;

        Span<int> localIds = stackalloc int[CandidateWriter.MaxCandidates];
        for (var index = 0; index < batch.Count; index++)
        {
            ref readonly var candidate = ref CandidateBatch.GetReference(in batch, index);
            for (var prior = 0; prior < index; prior++)
            {
                if (localIds[prior] == candidate.LocalId)
                    return CandidateWriteError.DuplicateLocalId;
            }
            localIds[index] = candidate.LocalId;

            var expectedLane = lane == ResolverLane.Ogcd ? ActionLane.Ogcd : ActionLane.Gcd;
            var expectedKind = lane == ResolverLane.Ogcd ? ActionKind.Ogcd : ActionKind.Gcd;
            if (candidate.Intent.Lane != expectedLane || candidate.Intent.Kind != expectedKind)
                return CandidateWriteError.LaneMismatch;

            if (candidate.Intent.ActionKey.Value is not { } actionKey
                || string.IsNullOrWhiteSpace(actionKey)
                || !catalog.TryGetEntry(candidate.Intent.ActionKey, out _))
                return CandidateWriteError.InvalidActionKey;

            if (candidate.HasInvalidPlan)
                return CandidateWriteError.InvalidPlan;
        }

        return CandidateWriteError.None;
    }

    // 单候选只读环境预检：只返回明确可证明的环境冲突；其余（资源/动画锁/窗口/用户禁令/未知）交正式校验。
    public static CandidateSkipReason Evaluate(
        in CombatFrame frame,
        in ExecutionHostState hostState,
        in CastSubmissionGate castGate,
        IActionExecutionHost? host,
        in Candidate candidate,
        out ulong targetObjectId)
    {
        targetObjectId = 0;
        var intent = candidate.Intent;
        if (intent.Kind is not (ActionKind.Gcd or ActionKind.Ogcd))
            return CandidateSkipReason.None;

        var states = frame.ActionStates.Span;
        var slot = FrameQuery.FindActionSlot(states, frame.ActionIndex, intent.ActionKey);
        uint? actionId = null;
        long? castTime = null;
        ActionTargetCompatibility? compatibility = null;
        if (slot >= 0)
        {
            ref readonly var state = ref states[slot];
            actionId = state.ResolvedId;
            castTime = state.CastTimeMs;
            compatibility = state.TargetCompatibility;
        }
        var resolvedId = actionId.GetValueOrDefault();

        // 已知读条/位置锁放不下：同源运动预算或旧保守上限；未知或停手/动画锁/实测移动不在此列。
        if (castGate.IsRestricted
            && castGate.TryPreviewBlock(intent.Kind, castTime, actionId, out var castReason)
            && castReason is MotionCastBlockReason.StationaryWindow
                or MotionCastBlockReason.PositionLock
                or MotionCastBlockReason.Channel
                or MotionCastBlockReason.LegacyLimit)
            return CandidateSkipReason.CastDoesNotFit;

        var declaredTarget = ActionTargetResolver.ApplyTargetCompatibility(compatibility, intent.Target);
        ResolvedActionTarget? resolvedTarget = null;
        if (resolvedId != 0)
        {
            var targetResolution = ActionTargetResolver.Resolve(in frame, declaredTarget,
                compatibility == ActionTargetCompatibility.DeadPartyMember);
            if (targetResolution.Succeeded)
                resolvedTarget = targetResolution.Target;
        }

        // 与正式提交门同源的有效弧/锁向判定：只有证明可能朝向落入禁弧或违反必保持朝向才跳过；
        // 关联/几何未知时回退旧禁向。自身动作不受影响。
        if (FacingGateEvaluator.BlocksTargetFacing(in frame, in hostState, declaredTarget, resolvedTarget, castTime, intent.Kind))
            return CandidateSkipReason.ForbiddenFacingArc;

        // 已知位移路径/落点明确不安全：只认当前帧发布的明确否定信号，未知/不可用交正式校验。
        if (IsMovementPathKnownUnsafe(in frame, resolvedId))
            return CandidateSkipReason.UnsafeMovementPath;

        // 预览目标超距/视线阻挡：只读解析目标并查询宿主只读探针；目标解析失败或探针未知不当作拒绝。
        if (resolvedTarget is not { } target || host is null)
            return CandidateSkipReason.None;
        if (target.Kind == ResolvedActionTargetKind.ObjectId)
            targetObjectId = target.ObjectId;
        return host.PreviewCandidateRange(resolvedId, target) switch
        {
            CandidateRangePreview.OutOfRange => CandidateSkipReason.TargetOutOfRange,
            CandidateRangePreview.LineOfSightBlocked => CandidateSkipReason.LineOfSightBlocked,
            _ => CandidateSkipReason.None,
        };
    }

    private static bool IsMovementPathKnownUnsafe(in CombatFrame frame, uint resolvedId)
    {
        if (resolvedId == 0)
            return false;

        var hints = frame.WorldHints;
        var special = hints.ImminentSpecialMode is WorldSpecialMode.Pyretic or WorldSpecialMode.NoMovement or WorldSpecialMode.Freezing;
        // 没有任何明确位移否定信号时结果必为 false：跳过位移动作表 switch（最常见路径，语义与原判定一致）。
        if (!special && hints.IsDashSafe != false && hints.IsBackdashSafe != false && hints.IsFixedDashSafe != false)
            return false;
        if (frame.Encounter.IsPvp == true || !MovementActionCatalog.TryGet(resolvedId, out var spec))
            return false;
        if (special)
            return true;
        return spec.Kind switch
        {
            MovementActionKind.TargetDash => hints.IsDashSafe == false,
            MovementActionKind.BackdashFromTarget => hints.IsBackdashSafe == false,
            MovementActionKind.FixedDash => hints.IsFixedDashSafe == false,
            _ => false,
        };
    }
}
