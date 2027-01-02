using System.Numerics;
using AEAssist4.Actions;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;

namespace AEAssist4.Mechanics;

/// <summary>
/// <see cref="CombatObjectiveBuilder"/> 的危险合并、击退仲裁与面向/静止约束分部（零堆分配）。
/// </summary>
public sealed partial class CombatObjectiveBuilder
{
    private readonly record struct FacingAndStillnessState(
        float? EffectiveLockedFacingRad,
        bool FacingPreLockActive,
        bool GazeFacingLocked,
        bool ForcedMarchLocked,
        bool TemporalAnchorLocked,
        bool ThinIceLocked,
        Vector2 ThinIceLandingXZ,
        bool MisdirectionActive,
        bool MisdirectionIsSpinning,
        float MisdirectionPointerAngleRad,
        StillnessWindowSpec EffectiveStillness,
        bool StillnessEnforcedNow,
        bool MovementSuppressedNow);

    private readonly record struct KnockbackMergeResult(
        int MergedCount,
        int ResolvedCount,
        bool SuppressKnockbackDependent,
        bool HasActiveUnexemptLocalKb,
        KnockbackArbitrationPlan PrimaryPlan,
        AntiKnockbackPlanMode PlanMode,
        AntiKnockbackWindow AntiKnockbackWindow,
        float? EffectiveNextKnockbackInSec,
        float SuppressBlockableKbTakeoverBeyondSec);

    private int CopyBaseHazards(EncounterPerceptionPipeline perceptionPipeline)
    {
        var baseHazards = perceptionPipeline.BaseHazards;
        var mergedCount = Math.Min(baseHazards.Length, _mergedHazards.Length);
        if (mergedCount > 0)
            baseHazards[..mergedCount].CopyTo(_mergedHazards);
        return mergedCount;
    }

    private KnockbackMergeResult EvaluateKnockbacksAndResolveHazards(
        in CombatFrame frame,
        EncounterPerceptionPipeline perceptionPipeline,
        in PerceptionFrameSnapshot perception,
        MechanicsSettings settings,
        bool isCombatPaused,
        bool isCombatStopped,
        bool combatRoutineEnabled,
        float moveSpeed,
        float effectiveGcdSec,
        bool effectiveIsCasting,
        float effectiveRemainingCastSec,
        bool hasRecentMobilityAction,
        in CombatValueField effectiveCombatValue,
        int mergedCount)
    {
        var sink = perceptionPipeline.Sink;
        var nowSec = perception.NowSec;
        var playerXZ = perception.PlayerXZ;
        var arena = perception.Arena;
        var localPlayerSlot = perception.LocalPlayerSlot;

        var canUsePlanAAntiKb = !isCombatPaused
            && !isCombatStopped
            && !sink.SuppressActions
            && combatRoutineEnabled;
        var hasAnyLocalKb = false;
        var hasAnyPreventableKb = false;
        var anyPlanASuppressed = false;
        var anyPlanBFallback = false;
        var anyPlanBIntentional = false;
        var hasActiveUnexemptLocalKb = false;
        float? earliestPreventableKbRemSec = null;
        KnockbackArbitrationPlan primaryKbPlan = default;
        AntiKnockbackWindow activeAntiKbWindow = default;
        var hasPrimaryKbPlan = false;
        var pendingAntiKnockbacks = 0u;
        _postCastKnockbackHold.ClearCurrentLive();

        if (sink.Knockbacks.Length > 0)
        {
            var kbs = sink.Knockbacks;
            // 仅将非击退依赖型并发 AoE 传入 KnockbackArbitrator，避免脚本的击退预定位辅助墙误判为 Plan A 必躲并发威胁。
            var concurrentNonKbCount = 0;
            for (var h = 0; h < mergedCount; h++)
            {
                if (!_mergedHazards[h].KnockbackDependent)
                    _concurrentKbHazards[concurrentNonKbCount++] = _mergedHazards[h];
            }
            var concurrentBase = _concurrentKbHazards.AsSpan(0, concurrentNonKbCount);
            var hasNextSafeZone = _nextStageSlotCount > 0;
            var nextSafeZoneCenter = hasNextSafeZone ? _nextStageSlotAnchors[0] : Vector2.Zero;
            var alreadySpentMoveResource = perception.HasSprintStatus || hasRecentMobilityAction;

            for (var i = 0; i < kbs.Length; i++)
            {
                if (!kbs[i].TargetPartyMask.IsEmpty && !kbs[i].TargetPartyMask.Has(localPlayerSlot))
                    continue;

                var kbRemSec = kbs[i].EndSec - nowSec;
                if (!float.IsFinite(kbRemSec) || kbRemSec < 0f)
                    continue;

                hasAnyLocalKb = true;
                if (kbs[i].ImmuneCanNegate)
                {
                    hasAnyPreventableKb = true;
                    earliestPreventableKbRemSec = earliestPreventableKbRemSec.HasValue
                        ? MathF.Min(earliestPreventableKbRemSec.Value, kbRemSec)
                        : kbRemSec;
                }

                var preImage = kbs[i].ToKnockbackPreImage();
                var planAAvailable = kbs[i].ImmuneCanNegate
                    && canUsePlanAAntiKb
                    && FrameworkActionDecision.IsAntiKnockbackPlanAAvailable(in frame, _configuration.CombatRoutine, _actions, kbRemSec);
                var antiKbInFlightOrReadyBelowThreshold = kbs[i].ImmuneCanNegate
                    && canUsePlanAAntiKb
                    && kbRemSec <= FrameworkActionDecision.AntiKnockbackConfirmWindowSec
                    && FrameworkActionDecision.IsAntiKnockbackPlanAAvailable(
                        in frame,
                        _configuration.CombatRoutine,
                        _actions,
                        FrameworkActionDecision.AntiKnockbackConfirmWindowSec + 0.5f);

                var kbInput = new KnockbackArbitrationInput
                {
                    Knockback = preImage,
                    PlayerPositionXZ = playerXZ,
                    PlayerMoveSpeedYps = moveSpeed,
                    EffectiveGcdSec = effectiveGcdSec,
                    NowSec = nowSec,
                    HasObservedImmunityBuff = perception.HasAntiKnockbackImmunity,
                    ObservedImmunityRemainingSec = perception.AntiKnockbackRemainingSec,
                    IsAntiKnockbackSkillReady = planAAvailable || antiKbInFlightOrReadyBelowThreshold,
                    IsAntiKnockbackScheduled = planAAvailable || antiKbInFlightOrReadyBelowThreshold,
                    IsCasting = effectiveIsCasting,
                    RemainingCastSec = effectiveRemainingCastSec,
                    CombatValue = effectiveCombatValue,
                    HasNextSafeZoneTarget = hasNextSafeZone,
                    NextSafeZoneCenterXZ = nextSafeZoneCenter,
                    NextSafeZoneRadiusYalms = 1.5f,
                    SafetyMarginYalms = settings.Coop.SafetyMarginYalms,
                    FallbackThresholdSec = FrameworkActionDecision.AntiKnockbackConfirmWindowSec,
                    LatencyBufferSec = 0.30f
                };

                var kbPlan = KnockbackArbitrator.Evaluate(in kbInput, in arena, concurrentBase);
                if (!hasPrimaryKbPlan)
                {
                    primaryKbPlan = kbPlan;
                    hasPrimaryKbPlan = true;
                }

                if (kbPlan.Mode == KnockbackArbitrationMode.AlreadyImmuneStay)
                {
                    _postCastKnockbackHold.RecordCurrentLive(in kbs[i], wasExempt: true);
                    continue;
                }

                // 若玩家已通过疾跑或离散位移到达击退安全起跳位（Plan B 当前无需额外移动且落点安全），
                // 则直接按 Plan B 主动走位处理，避免再浪费 120s 防击退冷却形成三花资源。
                var alreadySafeViaMoveResource = alreadySpentMoveResource
                    && kbPlan.PlanBFeasible
                    && kbPlan.PlanBPreMoveDistanceYalms <= 0.5f
                    && kbPlan.PlanBLandingSafety == KnockbackLandingSafety.Safe;

                if (!alreadySafeViaMoveResource
                    && kbPlan.SuppressKnockbackPreImage
                    && kbPlan.Mode == KnockbackArbitrationMode.PlanA_UseAntiKnockback)
                {
                    anyPlanASuppressed = true;
                    if (!activeAntiKbWindow.IsActive && kbPlan.AntiKnockbackWindow.IsActive)
                        activeAntiKbWindow = kbPlan.AntiKnockbackWindow;
                    if (!arena.IsUnbounded)
                        pendingAntiKnockbacks |= 1u << i;
                    _postCastKnockbackHold.RecordCurrentLive(in kbs[i], wasExempt: true);
                    continue;
                }

                hasActiveUnexemptLocalKb = true;
                _postCastKnockbackHold.RecordCurrentLive(in kbs[i], wasExempt: false);
                if (!kbs[i].ImmuneCanNegate || alreadySafeViaMoveResource || kbPlan.Mode == KnockbackArbitrationMode.PlanB_RideKnockback)
                    anyPlanBIntentional = true;
                else
                    anyPlanBFallback = true;

                if (!arena.IsUnbounded && mergedCount < _mergedHazards.Length)
                {
                    var kbPrim = preImage.ToHazardPrimitive(in arena, id: unchecked(0x4B42_0000u ^ (uint)i)) with
                    {
                        ActionId = kbs[i].ActionId,
                        SourceKind = HazardSourceKind.Declarative
                    };
                    _mergedHazards[mergedCount++] = kbPrim;
                }
            }
        }

        // 在读条结束至服务器实际位移生效的延迟窗内保活未豁免击退逆像，避免角色提前向外跑。
        UpdatePostCastKnockbackHold(in frame, in perception, ref mergedCount, ref hasActiveUnexemptLocalKb);

        // 当全部本地击退已被 Plan A 防击退或免疫 Buff 豁免时，剔除脚本标记为 KnockbackDependent 的击退辅助危险；
        // 一旦进入 <= 1.2s 回退窗或 Plan B 走位，hasActiveUnexemptLocalKb 变为 true，辅助危险自动保留生效。
        var suppressKnockbackDependent = hasAnyLocalKb
            ? !hasActiveUnexemptLocalKb
            : perception.HasAntiKnockbackImmunity;
        if (suppressKnockbackDependent && mergedCount > 0)
        {
            var write = 0;
            for (var h = 0; h < mergedCount; h++)
            {
                if (_mergedHazards[h].KnockbackDependent)
                    continue;
                if (write != h)
                    _mergedHazards[write] = _mergedHazards[h];
                write++;
            }
            mergedCount = write;
        }

        var antiKbPlanMode = !hasAnyLocalKb
            ? AntiKnockbackPlanMode.None
            : (!hasAnyPreventableKb || (anyPlanBIntentional && !anyPlanASuppressed && !anyPlanBFallback)
                ? AntiKnockbackPlanMode.PlanBIntentionalPosition
                : (anyPlanASuppressed && !anyPlanBFallback
                    ? AntiKnockbackPlanMode.PlanAUseAntiKnockback
                    : (anyPlanBFallback ? AntiKnockbackPlanMode.PlanBFallbackPrePosition : AntiKnockbackPlanMode.None)));

        var effectiveNextKnockbackInSec = hasAnyLocalKb
            ? earliestPreventableKbRemSec
            : sink.NextKnockbackInSec;
        var suppressBlockableKbTakeoverBeyondSec = anyPlanASuppressed && !anyPlanBFallback
            ? FrameworkActionDecision.AntiKnockbackConfirmWindowSec
            : float.PositiveInfinity;

        _mergedHazardCount = mergedCount;
        var rawActiveHazards = _mergedHazards.AsSpan(0, mergedCount);

        var coopOut = _coopResolver.Resolve(
            rawActiveHazards,
            perceptionPipeline.AllyKinematics,
            settings.Coop.ToSrdOptions(),
            playerXZ,
            moveSpeed,
            nowSec,
            settings.Coop.SafetyMarginYalms,
            _resolvedHazards.AsSpan(0, SolverWorkspace.MaxHazards),
            _coopVisuals,
            selfEntityId: frame.Player.ObjectId);
        _resolvedHazardCount = coopOut.ResolvedHazardCount;
        _pendingAntiKnockbackCount = 0;
        // 仅保留本地玩家等待免疫的条目。普通走位仍使用上面的 Plan A 仲裁结果。
        for (var i = 0; pendingAntiKnockbacks != 0; i++, pendingAntiKnockbacks >>= 1)
        {
            if ((pendingAntiKnockbacks & 1) != 0)
                _resolvedHazards[_resolvedHazardCount + _pendingAntiKnockbackCount++] =
                    sink.Knockbacks[i].ToKnockbackPreImage().ToHazardPrimitive(in arena, id: unchecked(0x4B42_0000u ^ (uint)i));
        }

        return new KnockbackMergeResult(
            MergedCount: mergedCount,
            ResolvedCount: _resolvedHazardCount,
            SuppressKnockbackDependent: suppressKnockbackDependent,
            HasActiveUnexemptLocalKb: hasActiveUnexemptLocalKb,
            PrimaryPlan: primaryKbPlan,
            PlanMode: antiKbPlanMode,
            AntiKnockbackWindow: antiKbPlanMode == AntiKnockbackPlanMode.PlanAUseAntiKnockback ? activeAntiKbWindow : default,
            EffectiveNextKnockbackInSec: effectiveNextKnockbackInSec,
            SuppressBlockableKbTakeoverBeyondSec: suppressBlockableKbTakeoverBeyondSec);
    }

    private FacingAndStillnessState EvaluateFacingAndStillnessConstraints(
        in CombatFrame frame,
        EncounterMechanicSink sink,
        in PerceptionFrameSnapshot perception,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        in LatencyBudgetModel latencyBudget,
        float safetyMarginYalms,
        out int gazeArcCount,
        out int forbiddenArcCount)
    {
        var nowSec = perception.NowSec;
        var playerXZ = perception.PlayerXZ;
        var localPlayerSlot = perception.LocalPlayerSlot;

        forbiddenArcCount = BuildGazeForbiddenArcs(sink.Gazes, playerXZ, _forbiddenArcs);
        gazeArcCount = forbiddenArcCount;
        var sinkForbiddenArcs = sink.ForbiddenFacingArcs;
        for (var i = 0; i < sinkForbiddenArcs.Length && forbiddenArcCount < _forbiddenArcs.Length; i++)
            _forbiddenArcs[forbiddenArcCount++] = sinkForbiddenArcs[i];
        TightenCombinedGazeArcs(_forbiddenArcs.AsSpan(0, forbiddenArcCount));
        _forbiddenArcCount = forbiddenArcCount;

        var selfFacingRad = perception.SelfFacingRad;
        var solvedGazeFacing = selfFacingRad;
        var gazeFacingLocked = forbiddenArcCount > 0
            && SyncRealtimeGuard.TrySolveMinimumSafeFacing(
                selfFacingRad,
                nowSec,
                in latencyBudget,
                _forbiddenArcs.AsSpan(0, forbiddenArcCount),
                ReadOnlySpan<ForbiddenFacingArc>.Empty,
                out solvedGazeFacing);
        var forcedMarchLocked = TryResolvePreLockForcedMarchFacing(
            sink.ForcedMarches,
            localPlayerSlot,
            playerXZ,
            selfFacingRad,
            in domain,
            activeHazards,
            nowSec,
            safetyMarginYalms,
            in latencyBudget,
            out var forcedMarchFacingRad);
        var temporalAnchorLocked = TryResolvePreLockTemporalAnchorFacing(
            sink.TemporalAnchors,
            nowSec,
            in latencyBudget,
            out var temporalAnchorFacingRad);
        var thinIceLocked = TryResolveThinIceFacingConstraint(
            sink.ThinIces,
            localPlayerSlot,
            playerXZ,
            selfFacingRad,
            in domain,
            activeHazards,
            nowSec,
            safetyMarginYalms,
            in latencyBudget,
            out var thinIceFacingRad,
            out var thinIceLandingXZ,
            out _);

        var misdirectionActive = false;
        var misdirectionIsSpinning = false;
        var misdirectionPointerAngleRad = 0f;
        var sinkMisdirections = sink.Misdirections;
        for (var i = 0; i < sinkMisdirections.Length; i++)
        {
            ref readonly var md = ref sinkMisdirections[i];
            if (!md.TargetPartyMask.IsEmpty && !md.TargetPartyMask.Has(localPlayerSlot))
                continue;
            var untimed = md.EndSec <= 0f || !float.IsFinite(md.EndSec);
            if (!untimed && nowSec > md.EndSec + 0.25f)
                continue;
            misdirectionActive = true;
            misdirectionIsSpinning = md.ExtraParam != 0;
            misdirectionPointerAngleRad = float.IsFinite(md.DirectionRad) ? md.DirectionRad : 0f;
            break;
        }

        var effectiveLockedFacingRad = temporalAnchorLocked
            ? temporalAnchorFacingRad
            : (forcedMarchLocked
                ? forcedMarchFacingRad
                : (thinIceLocked
                    ? thinIceFacingRad
                    : (gazeFacingLocked
                        ? solvedGazeFacing
                        : (sink.LockedFacingRad is { } forcedFace && float.IsFinite(forcedFace) ? forcedFace : (float?)null))));
        var facingPreLockActive = temporalAnchorLocked
            || forcedMarchLocked
            || thinIceLocked
            || gazeFacingLocked
            || effectiveLockedFacingRad.HasValue;

        BeginFacingGate(
            in frame,
            sink,
            playerXZ,
            selfFacingRad,
            in domain,
            activeHazards,
            nowSec,
            safetyMarginYalms,
            localPlayerSlot,
            in latencyBudget,
            _forbiddenArcs.AsSpan(0, gazeArcCount),
            _forbiddenArcs.AsSpan(gazeArcCount, forbiddenArcCount - gazeArcCount),
            thinIceLocked,
            thinIceFacingRad,
            forcedMarchLocked,
            forcedMarchFacingRad,
            temporalAnchorLocked,
            temporalAnchorFacingRad);

        var effectiveStillness = sink.StillnessWindow.IsActive
            && (sink.StillnessTargetPartyMask.IsEmpty || sink.StillnessTargetPartyMask.Has(localPlayerSlot))
            ? sink.StillnessWindow
            : default;
        var stillnessEnforcedNow = effectiveStillness.IsEnforcedAt(nowSec, in latencyBudget);
        var movementSuppressedNow = stillnessEnforcedNow
            || sink.ImminentSpecialMode is WorldSpecialMode.NoMovement or WorldSpecialMode.Pyretic;

        return new FacingAndStillnessState(
            EffectiveLockedFacingRad: effectiveLockedFacingRad,
            FacingPreLockActive: facingPreLockActive,
            GazeFacingLocked: gazeFacingLocked,
            ForcedMarchLocked: forcedMarchLocked,
            TemporalAnchorLocked: temporalAnchorLocked,
            ThinIceLocked: thinIceLocked,
            ThinIceLandingXZ: thinIceLandingXZ,
            MisdirectionActive: misdirectionActive,
            MisdirectionIsSpinning: misdirectionIsSpinning,
            MisdirectionPointerAngleRad: misdirectionPointerAngleRad,
            EffectiveStillness: effectiveStillness,
            StillnessEnforcedNow: stillnessEnforcedNow,
            MovementSuppressedNow: movementSuppressedNow);
    }
}
