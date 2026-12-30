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
        EncounterMechanicSink? sink = null,
        in CombatValueField combatValue = default,
        ReadOnlySpan<HazardPrimitive> rawHazards = default,
        float snapshotCushionSec = 0f,
        bool hasRequiredPosition = false,
        float solverHorizonSec = 0f,
        in GoalSpec effectiveGoal = default,
        bool goalIsMandatory = false,
        in HardConstraintBuffer hardConstraints = default,
        PartyPosition selfPartyPosition = PartyPosition.None,
        bool suppressPartyStack = false,
        in PartyRosterSnapshot partyRoster = default)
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

        var playerLevel = JobMobilityProfile.EffectivePlayerLevel(in frame, 100);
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
            var env = BuildMobilityEnvironment(in frame, playerXZ, in domain, activeHazards, nowSec, safetyMargin, allyKinematics, in partyRoster);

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
            AppendCandidateOptions(in frame, playerXZ, in domain, activeHazards, nowSec, safetyMargin, in lease, in normalBuf[i],
                isSurvivalOnly: false, allyKinematics, sink, in combatValue, rawHazards, snapshotCushionSec, hasAvoidanceContext, hasRequiredPosition, solverHorizonSec,
                in effectiveGoal, goalIsMandatory, in hardConstraints, selfPartyPosition, suppressPartyStack, in partyRoster, ref buffer);

        for (var i = 0; i < emergencyCount && buffer.Count < MobilityOptionBuffer.MaxOptions; i++)
        {
            var cand = emergencyBuf[i];
            if (ContainsActionId(normalBuf, normalCount, cand.Spec.ActionId))
                continue;
            AppendCandidateOptions(in frame, playerXZ, in domain, activeHazards, nowSec, safetyMargin, in lease, in cand,
                isSurvivalOnly: true, allyKinematics, sink, in combatValue, rawHazards, snapshotCushionSec, hasAvoidanceContext, hasRequiredPosition, solverHorizonSec,
                in effectiveGoal, goalIsMandatory, in hardConstraints, selfPartyPosition, suppressPartyStack, in partyRoster, ref buffer);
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
        in CombatValueField combatValue,
        ReadOnlySpan<HazardPrimitive> rawHazards,
        float snapshotCushionSec,
        bool hasAvoidanceContext,
        bool hasRequiredPosition,
        float solverHorizonSec,
        in GoalSpec effectiveGoal,
        bool goalIsMandatory,
        in HardConstraintBuffer hardConstraints,
        PartyPosition selfPartyPosition,
        bool suppressPartyStack,
        in PartyRosterSnapshot partyRoster,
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
                var effectiveSurvivalOnly = isSurvivalOnly || (spec.ActionId == 155u && !explicitAllyLease)
                    || sink is { HasPartyStackSubmission: true, Goal.IsPartyStack: false };
                var minAllyDist = effectiveSurvivalOnly ? 1.5f : 5.0f;
                var raw = rawHazards.IsEmpty ? activeHazards : rawHazards;
                var future = sink is null ? default : sink.FutureHazards;
                if (sink?.HasLocalSpreadMarker == true
                    || WorldHintsAndEdgeLogSystem.HasEscapeMarker(sink, raw, frame.Player.ObjectId, playerXZ, nowSec, nowSec + 4f, safetyMargin))
                    break;
                Span<ulong> allyIds = stackalloc ulong[3];
                Span<Vector2> allyPositions = stackalloc Vector2[3];
                Span<float> allyHitboxes = stackalloc float[3];
                var allyCount = CollectSafeAlliesForMobility(
                    in frame, playerXZ, minAllyDist, maxRange, in domain, activeHazards, nowSec, safetyMargin,
                    allyKinematics, allyIds, allyPositions, allyHitboxes, sink, raw, future, snapshotCushionSec,
                    in effectiveGoal, goalIsMandatory, in hardConstraints, selfPartyPosition, effectiveSurvivalOnly, in partyRoster);
                for (var ai = 0; ai < allyCount && buffer.Count < MobilityOptionBuffer.MaxOptions; ai++)
                {
                    buffer.TryAdd(new MobilityEdgeOption
                    {
                        ActionId = spec.ActionId,
                        TargetEntityId = allyIds[ai],
                        FixedTargetPosXZ = allyPositions[ai],
                        TargetHitboxRadiusYalms = allyHitboxes[ai],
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

                var hasAttackableTargetForMeleeUptime = spec.Job == JobId.Monk
                    && combatValue.IsActive
                    && TryGetCurrentAttackableTarget(in frame, out _, out _, out _, sink, rejectInvincible: true);
                // A pending stack must not fall through to unrestricted ally options, even without a boss target.
                var meleeStack = (effectiveGoal.IsPartyStack || sink?.HasPartyStackSubmission == true)
                    && goalIsMandatory && spec.Job is JobId.Viper or JobId.Monk;
                var allyLease = candidate.Authorization.UsedLease && lease.MatchesUsage(MobilityUsageFlags.Evade | MobilityUsageFlags.AllySnap);
                if (meleeStack || ((spec.Job == JobId.Viper || hasAttackableTargetForMeleeUptime) && !allyLease))
                {
                    if (!hasAvoidanceContext && !hasRequiredPosition && !meleeStack)
                        break;
                    var future = sink is null ? default : sink.FutureHazards;
                    var raw = rawHazards.IsEmpty ? activeHazards : rawHazards;
                    // A dash can leave an occupied area if it continuously moves out of danger.
                    var alreadyActiveUnderfoot = WorldHintsAndEdgeLogSystem.EvaluateMinHazardSdfOverWindow(
                        activeHazards, playerXZ, nowSec, nowSec, safetyMargin, snapshotCushionSec: 0f) < 0f;
                    var urgent = alreadyActiveUnderfoot || WorldHintsAndEdgeLogSystem.EvaluateMinHazardSdfOverWindow(
                        activeHazards, playerXZ, nowSec, nowSec + animLockSec, safetyMargin, snapshotCushionSec) < 0f;
                    var effectiveHorizon = solverHorizonSec > 0f ? solverHorizonSec : SolverConfig.Default.L0HorizonSafeSec;
                    var until = nowSec + (urgent ? 4f : effectiveHorizon);
                    if (sink?.HasLocalSpreadMarker == true
                        || WorldHintsAndEdgeLogSystem.HasEscapeMarker(sink, raw, frame.Player.ObjectId, playerXZ, nowSec, until, safetyMargin))
                        break;

                    var selected = default(PartyStackLanding);
                    var canStack = meleeStack && !suppressPartyStack && !isSurvivalOnly && !alreadyActiveUnderfoot
                        && candidate.AvailableCharges > 1 && (!candidate.Authorization.UsedLease || allyLease)
                        && (frame.Player.InCombat ?? frame.Encounter.InCombat) == true && frame.Encounter.IsPvp != true
                        && !frame.WorldHints.ForbiddenDirectionsActive && frame.WorldHints.ImminentSpecialMode == WorldSpecialMode.None
                        && sink?.ImminentSpecialMode == WorldSpecialMode.None
                        && PartyStackLanding.TrySelect(in frame, in domain, in effectiveGoal, goalIsMandatory, in hardConstraints,
                            sink, allyKinematics, activeHazards, raw, future, playerXZ, maxRange, nowSec, nowSec + effectiveHorizon,
                            safetyMargin, snapshotCushionSec, out selected);
                    var survivalOnly = meleeStack || isSurvivalOnly || candidate.AvailableCharges <= 1 || hasRequiredPosition || alreadyActiveUnderfoot
                        || sink is { GoalIsMandatory: true } or { ActiveBranchMask: not 0 } or { ForbiddenDirectionsActive: true }
                        || (!hasAttackableTargetForMeleeUptime
                            && !TryGetCurrentAttackableTarget(in frame, out _, out _, out _, sink, rejectInvincible: true));
                    // Keep every safe party member so melee reach and positionals can decide the winner.
                    foreach (ref readonly var member in frame.Party.Span)
                    {
                        if (buffer.Count >= MobilityOptionBuffer.MaxOptions)
                            break;
                        if (member.ObjectId == 0UL || member.ObjectId == frame.Player.ObjectId || member.IsDead == true
                            || member.IsTargetable == false || member.PositionYalms is not { } pos)
                            continue;

                        // Reuse the ally's slot so a full party retains every emergency destination.
                        var stackLanding = canStack && member.ObjectId == selected.AllyId;
                        var center = new Vector2(pos.X, pos.Z);
                        var predicted = center;
                        var hitbox = member.HitboxRadiusYalms ?? 0.5f;
                        var rescueOnly = false;
                        if (stackLanding)
                        {
                            predicted = selected.PredictedCenter;
                            hitbox = selected.Hitbox;
                        }
                        else
                        {
                            if (allyKinematics is not null && allyKinematics.TryGetKinematics(member.ObjectId, out var kin)
                                && kin.HasValidVelocity && !kin.IsIncapacitated)
                                predicted += kin.Velocity * animLockSec;
                            if (Vector2.DistanceSquared(playerXZ, predicted) < 1.5f * 1.5f
                                || WorldHintsAndEdgeLogSystem.HasEscapeMarker(sink, raw, member.ObjectId, center, nowSec, until, safetyMargin)
                                || !WorldHintsAndEdgeLogSystem.TryGetSafeEscapeLanding(in domain, activeHazards, raw, future,
                                    playerXZ, center, hitbox, maxRange, nowSec, until, safetyMargin, snapshotCushionSec, out var currentLanding, urgent))
                                continue;
                            var landing = currentLanding;
                            if (predicted != center && !WorldHintsAndEdgeLogSystem.TryGetSafeEscapeLanding(in domain, activeHazards, raw, future,
                                    playerXZ, predicted, hitbox, maxRange, nowSec, until, safetyMargin, snapshotCushionSec, out landing, urgent))
                                continue;
                            rescueOnly = survivalOnly || Vector2.DistanceSquared(playerXZ, predicted) < 5f * 5f
                                || !MobilityEdgeOption.CanMaintainMelee(in combatValue, currentLanding)
                                || !MobilityEdgeOption.CanMaintainMelee(in combatValue, landing);
                        }

                        buffer.TryAdd(new MobilityEdgeOption
                        {
                            ActionId = spec.ActionId,
                            TargetEntityId = member.ObjectId,
                            FixedTargetPosXZ = predicted,
                            TargetHitboxRadiusYalms = hitbox,
                            TargetMode = MobilityEdgeTargetMode.TargetAlly,
                            KinematicsKind = kinematics,
                            MaxRangeYalms = maxRange,
                            AnimationLockSec = animLockSec,
                            UsageCostPenaltyYalms = costPenalty,
                            StackTargetId = stackLanding ? effectiveGoal.TargetEntityId : 0UL,
                            PreferMeleeUptime = !stackLanding,
                            IsSurvivalOnly = rescueOnly,
                            UsageFlags = stackLanding ? usageFlags & ~MobilityEdgeUsageFlags.ReEngage : usageFlags
                        });
                    }
                    break;
                }

                if (buffer.Count < MobilityOptionBuffer.MaxOptions)
                {
                    var raw = rawHazards.IsEmpty ? activeHazards : rawHazards;
                    var future = sink is null ? default : sink.FutureHazards;
                    if (sink?.HasLocalSpreadMarker == true
                        || WorldHintsAndEdgeLogSystem.HasEscapeMarker(sink, raw, frame.Player.ObjectId, playerXZ, nowSec, nowSec + 4f, safetyMargin))
                        break;
                    var minDualAllyDist = isSurvivalOnly ? 1.5f : 5.0f;
                    Span<ulong> dualAllyIds = stackalloc ulong[3];
                    Span<Vector2> dualAllyPositions = stackalloc Vector2[3];
                    Span<float> dualAllyHitboxes = stackalloc float[3];
                    var dualCount = CollectSafeAlliesForMobility(
                        in frame, playerXZ, minDualAllyDist, maxRange, in domain, activeHazards, nowSec, safetyMargin,
                        allyKinematics, dualAllyIds, dualAllyPositions, dualAllyHitboxes, sink, raw, future, snapshotCushionSec,
                        in effectiveGoal, goalIsMandatory, in hardConstraints, selfPartyPosition, isSurvivalOnly, in partyRoster);
                    for (var ai = 0; ai < dualCount && buffer.Count < MobilityOptionBuffer.MaxOptions; ai++)
                    {
                        buffer.TryAdd(new MobilityEdgeOption
                        {
                            ActionId = spec.ActionId,
                            TargetEntityId = dualAllyIds[ai],
                            FixedTargetPosXZ = dualAllyPositions[ai],
                            TargetHitboxRadiusYalms = dualAllyHitboxes[ai],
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
        AllyKinematicsTracker? allyKinematics = null,
        in PartyRosterSnapshot partyRoster = default)
    {
        var entities = frame.Entities.Span;
        var playerId = frame.Player.ObjectId;
        var hasEnemy = TryGetCurrentAttackableTarget(in frame, out _, out _, out _);
        Span<ulong> probeIds = stackalloc ulong[1];
        Span<Vector2> probePos = stackalloc Vector2[1];
        Span<float> probeHitbox = stackalloc float[1];
        var hasSafeAlly = CollectSafeAlliesForMobility(in frame, playerXZ, 1.5f, 25f, in domain, activeHazards, nowSec, safetyMargin, allyKinematics, probeIds, probePos, probeHitbox, partyRoster: in partyRoster) > 0;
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
            PlayerIsMoving: frame.Player.IsMoving == true)
        {
            BeastmasterTp = frame.JobGauge?.Beastmaster?.TpGauge ?? 0
        };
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
        Span<Vector2> outPositions,
        Span<float> outHitboxes,
        EncounterMechanicSink? sink = null,
        ReadOnlySpan<HazardPrimitive> rawHazards = default,
        ReadOnlySpan<HazardPrimitive> futureHazards = default,
        float snapshotCushionSec = 0f,
        in GoalSpec effectiveGoal = default,
        bool goalIsMandatory = false,
        in HardConstraintBuffer hardConstraints = default,
        PartyPosition selfPartyPosition = PartyPosition.None,
        bool allowSurvivalOnlyConstraintDeferral = false,
        in PartyRosterSnapshot partyRoster = default)
    {
        const float AllyLeadSec = 0.5f;
        const float AllySafeHorizonSec = 4.0f;
        var cap = Math.Min(Math.Min(outIds.Length, outPositions.Length), outHitboxes.Length);
        if (cap <= 0)
            return 0;

        var playerId = frame.Player.ObjectId;
        var effectiveSelfPos = selfPartyPosition != PartyPosition.None
            ? selfPartyPosition
            : (partyRoster.SelfPosition != PartyPosition.None ? partyRoster.SelfPosition : frame.Player.PartyPosition);
        var groupedStackActive = WorldHintsAndEdgeLogSystem.IsGroupedStackMechanicActive(sink, in effectiveGoal, nowSec);
        var hasSpatialConstraints = goalIsMandatory || !hardConstraints.IsEmpty || (sink is not null && sink.ActiveBranchMask != 0);
        var minRangeSq = minRangeYalms * minRangeYalms;
        var maxRangeSq = maxRangeYalms * maxRangeYalms;
        var party = frame.Party.Span;
        Span<float> scores = stackalloc float[4];
        var count = 0;
        var maxSlots = Math.Min(cap, scores.Length);
        var dwellEndSec = nowSec + AllySafeHorizonSec;
        var raw = rawHazards.IsEmpty ? activeHazards : rawHazards;

        for (var i = 0; i < party.Length; i++)
        {
            ref readonly var m = ref party[i];
            if (m.ObjectId == 0UL || m.ObjectId == playerId || m.IsDead == true || m.IsTargetable == false || m.PositionYalms is not { } pos3D)
                continue;

            var rawPos = new Vector2(pos3D.X, pos3D.Z);
            var rawDistSq = Vector2.DistanceSquared(playerXZ, rawPos);
            if (rawDistSq > maxRangeSq)
                continue;

            if (WorldHintsAndEdgeLogSystem.HasEscapeMarker(sink, raw, m.ObjectId, rawPos, nowSec, dwellEndSec, safetyMargin))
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

            var hitbox = m.HitboxRadiusYalms ?? 0.5f;
            var actualEnd = MovementActionCatalog.ComputeTargetDashDestination(
                new Vector3(playerXZ.X, 0f, playerXZ.Y), new Vector3(predPos.X, 0f, predPos.Y), hitbox);
            var landingXZ = new Vector2(actualEnd.X, actualEnd.Z);
            if (!domain.ContainsWalkable(predPos, nowSec) || !domain.ContainsWalkable(predPos, dwellEndSec)
                || !domain.ContainsWalkable(landingXZ, nowSec) || !domain.ContainsWalkable(landingXZ, dwellEndSec))
                continue;

            var minSdf = MathF.Min(
                WorldHintsAndEdgeLogSystem.EvaluateMinHazardSdfOverWindow(activeHazards, predPos, nowSec, dwellEndSec, safetyMargin, snapshotCushionSec),
                WorldHintsAndEdgeLogSystem.EvaluateMinHazardSdfOverWindow(activeHazards, landingXZ, nowSec, dwellEndSec, safetyMargin, snapshotCushionSec));
            if (minSdf < 0f)
                continue;
            if (!raw.IsEmpty && raw != activeHazards
                && (WorldHintsAndEdgeLogSystem.EvaluateMinHazardSdfOverWindow(raw, predPos, nowSec, dwellEndSec, safetyMargin, snapshotCushionSec) < 0f
                    || WorldHintsAndEdgeLogSystem.EvaluateMinHazardSdfOverWindow(raw, landingXZ, nowSec, dwellEndSec, safetyMargin, snapshotCushionSec) < 0f))
                continue;
            if (!futureHazards.IsEmpty
                && (WorldHintsAndEdgeLogSystem.EvaluateMinHazardSdfOverWindow(futureHazards, predPos, nowSec, dwellEndSec, safetyMargin, snapshotCushionSec) < 0f
                    || WorldHintsAndEdgeLogSystem.EvaluateMinHazardSdfOverWindow(futureHazards, landingXZ, nowSec, dwellEndSec, safetyMargin, snapshotCushionSec) < 0f))
                continue;

            // S2：存在强制目标/硬约束/分摊分组时，过滤会带离已满足约束、落入其他槽位或异组分摊的队友。
            // 仅救命（IsSurvivalOnly）候选保留供 MobilityEdgePlanner 在真实生存危局下裁决，仍强制排除其他槽位与异组分摊。
            if (hasSpatialConstraints
                && !allowSurvivalOnlyConstraintDeferral
                && !WorldHintsAndEdgeLogSystem.IsDisplacementDestinationAllowedBySpatialConstraints(
                    in effectiveGoal,
                    goalIsMandatory,
                    in hardConstraints,
                    sink,
                    hasChoreographyBranchRegions: false,
                    default,
                    0,
                    playerXZ,
                    landingXZ,
                    nowSec,
                    allowProgressTowardUnsatisfied: true))
            {
                continue;
            }
            if (WorldHintsAndEdgeLogSystem.IsLandingInsideOtherSlotAnchor(sink, in effectiveGoal, in hardConstraints, landingXZ))
                continue;
            var allyPartyPos = partyRoster.TryGetPosition(m.ObjectId, out var resolvedAllyPos)
                ? resolvedAllyPos
                : m.ResolvedPartyPosition;
            if (groupedStackActive
                && PartyGroupHelper.AreOppositeLightParties(effectiveSelfPos, allyPartyPos)
                && !WorldHintsAndEdgeLogSystem.AreMandatorySpatialConstraintsSatisfied(in effectiveGoal, goalIsMandatory, in hardConstraints, landingXZ, nowSec))
            {
                continue;
            }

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
                outHitboxes[s] = outHitboxes[s - 1];
            }
            scores[insertAt] = score;
            outIds[insertAt] = m.ObjectId;
            outPositions[insertAt] = predPos;
            outHitboxes[insertAt] = hitbox;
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
