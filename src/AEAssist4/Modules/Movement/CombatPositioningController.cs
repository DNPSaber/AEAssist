using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;

namespace AEAssist4.Movement;

/// <summary>
/// 3D 走廊、高低差地形与拐角视线绕障战斗走位控制器：
/// 在 4 人本走廊拉怪、跨区域远距接敌、存在显著高度差或视线被墙柱遮挡时主导 3D Navex 寻路与安全接近；
/// 当机制避险启用移动控制且处于无 3D 障碍的平面首领场地（或机制当帧主动避险/保锁）时主动礼让，消除双脑站位冲突。
/// </summary>
public sealed class CombatPositioningController : ICombatFrameConsumer, ICombatPositioningSource
{
    /// <summary>停止移动后的最小驻留防抖时长（秒）。</summary>
    public const float StopHoldDurationSec = 0.5f;

    /// <summary>进入 Navex 寻路模式的水平距离迟滞上限（yalms）。</summary>
    public const float NavexEnterDistanceYalms = 10.5f;

    /// <summary>退出 Navex 寻路回切直行的水平距离迟滞下限（yalms）。</summary>
    public const float NavexExitDistanceYalms = 7.5f;

    /// <summary>视线恢复清晰后退出 Navex 模式前需连续保持的最短时长（秒）。</summary>
    public const float NavexLosClearExitHoldSec = 0.35f;

    /// <summary>既往视线通畅的目标在地面视线查询变阻时，切入 <c>los_blocked</c> 前需持续保持的最短防抖时长（秒）。</summary>
    public const float GroundLosBlockedDebounceSec = 0.25f;

    /// <summary>Navex 寻路期间锁定锚点实体移动超过该距离才重算落点，避免随玩家移动旋转漂移。</summary>
    public const float NavexAnchorRecomputeMoveYalms = 2.0f;

    /// <summary>触发 Navex 寻路与 3D 高度差覆写的最小高度差（yalms）。</summary>
    public const float NavexHeightDeltaThresholdYalms = 2.0f;

    /// <summary>允许纳入战斗走位目标筛选的最大垂直高度差（yalms），过滤多层副本上下层不可达敌对单位。</summary>
    public const float MaxTargetVerticalDeltaYalms = 15f;

    /// <summary>触发亲信坦克兜底跟随的水平距离阈值（yalms）。</summary>
    public const float NpcTankFallbackDistanceYalms = 12.0f;

    /// <summary>亲信坦克兜底跟随时的后方错位距离（yalms）。</summary>
    public const float NpcTankTrailOffsetYalms = 4.0f;

    /// <summary>技能超距/视线受阻反馈有效时长（毫秒）。</summary>
    public const long RangeFeedbackTtlMs = 1_500L;

    /// <summary>角色 3D 物理视线检测眼高抬升（对齐 FFXIV 客户端 ActionManager 约 +2.0y 视线高度，避开地面 0x4000 碰撞面与低矮栏杆）。</summary>
    internal const float CollisionLosEyeHeightYalms = 2.0f;

    /// <summary>角色 3D 物理视线检测胸高回退抬升（应对低矮拱门/洞窟顶棚）。</summary>
    internal const float CollisionLosChestHeightYalms = 1.0f;

    private const float TankEnterRangeYalms = 2.8f;
    private const float TankStopRangeYalms = 2.0f;
    private const float MeleeEnterRangeYalms = 2.8f;
    private const float MeleeStopRangeYalms = 1.8f;
    private const float DefaultRangedEnterRangeYalms = 21.0f;
    internal const float DefaultRangedStopRangeYalms = 17.0f;
    private const float RangedCloseAoeEnterRangeYalms = 11.0f;
    private const float RangedCloseAoeStopRangeYalms = 8.0f;
    private const float HealerTankEnterRangeYalms = 20.0f;
    private const float HealerTankStopRangeYalms = 15.0f;
    private const float NpcTankFallbackMaxHpRatio = 1.15f;
    private const float DragAggroHostileProximityYalms = 8.0f;
    private const float DragAggroEnterTankRangeYalms = 5.0f;
    private const float DragAggroStopTankRangeYalms = 3.0f;
    private const float DragAggroStandOffsetYalms = 2.2f;
    private const float HazardSafetyMarginYalms = 0.35f;
    private const float PackClusterRadiusYalms = 10.0f;
    private const float MinEffectiveMoveDeltaYalms = 0.45f;
    private const float MaxSearchFromPlayerYalms = 35.0f;
    private static readonly Vector3 LosSnapHalfExtents = new(3.0f, 4.0f, 3.0f);
    private const int MaxCapturedHostiles = 64;
    private const int MaxCapturedParty = 8;
    private const int MaxCapturedEnemyList = 32;

    private readonly CombatPositioningGoalChannel? _goalChannel;
    private readonly IMemApiCollision? _collision;
    private readonly Func<Vector3, Vector3, bool>? _collisionHasLoS;
    private readonly Func<Vector3, Vector3, bool>? _actorCollisionHasLoS;
    private readonly Func<Vector3, float?>? _collisionGroundYResolver;
    private readonly CorridorNavexRouter _router = new();

    // 帧快照缓存（零堆分配，由 OnCombatFrame 写入、UpdateFromCapturedFrame 消费）。
    private readonly EntitySnapshot[] _capturedHostiles = new EntitySnapshot[MaxCapturedHostiles];
    private readonly PartyMemberSnapshot[] _capturedParty = new PartyMemberSnapshot[MaxCapturedParty];
    private readonly ulong[] _capturedEnemyListIds = new ulong[MaxCapturedEnemyList];
    private int _capturedHostileCount;
    private int _capturedPartyCount;
    private int _capturedEnemyListCount;
    private CombatFrameHeader _capturedHeader;
    private PlayerSnapshot _capturedPlayer;
    private EncounterSnapshot _capturedEncounter;
    private CurrentTargetSnapshot _capturedCurrentTarget;
    private float _capturedPrimaryActionRange;
    private bool _capturedHasCloseAoeAction;
    private bool _capturedAoeDisabled;
    private bool _hasCapturedFrame;

    private IMemApiNavigation? _cachedNavigation;
    private CorridorNavQueries _cachedNavQueries;

    private enum HealerMoveIntent : byte
    {
        None = 0,
        FollowTank = 1,
        EngageTarget = 2
    }

    private readonly record struct RoleEngagementPlan(
        bool NeedMoveToStart,
        bool SatisfiedToStop,
        Vector3 DesiredDest,
        Vector3 NavexAnchorPos,
        float GoalMinRange,
        float GoalMaxRange,
        float EffectiveStopRange,
        bool UseMeleeRingGoal,
        string Reason);

    private readonly record struct DiagBase(
        bool Enabled,
        bool HasCapturedFrame,
        int HostileCount,
        bool PartyOrPlayerInCombat,
        JobRole EffectiveRole,
        CombatPositioningDutyContext DutyContext);

    private bool _isMoving;
    private bool _isDraggingAggroToTank;
    private float _stopHoldUntilSec = float.NegativeInfinity;
    private ulong _lastTrackedTargetId;
    private HealerMoveIntent _healerIntent;

    /// <summary>构造战斗走位控制器。</summary>
    public CombatPositioningController(CombatPositioningGoalChannel? goalChannel = null, IMemApiCollision? collision = null)
    {
        _goalChannel = goalChannel;
        _collision = collision;
        _collisionHasLoS = collision is null ? null : collision.HasLineOfSight;
        _actorCollisionHasLoS = collision is null ? null : HasActorCollisionLineOfSight;
        _collisionGroundYResolver = collision is null ? null : TryResolveCollisionGroundY;
    }

    /// <inheritdoc />
    public bool RequiresFullFrameSampling => false;

    /// <inheritdoc />
    public CombatPositioningRequest LatestCombatPositioningRequest { get; private set; } = CombatPositioningRequest.None;

    /// <summary>最近一次评估的零分配诊断快照。</summary>
    public CombatPositioningDiagnostics LastDiagnostics { get; private set; } = CombatPositioningDiagnostics.None;

    /// <summary>最近一次观测到的玩家或小队是否处于交战状态。</summary>
    public bool LastPartyOrPlayerInCombat { get; private set; }

    /// <summary>最近一次评估是否仍处于移动滞后区间内。</summary>
    public bool IsMovingState => _isMoving;

    /// <summary>
    /// 按真实职业解析有效职能：游戏 <c>ClassJob.Role</c> 将远敏与法系都报为 3（RangedDps），
    /// 必须用 <see cref="JobId"/> 区分法系读条职业，避免法系失去读条保护或误收紧到远敏近距 AoE 射程。
    /// </summary>
    public static JobRole ResolveEffectiveRole(JobId? jobId, JobRole? fallbackRole) => jobId switch
    {
        JobId.Thaumaturge or JobId.Arcanist or JobId.BlackMage or JobId.Summoner or JobId.RedMage or JobId.Pictomancer or JobId.BlueMage => JobRole.MagicDps,
        JobId.Archer or JobId.Bard or JobId.Machinist or JobId.Dancer => JobRole.RangedDps,
        JobId.Conjurer or JobId.WhiteMage or JobId.Scholar or JobId.Astrologian or JobId.Sage => JobRole.Healer,
        JobId.Gladiator or JobId.Marauder or JobId.Paladin or JobId.Warrior or JobId.DarkKnight or JobId.Gunbreaker => JobRole.Tank,
        JobId.Pugilist or JobId.Lancer or JobId.Rogue or JobId.Monk or JobId.Dragoon or JobId.Ninja or JobId.Samurai or JobId.Reaper or JobId.Viper => JobRole.MeleeDps,
        _ => fallbackRole ?? JobRole.None
    };

    /// <summary>
    /// 判定本帧是否应将平面战斗站位礼让给机制避险模块（消除双脑打架与微抖动）：
    /// 机制未开移动控制时不礼让；存在 3D 视线阻断或显著高度差时仅在机制主动保命/锁向帧暂让，其余时刻保留 3D Navex 绕障与爬坡；
    /// 平面首领场地内无 3D 障碍时全权礼让机制避险；走廊清怪期仅在机制主动驱动/保锁时礼让。
    /// </summary>
    public static bool ShouldYieldToPlanarMechanics(
        in CombatPositioningDutyContext dutyContext,
        in CombatPositioningMechanicsContext mechanicsContext,
        bool losClear,
        bool hasElevationObstacle)
    {
        if (!mechanicsContext.IsControlMovementEnabled)
            return false;

        if (!losClear || hasElevationObstacle)
            return mechanicsContext.IsMicroActivelyDriving;

        var inPlanarBossArena = (dutyContext.IsBossArena && dutyContext.IsInsideBossArena)
            || mechanicsContext.HasActiveBoundedArena
            || (mechanicsContext.IsBossEngaged && !dutyContext.IsNonBossCombatHold);
        return inPlanarBossArena || mechanicsContext.IsMicroActivelyDriving;
    }

    /// <summary>复位全部迟滞锁与缓存状态。</summary>
    public void Reset()
    {
        _isMoving = false;
        _isDraggingAggroToTank = false;
        _healerIntent = HealerMoveIntent.None;
        _stopHoldUntilSec = float.NegativeInfinity;
        _lastTrackedTargetId = 0UL;
        _router.ResetAll();
        _goalChannel?.Clear();
        LastPartyOrPlayerInCombat = false;
        LatestCombatPositioningRequest = CombatPositioningRequest.None;
        LastDiagnostics = CombatPositioningDiagnostics.None;
    }

    /// <inheritdoc />
    public void OnCombatFrame(in CombatFrame frame, bool isCombatPaused, bool isCombatStopped)
    {
        if (frame.Player.PositionYalms is null)
        {
            OnFrameUnavailable();
            return;
        }

        _capturedHeader = frame.Header;
        _capturedPlayer = frame.Player;
        _capturedEncounter = frame.Encounter;
        _capturedCurrentTarget = frame.CurrentTarget;

        var partySpan = frame.Party.Span;
        _capturedPartyCount = Math.Min(partySpan.Length, MaxCapturedParty);
        partySpan[.._capturedPartyCount].CopyTo(_capturedParty);

        _capturedHostileCount = CaptureLiveHostiles(frame.Entities.Span, frame.Player.ObjectId, frame.Player.PositionYalms, _capturedHostiles);
        _capturedEnemyListCount = CaptureEnemyListIds(frame.EnemyList, _capturedEnemyListIds);

        var effectiveRole = ResolveEffectiveRole(frame.Player.JobId, frame.Player.Role);
        InspectActionRanges(frame.ActionStates.Span, effectiveRole, out _capturedPrimaryActionRange, out _capturedHasCloseAoeAction);
        _capturedAoeDisabled = frame.AoeDisabled;
        _hasCapturedFrame = true;
    }

    /// <inheritdoc />
    public void OnFrameUnavailable()
    {
        _hasCapturedFrame = false;
        _capturedHostileCount = 0;
        _capturedPartyCount = 0;
        _capturedEnemyListCount = 0;
        _capturedAoeDisabled = false;
        Reset();
    }

    /// <summary>基于最近捕获的战斗帧、实时副本上下文、机制平面上下文与活跃危险原语更新当帧战斗走位请求。</summary>
    public CombatPositioningRequest UpdateFromCapturedFrame(
        in CombatPositioningDutyContext dutyContext,
        in CombatPositioningRangeFeedback rangeFeedback,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        IMemApiNavigation? navigation,
        float nowSec,
        bool enabled,
        float hazardSafetyMarginYalms = HazardSafetyMarginYalms,
        float hardHazardSafetyMarginYalms = HazardSafetyMarginYalms,
        in CombatPositioningNavexFeedback navexFeedback = default,
        in CombatPositioningMechanicsContext mechanicsContext = default)
    {
        if (!enabled)
        {
            var role = _hasCapturedFrame ? ResolveEffectiveRole(_capturedPlayer.JobId, _capturedPlayer.Role) : JobRole.None;
            Reset();
            return RecordInactive(new DiagBase(false, _hasCapturedFrame, _capturedHostileCount, false, role, dutyContext), false, "Disabled");
        }

        if (!_hasCapturedFrame)
        {
            Reset();
            return RecordInactive(new DiagBase(true, false, 0, false, JobRole.None, dutyContext), false, "NoFrame");
        }

        var navQueries = CorridorNavQueries.None;
        if (navigation is { IsAvailable: true, IsGroundReady: true })
        {
            if (!ReferenceEquals(_cachedNavigation, navigation))
            {
                _cachedNavigation = navigation;
                _cachedNavQueries = new CorridorNavQueries(
                    navigation.QueryGroundHasLineOfSight,
                    p => navigation.QueryGroundContains(p),
                    navigation.QueryGroundIsConnected,
                    p => navigation.QueryGroundNearestPoint(p, LosSnapHalfExtents));
            }
            navQueries = _cachedNavQueries;
        }

        var req = EvaluateCore(
            _capturedHeader.SampledAtMs, in _capturedPlayer, in _capturedEncounter, in _capturedCurrentTarget,
            _capturedParty.AsSpan(0, _capturedPartyCount),
            _capturedHostiles.AsSpan(0, _capturedHostileCount),
            _capturedEnemyListIds.AsSpan(0, _capturedEnemyListCount),
            _capturedPrimaryActionRange, _capturedHasCloseAoeAction, _capturedAoeDisabled,
            in dutyContext, in rangeFeedback, activeHazards, in navQueries, in navexFeedback, in mechanicsContext,
            nowSec, enabled, hazardSafetyMarginYalms, hardHazardSafetyMarginYalms);

        LatestCombatPositioningRequest = req;
        return req;
    }

    /// <summary>纯输入单帧求值入口（零分配主路径，便于离线与单元测试直接驱动）。</summary>
    public CombatPositioningRequest Evaluate(
        in CombatFrame frame,
        in CombatPositioningDutyContext dutyContext,
        in CombatPositioningRangeFeedback rangeFeedback,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        Func<Vector3, Vector3, bool>? hasLineOfSight,
        float nowSec,
        bool enabled = true,
        float hazardSafetyMarginYalms = HazardSafetyMarginYalms,
        float hardHazardSafetyMarginYalms = HazardSafetyMarginYalms,
        Func<Vector3, bool>? isPointWalkable = null,
        Func<Vector3, Vector3, bool>? isConnected = null,
        Func<Vector3, Vector3?>? nearestWalkablePoint = null,
        in CombatPositioningNavexFeedback navexFeedback = default,
        in CombatPositioningMechanicsContext mechanicsContext = default)
    {
        var effectiveRole = ResolveEffectiveRole(frame.Player.JobId, frame.Player.Role);
        InspectActionRanges(frame.ActionStates.Span, effectiveRole, out var primaryRange, out var hasCloseAoe);
        var hCount = CaptureLiveHostiles(frame.Entities.Span, frame.Player.ObjectId, frame.Player.PositionYalms, _capturedHostiles);
        var elCount = CaptureEnemyListIds(frame.EnemyList, _capturedEnemyListIds);
        var navQueries = new CorridorNavQueries(hasLineOfSight, isPointWalkable, isConnected, nearestWalkablePoint);

        var player = frame.Player;
        var encounter = frame.Encounter;
        var currentTarget = frame.CurrentTarget;
        var req = EvaluateCore(
            frame.Header.SampledAtMs, in player, in encounter, in currentTarget,
            frame.Party.Span, _capturedHostiles.AsSpan(0, hCount), _capturedEnemyListIds.AsSpan(0, elCount),
            primaryRange, hasCloseAoe, frame.AoeDisabled,
            in dutyContext, in rangeFeedback, activeHazards, in navQueries, in navexFeedback, in mechanicsContext,
            nowSec, enabled, hazardSafetyMarginYalms, hardHazardSafetyMarginYalms);

        LatestCombatPositioningRequest = req;
        return req;
    }

    private CombatPositioningRequest EvaluateCore(
        long sampledAtMs,
        in PlayerSnapshot player,
        in EncounterSnapshot encounter,
        in CurrentTargetSnapshot currentTarget,
        ReadOnlySpan<PartyMemberSnapshot> party,
        ReadOnlySpan<EntitySnapshot> liveHostiles,
        ReadOnlySpan<ulong> enemyListIds,
        float primaryActionRange,
        bool hasCloseAoeAction,
        bool aoeDisabled,
        in CombatPositioningDutyContext dutyContext,
        in CombatPositioningRangeFeedback rangeFeedback,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        in CorridorNavQueries nav,
        in CombatPositioningNavexFeedback navexFeedback,
        in CombatPositioningMechanicsContext mechanicsContext,
        float nowSec,
        bool enabled,
        float hazardSafetyMarginYalms,
        float hardHazardSafetyMarginYalms)
    {
        var role = ResolveEffectiveRole(player.JobId, player.Role);
        var diag = new DiagBase(enabled, true, liveHostiles.Length, false, role, dutyContext);

        if (!enabled)
        {
            Reset();
            return RecordInactive(in diag, false, "Disabled");
        }

        if (!dutyContext.IsDutyFlowEnabled
            || !dutyContext.IsActive
            || (!dutyContext.IsNonBossCombatHold && !(dutyContext.IsBossArena && dutyContext.IsInsideBossArena)))
        {
            Reset();
            return RecordInactive(in diag, false, "NotCombatHold");
        }

        if (encounter.IsPvp == true || encounter.IsBetweenAreas == true || player.IsDead == true
            || player.PositionYalms is not { } playerPos || !CorridorNavexRouter.IsFinite(playerPos))
        {
            var skip = encounter.IsPvp == true ? "Pvp"
                : encounter.IsBetweenAreas == true ? "BetweenAreas"
                : player.IsDead == true ? "PlayerDead" : "InvalidPlayerPos";
            Reset();
            return RecordInactive(in diag, false, skip);
        }

        var localInCombat = player.InCombat == true || encounter.InCombat == true;
        var partyOrPlayerInCombat = localInCombat || HasAnyEngagedHostile(liveHostiles, player.ObjectId, party, enemyListIds);
        LastPartyOrPlayerInCombat = partyOrPlayerInCombat;
        diag = diag with { PartyOrPlayerInCombat = partyOrPlayerInCombat };
        if (!partyOrPlayerInCombat && !(dutyContext.IsNonBossCombatHold && liveHostiles.Length > 0))
        {
            Reset();
            return RecordInactive(in diag, false, "NotInCombat");
        }

        var prefMargin = float.IsFinite(hazardSafetyMarginYalms) && hazardSafetyMarginYalms >= 0f ? hazardSafetyMarginYalms : HazardSafetyMarginYalms;

        // 1. 选择战斗锚点目标：当前目标 → 最近已进战/仇恨列表/锁队友敌对 → 亲信坦克兜底。
        if (!TrySelectCombatTarget(in player, currentTarget.ObjectId ?? 0UL, party, liveHostiles, enemyListIds, localInCombat, in dutyContext, out var target))
        {
            if (ShouldYieldToPlanarMechanics(in dutyContext, in mechanicsContext, losClear: true, hasElevationObstacle: false))
            {
                ClearMovementLatches(armStopHold: false, nowSec: 0f);
                return RecordInactive(in diag, false, "YieldToPlanarMechanics");
            }

            return TryBuildNpcTankFallback(
                in diag, player.ObjectId, playerPos, party, liveHostiles.Length > 0, localInCombat,
                in dutyContext, activeHazards, nav.HasLineOfSight, nowSec, prefMargin,
                mechanicsContext.RequiresVerifiedPath, in navexFeedback);
        }

        var targetPos = target.PositionYalms!.Value;
        var targetHitboxDist = FrameQuery.HitboxDistanceYalms(player, target) ?? CorridorNavexRouter.HorizontalDistance(playerPos, targetPos);
        var combinedHitbox = MathF.Max(0f, player.HitboxRadiusYalms ?? 0.5f) + MathF.Max(0f, target.HitboxRadiusYalms ?? 0.5f);

        var feedbackValid = rangeFeedback.AtMs > 0
            && (sampledAtMs - rangeFeedback.AtMs) is >= 0L and <= RangeFeedbackTtlMs
            && (rangeFeedback.IsOutOfRange || rangeFeedback.IsLineOfSightBlocked)
            && (rangeFeedback.TargetObjectId == 0UL || rangeFeedback.TargetObjectId == target.ObjectId);
        var feedbackLosBlocked = feedbackValid && rangeFeedback.IsLineOfSightBlocked;
        var feedbackOutOfRange = feedbackValid && rangeFeedback.IsOutOfRange;

        if (_lastTrackedTargetId != 0UL && _lastTrackedTargetId != target.ObjectId)
        {
            _stopHoldUntilSec = float.NegativeInfinity;
            _router.ResetForTargetSwitch();
        }
        _lastTrackedTargetId = target.ObjectId;

        var hasCollisionLos = _collision is { IsAvailable: true } && _actorCollisionHasLoS is not null;
        var suppressNavmeshEdgeLosInBossArena = mechanicsContext.HasActiveBoundedArena
            || (dutyContext.IsBossArena && dutyContext.IsInsideBossArena && targetHitboxDist <= MeleeEnterRangeYalms);
        // 具备真实 3D 碰撞视线时以抬升至眼高/胸高的 3D 射线为准（避开地面 0x4000 碰撞面）；
        // 处于机制有界平面首领场地或首领房近战贴脸距离内且无 3D 碰撞时，
        // 不把导航网格边缘 QueryGroundHasLineOfSight=false 当作视线遮挡（避免 Boss 冲锋至场地边沿时触发假 los_blocked 抢锁；
        // 真实遮挡仍由服务端 feedbackLosBlocked / 562 或真实 3D 碰撞兜底）。
        var rawGroundLosClear = hasCollisionLos
            ? HasActorCollisionLineOfSight(playerPos, targetPos)
            : (suppressNavmeshEdgeLosInBossArena || nav.HasLineOfSight is null || nav.HasLineOfSight(playerPos, targetPos));
        var groundLosClear = _router.UpdateDebouncedGroundLos(rawGroundLosClear, nowSec);
        var losClear = groundLosClear && !feedbackLosBlocked;
        _router.UpdateFailedLosTracking(losClear, targetPos, in navexFeedback);

        var hasElevationObstacle = _router.UpdateElevationObstacle(playerPos, targetPos, losClear, in nav);

        // 2. 平面机制礼让边界：无 3D 视线/高低差障碍的平面首领场地或机制主动避险/保锁帧，全权礼让机制避险。
        if (ShouldYieldToPlanarMechanics(in dutyContext, in mechanicsContext, losClear, hasElevationObstacle))
        {
            ClearMovementLatches(armStopHold: false, nowSec: 0f);
            return RecordInactive(in diag, false, "YieldToPlanarMechanics", targetId: target.ObjectId, targetDist: targetHitboxDist);
        }

        // 3. 按职能计算进出迟滞距离与理想落点（仅在走廊推图、3D 绕障或纯 DutyFlow 模式下执行）。
        var plan = ComputeRoleEngagementPlan(
            role, player.JobId, player.Level, aoeDisabled, playerPos, targetPos, targetHitboxDist, combinedHitbox, player.ObjectId,
            party, liveHostiles, enemyListIds, primaryActionRange, hasCloseAoeAction, in dutyContext);

        var desiredDest = plan.DesiredDest;
        var reason = plan.Reason;
        var isRangedLike = role is JobRole.MagicDps or JobRole.RangedDps or JobRole.Healer;
        var effectiveOutOfRangeUrgent = feedbackOutOfRange
            && (!isRangedLike || targetHitboxDist > MathF.Max(8.0f, plan.EffectiveStopRange - 2.0f));
        var urgent = !losClear || effectiveOutOfRangeUrgent || feedbackLosBlocked;
        if (feedbackLosBlocked || !groundLosClear)
            reason = "los_blocked";
        else if (effectiveOutOfRangeUrgent)
            reason = "out_of_range";

        var hardMargin = float.IsFinite(hardHazardSafetyMarginYalms) && hardHazardSafetyMarginYalms >= 0f
            ? MathF.Min(prefMargin, hardHazardSafetyMarginYalms)
            : MathF.Min(prefMargin, HazardSafetyMarginYalms);

        if (!losClear)
        {
            if (hasCollisionLos
                && TryFindLineOfSightUnblockPosition(
                    playerPos,
                    targetPos,
                    _actorCollisionHasLoS!,
                    out var losUnblockPos,
                    isWalkable: nav.IsPointWalkable,
                    isConnected: nav.IsConnected,
                    resolveGroundY: _collisionGroundYResolver)
                && CorridorNavexRouter.HorizontalDistance(playerPos, losUnblockPos) >= MinEffectiveMoveDeltaYalms)
            {
                desiredDest = losUnblockPos;
            }
            else
            {
                desiredDest = _router.ResolveLosBlockedDestination(
                    playerPos, targetPos, combinedHitbox, party, player.ObjectId, activeHazards,
                    in nav, in navexFeedback, nowSec, hardMargin);
            }
        }
        else if (urgent && CorridorNavexRouter.HorizontalDistance(playerPos, desiredDest) < 1.5f)
        {
            var urgentStandDist = isRangedLike
                ? combinedHitbox + MathF.Max(8.0f, plan.EffectiveStopRange - 3.0f)
                : combinedHitbox + MathF.Min(2.0f, plan.GoalMaxRange * 0.5f);
            desiredDest = CorridorNavexRouter.ComputeStandPoint(playerPos, targetPos, urgentStandDist);
        }

        // 非首领走廊持战期抑制穿透至 MacroNavex；首领房内仅在机制未控移且已进战时保留持锁，避免与机制争锁。
        var suppressMacroHold = dutyContext.IsNonBossCombatHold
            ? partyOrPlayerInCombat
            : (localInCombat && !mechanicsContext.IsControlMovementEnabled);

        // 4. 进出迟滞与 0.5s 停稳锁。
        if (!_isMoving)
        {
            if (!plan.NeedMoveToStart && !urgent)
            {
                ClearMovementLatches(armStopHold: false, nowSec: 0f);
                return RecordInactive(in diag, suppressMacroHold, "WithinRange", reason, target.ObjectId, targetHitboxDist);
            }

            if (!urgent && nowSec < _stopHoldUntilSec)
            {
                _healerIntent = HealerMoveIntent.None;
                _goalChannel?.Clear();
                return RecordInactive(in diag, suppressMacroHold, "StopHoldLock", reason, target.ObjectId, targetHitboxDist);
            }

            _isMoving = true;
        }
        else if (plan.SatisfiedToStop && !urgent)
        {
            ClearMovementLatches(armStopHold: true, nowSec: nowSec);
            return RecordInactive(in diag, suppressMacroHold, "WithinRange", reason, target.ObjectId, targetHitboxDist);
        }

        // 5. 拴绳钳位与最小位移死区校验。
        desiredDest = _router.ApplyLeashClamp(
            playerPos,
            desiredDest,
            losClear,
            in dutyContext,
            in nav,
            engagedTargetPos: partyOrPlayerInCombat ? targetPos : null,
            engagedMaxAttackRangeYalms: partyOrPlayerInCombat ? plan.GoalMaxRange : 0f);
        var moveHorizontalDist = CorridorNavexRouter.HorizontalDistance(playerPos, desiredDest);
        var heightDelta = MathF.Abs(desiredDest.Y - playerPos.Y);
        if (moveHorizontalDist <= MinEffectiveMoveDeltaYalms && heightDelta <= NavexHeightDeltaThresholdYalms && losClear)
        {
            ClearMovementLatches(armStopHold: true, nowSec: nowSec);
            return RecordInactive(in diag, suppressMacroHold, "WithinMinDelta", reason, target.ObjectId, targetHitboxDist, desiredDest);
        }

        // 6. 混合路由与 Navex 锚点锁定。
        // 执行端只允许沿核验路点走时，近距离也要锁定目的地，避免每帧按侧移后的位置重算站位。
        var preferNavex = mechanicsContext.RequiresVerifiedPath
            || _router.UpdatePreferNavexHysteresis(moveHorizontalDist, heightDelta, groundLosClear, feedbackLosBlocked, nowSec);
        if (preferNavex)
        {
            if (losClear
                && nav.IsPointWalkable is not null
                && (!nav.IsPointWalkable(desiredDest) || (nav.IsConnected is not null && !nav.IsConnected(playerPos, desiredDest))))
            {
                var walkableTarget = CorridorNavexRouter.ResolveWalkableTargetOrSnap(playerPos, targetPos, in nav);
                if (walkableTarget is { } validTarget)
                    desiredDest = validTarget;
            }

            desiredDest = _router.ResolveLockedNavexDestination(
                playerPos, target.ObjectId, plan.NavexAnchorPos, desiredDest, !losClear,
                in navexFeedback, in dutyContext, activeHazards, nowSec, prefMargin);
        }
        else
        {
            _router.ClearLockedNavex();
        }

        // 7. 走廊 AoE 安全校验：绝不主动踩入已知危险区。
        if (!_router.TryEnsureSafeDestination(
            activeHazards, playerPos, targetPos, combinedHitbox, target.ObjectId, plan.NavexAnchorPos,
            groundLosClear, feedbackLosBlocked, in dutyContext, in nav, nowSec, prefMargin, hardMargin,
            ref desiredDest, ref preferNavex, mechanicsContext.RequiresVerifiedPath))
        {
            _goalChannel?.Clear();
            return RecordInactive(in diag, suppressMacroHold, "HazardBlocked", reason, target.ObjectId, targetHitboxDist, desiredDest, preferNavex);
        }

        if (!preferNavex && _goalChannel is not null)
        {
            var targetXZ = new Vector2(targetPos.X, targetPos.Z);
            var goal = plan.UseMeleeRingGoal
                ? GoalSpec.CreateMeleeTargetRing(targetXZ, plan.GoalMinRange, plan.GoalMaxRange, uptimeWeight: 2.5f)
                : GoalSpec.CreateRangedCircle(targetXZ, plan.GoalMaxRange, uptimeWeight: 1.5f);
            _goalChannel.Publish(in goal, sampledAtMs);
        }
        else
        {
            _goalChannel?.Clear();
        }

        var arrivalTol = role is JobRole.Tank or JobRole.MeleeDps ? 0.45f : 0.65f;
        LastDiagnostics = new CombatPositioningDiagnostics(
            true, diag.HasCapturedFrame, diag.HostileCount, diag.PartyOrPlayerInCombat, role,
            IsActive: true, SkipReason: "Active", Reason: reason, SelectedTargetId: target.ObjectId,
            TargetDistanceYalms: targetHitboxDist, Destination3D: desiredDest, PreferNavex: preferNavex, DutyContext: dutyContext);
        return new CombatPositioningRequest(
            IsActive: true,
            Destination3D: desiredDest,
            ArrivalToleranceYalms: arrivalTol,
            PreferNavex: preferNavex,
            RequireCastProtection: role is JobRole.MagicDps or JobRole.Healer,
            Reason: reason,
            SuppressMacroFallback: suppressMacroHold);
    }

    private RoleEngagementPlan ComputeRoleEngagementPlan(
        JobRole role,
        JobId? jobId,
        byte? playerLevel,
        bool aoeDisabled,
        Vector3 playerPos,
        Vector3 targetPos,
        float targetHitboxDist,
        float combinedHitbox,
        ulong playerId,
        ReadOnlySpan<PartyMemberSnapshot> party,
        ReadOnlySpan<EntitySnapshot> liveHostiles,
        ReadOnlySpan<ulong> enemyListIds,
        float primaryActionRange,
        bool hasCloseAoeAction,
        in CombatPositioningDutyContext dutyContext)
    {
        if (dutyContext.IsNonBossCombatHold
            && role != JobRole.Tank
            && HasCloseHostileTargetingPlayer(liveHostiles, playerId, playerPos)
            && TryFindNpcTank(party, playerId, role, allowHumanTank: true, out _, out var dragTankPos))
        {
            var tankDist = CorridorNavexRouter.HorizontalDistance(playerPos, dragTankPos);
            var needDrag = _isDraggingAggroToTank
                ? tankDist > DragAggroStopTankRangeYalms
                : tankDist > DragAggroEnterTankRangeYalms;
            if (needDrag)
            {
                _isDraggingAggroToTank = true;
                if (role == JobRole.Healer)
                    _healerIntent = HealerMoveIntent.FollowTank;
                return new RoleEngagementPlan(
                    true,
                    false,
                    CorridorNavexRouter.ComputeStandPoint(playerPos, dragTankPos, DragAggroStandOffsetYalms),
                    dragTankPos,
                    0f,
                    DragAggroStopTankRangeYalms,
                    DragAggroStopTankRangeYalms,
                    false,
                    "drag_aggro_to_tank");
            }
        }

        _isDraggingAggroToTank = false;

        switch (role)
        {
            case JobRole.Tank:
            {
                var anchorPoint = targetPos;
                var metricDist = targetHitboxDist;
                if (dutyContext.IsNonBossCombatHold
                    && TryComputeEngagedPackCentroid(liveHostiles, playerId, party, enemyListIds, targetPos, PackClusterRadiusYalms, minPackCount: 2, out var centroid))
                {
                    anchorPoint = CorridorNavexRouter.ClampToRadius(centroid, targetPos, combinedHitbox + TankStopRangeYalms);
                    metricDist = MathF.Max(targetHitboxDist, MathF.Max(0f, CorridorNavexRouter.HorizontalDistance(playerPos, anchorPoint) - combinedHitbox));
                }

                var dest = CorridorNavexRouter.ClampToRadius(
                    CorridorNavexRouter.ComputeStandPoint(playerPos, anchorPoint, combinedHitbox + 1.4f),
                    targetPos,
                    combinedHitbox + TankStopRangeYalms);
                return new RoleEngagementPlan(metricDist > TankEnterRangeYalms, metricDist <= TankStopRangeYalms, dest, anchorPoint, MathF.Max(0.4f, combinedHitbox * 0.5f), combinedHitbox + TankStopRangeYalms, TankStopRangeYalms, true, "tank_engage");
            }

            case JobRole.MeleeDps:
                return new RoleEngagementPlan(
                    targetHitboxDist > MeleeEnterRangeYalms, targetHitboxDist <= MeleeStopRangeYalms,
                    CorridorNavexRouter.ComputeStandPoint(playerPos, targetPos, combinedHitbox + 1.4f), targetPos,
                    MathF.Max(0.4f, combinedHitbox * 0.5f), combinedHitbox + MeleeStopRangeYalms, MeleeStopRangeYalms, true, "melee_engage");

            case JobRole.MagicDps:
            {
                var enterRange = primaryActionRange is >= 12f and <= 30f
                    ? Math.Clamp(MathF.Min(DefaultRangedEnterRangeYalms, primaryActionRange - 3.0f), 12.0f, DefaultRangedEnterRangeYalms)
                    : DefaultRangedEnterRangeYalms;
                var stopRange = MathF.Min(DefaultRangedStopRangeYalms, enterRange - 3.0f);
                return new RoleEngagementPlan(
                    targetHitboxDist > enterRange, targetHitboxDist <= stopRange,
                    CorridorNavexRouter.ComputeStandPoint(playerPos, targetPos, combinedHitbox + MathF.Max(2.0f, stopRange - 1.0f)), targetPos,
                    0f, combinedHitbox + stopRange, stopRange, false, "caster_engage");
            }

            case JobRole.RangedDps:
            {
                var guardrails = jobId is { } rangedJob ? JobCatalog.For(rangedJob)?.Guardrails : null;
                if (guardrails?.EffectiveRangedEngageMaxYalms is { } rangedEngageMax)
                {
                    var rangedEngageStop = guardrails.EffectiveRangedEngageStopYalms ?? MathF.Max(1.0f, rangedEngageMax - 2.5f);
                    if (guardrails.RangedAoeCloseEnterYalms is { } aoeEnter
                        && guardrails.RangedAoeCloseStopYalms is { } aoeStop
                        && !aoeDisabled
                        && (playerLevel is null || playerLevel >= guardrails.RangedAoeMinLevel)
                        && CountClusterHostiles(liveHostiles, targetPos, PackClusterRadiusYalms) >= 2)
                    {
                        var anchorPoint = targetPos;
                        var metricDist = targetHitboxDist;
                        if (TryComputeEngagedPackCentroid(liveHostiles, playerId, party, enemyListIds, targetPos, PackClusterRadiusYalms, minPackCount: 2, out var centroid))
                        {
                            anchorPoint = CorridorNavexRouter.ClampToRadius(centroid, targetPos, combinedHitbox + aoeStop);
                            metricDist = MathF.Max(targetHitboxDist, MathF.Max(0f, CorridorNavexRouter.HorizontalDistance(playerPos, anchorPoint) - combinedHitbox));
                        }

                        var dest = CorridorNavexRouter.ClampToRadius(
                            CorridorNavexRouter.ComputeStandPoint(playerPos, anchorPoint, combinedHitbox + MathF.Max(1.0f, aoeStop - 0.8f)),
                            targetPos,
                            combinedHitbox + aoeStop);
                        return new RoleEngagementPlan(
                            metricDist > aoeEnter,
                            metricDist <= aoeStop,
                            dest,
                            anchorPoint,
                            0f,
                            combinedHitbox + aoeStop,
                            aoeStop,
                            false,
                            "ranged_aoe_engage");
                    }

                    return new RoleEngagementPlan(
                        targetHitboxDist > rangedEngageMax,
                        targetHitboxDist <= rangedEngageStop,
                        CorridorNavexRouter.ComputeStandPoint(playerPos, targetPos, combinedHitbox + MathF.Max(2.0f, rangedEngageStop - 1.0f)),
                        targetPos,
                        0f,
                        combinedHitbox + rangedEngageStop,
                        rangedEngageStop,
                        false,
                        "ranged_engage");
                }

                var closeAoe = hasCloseAoeAction && CountClusterHostiles(liveHostiles, targetPos, PackClusterRadiusYalms) >= 3;
                var enterRange = closeAoe ? RangedCloseAoeEnterRangeYalms : DefaultRangedEnterRangeYalms;
                var stopRange = closeAoe ? RangedCloseAoeStopRangeYalms : DefaultRangedStopRangeYalms;
                return new RoleEngagementPlan(
                    targetHitboxDist > enterRange, targetHitboxDist <= stopRange,
                    CorridorNavexRouter.ComputeStandPoint(playerPos, targetPos, combinedHitbox + MathF.Max(2.0f, stopRange - 1.0f)), targetPos,
                    0f, combinedHitbox + stopRange, stopRange, false, closeAoe ? "ranged_aoe_engage" : "ranged_engage");
            }

            case JobRole.Healer:
            {
                // 治疗拆分“跟坦”与“接敌”两个独立迟滞态，消除 15y < allyDist <= 20y 时的反向乒乓拉扯。
                var hasAlly = TryGetHealerAllyAnchor(party, playerId, role, out var allyPos);
                var allyDist = hasAlly ? CorridorNavexRouter.HorizontalDistance(playerPos, allyPos) : 0f;
                var followTank = hasAlly && (_healerIntent == HealerMoveIntent.FollowTank ? allyDist > HealerTankStopRangeYalms : allyDist > HealerTankEnterRangeYalms);
                var engageTarget = _healerIntent == HealerMoveIntent.EngageTarget ? targetHitboxDist > DefaultRangedStopRangeYalms : targetHitboxDist > DefaultRangedEnterRangeYalms;

                if (followTank)
                {
                    _healerIntent = HealerMoveIntent.FollowTank;
                    return new RoleEngagementPlan(true, false, CorridorNavexRouter.ComputeStandPoint(playerPos, allyPos, HealerTankStopRangeYalms - 1.0f), allyPos, 0f, HealerTankStopRangeYalms, HealerTankStopRangeYalms, false, "healer_follow_tank");
                }

                var dest = CorridorNavexRouter.ComputeStandPoint(playerPos, targetPos, combinedHitbox + DefaultRangedStopRangeYalms - 1.0f);
                if (engageTarget)
                {
                    _healerIntent = HealerMoveIntent.EngageTarget;
                    if (hasAlly && CorridorNavexRouter.HorizontalDistance(dest, allyPos) > HealerTankEnterRangeYalms - 1.0f)
                        dest = CorridorNavexRouter.ClampToRadius(dest, allyPos, HealerTankEnterRangeYalms - 1.0f);
                }
                else
                {
                    _healerIntent = HealerMoveIntent.None;
                }

                return new RoleEngagementPlan(engageTarget, !engageTarget, dest, targetPos, 0f, combinedHitbox + DefaultRangedStopRangeYalms, DefaultRangedStopRangeYalms, false, "healer_engage");
            }

            default:
                return new RoleEngagementPlan(
                    targetHitboxDist > DefaultRangedEnterRangeYalms, targetHitboxDist <= DefaultRangedStopRangeYalms,
                    CorridorNavexRouter.ComputeStandPoint(playerPos, targetPos, combinedHitbox + DefaultRangedStopRangeYalms - 1.0f), targetPos,
                    0f, combinedHitbox + DefaultRangedStopRangeYalms, DefaultRangedStopRangeYalms, false, "default_engage");
        }
    }

    private CombatPositioningRequest TryBuildNpcTankFallback(
        in DiagBase diag,
        ulong playerId,
        Vector3 playerPos,
        ReadOnlySpan<PartyMemberSnapshot> party,
        bool hasAnyLiveHostile,
        bool localInCombat,
        in CombatPositioningDutyContext dutyContext,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        Func<Vector3, Vector3, bool>? hasLineOfSight,
        float nowSec,
        float prefMargin,
        bool requiresVerifiedPath,
        in CombatPositioningNavexFeedback navexFeedback)
    {
        if (!dutyContext.IsNonBossCombatHold || (!hasAnyLiveHostile && !localInCombat))
        {
            Reset();
            return RecordInactive(in diag, false, !dutyContext.IsNonBossCombatHold ? "NotCombatHold" : "NoTargetNoNpcTank");
        }

        if (!TryFindNpcTank(party, playerId, diag.EffectiveRole, allowHumanTank: diag.PartyOrPlayerInCombat, out var npcTankId, out var npcTankPos))
        {
            Reset();
            return RecordInactive(in diag, false, "NoTargetNoNpcTank");
        }

        var distToTank = CorridorNavexRouter.HorizontalDistance(playerPos, npcTankPos);
        var suppressMacroHold = diag.PartyOrPlayerInCombat;
        if (!_isMoving)
        {
            if (distToTank <= NpcTankFallbackDistanceYalms)
            {
                ClearMovementLatches(armStopHold: false, nowSec: 0f);
                return RecordInactive(in diag, suppressMacroHold, "WithinRange", "npc_tank_fallback", npcTankId, distToTank);
            }

            if (nowSec < _stopHoldUntilSec)
            {
                _goalChannel?.Clear();
                return RecordInactive(in diag, suppressMacroHold, "StopHoldLock", "npc_tank_fallback", npcTankId, distToTank);
            }

            _isMoving = true;
        }
        else if (distToTank <= NpcTankTrailOffsetYalms + 2.0f)
        {
            ClearMovementLatches(armStopHold: true, nowSec: nowSec);
            return RecordInactive(in diag, suppressMacroHold, "WithinRange", "npc_tank_fallback", npcTankId, distToTank);
        }

        var dest = CorridorNavexRouter.ComputeStandPoint(playerPos, npcTankPos, NpcTankTrailOffsetYalms);
        // 仅在尚未开战的探路跟随阶段按旧锚点拴绳钳位；已进入一波流交战且怪群拉离旧锚点时直接跟进坦克，避免停在旧路点外打不到怪。
        if (!diag.PartyOrPlayerInCombat && dutyContext.LeashRadiusYalms > 0f && CorridorNavexRouter.IsFinite(dutyContext.AnchorPosition))
            dest = CorridorNavexRouter.ClampToRadius(dest, dutyContext.AnchorPosition, dutyContext.LeashRadiusYalms);

        var moveDist = CorridorNavexRouter.HorizontalDistance(playerPos, dest);
        if (moveDist <= MinEffectiveMoveDeltaYalms)
        {
            ClearMovementLatches(armStopHold: true, nowSec: nowSec);
            return RecordInactive(in diag, suppressMacroHold, "WithinMinDelta", "npc_tank_fallback", npcTankId, distToTank, dest);
        }

        var losClear = hasLineOfSight is null || hasLineOfSight(playerPos, dest);
        var preferNavex = requiresVerifiedPath
            || _router.UpdatePreferNavexHysteresis(moveDist, MathF.Abs(dest.Y - playerPos.Y), losClear, false, nowSec);
        if (preferNavex)
        {
            dest = _router.ResolveLockedNavexDestination(
                playerPos, npcTankId, npcTankPos, dest, isLosBlocked: false,
                in navexFeedback, in dutyContext, activeHazards, nowSec, prefMargin);
        }
        else
        {
            _router.ClearLockedNavex();
        }

        if (activeHazards.Length > 0)
        {
            var playerXZ = new Vector2(playerPos.X, playerPos.Z);
            var destXZ = new Vector2(dest.X, dest.Z);
            var unsafeMove = !preferNavex
                ? !CorridorNavexRouter.IsDestinationAndSegmentSafe(activeHazards, playerXZ, destXZ, nowSec, prefMargin)
                : CorridorNavexRouter.IsPointInsideAnyHazard(activeHazards, destXZ, nowSec, prefMargin);
            if (unsafeMove)
            {
                _goalChannel?.Clear();
                return RecordInactive(in diag, suppressMacroHold, "HazardBlocked", "npc_tank_fallback", npcTankId, distToTank, dest, preferNavex);
            }
        }

        _goalChannel?.Clear();
        LastDiagnostics = new CombatPositioningDiagnostics(
            true, diag.HasCapturedFrame, diag.HostileCount, diag.PartyOrPlayerInCombat, diag.EffectiveRole,
            IsActive: true, SkipReason: "Active", Reason: "npc_tank_fallback", SelectedTargetId: npcTankId,
            TargetDistanceYalms: distToTank, Destination3D: dest, PreferNavex: preferNavex, DutyContext: dutyContext);
        return new CombatPositioningRequest(
            IsActive: true,
            Destination3D: dest,
            ArrivalToleranceYalms: 0.75f,
            PreferNavex: preferNavex,
            RequireCastProtection: diag.EffectiveRole is JobRole.MagicDps or JobRole.Healer,
            Reason: "npc_tank_fallback",
            SuppressMacroFallback: suppressMacroHold);
    }

    private void ClearMovementLatches(bool armStopHold, float nowSec)
    {
        _isMoving = false;
        _isDraggingAggroToTank = false;
        _healerIntent = HealerMoveIntent.None;
        _router.ClearMovementLatches();
        if (armStopHold)
            _stopHoldUntilSec = nowSec + StopHoldDurationSec;
        _goalChannel?.Clear();
    }

    private CombatPositioningRequest RecordInactive(
        in DiagBase diag,
        bool suppressMacroHold,
        string skipReason,
        string reason = "",
        ulong targetId = 0UL,
        float targetDist = float.NaN,
        Vector3 dest = default,
        bool preferNavex = false)
    {
        LastDiagnostics = new CombatPositioningDiagnostics(
            diag.Enabled, diag.HasCapturedFrame, diag.HostileCount, diag.PartyOrPlayerInCombat, diag.EffectiveRole,
            IsActive: false, SkipReason: skipReason, Reason: reason, SelectedTargetId: targetId,
            TargetDistanceYalms: targetDist, Destination3D: dest, PreferNavex: preferNavex, DutyContext: diag.DutyContext);
        return suppressMacroHold ? CombatPositioningRequest.HoldPosition(skipReason) : CombatPositioningRequest.None;
    }

    private static int CaptureLiveHostiles(ReadOnlySpan<EntitySnapshot> entities, ulong playerObjectId, Vector3? playerPosition, EntitySnapshot[] destination)
    {
        var hasPlayerPos = playerPosition is { } playerPosVal && CorridorNavexRouter.IsFinite(playerPosVal);
        var playerY = hasPlayerPos ? playerPosition!.Value.Y : 0f;
        var count = 0;
        for (var i = 0; i < entities.Length && count < destination.Length; i++)
        {
            ref readonly var e = ref entities[i];
            if (e.ObjectId != 0 && e.ObjectId != playerObjectId
                && e.Category == CombatEntityCategory.Hostile && e.IsHostile == true
                && e.IsDead == false && e.IsTargetable == true
                && e.PositionYalms is { } pos && CorridorNavexRouter.IsFinite(pos)
                && (!hasPlayerPos || MathF.Abs(pos.Y - playerY) <= MaxTargetVerticalDeltaYalms))
            {
                destination[count++] = e;
            }
        }
        return count;
    }

    private static int CaptureEnemyListIds(in EnemyListSnapshot enemyList, ulong[] destination)
    {
        if (!enemyList.IsAvailable)
            return 0;

        var entries = enemyList.Entries.Span;
        var count = 0;
        for (var i = 0; i < entries.Length && count < destination.Length; i++)
        {
            var id = entries[i].ObjectId;
            if (id != 0UL)
                destination[count++] = id;
        }
        return count;
    }

    /// <summary>
    /// 当队伍中无任何正规坦克职业（含玩家与亲信）时，按存活亲信队友的最大生命值兜底识别剧情辅助坦克
    /// （如多玛王城的豪雪职业标为 Samurai 但 MaxHp 明显高于同队输出亲信）。
    /// </summary>
    internal static ulong ResolveInferredNpcTankObjectId(
        ReadOnlySpan<PartyMemberSnapshot> party,
        ulong localPlayerId,
        JobRole localPlayerRole)
    {
        if (localPlayerRole == JobRole.Tank)
            return 0UL;

        var aliveBuddyCount = 0;
        var bestId = 0UL;
        var bestMaxHp = 0u;
        for (var i = 0; i < party.Length; i++)
        {
            ref readonly var m = ref party[i];
            if (m.ObjectId == 0UL)
                continue;

            var effectiveRole = ResolveEffectiveRole(m.JobId, m.Role);
            if (effectiveRole == JobRole.Tank)
                return 0UL;

            if (m.ObjectId == localPlayerId || !m.IsNpcBuddy || m.IsDead == true
                || m.MaxHp is not > 0u || m.PositionYalms is not { } pos || !CorridorNavexRouter.IsFinite(pos))
            {
                continue;
            }

            aliveBuddyCount++;
            if (effectiveRole != JobRole.Healer && m.MaxHp.Value > bestMaxHp)
            {
                bestMaxHp = m.MaxHp.Value;
                bestId = m.ObjectId;
            }
        }

        if (aliveBuddyCount < 2 || bestId == 0UL)
            return 0UL;

        var secondMaxHp = 0u;
        for (var i = 0; i < party.Length; i++)
        {
            ref readonly var m = ref party[i];
            if (m.ObjectId == 0UL || m.ObjectId == localPlayerId || m.ObjectId == bestId
                || !m.IsNpcBuddy || m.IsDead == true
                || m.MaxHp is not > 0u || m.PositionYalms is not { } pos || !CorridorNavexRouter.IsFinite(pos))
            {
                continue;
            }

            if (m.MaxHp.Value > secondMaxHp)
                secondMaxHp = m.MaxHp.Value;
        }

        return secondMaxHp > 0u && bestMaxHp >= secondMaxHp * NpcTankFallbackMaxHpRatio ? bestId : 0UL;
    }

    private static bool HasCloseHostileTargetingPlayer(
        ReadOnlySpan<EntitySnapshot> liveHostiles,
        ulong playerId,
        Vector3 playerPos)
    {
        var maxHorizSq = DragAggroHostileProximityYalms * DragAggroHostileProximityYalms;
        for (var i = 0; i < liveHostiles.Length; i++)
        {
            ref readonly var e = ref liveHostiles[i];
            if (e.IsBoss == true || e.CurrentTargetObjectId != playerId
                || e.PositionYalms is not { } pos || !CorridorNavexRouter.IsFinite(pos))
            {
                continue;
            }

            if (MathF.Abs(pos.Y - playerPos.Y) <= MaxTargetVerticalDeltaYalms
                && CorridorNavexRouter.HorizontalDistanceSquared(playerPos, pos) <= maxHorizSq)
            {
                return true;
            }
        }

        return false;
    }

    private static bool TryFindNpcTank(
        ReadOnlySpan<PartyMemberSnapshot> party,
        ulong playerId,
        JobRole playerRole,
        bool allowHumanTank,
        out ulong npcTankId,
        out Vector3 npcTankPos)
    {
        ulong humanTankId = 0UL;
        var humanTankPos = default(Vector3);

        for (var i = 0; i < party.Length; i++)
        {
            ref readonly var m = ref party[i];
            if (m.ObjectId == 0UL || m.ObjectId == playerId
                || ResolveEffectiveRole(m.JobId, m.Role) != JobRole.Tank
                || m.IsDead == true || m.PositionYalms is not { } pos || !CorridorNavexRouter.IsFinite(pos))
            {
                continue;
            }

            if (m.IsNpcBuddy)
            {
                npcTankId = m.ObjectId;
                npcTankPos = pos;
                return true;
            }

            if (allowHumanTank && humanTankId == 0UL)
            {
                humanTankId = m.ObjectId;
                humanTankPos = pos;
            }
        }

        if (humanTankId != 0UL)
        {
            npcTankId = humanTankId;
            npcTankPos = humanTankPos;
            return true;
        }

        var inferredId = ResolveInferredNpcTankObjectId(party, playerId, playerRole);
        if (inferredId != 0UL)
        {
            for (var i = 0; i < party.Length; i++)
            {
                ref readonly var m = ref party[i];
                if (m.ObjectId == inferredId && m.PositionYalms is { } pos && CorridorNavexRouter.IsFinite(pos))
                {
                    npcTankId = inferredId;
                    npcTankPos = pos;
                    return true;
                }
            }
        }

        npcTankId = 0UL;
        npcTankPos = default;
        return false;
    }

    private static bool TrySelectCombatTarget(
        in PlayerSnapshot player,
        ulong currentTargetId,
        ReadOnlySpan<PartyMemberSnapshot> party,
        ReadOnlySpan<EntitySnapshot> liveHostiles,
        ReadOnlySpan<ulong> enemyListIds,
        bool localInCombat,
        in CombatPositioningDutyContext dutyContext,
        out EntitySnapshot selected)
    {
        var maxSearchFromAnchor = dutyContext.LeashRadiusYalms > 0f ? dutyContext.LeashRadiusYalms + 25.0f : float.PositiveInfinity;
        var playerPos = player.PositionYalms!.Value;

        if (currentTargetId != 0UL)
        {
            for (var i = 0; i < liveHostiles.Length; i++)
            {
                ref readonly var e = ref liveHostiles[i];
                if (e.ObjectId != currentTargetId)
                    continue;

                var engaged = localInCombat || IsEngagedHostile(in e, player.ObjectId, party, enemyListIds);
                if (engaged && IsWithinSearchScope(e.PositionYalms!.Value, playerPos, in dutyContext, maxSearchFromAnchor))
                {
                    selected = e;
                    return true;
                }
                break;
            }
        }

        var bestIdx = -1;
        var bestDistSq = float.PositiveInfinity;
        for (var i = 0; i < liveHostiles.Length; i++)
        {
            ref readonly var e = ref liveHostiles[i];
            if (!IsEngagedHostile(in e, player.ObjectId, party, enemyListIds))
                continue;
            var pos = e.PositionYalms!.Value;
            if (!IsWithinSearchScope(pos, playerPos, in dutyContext, maxSearchFromAnchor))
                continue;
            var dSq = CorridorNavexRouter.HorizontalDistanceSquared(playerPos, pos);
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                bestIdx = i;
            }
        }

        if (bestIdx >= 0)
        {
            selected = liveHostiles[bestIdx];
            return true;
        }

        selected = default;
        return false;
    }

    private static bool IsWithinSearchScope(Vector3 pos, Vector3 playerPos, in CombatPositioningDutyContext dutyContext, float maxFromAnchor)
    {
        var anchorFinite = CorridorNavexRouter.IsFinite(dutyContext.AnchorPosition);
        var minDy = MathF.Min(
            MathF.Abs(pos.Y - playerPos.Y),
            anchorFinite ? MathF.Abs(pos.Y - dutyContext.AnchorPosition.Y) : float.PositiveInfinity);
        if (minDy > MaxTargetVerticalDeltaYalms)
            return false;

        return CorridorNavexRouter.HorizontalDistance(pos, playerPos) <= MaxSearchFromPlayerYalms
            || !float.IsFinite(maxFromAnchor)
            || !anchorFinite
            || CorridorNavexRouter.HorizontalDistance(pos, dutyContext.AnchorPosition) <= maxFromAnchor;
    }

    private static bool HasAnyEngagedHostile(ReadOnlySpan<EntitySnapshot> liveHostiles, ulong playerId, ReadOnlySpan<PartyMemberSnapshot> party, ReadOnlySpan<ulong> enemyListIds)
    {
        for (var i = 0; i < liveHostiles.Length; i++)
        {
            if (IsEngagedHostile(in liveHostiles[i], playerId, party, enemyListIds))
                return true;
        }
        return false;
    }

    private static bool IsEngagedHostile(in EntitySnapshot entity, ulong playerId, ReadOnlySpan<PartyMemberSnapshot> party, ReadOnlySpan<ulong> enemyListIds)
    {
        if (entity.InCombat == true)
            return true;
        for (var i = 0; i < enemyListIds.Length; i++)
        {
            if (enemyListIds[i] == entity.ObjectId)
                return true;
        }
        if (entity.CurrentTargetObjectId is not > 0UL)
            return false;
        var tid = entity.CurrentTargetObjectId.Value;
        if (tid == playerId)
            return true;
        for (var i = 0; i < party.Length; i++)
        {
            if (party[i].ObjectId == tid)
                return true;
        }
        return false;
    }

    private static bool TryGetHealerAllyAnchor(ReadOnlySpan<PartyMemberSnapshot> party, ulong playerId, JobRole playerRole, out Vector3 anchor)
    {
        var inferredNpcTankId = ResolveInferredNpcTankObjectId(party, playerId, playerRole);
        var inferredTankPos = default(Vector3);
        var hasInferredTank = false;
        var sum = Vector3.Zero;
        var count = 0;
        for (var i = 0; i < party.Length; i++)
        {
            ref readonly var m = ref party[i];
            if (m.ObjectId == 0UL || m.ObjectId == playerId || m.IsDead == true || m.PositionYalms is not { } pos || !CorridorNavexRouter.IsFinite(pos))
                continue;

            if (ResolveEffectiveRole(m.JobId, m.Role) == JobRole.Tank)
            {
                anchor = pos;
                return true;
            }

            if (inferredNpcTankId != 0UL && m.ObjectId == inferredNpcTankId)
            {
                inferredTankPos = pos;
                hasInferredTank = true;
            }

            sum += pos;
            count++;
        }

        if (hasInferredTank)
        {
            anchor = inferredTankPos;
            return true;
        }

        if (count > 0)
        {
            anchor = sum / count;
            return true;
        }

        anchor = default;
        return false;
    }

    private static int CountClusterHostiles(ReadOnlySpan<EntitySnapshot> liveHostiles, Vector3 center, float radiusYalms)
    {
        var rSq = radiusYalms * radiusYalms;
        var count = 0;
        for (var i = 0; i < liveHostiles.Length; i++)
        {
            if (CorridorNavexRouter.HorizontalDistanceSquared(liveHostiles[i].PositionYalms!.Value, center) <= rSq)
                count++;
        }
        return count;
    }

    private static bool TryComputeEngagedPackCentroid(
        ReadOnlySpan<EntitySnapshot> liveHostiles,
        ulong playerId,
        ReadOnlySpan<PartyMemberSnapshot> party,
        ReadOnlySpan<ulong> enemyListIds,
        Vector3 seedPos,
        float radiusYalms,
        int minPackCount,
        out Vector3 centroid)
    {
        var rSq = radiusYalms * radiusYalms;
        var sum = Vector3.Zero;
        var count = 0;
        for (var i = 0; i < liveHostiles.Length; i++)
        {
            ref readonly var e = ref liveHostiles[i];
            if (!IsEngagedHostile(in e, playerId, party, enemyListIds))
                continue;
            var pos = e.PositionYalms!.Value;
            if (CorridorNavexRouter.HorizontalDistanceSquared(pos, seedPos) <= rSq)
            {
                sum += pos;
                count++;
            }
        }

        if (count >= minPackCount)
        {
            centroid = sum / count;
            return true;
        }

        centroid = seedPos;
        return false;
    }

    private static void InspectActionRanges(ReadOnlySpan<ActionStateSnapshot> actions, JobRole role, out float primaryRange, out bool hasCloseAoe)
    {
        primaryRange = role is JobRole.Tank or JobRole.MeleeDps ? 3.0f : 25.0f;
        hasCloseAoe = false;
        var bestRanged = 0f;

        for (var i = 0; i < actions.Length; i++)
        {
            ref readonly var a = ref actions[i];
            if (a.Availability != Availability.Available || a.IsUnlocked == false || a.RangeYalms is not { } range || !float.IsFinite(range))
                continue;

            if (a.TargetCompatibility is ActionTargetCompatibility.Hostile or ActionTargetCompatibility.Any)
            {
                if (range is >= 15.0f and <= 30.0f && range > bestRanged)
                    bestRanged = range;
                if (range is > 0f and <= 12.0f)
                    hasCloseAoe = true;
            }
            else if (a.TargetCompatibility == ActionTargetCompatibility.Self && range is > 0f and <= 12.0f)
            {
                hasCloseAoe = true;
            }
        }

        if (bestRanged > 0f && role is JobRole.MagicDps or JobRole.RangedDps or JobRole.Healer)
            primaryRange = bestRanged;
    }

    /// <summary>
    /// 角色脚底坐标到目标脚底坐标的 3D 物理视线检测：优先按眼高（+2.0y，对齐 FFXIV 客户端 ActionManager 射线高度）检测，
    /// 若命中低矮拱门/洞顶再回退至胸高（+1.0y），避免脚底直线擦碰地面 0x4000 碰撞面触发假 <c>los_blocked</c>。
    /// </summary>
    private bool HasActorCollisionLineOfSight(Vector3 fromFoot, Vector3 toFoot)
    {
        var hasLos = _collisionHasLoS!;
        var eyeOffset = new Vector3(0f, CollisionLosEyeHeightYalms, 0f);
        if (hasLos(fromFoot + eyeOffset, toFoot + eyeOffset))
            return true;

        var chestOffset = new Vector3(0f, CollisionLosChestHeightYalms, 0f);
        return hasLos(fromFoot + chestOffset, toFoot + chestOffset);
    }

    private float? TryResolveCollisionGroundY(Vector3 samplePos)
    {
        if (_collision is { IsAvailable: true }
            && _collision.TryProbeFloor(new Vector2(samplePos.X, samplePos.Z), samplePos.Y, out var floorHit))
        {
            return floorHit.Point.Y;
        }

        return null;
    }

    /// <summary>
    /// 无 Navex 依赖的短半径 BFS 视线解锁（LoS unblock）回退求解器（零堆分配）：
    /// 从玩家当前位置出发按 <paramref name="stepYalms"/> 网格扩张搜索至 <paramref name="maxRadiusYalms"/>，
    /// 返回首个同时满足可选贴地高度修正、可行走/连通检查与 <paramref name="hasLineOfSight"/> 的最近站位。
    /// 合并后可直接接入 <c>IMemApiCollision.HasLineOfSight</c>（<c>0x4000</c> 掩码）。
    /// </summary>
    internal static bool TryFindLineOfSightUnblockPosition(
        Vector3 playerPos,
        Vector3 targetPos,
        Func<Vector3, Vector3, bool> hasLineOfSight,
        out Vector3 unblockPos,
        float stepYalms = 1.5f,
        float maxRadiusYalms = 6.0f,
        Func<Vector3, bool>? isWalkable = null,
        Func<Vector3, Vector3, bool>? isConnected = null,
        Func<Vector3, float?>? resolveGroundY = null)
    {
        unblockPos = playerPos;
        if (hasLineOfSight(playerPos, targetPos))
            return true;

        var step = stepYalms > 0.25f && float.IsFinite(stepYalms) ? stepYalms : 1.5f;
        var maxR = maxRadiusYalms >= step && float.IsFinite(maxRadiusYalms) ? maxRadiusYalms : step * 4f;
        var gridRadius = Math.Clamp((int)MathF.Ceiling(maxR / step), 1, 8);
        var side = (gridRadius * 2) + 1;
        var maxNodes = side * side;
        var maxRSq = maxR * maxR;

        Span<int> queueX = maxNodes <= 289 ? stackalloc int[maxNodes] : new int[maxNodes];
        Span<int> queueZ = maxNodes <= 289 ? stackalloc int[maxNodes] : new int[maxNodes];
        Span<bool> visited = maxNodes <= 289 ? stackalloc bool[maxNodes] : new bool[maxNodes];
        ReadOnlySpan<int> dx = [1, -1, 0, 0, 1, 1, -1, -1];
        ReadOnlySpan<int> dz = [0, 0, 1, -1, 1, -1, 1, -1];

        var head = 0;
        var tail = 0;
        queueX[tail] = 0;
        queueZ[tail] = 0;
        tail++;
        visited[(gridRadius * side) + gridRadius] = true;

        while (head < tail)
        {
            var cx = queueX[head];
            var cz = queueZ[head];
            head++;

            for (var d = 0; d < 8; d++)
            {
                var nx = cx + dx[d];
                var nz = cz + dz[d];
                if (nx < -gridRadius || nx > gridRadius || nz < -gridRadius || nz > gridRadius)
                    continue;

                var vIdx = ((nz + gridRadius) * side) + (nx + gridRadius);
                if (visited[vIdx])
                    continue;
                visited[vIdx] = true;

                var offX = nx * step;
                var offZ = nz * step;
                if ((offX * offX) + (offZ * offZ) > maxRSq)
                    continue;

                var candidate = new Vector3(playerPos.X + offX, playerPos.Y, playerPos.Z + offZ);
                if (resolveGroundY is not null && resolveGroundY(candidate) is { } groundY && float.IsFinite(groundY))
                    candidate.Y = groundY;
                if (isWalkable is not null && !isWalkable(candidate))
                    continue;
                if (isConnected is not null && !isConnected(playerPos, candidate))
                    continue;

                if (hasLineOfSight(candidate, targetPos))
                {
                    unblockPos = candidate;
                    return true;
                }

                if (tail < maxNodes)
                {
                    queueX[tail] = nx;
                    queueZ[tail] = nz;
                    tail++;
                }
            }
        }

        return false;
    }
}
