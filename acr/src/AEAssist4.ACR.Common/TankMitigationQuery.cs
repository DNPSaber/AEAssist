using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>坦克减伤共用的状态覆盖、Boss 高伤读条感知、队友无敌识别与范围查询（零堆分配）。</summary>
public static class TankMitigationQuery
{
    private const uint PaladinHallowedGroundStatus = 82;
    private const uint WarriorHolmgangStatus = 409;
    private const uint DarkKnightLivingDeadStatus = 810;
    private const uint DarkKnightWalkingDeadStatus = 811;
    private const uint DarkKnightUndeadRebirthStatus = 3255;
    private const uint GunbreakerSuperbolideStatus = 1836;

    /// <summary>自动减伤中「无敌是否参与」的通用设置键。</summary>
    public const string AutoInvulnSettingKey = "auto-invuln";

    /// <summary>自动减伤默认允许自动使用无敌；强制 1 血机制由 <see cref="TankHpToOneTracker"/> 单独暂缓。</summary>
    public const bool AutoInvulnDefault = true;

    /// <summary>默认坦克死刑前瞻窗口（毫秒）。</summary>
    public const long DefaultBossBusterLeadMs = 4_500;

    /// <summary>短窗个人减伤（4s 额外减伤或 6–7s 护盾/格挡）的最佳开启窗口上限（毫秒）。</summary>
    public const long ShortMitigationWindowMs = 2_400;

    /// <summary>默认近身雪仇范围半径（yalms）。</summary>
    public const float ReprisalRadiusYalms = 5f;

    /// <summary>读取自动减伤是否允许自动使用坦克无敌；设置缺失或类型不符时按默认开启处理。</summary>
    public static bool AutoInvulnEnabled(ICallbackContext? context) =>
        SettingQuery.ReadBoolOrDefault(context, AutoInvulnSettingKey, AutoInvulnDefault);

    /// <summary>时间轴存在有效事实时，坦克无敌由时间轴脚本调度，自动减伤不再把它当作大减伤使用。</summary>
    public static bool TimelineControlsInvulnerability(AcrTimelineView? timeline) =>
        timeline?.HasFacts == true;

    /// <summary>判断状态是否持续覆盖到预计命中时刻之后。</summary>
    public static bool CoversImpact(StatusSnapshot? status, long untilImpactMs) =>
        status is { } active
        && FrameQuery.IsStatusActive(in active)
        && (active.IsPermanent || active.RemainingMs is null || active.RemainingMs > untilImpactMs);

    /// <summary>检查目标身上是否存在指定状态并覆盖到预计命中时刻之后。</summary>
    public static bool HasStatusCoveringImpact(ICombatFrame frame, ulong targetObjectId, uint statusId, long untilImpactMs) =>
        targetObjectId != 0 && StatusQuery.HasActiveStatus(frame, targetObjectId, statusId, untilImpactMs);

    /// <summary>检查目标身上是否存在任意一个指定状态并覆盖到预计命中时刻之后。</summary>
    public static bool HasAnyStatusCoveringImpact(
        ICombatFrame frame,
        ulong targetObjectId,
        ReadOnlySpan<uint> statusIds,
        long untilImpactMs)
    {
        if (targetObjectId == 0)
            return false;

        for (var i = 0; i < statusIds.Length; i++)
        {
            if (StatusQuery.HasActiveStatus(frame, targetObjectId, statusIds[i], untilImpactMs))
                return true;
        }

        return false;
    }

    /// <summary>检查目标（自己或搭档坦克）是否处于任意坦克无敌状态覆盖中。</summary>
    public static bool HasAnyTankInvulnCovering(ICombatFrame frame, ulong targetObjectId, long untilImpactMs)
    {
        if (targetObjectId == 0)
            return false;

        return HasStatusCoveringImpact(frame, targetObjectId, PaladinHallowedGroundStatus, untilImpactMs)
            || HasStatusCoveringImpact(frame, targetObjectId, WarriorHolmgangStatus, untilImpactMs)
            || HasStatusCoveringImpact(frame, targetObjectId, DarkKnightLivingDeadStatus, untilImpactMs)
            || HasStatusCoveringImpact(frame, targetObjectId, DarkKnightWalkingDeadStatus, untilImpactMs)
            || HasStatusCoveringImpact(frame, targetObjectId, DarkKnightUndeadRebirthStatus, untilImpactMs)
            || HasStatusCoveringImpact(frame, targetObjectId, GunbreakerSuperbolideStatus, untilImpactMs);
    }

    /// <summary>判断当前帧中是否有周围敌对 Boss 正在对本地玩家读条不可打断的单体高伤技能，并返回最早命中的一条。</summary>
    public static bool TryFindIncomingBossTankBuster(
        ICombatFrame frame,
        long maxRemainingMs,
        out EntitySnapshot boss,
        out long remainingMs)
    {
        boss = default;
        remainingMs = long.MaxValue;
        var playerId = frame.Player.ObjectId;
        if (playerId == 0)
            return false;

        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (entity is not
                {
                    ObjectId: > 0,
                    Category: CombatEntityCategory.Hostile,
                    IsHostile: true,
                    IsDead: false,
                    IsBoss: true,
                    IsDummy: not true,
                    IsCasting: true,
                    IsCastInterruptible: not true,
                    InCombat: not false,
                    CastActionId: > 0,
                    CastRemainingMs: > 0 and var remaining
                }
                || remaining > maxRemainingMs
                || entity.CastTargetObjectId != playerId)
            {
                continue;
            }

            if (remaining < remainingMs)
            {
                boss = entity;
                remainingMs = remaining;
            }
        }

        return remainingMs != long.MaxValue;
    }

    /// <summary>判断是否存在即将在窗口内命中本地玩家的 Boss 定向读条。</summary>
    public static bool HasIncomingBossTankBuster(ICombatFrame frame, long maxRemainingMs = DefaultBossBusterLeadMs) =>
        TryFindIncomingBossTankBuster(frame, maxRemainingMs, out _, out _);

    /// <summary>判断周围是否有 Boss 正在读条不可打断的技能（指向玩家或以当前玩家为一仇目标）。</summary>
    public static bool HasBossCastThreat(ICombatFrame frame, long maxRemainingMs = DefaultBossBusterLeadMs)
    {
        var playerId = frame.Player.ObjectId;
        if (playerId == 0)
            return false;

        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (entity is not
                {
                    ObjectId: > 0,
                    Category: CombatEntityCategory.Hostile,
                    IsHostile: true,
                    IsDead: false,
                    IsBoss: true,
                    IsDummy: not true,
                    IsCasting: true,
                    IsCastInterruptible: not true,
                    InCombat: not false,
                    CastActionId: > 0,
                    CastRemainingMs: > 0 and var remaining
                }
                || remaining > maxRemainingMs)
            {
                continue;
            }

            if (entity.CastTargetObjectId == playerId
                || ((entity.CastTargetObjectId is null or 0 || entity.CastTargetObjectId == entity.ObjectId)
                    && entity.CurrentTargetObjectId == playerId))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Boss 定向死刑即将来袭但尚早于短窗时，提示常规血量兜底暂留短减给即将落地的死刑。</summary>
    public static bool ShouldHoldShortCooldownForBuster(
        ICombatFrame frame,
        long holdWindowMaxMs = DefaultBossBusterLeadMs,
        long shortWindowMs = ShortMitigationWindowMs) =>
        TryFindIncomingBossTankBuster(frame, holdWindowMaxMs, out _, out var remainingMs)
        && remainingMs > shortWindowMs;

    /// <summary>判断本次死刑请求是否应启用“长减 + 短减”分层叠加：高难本 Boss/死刑标记、高危/多段死刑或血量 ≤ 75% 时叠交，普通本默认单短减优先。</summary>
    public static bool ShouldStackTankBuster(ICombatFrame frame, in MitigationRequest request)
    {
        if (request.Severity is TimelineEventSeverity.High or TimelineEventSeverity.Lethal
            || request.IsMultiHit
            || request.Forecast is { Lethal: true })
        {
            return true;
        }

        if (frame.Encounter.IsHighEndDuty == true
            && (request.MarkerKind == DamageMarkerKind.TankBuster
                || (TargetSelection.TryFindEntity(frame, request.CasterObjectId, out var caster) && caster.IsBoss == true)))
        {
            return true;
        }

        return FrameQuery.HpPercent(frame.Player) is <= 75;
    }

    /// <summary>判断本次团伤请求是否需要高优先级允许双减（如雪仇 + 团盾）。</summary>
    public static bool ShouldStackPartyMitigation(in MitigationRequest request) =>
        request.Severity is TimelineEventSeverity.High or TimelineEventSeverity.Lethal
        || request.IsMultiHit
        || request.MarkerKind == DamageMarkerKind.MultiHitStack
        || request.Forecast is { Lethal: true };

    /// <summary>检查施法者是否在自身雪仇范围内；当请求未给出施法者 ID（如纯特效/预测）时检查周围是否存在近身敌对单位。</summary>
    public static bool CanReprisalHit(ICombatFrame frame, ulong casterObjectId, float radiusYalms = ReprisalRadiusYalms)
    {
        if (frame.Player.PositionYalms is not { } position)
            return false;

        var circle = new AoeCircle(position, radiusYalms);
        if (casterObjectId != 0)
            return TargetSelection.TryFindEntity(frame, casterObjectId, out var caster) && circle.Contains(caster);

        return FrameQuery.CountHostileHits(frame, circle, includeInvincible: true) > 0;
    }

    /// <summary>检查本地玩家周围指定半径内是否已有可命中的敌对单位携带覆盖到预计命中时刻之后的雪仇状态。</summary>
    public static bool HasNearbyReprisalCoveringImpact(
        ICombatFrame frame,
        uint reprisalStatus,
        long untilImpactMs,
        float radiusYalms = ReprisalRadiusYalms)
    {
        if (frame.Player.PositionYalms is not { } position)
            return false;

        var circle = new AoeCircle(position, radiusYalms);
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (entity is { ObjectId: > 0 and var id, IsHostile: true, IsTargetable: true, IsDead: false }
                && circle.Contains(entity)
                && HasStatusCoveringImpact(frame, id, reprisalStatus, untilImpactMs))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>判断本地玩家周围指定半径内是否存在存活且可攻击的敌对单位。</summary>
    public static bool HasEnemyInReach(ICombatFrame frame, float radiusYalms = ReprisalRadiusYalms)
    {
        if (frame.Player.PositionYalms is not { } position)
            return false;

        return FrameQuery.CountHostileHits(frame, new AoeCircle(position, radiusYalms), includeInvincible: true) > 0;
    }

    /// <summary>检查近期是否已经提交或确认过任意一项个人保命技能，避免常规血量兜底在连续帧内倾泻多个大减。</summary>
    public static bool RecentlyUsedAnyDefensive(
        ICombatFrame frame,
        in ActionCatalogEntry first,
        in ActionCatalogEntry second,
        in ActionCatalogEntry third,
        long windowMs = 2_000) =>
        FrameQuery.RecentlyUsedAction(frame, first.Key, windowMs)
        || FrameQuery.RecentlyUsedAction(frame, second.Key, windowMs)
        || FrameQuery.RecentlyUsedAction(frame, third.Key, windowMs);
}
