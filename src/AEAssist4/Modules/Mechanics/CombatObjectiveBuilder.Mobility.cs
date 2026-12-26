using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;

namespace AEAssist4.Mechanics;

/// <summary>
/// <see cref="CombatObjectiveBuilder"/> 的零分配可用离散位移能力构造、目标/队友过滤与运行态采集分部。
/// </summary>
public sealed partial class CombatObjectiveBuilder
{
    private static bool HasAuthorizedReEngageOption(in MobilityOptionBuffer options)
    {
        for (var i = 0; i < options.Count; i++)
        {
            var opt = options[i];
            if (opt.IsValid
                && !opt.IsSurvivalOnly
                && (opt.UsageFlags & (MobilityEdgeUsageFlags.ReEngage | MobilityEdgeUsageFlags.AnchorReturn)) != 0)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// 从 <see cref="JobMobilityProfile.QueryAvailable"/> 按两段式授权（常规授权 + 仅救命越权）
    /// 1:1 零堆分配映射构造 <see cref="MobilityOptionBuffer"/>。
    /// </summary>
    internal static MobilityOptionBuffer BuildMobilityOptions(
        in CombatFrame frame,
        Vector2 playerXZ,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        float nowSec,
        float safetyMargin,
        MobilityExecutionPolicy policy,
        bool hasAvoidanceContext,
        in MobilityLease lease,
        IMemApiAction? actions,
        AllyKinematicsTracker? allyKinematics = null,
        EncounterMechanicSink? sink = null)
    {
        if (policy == MobilityExecutionPolicy.Disabled
            || frame.Player.JobId is not { } job
            || frame.Player.IsDead == true
            || frame.WorldHints.ImminentSpecialMode == WorldSpecialMode.NoMovement)
        {
            return MobilityOptionBuffer.Empty;
        }

        var jobAbilities = JobMobilityProfile.ForJob(job);
        if (jobAbilities.IsEmpty)
            return MobilityOptionBuffer.Empty;

        var playerLevel = frame.Player.Level ?? 100;
        var nowMs = frame.Header.SampledAtMs;
        var normalUrgency = hasAvoidanceContext ? MobilityUrgency.MechanicAvoidance : MobilityUrgency.Routine;

        JobMobilityCandidateBuffer8 normalBuf = default;
        JobMobilityCandidateBuffer8 emergencyBuf = default;
        int normalCount;
        int emergencyCount;

        // 优先使用帧内 ActionStates；若部分职业位移技能未在 ACR 目录声明且存在 IMemApiAction，则零分配补读原生冷却与充能。
        var frameStates = frame.ActionStates.Span;
        if (actions is not null && !ContainsAllJobMobilityStates(jobAbilities, frameStates))
        {
            Span<JobMobilityActionRuntime> runtimes = stackalloc JobMobilityActionRuntime[8];
            var runtimeCount = PopulateMobilityRuntimes(jobAbilities, playerLevel, frameStates, actions, runtimes);
            Span<uint> activeStatuses = stackalloc uint[32];
            var statusCount = CollectPlayerStatusIds(in frame, activeStatuses);
            var env = BuildMobilityEnvironment(in frame, playerXZ, in domain, activeHazards, nowSec, safetyMargin, allyKinematics);

            normalCount = JobMobilityProfile.QueryAvailable(
                job, playerLevel, nowMs, MobilityUsageFlags.All, policy, normalUrgency, in lease,
                runtimes[..runtimeCount], activeStatuses[..statusCount], in env, normalBuf, assumeReadyWhenUnlisted: false);
            emergencyCount = JobMobilityProfile.QueryAvailable(
                job, playerLevel, nowMs, MobilityUsageFlags.All, policy, MobilityUrgency.MandatoryHard, in lease,
                runtimes[..runtimeCount], activeStatuses[..statusCount], in env, emergencyBuf, assumeReadyWhenUnlisted: false);
        }
        else
        {
            normalCount = JobMobilityProfile.QueryAvailable(
                in frame, MobilityUsageFlags.All, policy, normalUrgency, in lease, normalBuf, assumeReadyWhenUnlisted: false);
            emergencyCount = JobMobilityProfile.QueryAvailable(
                in frame, MobilityUsageFlags.All, policy, MobilityUrgency.MandatoryHard, in lease, emergencyBuf, assumeReadyWhenUnlisted: false);
        }

        if (normalCount == 0 && emergencyCount == 0)
            return MobilityOptionBuffer.Empty;

        var buffer = MobilityOptionBuffer.Empty;

        for (var i = 0; i < normalCount && buffer.Count < MobilityOptionBuffer.MaxOptions; i++)
            AppendCandidateOptions(in frame, playerXZ, in domain, activeHazards, nowSec, safetyMargin, in lease, in normalBuf[i], isSurvivalOnly: false, allyKinematics, sink, ref buffer);

        for (var i = 0; i < emergencyCount && buffer.Count < MobilityOptionBuffer.MaxOptions; i++)
        {
            var cand = emergencyBuf[i];
            if (ContainsActionId(normalBuf, normalCount, cand.Spec.ActionId))
                continue;
            AppendCandidateOptions(in frame, playerXZ, in domain, activeHazards, nowSec, safetyMargin, in lease, in cand, isSurvivalOnly: true, allyKinematics, sink, ref buffer);
        }

        return buffer;
    }

    private static void AppendCandidateOptions(
        in CombatFrame frame,
        Vector2 playerXZ,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        float nowSec,
        float safetyMargin,
        in MobilityLease lease,
        in JobMobilityAbilityCandidate candidate,
        bool isSurvivalOnly,
        AllyKinematicsTracker? allyKinematics,
        EncounterMechanicSink? sink,
        ref MobilityOptionBuffer buffer)
    {
        var spec = candidate.Spec;
        // 充能未知时最多按一层估计，仍允许求解器为强制救命规划这次位移。
        if (frame.ReservedDashActionId == spec.ActionId && candidate.AvailableCharges <= 1)
            isSurvivalOnly = true;
        var kinematics = spec.Kinematics == MobilityKinematicsKind.Blink
            ? MobilityEdgeKinematics.Blink
            : MobilityEdgeKinematics.SlideDash;
        var usageFlags = MapUsageFlags(spec.Usage);
        if (usageFlags == MobilityEdgeUsageFlags.None)
            return;

        var animLockSec = spec.AnimationLockMs > 0 ? spec.AnimationLockMs / 1000f : 0.60f;
        var costPenalty = ComputeMobilityUsageCostPenalty(in candidate, isSurvivalOnly);
        var maxRange = spec.CastRangeYalms > 0f ? spec.CastRangeYalms : spec.TravelDistanceYalms;

        switch (spec.TargetMode)
        {
            case MobilityTargetMode.SelfForward:
                buffer.TryAdd(new MobilityEdgeOption
                {
                    ActionId = spec.ActionId,
                    TargetMode = MobilityEdgeTargetMode.SelfForward,
                    KinematicsKind = kinematics,
                    MaxRangeYalms = spec.TravelDistanceYalms,
                    FixedDistanceYalms = spec.TravelDistanceYalms,
                    AnimationLockSec = animLockSec,
                    UsageCostPenaltyYalms = costPenalty,
                    CanBreakCast = false,
                    IsSurvivalOnly = isSurvivalOnly,
                    UsageFlags = usageFlags
                });
                break;

            case MobilityTargetMode.SelfBackward:
                buffer.TryAdd(new MobilityEdgeOption
                {
                    ActionId = spec.ActionId,
                    TargetMode = MobilityEdgeTargetMode.SelfBackward,
                    KinematicsKind = kinematics,
                    MaxRangeYalms = spec.TravelDistanceYalms,
                    FixedDistanceYalms = spec.TravelDistanceYalms,
                    AnimationLockSec = animLockSec,
                    UsageCostPenaltyYalms = costPenalty,
                    CanBreakCast = false,
                    IsSurvivalOnly = isSurvivalOnly,
                    UsageFlags = usageFlags
                });
                break;

            case MobilityTargetMode.GroundTarget:
                buffer.TryAdd(new MobilityEdgeOption
                {
                    ActionId = spec.ActionId,
                    TargetMode = MobilityEdgeTargetMode.GroundTarget,
                    KinematicsKind = kinematics,
                    MaxRangeYalms = maxRange,
                    FixedDistanceYalms = 0f,
                    AnimationLockSec = animLockSec,
                    UsageCostPenaltyYalms = costPenalty,
                    CanBreakCast = false,
                    IsSurvivalOnly = isSurvivalOnly,
                    UsageFlags = usageFlags
                });
                break;

            case MobilityTargetMode.AnchorReturn:
                if (spec.OwnedAnchorDataId != 0u
                    && TryFindOwnedEntityPosition(frame.Entities.Span, frame.Player.ObjectId, spec.OwnedAnchorDataId, out var anchorPos))
                {
                    // 未获显式 MobilityLease(ReturnToAnchor) 授权时，常规回黑魔纹交由 BlackMageAI 决策（可权衡 BTL 与 Retrace），
                    // 宿主求解器仅在致命生存避险（IsSurvivalOnly）时才考虑 7419。
                    var explicitAnchorLease = lease.IsActive
                        && (lease.ActionId == 0u || lease.ActionId == spec.ActionId)
                        && (lease.AllowedUsage & MobilityUsageFlags.ReturnToAnchor) != 0;
                    buffer.TryAdd(new MobilityEdgeOption
                    {
                        ActionId = spec.ActionId,
                        FixedTargetPosXZ = anchorPos,
                        TargetMode = MobilityEdgeTargetMode.AnchorReturn,
                        KinematicsKind = kinematics,
                        MaxRangeYalms = maxRange,
                        AnimationLockSec = animLockSec,
                        UsageCostPenaltyYalms = costPenalty,
                        CanBreakCast = false,
                        IsSurvivalOnly = isSurvivalOnly || !explicitAnchorLease,
                        UsageFlags = usageFlags
                    });
                }
                break;

            case MobilityTargetMode.TargetEnemy:
                if (TryGetCurrentAttackableTarget(in frame, out var enemyId, out var enemyPos, out var enemyHitbox, sink, rejectInvincible: spec.DealsDamage || spec.Tier == MobilityTier.Tier2Damaging))
                {
                    buffer.TryAdd(new MobilityEdgeOption
                    {
                        ActionId = spec.ActionId,
                        TargetEntityId = enemyId,
                        FixedTargetPosXZ = enemyPos,
                        TargetHitboxRadiusYalms = enemyHitbox,
                        TargetMode = MobilityEdgeTargetMode.TargetEnemy,
                        KinematicsKind = kinematics,
                        MaxRangeYalms = maxRange,
                        FixedDistanceYalms = spec.IsBackward ? spec.TravelDistanceYalms : 0f,
                        AnimationLockSec = animLockSec,
                        UsageCostPenaltyYalms = costPenalty,
                        CanBreakCast = false,
                        IsSurvivalOnly = isSurvivalOnly,
                        UsageFlags = usageFlags
                    });
                }
                break;

            case MobilityTargetMode.TargetAlly:
            {
                // 与魔纹步 7419 对齐：黑魔以太步 155 未获显式 MobilityLease 授权时，常规输出位移交由 BlackMageAI 统一决策，
                // 宿主求解器仅在致命生存避险（IsSurvivalOnly）时越权触发，消除宿主与 ACR 双管线抢占。
                var explicitAllyLease = lease.IsActive
                    && (lease.ActionId == 0u || lease.ActionId == spec.ActionId)
                    && (lease.AllowedUsage & (MobilityUsageFlags.Evade | MobilityUsageFlags.AllySnap)) != 0;
                var effectiveSurvivalOnly = isSurvivalOnly || (spec.ActionId == 155u && !explicitAllyLease);
                var minAllyDist = effectiveSurvivalOnly ? 1.5f : 5.0f;
                Span<ulong> allyIds = stackalloc ulong[3];
                Span<Vector2> allyPositions = stackalloc Vector2[3];
                var allyCount = CollectSafeAlliesForMobility(
                    in frame, playerXZ, minAllyDist, maxRange, in domain, activeHazards, nowSec, safetyMargin, allyKinematics, allyIds, allyPositions);
                for (var ai = 0; ai < allyCount && buffer.Count < MobilityOptionBuffer.MaxOptions; ai++)
                {
                    buffer.TryAdd(new MobilityEdgeOption
                    {
                        ActionId = spec.ActionId,
                        TargetEntityId = allyIds[ai],
                        FixedTargetPosXZ = allyPositions[ai],
                        TargetMode = MobilityEdgeTargetMode.TargetAlly,
                        KinematicsKind = kinematics,
                        MaxRangeYalms = maxRange,
                        AnimationLockSec = animLockSec,
                        UsageCostPenaltyYalms = effectiveSurvivalOnly ? MathF.Max(costPenalty, 6.0f) : costPenalty,
                        CanBreakCast = false,
                        IsSurvivalOnly = effectiveSurvivalOnly,
                        UsageFlags = usageFlags
                    });
                }
                break;
            }

            case MobilityTargetMode.TargetEnemyOrAlly:
                if (TryGetCurrentAttackableTarget(in frame, out var dualEnemyId, out var dualEnemyPos, out var dualEnemyHitbox, sink, rejectInvincible: spec.DealsDamage || spec.Tier == MobilityTier.Tier2Damaging))
                {
                    buffer.TryAdd(new MobilityEdgeOption
                    {
                        ActionId = spec.ActionId,
                        TargetEntityId = dualEnemyId,
                        FixedTargetPosXZ = dualEnemyPos,
                        TargetHitboxRadiusYalms = dualEnemyHitbox,
                        TargetMode = MobilityEdgeTargetMode.TargetEnemy,
                        KinematicsKind = kinematics,
                        MaxRangeYalms = maxRange,
                        FixedDistanceYalms = spec.IsBackward ? spec.TravelDistanceYalms : 0f,
                        AnimationLockSec = animLockSec,
                        UsageCostPenaltyYalms = costPenalty,
                        CanBreakCast = false,
                        IsSurvivalOnly = isSurvivalOnly,
                        UsageFlags = usageFlags
                    });
                }

                if (buffer.Count < MobilityOptionBuffer.MaxOptions)
                {
                    var minDualAllyDist = isSurvivalOnly ? 1.5f : 5.0f;
                    Span<ulong> dualAllyIds = stackalloc ulong[3];
                    Span<Vector2> dualAllyPositions = stackalloc Vector2[3];
                    var dualCount = CollectSafeAlliesForMobility(
                        in frame, playerXZ, minDualAllyDist, maxRange, in domain, activeHazards, nowSec, safetyMargin, allyKinematics, dualAllyIds, dualAllyPositions);
                    for (var ai = 0; ai < dualCount && buffer.Count < MobilityOptionBuffer.MaxOptions; ai++)
                    {
                        buffer.TryAdd(new MobilityEdgeOption
                        {
                            ActionId = spec.ActionId,
                            TargetEntityId = dualAllyIds[ai],
                            FixedTargetPosXZ = dualAllyPositions[ai],
                            TargetMode = MobilityEdgeTargetMode.TargetAlly,
                            KinematicsKind = kinematics,
                            MaxRangeYalms = maxRange,
                            AnimationLockSec = animLockSec,
                            UsageCostPenaltyYalms = costPenalty,
                            CanBreakCast = false,
                            IsSurvivalOnly = isSurvivalOnly,
                            UsageFlags = usageFlags
                        });
                    }
                }
                break;
        }
    }

    private static float ComputeMobilityUsageCostPenalty(in JobMobilityAbilityCandidate candidate, bool isSurvivalOnly)
    {
        if (isSurvivalOnly)
            return 6.0f;

        var multiChargeHeadroom = candidate.AvailableCharges >= 2 || (candidate.MaxCharges > 1 && candidate.AvailableCharges >= candidate.MaxCharges);
        return candidate.Spec.Tier switch
        {
            MobilityTier.Tier0PureUtility => multiChargeHeadroom ? 0.8f : 1.5f,
            MobilityTier.Tier1Conditional => multiChargeHeadroom ? 2.0f : 3.0f,
            MobilityTier.Tier2Damaging => multiChargeHeadroom ? 2.5f : 4.0f,
            _ => 2.5f
        };
    }

    private static MobilityEdgeUsageFlags MapUsageFlags(MobilityUsageFlags flags)
    {
        var result = MobilityEdgeUsageFlags.None;
        if ((flags & MobilityUsageFlags.Evade) != 0)
            result |= MobilityEdgeUsageFlags.Evade;
        if ((flags & MobilityUsageFlags.ReEngage) != 0)
            result |= MobilityEdgeUsageFlags.ReEngage;
        if ((flags & MobilityUsageFlags.Backstep) != 0)
            result |= MobilityEdgeUsageFlags.Backstep;
        if ((flags & MobilityUsageFlags.ReturnToAnchor) != 0)
            result |= MobilityEdgeUsageFlags.AnchorReturn;
        if ((flags & MobilityUsageFlags.AllySnap) != 0)
            result |= MobilityEdgeUsageFlags.AllySnap;
        return result;
    }

    private static bool ContainsActionId(in JobMobilityCandidateBuffer8 buffer, int count, uint actionId)
    {
        for (var i = 0; i < count; i++)
        {
            if (buffer[i].Spec.ActionId == actionId)
                return true;
        }
        return false;
    }

    private static bool ContainsAllJobMobilityStates(ReadOnlySpan<JobMobilityAbilitySpec> specs, ReadOnlySpan<ActionStateSnapshot> states)
    {
        for (var i = 0; i < specs.Length; i++)
        {
            var id = specs[i].ActionId;
            var found = false;
            for (var j = 0; j < states.Length; j++)
            {
                if (states[j].CanonicalId == id || states[j].ResolvedId == id)
                {
                    found = true;
                    break;
                }
            }
            if (!found)
                return false;
        }
        return true;
    }

    private static int PopulateMobilityRuntimes(
        ReadOnlySpan<JobMobilityAbilitySpec> specs,
        byte playerLevel,
        ReadOnlySpan<ActionStateSnapshot> frameStates,
        IMemApiAction actions,
        Span<JobMobilityActionRuntime> dest)
    {
        var count = 0;
        for (var i = 0; i < specs.Length && count < dest.Length; i++)
        {
            ref readonly var spec = ref specs[i];
            var foundInFrame = false;
            for (var j = 0; j < frameStates.Length; j++)
            {
                ref readonly var st = ref frameStates[j];
                if (st.CanonicalId != spec.ActionId && st.ResolvedId != spec.ActionId)
                    continue;
                foundInFrame = true;
                if (st.Availability != Availability.Available)
                {
                    dest[count++] = new JobMobilityActionRuntime(spec.ActionId, 0, 0, IsUnlocked: false, IsUsable: false, HasSufficientResource: false);
                    break;
                }

                var cdMs = Math.Max(0L, st.CooldownRemainingMs ?? 0L);
                var charges = st.CurrentCharges ?? (st.IsOffCooldown == true || cdMs <= 0L ? (byte)1 : (byte)0);
                dest[count++] = new JobMobilityActionRuntime(
                    spec.ActionId,
                    charges,
                    cdMs,
                    IsUnlocked: st.IsUnlocked ?? true,
                    IsUsable: st.IsUsable ?? true,
                    HasSufficientResource: st.IsResourceSufficient ?? true);
                break;
            }

            if (foundInFrame)
                continue;

            var unlocked = actions.IsUnlocked(spec.ActionId) && actions.IsLevelEnough(spec.ActionId) && playerLevel >= spec.UnlockLevel;
            var rawCharges = actions.CurrentCharges(spec.ActionId);
            var rawCd = actions.GetCooldownMs(spec.ActionId);
            var cdLong = float.IsFinite(rawCd) && rawCd > 0f ? (long)MathF.Ceiling(rawCd) : 0L;
            var effCharges = rawCharges > 0u
                ? (byte)Math.Min(rawCharges, 255u)
                : (actions.IsActionOffCooldown(spec.ActionId) && cdLong <= 0L ? (byte)1 : (byte)0);
            var resourceOk = actions.IsResourceSufficient(spec.ActionId);
            dest[count++] = new JobMobilityActionRuntime(
                spec.ActionId,
                effCharges,
                cdLong,
                IsUnlocked: unlocked,
                IsUsable: unlocked && effCharges > 0,
                HasSufficientResource: resourceOk);
        }
        return count;
    }

    private static int CollectPlayerStatusIds(in CombatFrame frame, Span<uint> dest)
    {
        var count = 0;
        var playerId = frame.Player.ObjectId;
        var statuses = frame.Statuses.Span;
        for (var i = 0; i < statuses.Length && count < dest.Length; i++)
        {
            if (statuses[i].TargetObjectId == playerId)
                dest[count++] = statuses[i].StatusId;
        }
        return count;
    }

    private static JobMobilityEnvironmentState BuildMobilityEnvironment(
        in CombatFrame frame,
        Vector2 playerXZ,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        float nowSec,
        float safetyMargin,
        AllyKinematicsTracker? allyKinematics = null)
    {
        var entities = frame.Entities.Span;
        var playerId = frame.Player.ObjectId;
        var hasEnemy = TryGetCurrentAttackableTarget(in frame, out _, out _, out _);
        Span<ulong> probeIds = stackalloc ulong[1];
        Span<Vector2> probePos = stackalloc Vector2[1];
        var hasSafeAlly = CollectSafeAlliesForMobility(in frame, playerXZ, 1.5f, 25f, in domain, activeHazards, nowSec, safetyMargin, allyKinematics, probeIds, probePos) > 0;
        var hasSelfStationAnchor = TryFindOwnedEntityPosition(entities, playerId, JobStationCatalog.LeyLinesAnchorDataId, out _);
        var hasHellsGate = TryFindOwnedEntityPosition(entities, playerId, JobStationCatalog.HellsGateAnchorDataId, out _);
        var hasLotd = false;
        byte kenki = 0;
        if (frame.JobGauge is { } gauge && frame.Player.JobId is { } jobId)
        {
            if (gauge.Kind == JobGaugeKind.Dragoon
                && JobCatalog.TryReadCustomGaugeField(jobId, in gauge, slot: 2, out var lifeActive))
            {
                hasLotd = lifeActive > 0;
            }
            else if (gauge.Kind == JobGaugeKind.Samurai
                && JobCatalog.TryReadCustomGaugeField(jobId, in gauge, slot: 0, out var kenkiVal))
            {
                kenki = (byte)Math.Clamp(kenkiVal, 0, 100);
            }
        }

        return new JobMobilityEnvironmentState(
            HasValidEnemyTarget: hasEnemy,
            HasSafeAllyTarget: hasSafeAlly,
            HasSelfStationAnchor: hasSelfStationAnchor,
            HasHellsGateAnchor: hasHellsGate,
            IsNoMovementActive: frame.WorldHints.ImminentSpecialMode == WorldSpecialMode.NoMovement,
            HasLifeOfTheDragon: hasLotd,
            SamuraiKenki: kenki,
            CurrentMp: frame.Player.CurrentMp ?? 10_000u,
            PlayerIsMoving: frame.Player.IsMoving == true);
    }

    private static bool TryGetCurrentAttackableTarget(
        in CombatFrame frame,
        out ulong targetId,
        out Vector2 targetPosXZ,
        out float hitboxRadius,
        EncounterMechanicSink? sink = null,
        bool rejectInvincible = false)
    {
        targetId = 0UL;
        targetPosXZ = Vector2.Zero;
        hitboxRadius = 0f;

        if (sink?.ForbidAllTargets == true
            || frame.CurrentTarget.ObjectId is not (> 0UL and var id)
            || !FrameQuery.TryFindEntity(in frame, id, out var ent)
            || ent.IsHostile != true
            || ent.IsDead == true
            || ent.IsTargetable == false
            || (rejectInvincible && ent.IsInvincible)
            || ent.PositionYalms is not { } pos3D)
        {
            return false;
        }

        if (sink is not null)
        {
            foreach (ref readonly var forbidden in sink.ForbiddenTargets)
                if (forbidden.EntityId != 0UL ? forbidden.EntityId == id : forbidden.DataId == ent.DataId)
                    return false;
        }

        targetId = id;
        targetPosXZ = new Vector2(pos3D.X, pos3D.Z);
        hitboxRadius = ent.HitboxRadiusYalms is { } r && float.IsFinite(r) && r >= 0f ? r : 0f;
        return true;
    }

    private static bool TryGetPrimaryTargetPose(
        in CombatFrame frame,
        out Vector2 targetPosXZ,
        out float targetFacingRad,
        out float hitboxRadius)
    {
        targetPosXZ = Vector2.Zero;
        targetFacingRad = 0f;
        hitboxRadius = 0f;

        if (frame.CurrentTarget.ObjectId is not (> 0UL and var id)
            || !FrameQuery.TryFindEntity(in frame, id, out var ent)
            || ent.IsHostile != true
            || ent.IsDead == true
            || ent.PositionYalms is not { } pos3D)
        {
            return false;
        }

        targetPosXZ = new Vector2(pos3D.X, pos3D.Z);
        targetFacingRad = ent.FacingRadians ?? 0f;
        hitboxRadius = ent.HitboxRadiusYalms is { } r && float.IsFinite(r) && r >= 0f ? r : 0f;
        return true;
    }

    private static int CollectSafeAlliesForMobility(
        in CombatFrame frame,
        Vector2 playerXZ,
        float minRangeYalms,
        float maxRangeYalms,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        float nowSec,
        float safetyMargin,
        AllyKinematicsTracker? allyKinematics,
        Span<ulong> outIds,
        Span<Vector2> outPositions)
    {
        const float AllyLeadSec = 0.5f;
        const float AllySafeHorizonSec = 4.0f;
        var cap = Math.Min(outIds.Length, outPositions.Length);
        if (cap <= 0)
            return 0;

        var playerId = frame.Player.ObjectId;
        var minRangeSq = minRangeYalms * minRangeYalms;
        var maxRangeSq = maxRangeYalms * maxRangeYalms;
        var party = frame.Party.Span;
        Span<float> scores = stackalloc float[4];
        var count = 0;
        var maxSlots = Math.Min(cap, scores.Length);

        for (var i = 0; i < party.Length; i++)
        {
            ref readonly var m = ref party[i];
            if (m.ObjectId == 0UL || m.ObjectId == playerId || m.IsDead == true || m.IsTargetable == false || m.PositionYalms is not { } pos3D)
                continue;

            var rawPos = new Vector2(pos3D.X, pos3D.Z);
            var rawDistSq = Vector2.DistanceSquared(playerXZ, rawPos);
            if (rawDistSq > maxRangeSq)
                continue;

            var predPos = rawPos;
            if (allyKinematics is not null
                && allyKinematics.TryGetKinematics(m.ObjectId, out var kin)
                && kin.HasValidVelocity
                && !kin.IsIncapacitated)
            {
                predPos = rawPos + (kin.Velocity * AllyLeadSec);
            }

            var distSq = Vector2.DistanceSquared(playerXZ, predPos);
            if (distSq < minRangeSq || distSq > maxRangeSq)
                continue;
            if (!domain.ContainsWalkable(predPos, nowSec) || !domain.ContainsWalkable(predPos, nowSec + AllySafeHorizonSec))
                continue;

            var minSdf = WorldHintsAndEdgeLogSystem.EvaluateMinHazardSdfOverWindow(
                activeHazards, predPos, nowSec, nowSec + AllySafeHorizonSec, safetyMargin);
            if (minSdf < 0f)
                continue;

            // 以安全裕度为主、轻微偏好更近的安全队友（严禁奖励超远对岸队友），并保留多个候选供 MobilityEdgePlanner 按综合代价择优。
            var score = MathF.Min(minSdf, 6.0f) - (MathF.Sqrt(distSq) * 0.05f);
            var insertAt = count;
            while (insertAt > 0 && score > scores[insertAt - 1])
                insertAt--;

            if (insertAt >= maxSlots)
                continue;

            var end = Math.Min(count, maxSlots - 1);
            for (var s = end; s > insertAt; s--)
            {
                scores[s] = scores[s - 1];
                outIds[s] = outIds[s - 1];
                outPositions[s] = outPositions[s - 1];
            }
            scores[insertAt] = score;
            outIds[insertAt] = m.ObjectId;
            outPositions[insertAt] = predPos;
            if (count < maxSlots)
                count++;
        }

        return count;
    }

    private static bool TryFindOwnedEntityPosition(
        ReadOnlySpan<EntitySnapshot> entities,
        ulong ownerId,
        uint dataId,
        out Vector2 posXZ)
    {
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var e = ref entities[i];
            if (e.DataId == dataId && e.OwnerObjectId == ownerId && e.PositionYalms is { } pos)
            {
                posXZ = new Vector2(pos.X, pos.Z);
                return true;
            }
        }

        posXZ = Vector2.Zero;
        return false;
    }

}
