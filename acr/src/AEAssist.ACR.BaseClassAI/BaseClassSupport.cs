using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist.ACR.BaseClassAI;

/// <summary>九个独立基础职业循环共享的零堆分配守卫、动作就绪、选靶、减伤与职能命令辅助。</summary>
internal static class BaseClassSupport
{
    /// <summary>基础职业循环有效等级上限。</summary>
    public const byte MaxLevelCap = 30;

    /// <summary>近战常规攻击距离（yalms）。</summary>
    public const float MeleeRange = 3f;

    /// <summary>即刻咏唱状态 ID。</summary>
    public const uint SwiftcastStatusId = 167u;

    /// <summary>返回当前有效连击的上一段动作 ID（无有效连击时为 0）。</summary>
    public static uint ActiveCombo(ICombatFrame frame) =>
        frame.Player.Combo is { RemainingMs: > 0 } active ? active.LastActionId : 0u;

    /// <summary>返回目标身上由本地玩家施加的指定状态剩余毫秒数（无有效条目时为 0）。</summary>
    public static long OwnStatusRemainingMs(ICombatFrame frame, ulong targetObjectId, uint statusId)
    {
        var playerId = frame.Player.ObjectId;
        if (playerId == 0 || targetObjectId == 0 || statusId == 0)
            return 0;

        var statuses = frame.Statuses.Span;
        var slot = frame.StatusIndex.First(statuses, targetObjectId, statusId);
        if (slot >= 0)
        {
            var max = 0L;
            for (var current = slot; current >= 0; current = frame.StatusIndex.Next(current))
            {
                if ((uint)current >= (uint)statuses.Length)
                    break;

                ref readonly var status = ref statuses[current];
                if (status.TargetObjectId == targetObjectId
                    && status.StatusId == statusId
                    && status.SourceObjectId == playerId
                    && FrameQuery.IsStatusActive(in status)
                    && status.RemainingMs is { } remaining
                    && remaining > max)
                {
                    max = remaining;
                }
            }

            return max;
        }

        if (!frame.StatusIndex.IsEmpty)
            return 0;

        var fallback = 0L;
        foreach (ref readonly var status in statuses)
        {
            if (status.TargetObjectId == targetObjectId
                && status.StatusId == statusId
                && status.SourceObjectId == playerId
                && FrameQuery.IsStatusActive(in status)
                && status.RemainingMs is { } remaining
                && remaining > fallback)
            {
                fallback = remaining;
            }
        }

        return fallback;
    }

    /// <summary>校验当前职业、存活与非 PvP，并将有效等级截断至 30 级上限（31+ 级未带水晶仍按 30 级运行）。</summary>
    public static bool TryActiveLevel(ICombatFrame frame, JobId expectedJob, out byte level)
    {
        var effective = RoutineGuard.EffectiveLevel(frame);
        level = effective > MaxLevelCap ? MaxLevelCap : effective;
        return frame.Player.JobId == expectedJob
            && frame.Player.IsDead != true
            && frame.Encounter.IsPvp != true
            && level >= 1;
    }

    /// <summary>判断当前是否允许发起攻击（已进战，或宿主允许主动开怪）。</summary>
    public static bool CanAttack(ICombatFrame frame) =>
        frame.Encounter.InCombat == true || frame.IsProactiveAttack;

    /// <summary>检查动作是否就绪、遵守 AoE 禁用开关并满足原生目标准入。</summary>
    public static bool Ready(ICombatFrame frame, in ActionCatalogEntry action, ulong? nativeTarget = null)
    {
        var state = FrameQuery.Action(frame, action.Key);
        return ActionReadyQuery.TryReadyResolved(frame, state, action, frame.AoeDisabled, out var resolvedId)
            && (action.RequiresReplacementResolution || resolvedId == action.CanonicalId)
            && ActionReadyQuery.AcceptsNativeTarget(state, nativeTarget);
    }

    /// <summary>检查敌对动作是否就绪且对目标可达。</summary>
    public static bool ReadyHostile(
        ICombatFrame frame,
        in ActionCatalogEntry action,
        in EntitySnapshot target,
        float rangeYalms,
        ulong? nativeTarget = null) =>
        Ready(frame, action, nativeTarget)
        && TargetQuery.CanReach(frame, action.Key, target, rangeYalms);

    /// <summary>检查自身动作是否就绪。</summary>
    public static bool ReadySelf(ICombatFrame frame, in ActionCatalogEntry action) =>
        Ready(frame, action);

    /// <summary>判断当前是否可以完成咏唱（可站定硬读或持有即刻咏唱）。</summary>
    public static bool CanCast(ICombatFrame frame, uint swiftcastStatusId = SwiftcastStatusId) =>
        !FrameQuery.CannotHardcast(frame)
        || StatusQuery.HasActiveStatus(frame, frame.Player.ObjectId, swiftcastStatusId);

    /// <summary>选择射程内圆形 AoE 命中敌人数最多的目标（零堆分配）。</summary>
    public static AoeTargetingDecision SelectTargetCircleAoe(
        ICombatFrame frame,
        in AoeTargetingContext targets,
        ActionCatalogKey actionKey,
        float rangeYalms,
        float radiusYalms,
        double potencyPerHit)
    {
        if (!AoeTargetingHelper.CanEvaluateAoe(frame, targets))
            return default;

        var enemies = targets.Enemies.Span;
        ulong bestId = 0;
        var bestHits = 0;
        var bestDistance = float.PositiveInfinity;

        for (var i = 0; i < enemies.Length; i++)
        {
            ref readonly var enemy = ref enemies[i];
            if (!TargetQuery.CanBeHitByAoe(enemy)
                || enemy.PositionYalms is not { } pos
                || TargetSelection.Admit(frame, enemy.ObjectId) != TargetAdmission.Admitted
                || FrameQuery.HitboxDistanceYalms(frame.Player, enemy) is not { } distance
                || distance > rangeYalms)
            {
                continue;
            }

            var hits = AoeTargetingHelper.CountCircleHits(pos, radiusYalms, enemies, requireCanBeHitByAoe: true);
            if (hits > bestHits || (hits == bestHits && hits > 0 && distance < bestDistance))
            {
                bestId = enemy.ObjectId;
                bestHits = hits;
                bestDistance = distance;
            }
        }

        return bestId != 0 && bestHits >= 2
            ? new AoeTargetingDecision(bestId, actionKey, bestHits * potencyPerHit, bestHits)
            : default;
    }

    /// <summary>默认空 AoE 选靶回调。</summary>
    public static AoeTargetingDecision NoOpAoeTargeting(
        ICombatFrame frame,
        ICallbackContext context,
        AoeTargetingContext targets)
    {
        _ = frame;
        _ = context;
        _ = targets;
        return default;
    }

    /// <summary>默认空减伤回调。</summary>
    public static MitigationAction? NoOpMitigation(
        ICombatFrame frame,
        ICallbackContext context,
        MitigationRequest request)
    {
        _ = frame;
        _ = context;
        _ = request;
        return null;
    }

    /// <summary>坦克团伤减伤：优先对 5 码内施法者施放雪仇，其次在未覆盖铁壁时施放铁壁。</summary>
    public static MitigationAction? SelectTankRaidwideMitigation(
        ICombatFrame frame,
        in MitigationRequest request,
        in ActionCatalogEntry reprisal,
        in ActionCatalogEntry rampart,
        uint reprisalStatus,
        uint rampartStatus)
    {
        if (!RangedMitigationQuery.TryTimeToImpactMs(frame, request, out var remaining)
            || remaining <= MeleeMitigationQuery.MitigationApplicationMs)
        {
            return null;
        }

        if (request.CasterObjectId != 0
            && !PendingEffectQuery.IsActionOnDebounce(frame, reprisal.Key, 1_500)
            && !TankMitigationQuery.HasStatusCoveringImpact(frame, request.CasterObjectId, reprisalStatus, remaining)
            && TargetSelection.TryFindEntity(frame, request.CasterObjectId, out var caster)
            && FrameQuery.HitboxDistanceYalms(frame.Player, caster) is { } distance
            && distance <= TankMitigationQuery.ReprisalRadiusYalms
            && ReadySelf(frame, reprisal))
        {
            return new MitigationAction(reprisal.Key, ActionTarget.Self);
        }

        if (!PendingEffectQuery.IsActionOnDebounce(frame, rampart.Key, 1_500)
            && !TankMitigationQuery.HasStatusCoveringImpact(frame, frame.Player.ObjectId, rampartStatus, remaining)
            && ReadySelf(frame, rampart))
        {
            return new MitigationAction(rampart.Key, ActionTarget.Self);
        }

        return null;
    }

    /// <summary>坦克死刑减伤：仅针对本地玩家，优先铁壁，其次可选战栗。</summary>
    public static MitigationAction? SelectTankBusterMitigation(
        ICombatFrame frame,
        in MitigationRequest request,
        in ActionCatalogEntry rampart,
        ActionCatalogEntry? extraSelf,
        uint rampartStatus,
        uint extraStatus)
    {
        var playerId = frame.Player.ObjectId;
        if (playerId == 0
            || (request.TargetObjectId != 0 && request.TargetObjectId != playerId)
            || !RangedMitigationQuery.TryTimeToImpactMs(frame, request, out var remaining)
            || remaining <= MeleeMitigationQuery.MitigationApplicationMs)
        {
            return null;
        }

        if (TankMitigationQuery.HasStatusCoveringImpact(frame, playerId, rampartStatus, remaining)
            || (extraStatus != 0 && TankMitigationQuery.HasStatusCoveringImpact(frame, playerId, extraStatus, remaining)))
        {
            return null;
        }

        if (!PendingEffectQuery.IsActionOnDebounce(frame, rampart.Key, 1_500) && ReadySelf(frame, rampart))
            return new MitigationAction(rampart.Key, ActionTarget.Self);

        if (extraSelf is { } extra
            && !PendingEffectQuery.IsActionOnDebounce(frame, extra.Key, 1_500)
            && ReadySelf(frame, extra))
        {
            return new MitigationAction(extra.Key, ActionTarget.Self);
        }

        return null;
    }

    /// <summary>团伤窗口内的自身防御兜底（残影、魔罩、守护之光）。</summary>
    public static MitigationAction? SelectSelfDefenseMitigation(
        ICombatFrame frame,
        in MitigationRequest request,
        in ActionCatalogEntry action,
        uint statusId)
    {
        if (frame.Player.ObjectId == 0
            || !RangedMitigationQuery.TryTimeToImpactMs(frame, request, out var remaining)
            || remaining <= MeleeMitigationQuery.MitigationApplicationMs
            || PendingEffectQuery.IsActionOnDebounce(frame, action.Key, 1_500)
            || StatusQuery.HasActiveStatus(frame, frame.Player.ObjectId, statusId, remaining)
            || !ReadySelf(frame, action))
        {
            return null;
        }

        return new MitigationAction(action.Key, ActionTarget.Self);
    }

    /// <summary>执行自身目标 oGCD 命名命令。</summary>
    public static NamedCommandResult ExecuteSelfCommand(
        ICombatFrame frame,
        JobId expectedJob,
        in ActionCatalogEntry action) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, action, expectedJob, minLevel: 1, maxLevel: 100);

    /// <summary>执行敌对目标 oGCD 命名命令（如牵制、昏乱）。</summary>
    public static NamedCommandResult ExecuteHostileCommand(
        ICombatFrame frame,
        JobId expectedJob,
        in ActionCatalogEntry action,
        float rangeYalms)
    {
        if (!TryActiveLevel(frame, expectedJob, out _)
            || !ActionReadyQuery.IsOffCooldownForCommand(frame, action)
            || !TargetQuery.TryHostileTarget(frame, out var target, out var native)
            || !TargetQuery.CanReach(frame, action.Key, target, rangeYalms)
            || !ActionReadyQuery.AcceptsNativeTarget(FrameQuery.Action(frame, action.Key), native))
        {
            return NamedCommandResult.Rejected;
        }

        return NamedCommandResult.Execute(
            IntentBuild.Ogcd(action.Key, target: ActionTarget.ForObjectId(target.ObjectId)).Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle });
    }
}
