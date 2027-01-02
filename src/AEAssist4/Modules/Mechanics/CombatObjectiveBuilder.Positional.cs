using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;

namespace AEAssist4.Mechanics;

/// <summary>
/// <see cref="CombatObjectiveBuilder"/> 的近战身位价值场、Boss 朝向防抖、真北权重与定向格挡扇区评估分部。
/// </summary>
public sealed partial class CombatObjectiveBuilder
{
    /// <summary>木人（Striking Dummy）的标准 NameId（541）。</summary>
    internal const uint StrikingDummyNameId = 541u;

    private MeleeFacingForecast PredictPositionalFacing(in EntitySnapshot target, in ExecutionWindow window, long nowMs)
    {
        if (target.IsBoss != true || IsStrikingDummy(in target) || target.IsOmnidirectional == true
            || target.IsCasting != true || target.CastActionId is not > 0
            || target.CastRemainingMs is not > 0
            || target.FacingRadians is not { } facing || !float.IsFinite(facing)
            || _pendingFacingSinceMs == long.MinValue || nowMs - _pendingFacingSinceMs < BossFacingJitterSustainMs)
            return default;

        // Cast direction can describe an independent effect. Project only a sustained body turn.
        var durationMs = window.GcdDurationMs is >= 1_000 and <= 3_000 ? window.GcdDurationMs.Value : 2_500L;
        var horizonMs = Math.Clamp(window.GcdRemainingMs ?? 0L, 0L, durationMs) + 2 * durationMs;
        return new MeleeFacingForecast(facing, (int)Math.Min(target.CastRemainingMs.Value, horizonMs));
    }

    /// <summary>
    /// 判断目标是否为木人：结合快照 <see cref="EntitySnapshot.IsDummy"/> 与可选 NameId（541），
    /// 避免木人测试时被当作面向玩家的 Boss 处理。
    /// </summary>
    internal static bool IsStrikingDummy(in EntitySnapshot entity, uint? nameId = null) =>
        entity.IsDummy == true || (nameId ?? entity.BattleNpcNameId) == StrikingDummyNameId;

    /// <summary>
    /// 脱离 DutyFlow 时为当前已确认目标同时构造 <see cref="CombatValueField"/> 与兼容 <see cref="GoalSpec"/>（零堆分配）：
    /// 复用 <see cref="MeleePositionalSnapshotChannel"/> 与真北可用状态、读条滑步预算、多槽 <see cref="SpatialValueZoneSet"/> 及精确 <c>DirectionalParries</c> 弧段。
    /// </summary>
    internal static bool TryBuildCombatValueAndGoal(
        in CombatFrame frame,
        bool inCombat,
        bool directionalParryActive,
        bool hasExactParryArc,
        Vector2 parrySourceXZ,
        float parryCenterAngleRad,
        float parryHalfAngleRad,
        bool isCasting,
        float remainingCastSec,
        float moveSpeedYps,
        in SpatialValueZoneSet valueZones,
        float softMarginYalms,
        MeleePositionalSnapshotChannel? positionalChannel,
        IMemApiAction? actions,
        out CombatValueField combatValue,
        out GoalSpec combatGoal,
        out bool targetInAttackRing)
    {
        combatValue = CombatValueField.None;
        combatGoal = GoalSpec.None(softMarginYalms);
        targetInAttackRing = false;

        if (!inCombat
            || frame.Encounter.IsPvp == true
            || frame.Player.IsDead == true
            || frame.Player.PositionYalms is not { } playerPos3D
            || frame.CurrentTarget.ObjectId is not (> 0UL and var targetId)
            || !FrameQuery.TryFindEntity(in frame, targetId, out var target)
            || target.IsHostile != true
            || target.IsDead == true
            || target.IsTargetable == false
            || target.PositionYalms is not { } targetPos3D)
        {
            return false;
        }

        var role = frame.Player.Role ?? PartyPositionResolver.InferRole(frame.Player.JobId, frame.Player.Role);
        var baseAttackRange = JobRangeFacts.AttackRange(role);
        if (baseAttackRange <= 0f)
            return false;
        // 按职业护栏收紧远敏有效贴近射程（例如舞者舞步与提拉纳射程 15y -> 14y），避免躲机制后停留在攻击环外。
        if (role == JobRole.RangedDps
            && frame.Player.JobId is { } jobId
            && JobCatalog.For(jobId)?.Guardrails.EffectiveRangedEngageMaxYalms is { } rangedEngageMax)
        {
            baseAttackRange = MathF.Min(baseAttackRange, rangedEngageMax);
        }

        var targetRadius = target.HitboxRadiusYalms is { } tr && float.IsFinite(tr) && tr >= 0f ? tr : 0f;
        var playerRadius = frame.Player.HitboxRadiusYalms is { } pr && float.IsFinite(pr) && pr >= 0f ? pr : 0f;
        var combinedHitbox = targetRadius + playerRadius;
        var targetXZ = new Vector2(targetPos3D.X, targetPos3D.Z);
        var playerXZ = new Vector2(playerPos3D.X, playerPos3D.Z);
        var centerDist = Vector2.Distance(playerXZ, targetXZ);

        if (role is JobRole.MeleeDps or JobRole.Tank)
        {
            var meleeReach = MathF.Max(0.5f, baseAttackRange - 0.15f);
            var maxRange = combinedHitbox + meleeReach;
            var minRange = MathF.Min(maxRange * 0.6f, MathF.Max(0.5f, targetRadius * 0.45f));
            targetInAttackRing = centerDist <= combinedHitbox + meleeReach + 0.02f;

            var targetFacing = target.FacingRadians is { } tf && float.IsFinite(tf) ? tf : 0f;
            var isOmni = JobActionPositional.IsTargetOmnidirectional(in frame, in target);
            var isDummyTarget = IsStrikingDummy(in target, target.BattleNpcNameId);
            var desiredSide = PositionalSide.Any;
            var trueNorthWeight = 0f;

            if (role == JobRole.MeleeDps && !isDummyTarget && target.FacingRadians is { } facing && float.IsFinite(facing))
            {
                if (directionalParryActive)
                {
                    desiredSide = PositionalSide.Rear;
                }
                else if (!isOmni && !target.IsInvincible)
                {
                    var posByte = ResolveDesiredPositionalByte(in frame, targetId, positionalChannel, out var hasTrueNorthBuff);
                    desiredSide = posByte switch
                    {
                        MeleePositionalAdvisor.Rear => PositionalSide.Rear,
                        MeleePositionalAdvisor.Flank => PositionalSide.Flank,
                        _ => PositionalSide.Any
                    };
                    trueNorthWeight = EvaluateTrueNorthWeight(in frame, hasTrueNorthBuff, actions);
                }

                if (desiredSide != PositionalSide.Any)
                {
                    combatGoal = GoalSpec.CreatePositionalSector(
                        targetXZ,
                        facing,
                        minRange,
                        maxRange,
                        desiredSide,
                        uptimeWeight: 3.0f,
                        positionalWeight: directionalParryActive ? 2.5f : 1.5f) with
                    {
                        SoftMarginYalms = softMarginYalms,
                        EdgeSoftWeight = 0.5f
                    };
                }
            }

            if (combatGoal.Kind == GoalKind.None)
            {
                combatGoal = GoalSpec.CreateMeleeTargetRing(targetXZ, minRange, maxRange, uptimeWeight: 3.0f) with
                {
                    SoftMarginYalms = softMarginYalms,
                    EdgeSoftWeight = 0.5f
                };
            }

            combatValue = CombatValueField.CreateMelee(
                targetXZ,
                combinedHitbox,
                targetFacing,
                desiredSide,
                trueNorthAvailableWeight: trueNorthWeight,
                meleeReachYalms: meleeReach,
                targetIsOmnidirectional: isOmni,
                softMarginYalms: softMarginYalms,
                valueZones: valueZones);
            if (isCasting)
            {
                var slidecastReach = (SlidecastWindowMaxMs / 1000f) * (moveSpeedYps > 0.1f ? moveSpeedYps : NormalMoveSpeedYalmsPerSec);
                combatValue = combatValue with
                {
                    IsCasting = true,
                    RemainingCastSec = MathF.Max(0f, remainingCastSec),
                    SlidecastReachYalms = slidecastReach,
                    CastInterruptPenalty = CombatValueField.DefaultCastInterruptPenalty
                };
            }
            if (hasExactParryArc && !isDummyTarget)
                combatValue = combatValue.WithDirectionalParry(parrySourceXZ, parryCenterAngleRad, parryHalfAngleRad);
            return true;
        }

        var rangedReach = MathF.Max(5.0f, baseAttackRange - 1.0f);
        var rangedMax = combinedHitbox + rangedReach;
        targetInAttackRing = centerDist <= combinedHitbox + baseAttackRange + 0.25f;
        combatGoal = GoalSpec.CreateRangedCircle(targetXZ, rangedMax, uptimeWeight: 2.0f) with
        {
            SoftMarginYalms = softMarginYalms,
            EdgeSoftWeight = 0.5f
        };

        var isCaster = role is JobRole.MagicDps or JobRole.Healer;
        if (isCaster)
        {
            var slidecastReach = isCasting
                ? (SlidecastWindowMaxMs / 1000f) * (moveSpeedYps > 0.1f ? moveSpeedYps : NormalMoveSpeedYalmsPerSec)
                : 0f;
            combatValue = CombatValueField.CreateCaster(
                targetXZ,
                combinedHitbox,
                isCasting,
                remainingCastSec,
                slidecastReach,
                valueZones,
                maxRangeYalms: rangedReach,
                softMarginYalms: softMarginYalms);
        }
        else
        {
            combatValue = CombatValueField.CreateRanged(
                targetXZ,
                combinedHitbox,
                maxRangeYalms: rangedReach,
                softMarginYalms: softMarginYalms,
                valueZones: valueZones);
            if (isCasting)
            {
                var slidecastReach = (SlidecastWindowMaxMs / 1000f) * (moveSpeedYps > 0.1f ? moveSpeedYps : NormalMoveSpeedYalmsPerSec);
                combatValue = combatValue with
                {
                    IsCasting = true,
                    RemainingCastSec = MathF.Max(0f, remainingCastSec),
                    SlidecastReachYalms = slidecastReach,
                    CastInterruptPenalty = CombatValueField.DefaultCastInterruptPenalty
                };
            }
        }

        if (hasExactParryArc)
            combatValue = combatValue.WithDirectionalParry(parrySourceXZ, parryCenterAngleRad, parryHalfAngleRad);
        return true;
    }

    /// <summary>向后兼容默认战斗目标构造入口。</summary>
    internal static bool TryBuildDefaultCombatGoal(
        in CombatFrame frame,
        bool inCombat,
        bool directionalParryActive,
        float softMarginYalms,
        out GoalSpec combatGoal,
        out bool targetInAttackRing)
    {
        var emptyZones = SpatialValueZoneSet.Empty;
        return TryBuildCombatValueAndGoal(
            in frame,
            inCombat,
            directionalParryActive,
            hasExactParryArc: false,
            Vector2.Zero,
            0f,
            0f,
            isCasting: frame.Player.IsCasting == true,
            remainingCastSec: frame.Player.CastRemainingMs is { } rem && rem > 0 ? rem / 1000f : 0f,
            moveSpeedYps: NormalMoveSpeedYalmsPerSec,
            in emptyZones,
            softMarginYalms,
            positionalChannel: null,
            actions: null,
            out _,
            out combatGoal,
            out targetInAttackRing);
    }

    private bool UpdateBossMotionTransient(ulong targetId, Vector2 targetPosXZ, float rawFacingRad, bool targetIsCasting, long nowMs)
    {
        if (_bossMotionTargetId != targetId
            || _lastBossSampleMs == long.MinValue
            || nowMs <= _lastBossSampleMs
            || nowMs - _lastBossSampleMs > 1_000L)
        {
            _pendingFacingSinceMs = long.MinValue;
            _bossMotionTargetId = targetId;
            _lastBossPosXZ = targetPosXZ;
            _lastBossObservedFacingRad = float.IsFinite(rawFacingRad) ? rawFacingRad : 0f;
            _lastBossSampleMs = nowMs;
            _lastDiscreteBossTurnMs = long.MinValue;
            _bossMotionTransientUntilMs = long.MinValue;
            return false;
        }

        var dtSec = (nowMs - _lastBossSampleMs) / 1000f;
        if (dtSec > 0.005f)
        {
            var speed = Vector2.Distance(targetPosXZ, _lastBossPosXZ) / dtSec;
            if (speed > BossRelocationSpeedThresholdYps)
                _bossMotionTransientUntilMs = Math.Max(_bossMotionTransientUntilMs, nowMs + BossMotionTransientHoldMs);
        }

        if (!targetIsCasting && float.IsFinite(rawFacingRad) && float.IsFinite(_lastBossObservedFacingRad))
        {
            var turnDiff = MathF.Abs(MechanicsMath.WrapAngleRad(rawFacingRad - _lastBossObservedFacingRad));
            if (turnDiff >= BossFacingJitterThresholdRad)
            {
                if (_lastDiscreteBossTurnMs != long.MinValue && nowMs - _lastDiscreteBossTurnMs <= BossSpinDoubleTurnWindowMs)
                    _bossMotionTransientUntilMs = Math.Max(_bossMotionTransientUntilMs, nowMs + BossMotionTransientHoldMs);
                _lastDiscreteBossTurnMs = nowMs;
            }
        }

        _lastBossPosXZ = targetPosXZ;
        if (float.IsFinite(rawFacingRad))
            _lastBossObservedFacingRad = rawFacingRad;
        _lastBossSampleMs = nowMs;
        return nowMs < _bossMotionTransientUntilMs;
    }

    private static bool IsSideAllowedByMask(byte side, PositionalSectorMask mask) => side switch
    {
        JobActionPositional.Rear => (mask & PositionalSectorMask.Rear) != 0,
        JobActionPositional.Flank => (mask & (PositionalSectorMask.LeftFlank | PositionalSectorMask.RightFlank)) != 0,
        _ => false
    };

    private float StabilizeTargetFacing(ulong targetId, float rawFacingRad, bool targetIsCasting, long nowMs)
    {
        if (!float.IsFinite(rawFacingRad))
            return 0f;

        if (_facingHysteresisTargetId != targetId)
        {
            _facingHysteresisTargetId = targetId;
            _stabilizedTargetFacingRad = rawFacingRad;
            _pendingFacingRad = rawFacingRad;
            _pendingFacingSinceMs = long.MinValue;
            _preferredCornerSign = 0;
            _preferredCornerSignSinceMs = long.MinValue;
            return rawFacingRad;
        }

        var diff = MathF.Abs(MechanicsMath.WrapAngleRad(rawFacingRad - _stabilizedTargetFacingRad));
        if (diff >= BossFacingJitterThresholdRad)
        {
            _stabilizedTargetFacingRad = rawFacingRad;
            _pendingFacingSinceMs = long.MinValue;
            return rawFacingRad;
        }

        if (diff <= 1e-3f)
        {
            _pendingFacingSinceMs = long.MinValue;
            return _stabilizedTargetFacingRad;
        }

        if (_pendingFacingSinceMs == long.MinValue
            || MathF.Abs(MechanicsMath.WrapAngleRad(rawFacingRad - _pendingFacingRad)) > 0.08f)
        {
            _pendingFacingRad = rawFacingRad;
            _pendingFacingSinceMs = nowMs;
            return _stabilizedTargetFacingRad;
        }

        if (!targetIsCasting && nowMs - _pendingFacingSinceMs >= BossFacingJitterSustainMs)
        {
            _stabilizedTargetFacingRad = rawFacingRad;
            _pendingFacingSinceMs = long.MinValue;
        }

        return _stabilizedTargetFacingRad;
    }

    internal static MeleePositionalPlan ResolveMeleePositionalPlan(
        in CombatFrame frame,
        ulong targetId,
        IMeleePositionalPlanChannel? planChannel,
        MeleePositionalSnapshotChannel? snapshotChannel,
        out bool hasTrueNorthBuff,
        out bool hasImpactTime)
    {
        hasTrueNorthBuff = frame.Player.ObjectId != 0UL
            && FrameQuery.HasStatus(in frame, frame.Player.ObjectId, JobActionPositional.TrueNorthStatusId);

        if (planChannel is not null)
        {
            var current = planChannel.Current;
            var matchesTarget = current.TargetObjectId == targetId || (current.TargetObjectId == 0UL && current.HasSteps);
            if (matchesTarget && (current.HasSteps || current.TrueNorthBuffActive || current.PublishedAtMs != 0))
            {
                hasTrueNorthBuff |= current.TrueNorthBuffActive;
                hasImpactTime = true;
                return RebaseOrAdvancePlan(in current, in frame);
            }
        }

        var posByte = ResolveDesiredPositionalByte(in frame, targetId, snapshotChannel, out var snapHasTn);
        hasTrueNorthBuff |= snapHasTn;
        // A side-only snapshot without a GCD clock has no deadline. Zero is a real deadline.
        hasImpactTime = frame.ExecutionWindow.GcdRemainingMs is >= 0;
        var gcdRemMs = (int)Math.Max(0L, frame.ExecutionWindow.GcdRemainingMs ?? 0L);
        var flags = hasTrueNorthBuff ? MeleePositionalPlanFlags.TrueNorthBuffActive : MeleePositionalPlanFlags.None;
        return MeleePositionalPlan.FromSingleSide(
            targetId,
            posByte,
            etaMs: gcdRemMs,
            missedPotency: posByte is JobActionPositional.Rear or JobActionPositional.Flank ? (ushort)60 : (ushort)0,
            publishedAtMs: unchecked((int)frame.Header.SampledAtMs),
            flags: flags);
    }

    private static MeleePositionalPlan RebaseOrAdvancePlan(in MeleePositionalPlan current, in CombatFrame frame)
    {
        if (!current.HasSteps || current.PublishedAtMs == 0)
            return current;

        var ageMs = unchecked((int)frame.Header.SampledAtMs - current.PublishedAtMs);
        if (ageMs <= 0 || ageMs > 10_000)
            return current;

        var gcdRemMs = frame.ExecutionWindow.GcdRemainingMs;
        var gcdDurMs = frame.ExecutionWindow.GcdDurationMs;
        var rebasedStep0 = Math.Max(0, current.Steps[0].EtaMs - ageMs);
        // 忍者 0.5s 结印（GcdDurationMs <= 600）不触发主连击身位计划左移；
        // 1.5s 疾速 GCD（忍术/夜游魂衣/祖灵降临）与 1.94s–3.0s 常规 GCD 按 GCD 时长自适应跳变阈值识别翻周期。
        var isMudraMiniGcd = gcdDurMs is > 0L and <= 600L;
        var minRolledGcdRemMs = gcdDurMs is >= 1_000L and < 1_800L ? 800L : 1_000L;
        var minJumpMs = gcdDurMs is >= 1_000L and < 1_800L ? 600L : 900L;
        var gcdRolledOver = !isMudraMiniGcd
            && gcdRemMs is { } rem
            && rem >= minRolledGcdRemMs
            && rebasedStep0 <= 500
            && rem > rebasedStep0 + minJumpMs;

        var startIdx = gcdRolledOver ? 1 : 0;
        var count = Math.Min((int)current.Count, MeleePositionalPlan.MaxSteps);
        var newCount = Math.Max(0, count - startIdx);
        MeleePositionalStepBuffer8 buf = default;
        for (var i = 0; i < newCount; i++)
        {
            var step = current.Steps[startIdx + i];
            var rebasedEta = Math.Max(0, step.EtaMs - ageMs);
            if (gcdRolledOver && i == 0 && gcdRemMs.HasValue && !step.HasCastBeforeGcd)
                rebasedEta = Math.Max(rebasedEta, (int)Math.Min(int.MaxValue, gcdRemMs.Value));
            buf[i] = step with { EtaMs = rebasedEta };
        }

        return new MeleePositionalPlan
        {
            TargetObjectId = current.TargetObjectId,
            PublishedAtMs = unchecked((int)frame.Header.SampledAtMs),
            Count = (byte)newCount,
            Flags = current.Flags,
            Steps = buf
        };
    }

    internal static void ReadTrueNorthRuntime(
        in CombatFrame frame,
        IMemApiAction? actions,
        out int charges,
        out int nextChargeRemainingMs)
    {
        var states = frame.ActionStates.Span;
        for (var i = 0; i < states.Length; i++)
        {
            ref readonly var st = ref states[i];
            if (st.CanonicalId != JobActionPositional.TrueNorthActionId && st.ResolvedId != JobActionPositional.TrueNorthActionId)
                continue;
            if (st.Availability != Availability.Available || st.IsUnlocked == false)
            {
                charges = 0;
                nextChargeRemainingMs = 0;
                return;
            }

            if (st.CurrentCharges is { } ch)
            {
                charges = Math.Clamp((int)ch, 0, JobActionPositional.TrueNorthMaxCharges);
                var nextMs = st.NextChargeRemainingMs ?? st.CooldownRemainingMs ?? 0L;
                nextChargeRemainingMs = charges >= JobActionPositional.TrueNorthMaxCharges
                    ? 0
                    : (int)Math.Clamp(nextMs, 0L, JobActionPositional.TrueNorthRechargeMs);
                return;
            }

            if (st.IsOffCooldown == true || (st.CooldownRemainingMs ?? 0L) <= 0L)
            {
                charges = 1;
                nextChargeRemainingMs = (int)Math.Clamp(st.NextChargeRemainingMs ?? 0L, 0L, JobActionPositional.TrueNorthRechargeMs);
            }
            else
            {
                charges = 0;
                var nextMs = st.NextChargeRemainingMs ?? st.CooldownRemainingMs ?? 0L;
                nextChargeRemainingMs = (int)Math.Clamp(nextMs, 0L, JobActionPositional.TrueNorthRechargeMs);
            }
            return;
        }

        if (actions is not null
            && actions.IsUnlocked(JobActionPositional.TrueNorthActionId)
            && actions.IsLevelEnough(JobActionPositional.TrueNorthActionId))
        {
            var rawCharges = actions.CurrentCharges(JobActionPositional.TrueNorthActionId);
            var rawNext = actions.GetNextChargeMs(JobActionPositional.TrueNorthActionId);
            var rawCd = float.IsFinite(rawNext) && rawNext > 0f
                ? rawNext
                : actions.GetCooldownMs(JobActionPositional.TrueNorthActionId);
            var cdMs = float.IsFinite(rawCd) && rawCd > 0f ? (int)MathF.Ceiling(rawCd) : 0;
            charges = Math.Clamp((int)rawCharges, 0, JobActionPositional.TrueNorthMaxCharges);
            nextChargeRemainingMs = charges >= JobActionPositional.TrueNorthMaxCharges
                ? 0
                : Math.Clamp(cdMs, 0, JobActionPositional.TrueNorthRechargeMs);
            return;
        }

        charges = 0;
        nextChargeRemainingMs = 0;
    }

    private static bool IsRecentActiveTrueNorth(in CombatFrame frame)
    {
        var entries = frame.ExecutionHistory.Entries.Span;
        var sinceMs = frame.Header.SampledAtMs - JobActionPositional.DefaultTrueNorthDebounceMs;
        var found = false;
        ExecutionHistoryEntry latest = default;
        for (var i = 0; i < entries.Length; i++)
        {
            ref readonly var candidate = ref entries[i];
            if (candidate.ActualId != JobActionPositional.TrueNorthActionId || candidate.OccurredAtMs < sinceMs)
                continue;
            if (!found || candidate.Sequence > latest.Sequence)
            {
                latest = candidate;
                found = true;
            }
        }

        return found && latest.State is ExecutionHistoryState.Submitted or ExecutionHistoryState.Confirmed;
    }

    /// <summary>优先复用当帧同目标的 <see cref="MeleePositionalSnapshotChannel"/>，缺失时回退至 <see cref="MeleePositionalAdvisor"/>。</summary>
    internal static byte ResolveDesiredPositionalByte(
        in CombatFrame frame,
        ulong targetId,
        MeleePositionalSnapshotChannel? channel,
        out bool hasTrueNorthBuff)
    {
        if (channel is not null)
        {
            var snap = channel.Latest;
            if (snap.SampledAtMs == frame.Header.SampledAtMs && snap.TargetObjectId == targetId)
            {
                if (snap.HasTrueNorth)
                {
                    hasTrueNorthBuff = true;
                    return MeleePositionalAdvisor.None;
                }
                if (snap.IsValid)
                {
                    hasTrueNorthBuff = false;
                    return snap.DesiredPositional;
                }
            }
        }

        hasTrueNorthBuff = frame.Player.ObjectId != 0UL
            && FrameQuery.Status(in frame, frame.Player.ObjectId, JobActionPositional.TrueNorthStatusId) is not null;
        if (hasTrueNorthBuff)
            return MeleePositionalAdvisor.None;

        var evalFrame = frame.Encounter.InCombat == true
            ? frame
            : frame with { Encounter = frame.Encounter with { InCombat = true } };
        return MeleePositionalAdvisor.Evaluate(in evalFrame);
    }

    /// <summary>评估真北可用权重 [0..1]（持有真北 Buff=1.0；2 层充能=0.80；1 层充能=0.50；不可用=0）。</summary>
    internal static float EvaluateTrueNorthWeight(in CombatFrame frame, bool hasTrueNorthBuff, IMemApiAction? actions)
    {
        if (hasTrueNorthBuff)
            return 1.0f;

        var states = frame.ActionStates.Span;
        for (var i = 0; i < states.Length; i++)
        {
            ref readonly var st = ref states[i];
            if (st.CanonicalId != JobActionPositional.TrueNorthActionId && st.ResolvedId != JobActionPositional.TrueNorthActionId)
                continue;
            if (st.Availability != Availability.Available || st.IsUnlocked == false)
                return 0f;
            if (st.CurrentCharges is { } ch)
                return ch >= 2 ? 0.80f : (ch == 1 ? 0.50f : 0f);
            return st.IsOffCooldown == true ? 0.50f : 0f;
        }

        if (actions is not null
            && actions.IsUnlocked(JobActionPositional.TrueNorthActionId)
            && actions.IsLevelEnough(JobActionPositional.TrueNorthActionId))
        {
            var charges = actions.CurrentCharges(JobActionPositional.TrueNorthActionId);
            if (charges >= 2u)
                return 0.80f;
            if (charges == 1u)
                return 0.50f;
        }

        return 0f;
    }

    /// <summary>解析当前目标生效的精确 <see cref="EncounterMechanicSink.DirectionalParries"/> 弧段（无显式弧角时回退正面 ±45°）。</summary>
    internal static bool TryResolveDirectionalParryArc(
        in CombatFrame frame,
        ReadOnlySpan<CombatHintSpec> directionalParries,
        bool directionalParryActive,
        out Vector2 sourceXZ,
        out float centerAngleRad,
        out float halfAngleRad)
    {
        sourceXZ = Vector2.Zero;
        centerAngleRad = 0f;
        halfAngleRad = 0f;

        var currentTargetId = frame.CurrentTarget.ObjectId ?? 0UL;
        if (currentTargetId == 0UL)
            return false;

        for (var i = 0; i < directionalParries.Length; i++)
        {
            ref readonly var parry = ref directionalParries[i];
            if (parry.SourceEntityId != 0UL && parry.SourceEntityId != currentTargetId)
                continue;
            if (TryExtractParryArcForHint(in frame, in parry, out sourceXZ, out centerAngleRad, out halfAngleRad))
                return true;
        }

        if (!directionalParryActive)
            return false;

        if (currentTargetId != 0UL
            && FrameQuery.TryFindEntity(in frame, currentTargetId, out var target)
            && target.IsHostile == true
            && target.IsDead != true
            && target.PositionYalms is { } pos3D
            && target.FacingRadians is { } facing
            && float.IsFinite(facing))
        {
            sourceXZ = new Vector2(pos3D.X, pos3D.Z);
            centerAngleRad = facing;
            halfAngleRad = DirectionalParryFrontHalfAngleRad;
            return true;
        }

        return false;
    }

    /// <summary>
    /// 聚合判定玩家是否位于当前目标任一生效定向招架弧段内（覆盖四向位掩码同时开启多面的情况，如拉瓦那/索菲娅/瓦厉斯）。
    /// </summary>
    internal static bool IsPlayerInAnyDirectionalParryArc(
        in CombatFrame frame,
        ReadOnlySpan<CombatHintSpec> directionalParries,
        bool directionalParryActive,
        Vector2 playerXZ)
    {
        var currentTargetId = frame.CurrentTarget.ObjectId ?? 0UL;
        if (currentTargetId == 0UL)
            return false;

        var matchedAnyHint = false;
        for (var i = 0; i < directionalParries.Length; i++)
        {
            ref readonly var parry = ref directionalParries[i];
            if (parry.SourceEntityId != 0UL && parry.SourceEntityId != currentTargetId)
                continue;
            if (!TryExtractParryArcForHint(in frame, in parry, out var srcXZ, out var centerRad, out var halfRad))
                continue;
            matchedAnyHint = true;
            if (IsPointInsideDirectionalArc(playerXZ, srcXZ, centerRad, halfRad))
                return true;
        }

        if (matchedAnyHint || !directionalParryActive)
            return false;

        return TryResolveDirectionalParryArc(in frame, ReadOnlySpan<CombatHintSpec>.Empty, directionalParryActive: true,
                out var fallbackSrcXZ, out var fallbackCenterRad, out var fallbackHalfRad)
            && IsPointInsideDirectionalArc(playerXZ, fallbackSrcXZ, fallbackCenterRad, fallbackHalfRad);
    }

    private static bool TryExtractParryArcForHint(
        in CombatFrame frame,
        in CombatHintSpec parry,
        out Vector2 sourceXZ,
        out float centerAngleRad,
        out float halfAngleRad)
    {
        sourceXZ = Vector2.Zero;
        centerAngleRad = 0f;
        halfAngleRad = 0f;

        var entityId = parry.SourceEntityId != 0UL ? parry.SourceEntityId : (frame.CurrentTarget.ObjectId ?? 0UL);
        if (entityId == 0UL
            || !FrameQuery.TryFindEntity(in frame, entityId, out var entity)
            || entity.IsHostile != true
            || entity.IsDead == true
            || entity.PositionYalms is not { } pos3D)
        {
            return false;
        }

        sourceXZ = new Vector2(pos3D.X, pos3D.Z);
        if (parry.ArcHalfAngleRad > 1e-4f && float.IsFinite(parry.DirectionRad))
        {
            centerAngleRad = parry.DirectionRad;
            halfAngleRad = Math.Clamp(parry.ArcHalfAngleRad, 0.05f, MathF.PI);
            return true;
        }

        if (entity.FacingRadians is { } facing && float.IsFinite(facing))
        {
            centerAngleRad = facing;
            halfAngleRad = DirectionalParryFrontHalfAngleRad;
            return true;
        }

        return false;
    }

    internal static bool IsPointInsideDirectionalArc(
        Vector2 pointXZ,
        Vector2 sourceXZ,
        float centerAngleRad,
        float halfAngleRad)
    {
        var delta = pointXZ - sourceXZ;
        var distSq = delta.LengthSquared();
        if (distSq <= 1e-4f)
            return false;

        var angle = MathF.Atan2(delta.X, delta.Y);
        var diff = MathF.Abs(MechanicsMath.WrapAngleRad(angle - centerAngleRad));
        return diff <= halfAngleRad;
    }

    /// <summary>向后兼容：判断玩家是否站在当前战斗目标正面 ±45° 招架弧段内。</summary>
    internal static bool IsPlayerInTargetFrontArc(in CombatFrame frame, Vector2 playerXZ)
    {
        if (frame.CurrentTarget.ObjectId is not (> 0UL and var targetId)
            || !FrameQuery.TryFindEntity(in frame, targetId, out var target)
            || target.IsHostile != true
            || target.IsDead == true
            || target.PositionYalms is not { } targetPos3D
            || target.FacingRadians is not { } targetFacing
            || !float.IsFinite(targetFacing))
        {
            return false;
        }

        return IsPointInsideDirectionalArc(playerXZ, new Vector2(targetPos3D.X, targetPos3D.Z), targetFacing, DirectionalParryFrontHalfAngleRad);
    }

}
