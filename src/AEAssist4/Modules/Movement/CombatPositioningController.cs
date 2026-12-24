using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Mechanics;

namespace AEAssist4.Movement;

/// <summary>
/// 4 人本非首领拉怪（及首领场内超距）战斗走位控制器：
/// 按职能射程、迟滞死区与 0.5s 停稳锁决定接敌站位；远距/高差/视线受阻走 Navex 寻路，
/// 近距清晰视线走本地直行并与避险危险区校验融合，绝不踩进已知 AoE。
/// </summary>
public sealed class CombatPositioningController : ICombatFrameConsumer, ICombatPositioningSource
{
    /// <summary>停止移动后的最小驻留防抖时长（秒）。</summary>
    public const float StopHoldDurationSec = 0.5f;

    /// <summary>近距离直行与远距离 Navex 路由的水平距离分界（雅尔姆）。</summary>
    public const float DirectMoveMaxDistanceYalms = 9.0f;

    /// <summary>进入 Navex 寻路模式的水平距离迟滞上限（雅尔姆）。</summary>
    public const float NavexEnterDistanceYalms = 10.5f;

    /// <summary>退出 Navex 寻路回切直行的水平距离迟滞下限（雅尔姆）。</summary>
    public const float NavexExitDistanceYalms = 7.5f;

    /// <summary>视线恢复清晰后退出 Navex 模式前需连续保持的最短时长（秒）。</summary>
    public const float NavexLosClearExitHoldSec = 0.35f;

    /// <summary>Navex 寻路期间锁定锚点实体移动超过该距离才重算落点，避免随玩家移动旋转漂移。</summary>
    public const float NavexAnchorRecomputeMoveYalms = 2.0f;

    /// <summary>触发 Navex 寻路的最小高度差（雅尔姆）。</summary>
    public const float NavexHeightDeltaThresholdYalms = 2.0f;

    /// <summary>触发亲信坦克兜底跟随的水平距离阈值（雅尔姆）。</summary>
    public const float NpcTankFallbackDistanceYalms = 12.0f;

    /// <summary>亲信坦克兜底跟随时的后方错位距离（雅尔姆）。</summary>
    public const float NpcTankTrailOffsetYalms = 4.0f;

    /// <summary>技能超距/视线受阻反馈有效时长（毫秒）。</summary>
    public const long RangeFeedbackTtlMs = 1_500L;

    private const float TankEnterRangeYalms = 3.0f;
    private const float TankStopRangeYalms = 2.0f;
    private const float MeleeEnterRangeYalms = 2.8f;
    private const float MeleeStopRangeYalms = 1.8f;
    private const float DefaultRangedEnterRangeYalms = 21.0f;
    private const float DefaultRangedStopRangeYalms = 17.0f;
    private const float RangedCloseAoeEnterRangeYalms = 11.0f;
    private const float RangedCloseAoeStopRangeYalms = 8.0f;
    private const float HealerTankEnterRangeYalms = 20.0f;
    private const float HealerTankStopRangeYalms = 15.0f;
    private const float HazardSafetyMarginYalms = 0.35f;
    private const float PackClusterRadiusYalms = 10.0f;
    private const float MinEffectiveMoveDeltaYalms = 0.45f;
    private const float MaxSearchFromPlayerYalms = 35.0f;
    private const int MaxCapturedHostiles = 64;
    private const int MaxCapturedParty = 8;
    private const int MaxCapturedEnemyList = 32;

    private readonly CombatPositioningGoalChannel? _goalChannel;

    // 帧快照缓存（零堆分配，由 OnCombatFrame 写入、EvaluateLatest 消费）。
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
    private bool _hasCapturedFrame;

    private enum HealerMoveIntent : byte
    {
        None = 0,
        FollowTank = 1,
        EngageTarget = 2
    }

    private bool _isMoving;
    private float _stopHoldUntilSec = float.NegativeInfinity;
    private ulong _lastTrackedTargetId;
    private HealerMoveIntent _healerIntent;
    private bool _preferNavexActive;
    private float _losClearSinceSec = float.NegativeInfinity;
    private bool _hasLockedNavexDest;
    private Vector3 _lockedNavexDest;
    private ulong _lockedNavexAnchorId;
    private Vector3 _lockedNavexAnchorPos;
    private bool _hasLastSafeStandAngle;
    private float _lastSafeStandAngleRad;

    /// <summary>构造战斗走位控制器。</summary>
    public CombatPositioningController(CombatPositioningGoalChannel? goalChannel = null)
    {
        _goalChannel = goalChannel;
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

    /// <summary>复位迟滞锁与缓存状态。</summary>
    public void Reset()
    {
        _isMoving = false;
        _stopHoldUntilSec = float.NegativeInfinity;
        _lastTrackedTargetId = 0UL;
        _healerIntent = HealerMoveIntent.None;
        _preferNavexActive = false;
        _losClearSinceSec = float.NegativeInfinity;
        _hasLockedNavexDest = false;
        _lockedNavexDest = Vector3.Zero;
        _lockedNavexAnchorId = 0UL;
        _lockedNavexAnchorPos = Vector3.Zero;
        _hasLastSafeStandAngle = false;
        _lastSafeStandAngleRad = 0f;
        LastPartyOrPlayerInCombat = false;
        LatestCombatPositioningRequest = CombatPositioningRequest.None;
        LastDiagnostics = CombatPositioningDiagnostics.None;
        _goalChannel?.Clear();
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
        var pCount = 0;
        for (var i = 0; i < partySpan.Length && pCount < MaxCapturedParty; i++)
            _capturedParty[pCount++] = partySpan[i];
        _capturedPartyCount = pCount;

        var entities = frame.Entities.Span;
        var hCount = 0;
        for (var i = 0; i < entities.Length && hCount < MaxCapturedHostiles; i++)
        {
            ref readonly var e = ref entities[i];
            if (e.ObjectId != 0
                && e.ObjectId != frame.Player.ObjectId
                && e.Category == CombatEntityCategory.Hostile
                && e.IsHostile == true
                && e.IsDead == false
                && e.IsTargetable == true
                && e.PositionYalms is not null)
            {
                _capturedHostiles[hCount++] = e;
            }
        }
        _capturedHostileCount = hCount;
        _capturedEnemyListCount = CaptureEnemyListIds(frame.EnemyList, _capturedEnemyListIds);

        var effectiveRole = ResolveEffectiveRole(frame.Player.JobId, frame.Player.Role);
        InspectActionRanges(frame.ActionStates.Span, effectiveRole, out _capturedPrimaryActionRange, out _capturedHasCloseAoeAction);
        _hasCapturedFrame = true;
    }

    /// <inheritdoc />
    public void OnFrameUnavailable()
    {
        _hasCapturedFrame = false;
        _capturedHostileCount = 0;
        _capturedPartyCount = 0;
        _capturedEnemyListCount = 0;
        Reset();
    }

    /// <summary>基于最近捕获的战斗帧、实时副本上下文与活跃危险原语更新当帧战斗走位请求。</summary>
    public CombatPositioningRequest UpdateFromCapturedFrame(
        in CombatPositioningDutyContext dutyContext,
        in CombatPositioningRangeFeedback rangeFeedback,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        IMemApiNavigation? navigation,
        float nowSec,
        bool enabled,
        float hazardSafetyMarginYalms = HazardSafetyMarginYalms,
        float hardHazardSafetyMarginYalms = HazardSafetyMarginYalms)
    {
        if (!enabled)
        {
            var role = _hasCapturedFrame ? ResolveEffectiveRole(_capturedPlayer.JobId, _capturedPlayer.Role) : JobRole.None;
            Reset();
            LastDiagnostics = MakeDiagnostics(
                enabled: false,
                hasCapturedFrame: _hasCapturedFrame,
                capturedHostileCount: _capturedHostileCount,
                partyOrPlayerInCombat: false,
                effectiveRole: role,
                isActive: false,
                skipReason: "Disabled",
                reason: string.Empty,
                selectedTargetId: 0UL,
                targetDistanceYalms: float.NaN,
                destination3D: Vector3.Zero,
                preferNavex: false,
                in dutyContext);
            return CombatPositioningRequest.None;
        }

        if (!_hasCapturedFrame)
        {
            Reset();
            LastDiagnostics = MakeDiagnostics(
                enabled: true,
                hasCapturedFrame: false,
                capturedHostileCount: 0,
                partyOrPlayerInCombat: false,
                effectiveRole: JobRole.None,
                isActive: false,
                skipReason: "NoFrame",
                reason: string.Empty,
                selectedTargetId: 0UL,
                targetDistanceYalms: float.NaN,
                destination3D: Vector3.Zero,
                preferNavex: false,
                in dutyContext);
            return CombatPositioningRequest.None;
        }

        var navReady = navigation is { IsAvailable: true, IsGroundReady: true };
        Func<Vector3, Vector3, bool>? losCheck = navReady
            ? navigation!.QueryGroundHasLineOfSight
            : null;
        Func<Vector3, bool>? walkableCheck = navReady
            ? p => navigation!.QueryGroundContains(p)
            : null;

        var req = EvaluateCore(
            _capturedHeader.SampledAtMs,
            in _capturedPlayer,
            in _capturedEncounter,
            in _capturedCurrentTarget,
            _capturedParty.AsSpan(0, _capturedPartyCount),
            _capturedHostiles.AsSpan(0, _capturedHostileCount),
            _capturedEnemyListIds.AsSpan(0, _capturedEnemyListCount),
            _capturedPrimaryActionRange,
            _capturedHasCloseAoeAction,
            hasCapturedFrame: true,
            in dutyContext,
            in rangeFeedback,
            activeHazards,
            losCheck,
            walkableCheck,
            nowSec,
            enabled,
            hazardSafetyMarginYalms,
            hardHazardSafetyMarginYalms);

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
        Func<Vector3, bool>? isPointWalkable = null)
    {
        var effectiveRole = ResolveEffectiveRole(frame.Player.JobId, frame.Player.Role);
        InspectActionRanges(frame.ActionStates.Span, effectiveRole, out var primaryRange, out var hasCloseAoe);

        // 筛选活体可选敌对单位（复用预分配缓冲，零堆分配）。
        var entities = frame.Entities.Span;
        var hCount = 0;
        for (var i = 0; i < entities.Length && hCount < MaxCapturedHostiles; i++)
        {
            ref readonly var e = ref entities[i];
            if (e.ObjectId != 0
                && e.ObjectId != frame.Player.ObjectId
                && e.Category == CombatEntityCategory.Hostile
                && e.IsHostile == true
                && e.IsDead == false
                && e.IsTargetable == true
                && e.PositionYalms is not null)
            {
                _capturedHostiles[hCount++] = e;
            }
        }

        var elCount = CaptureEnemyListIds(frame.EnemyList, _capturedEnemyListIds);

        var player = frame.Player;
        var encounter = frame.Encounter;
        var currentTarget = frame.CurrentTarget;
        var req = EvaluateCore(
            frame.Header.SampledAtMs,
            in player,
            in encounter,
            in currentTarget,
            frame.Party.Span,
            _capturedHostiles.AsSpan(0, hCount),
            _capturedEnemyListIds.AsSpan(0, elCount),
            primaryRange,
            hasCloseAoe,
            hasCapturedFrame: true,
            in dutyContext,
            in rangeFeedback,
            activeHazards,
            hasLineOfSight,
            isPointWalkable,
            nowSec,
            enabled,
            hazardSafetyMarginYalms,
            hardHazardSafetyMarginYalms);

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
        bool hasCapturedFrame,
        in CombatPositioningDutyContext dutyContext,
        in CombatPositioningRangeFeedback rangeFeedback,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        Func<Vector3, Vector3, bool>? hasLineOfSight,
        Func<Vector3, bool>? isPointWalkable,
        float nowSec,
        bool enabled,
        float hazardSafetyMarginYalms,
        float hardHazardSafetyMarginYalms)
    {
        var role = ResolveEffectiveRole(player.JobId, player.Role);

        if (!enabled)
        {
            Reset();
            LastDiagnostics = MakeDiagnostics(false, hasCapturedFrame, liveHostiles.Length, false, role, false, "Disabled", string.Empty, 0UL, float.NaN, Vector3.Zero, false, in dutyContext);
            return CombatPositioningRequest.None;
        }

        if (!dutyContext.IsDutyFlowEnabled
            || !dutyContext.IsActive
            || (!dutyContext.IsNonBossCombatHold && !(dutyContext.IsBossArena && dutyContext.IsInsideBossArena)))
        {
            Reset();
            LastDiagnostics = MakeDiagnostics(true, hasCapturedFrame, liveHostiles.Length, false, role, false, "NotCombatHold", string.Empty, 0UL, float.NaN, Vector3.Zero, false, in dutyContext);
            return CombatPositioningRequest.None;
        }

        if (encounter.IsPvp == true
            || encounter.IsBetweenAreas == true
            || player.IsDead == true
            || player.PositionYalms is not { } playerPos
            || !IsFinite(playerPos))
        {
            var skip = encounter.IsPvp == true
                ? "Pvp"
                : encounter.IsBetweenAreas == true
                    ? "BetweenAreas"
                    : player.IsDead == true
                        ? "PlayerDead"
                        : "InvalidPlayerPos";
            Reset();
            LastDiagnostics = MakeDiagnostics(true, hasCapturedFrame, liveHostiles.Length, false, role, false, skip, string.Empty, 0UL, float.NaN, Vector3.Zero, false, in dutyContext);
            return CombatPositioningRequest.None;
        }

        var localInCombat = player.InCombat == true || encounter.InCombat == true;
        var anyEngagedHostile = false;
        for (var i = 0; i < liveHostiles.Length; i++)
        {
            if (IsEngagedHostile(in liveHostiles[i], player.ObjectId, party, enemyListIds))
            {
                anyEngagedHostile = true;
                break;
            }
        }

        var partyOrPlayerInCombat = localInCombat || anyEngagedHostile;
        LastPartyOrPlayerInCombat = partyOrPlayerInCombat;
        if (!partyOrPlayerInCombat && !(dutyContext.IsNonBossCombatHold && liveHostiles.Length > 0))
        {
            Reset();
            LastDiagnostics = MakeDiagnostics(true, hasCapturedFrame, liveHostiles.Length, false, role, false, "NotInCombat", string.Empty, 0UL, float.NaN, Vector3.Zero, false, in dutyContext);
            return CombatPositioningRequest.None;
        }

        // 1. 选择战斗锚点目标：当前目标 → 最近进战/仇恨列表/锁队友敌对 → 亲信坦克兜底。
        var hasTarget = TrySelectCombatTarget(
            in player,
            currentTarget.ObjectId ?? 0UL,
            party,
            liveHostiles,
            enemyListIds,
            localInCombat,
            in dutyContext,
            out var target);

        var prefMargin = float.IsFinite(hazardSafetyMarginYalms) && hazardSafetyMarginYalms >= 0f
            ? hazardSafetyMarginYalms
            : HazardSafetyMarginYalms;

        if (!hasTarget)
        {
            return TryBuildNpcTankFallback(
                in player,
                role,
                playerPos,
                party,
                liveHostiles.Length > 0,
                liveHostiles.Length,
                localInCombat,
                partyOrPlayerInCombat,
                hasCapturedFrame,
                in dutyContext,
                activeHazards,
                hasLineOfSight,
                nowSec,
                sampledAtMs,
                prefMargin);
        }

        var targetPos = target.PositionYalms!.Value;
        var isCastProtected = role is JobRole.MagicDps or JobRole.Healer;
        var targetHitboxDist = FrameQuery.HitboxDistanceYalms(player, target) ?? HorizontalDistance(playerPos, targetPos);
        var combinedHitbox = MathF.Max(0f, player.HitboxRadiusYalms ?? 0.5f) + MathF.Max(0f, target.HitboxRadiusYalms ?? 0.5f);

        var feedbackValid = rangeFeedback.AtMs > 0
            && (sampledAtMs - rangeFeedback.AtMs) is >= 0L and <= RangeFeedbackTtlMs
            && (rangeFeedback.IsOutOfRange || rangeFeedback.IsLineOfSightBlocked)
            && (rangeFeedback.TargetObjectId == 0UL || rangeFeedback.TargetObjectId == target.ObjectId);
        var feedbackLosBlocked = feedbackValid && rangeFeedback.IsLineOfSightBlocked;
        var feedbackOutOfRange = feedbackValid && rangeFeedback.IsOutOfRange;

        var groundLosClear = hasLineOfSight is null || hasLineOfSight(playerPos, targetPos);
        var losClear = groundLosClear && !feedbackLosBlocked;

        if (_lastTrackedTargetId != 0UL && _lastTrackedTargetId != target.ObjectId)
        {
            _stopHoldUntilSec = float.NegativeInfinity;
            _hasLockedNavexDest = false;
            _hasLastSafeStandAngle = false;
        }
        _lastTrackedTargetId = target.ObjectId;

        var packCount = CountClusterHostiles(liveHostiles, targetPos, PackClusterRadiusYalms);
        var engagedPackCount = CountEngagedClusterHostiles(liveHostiles, player.ObjectId, party, enemyListIds, targetPos, PackClusterRadiusYalms);

        // 2. 按职能计算进出迟滞距离与理想落点。
        bool needMoveToStart;
        bool satisfiedToStop;
        Vector3 desiredDest;
        Vector3 navexAnchorPos = targetPos;
        ulong navexAnchorId = target.ObjectId;
        float goalMinRange;
        float goalMaxRange;
        float effectiveStopRange;
        bool useMeleeRingGoal;
        string reason;

        switch (role)
        {
            case JobRole.Tank:
            {
                var anchorPoint = targetPos;
                var metricDist = targetHitboxDist;
                if (dutyContext.IsNonBossCombatHold && engagedPackCount >= 2
                    && TryComputePackCentroid(liveHostiles, player.ObjectId, party, enemyListIds, targetPos, PackClusterRadiusYalms, out var centroid))
                {
                    // 坦克居中聚怪时确保质心落点始终处于主目标近战攻击圈内，防止站在质心却打不到主目标引发震荡。
                    anchorPoint = ClampToRadius(centroid, targetPos, combinedHitbox + TankStopRangeYalms);
                    var centroidGap = MathF.Max(0f, HorizontalDistance(playerPos, anchorPoint) - combinedHitbox);
                    metricDist = MathF.Max(targetHitboxDist, centroidGap);
                }

                needMoveToStart = metricDist > TankEnterRangeYalms;
                satisfiedToStop = metricDist <= TankStopRangeYalms;
                desiredDest = ComputeStandPoint(playerPos, anchorPoint, combinedHitbox + 1.4f);
                desiredDest = ClampToRadius(desiredDest, targetPos, combinedHitbox + TankStopRangeYalms);
                navexAnchorPos = anchorPoint;
                effectiveStopRange = TankStopRangeYalms;
                goalMinRange = MathF.Max(0.4f, combinedHitbox * 0.5f);
                goalMaxRange = combinedHitbox + TankStopRangeYalms;
                useMeleeRingGoal = true;
                reason = "tank_engage";
                break;
            }

            case JobRole.MeleeDps:
            {
                needMoveToStart = targetHitboxDist > MeleeEnterRangeYalms;
                satisfiedToStop = targetHitboxDist <= MeleeStopRangeYalms;
                desiredDest = ComputeStandPoint(playerPos, targetPos, combinedHitbox + 1.4f);
                effectiveStopRange = MeleeStopRangeYalms;
                goalMinRange = MathF.Max(0.4f, combinedHitbox * 0.5f);
                goalMaxRange = combinedHitbox + MeleeStopRangeYalms;
                useMeleeRingGoal = true;
                reason = "melee_engage";
                break;
            }

            case JobRole.MagicDps:
            {
                var enterRange = primaryActionRange is >= 12f and <= 30f
                    ? MathF.Min(DefaultRangedEnterRangeYalms, primaryActionRange - 3.0f)
                    : DefaultRangedEnterRangeYalms;
                enterRange = Math.Clamp(enterRange, 12.0f, DefaultRangedEnterRangeYalms);
                var stopRange = MathF.Min(DefaultRangedStopRangeYalms, enterRange - 3.0f);

                needMoveToStart = targetHitboxDist > enterRange;
                satisfiedToStop = targetHitboxDist <= stopRange;
                desiredDest = ComputeStandPoint(playerPos, targetPos, combinedHitbox + MathF.Max(2.0f, stopRange - 1.0f));
                effectiveStopRange = stopRange;
                goalMinRange = 0f;
                goalMaxRange = combinedHitbox + stopRange;
                useMeleeRingGoal = false;
                reason = "caster_engage";
                break;
            }

            case JobRole.RangedDps:
            {
                var closeAoe = packCount >= 3 && hasCloseAoeAction;
                var enterRange = closeAoe ? RangedCloseAoeEnterRangeYalms : DefaultRangedEnterRangeYalms;
                var stopRange = closeAoe ? RangedCloseAoeStopRangeYalms : DefaultRangedStopRangeYalms;

                needMoveToStart = targetHitboxDist > enterRange;
                satisfiedToStop = targetHitboxDist <= stopRange;
                desiredDest = ComputeStandPoint(playerPos, targetPos, combinedHitbox + MathF.Max(2.0f, stopRange - 1.0f));
                effectiveStopRange = stopRange;
                goalMinRange = 0f;
                goalMaxRange = combinedHitbox + stopRange;
                useMeleeRingGoal = false;
                reason = closeAoe ? "ranged_aoe_engage" : "ranged_engage";
                break;
            }

            case JobRole.Healer:
            {
                // 治疗拆分“跟坦”与“接敌”两个独立迟滞态，消除 15y < allyDist <= 20y 时 _isMoving 突变导致的反向乒乓拉扯。
                var hasAllyAnchor = TryGetHealerAllyAnchor(party, player.ObjectId, out var allyPos);
                var allyDist = hasAllyAnchor ? HorizontalDistance(playerPos, allyPos) : 0f;

                var followTankActive = hasAllyAnchor && (_healerIntent == HealerMoveIntent.FollowTank
                    ? allyDist > HealerTankStopRangeYalms
                    : allyDist > HealerTankEnterRangeYalms);
                var engageTargetActive = _healerIntent == HealerMoveIntent.EngageTarget
                    ? targetHitboxDist > DefaultRangedStopRangeYalms
                    : targetHitboxDist > DefaultRangedEnterRangeYalms;

                if (followTankActive)
                {
                    _healerIntent = HealerMoveIntent.FollowTank;
                    needMoveToStart = true;
                    satisfiedToStop = false;
                    desiredDest = ComputeStandPoint(playerPos, allyPos, HealerTankStopRangeYalms - 1.0f);
                    navexAnchorPos = allyPos;
                    effectiveStopRange = HealerTankStopRangeYalms;
                    goalMinRange = 0f;
                    goalMaxRange = HealerTankStopRangeYalms;
                    useMeleeRingGoal = false;
                    reason = "healer_follow_tank";
                }
                else if (engageTargetActive)
                {
                    _healerIntent = HealerMoveIntent.EngageTarget;
                    needMoveToStart = true;
                    satisfiedToStop = false;
                    desiredDest = ComputeStandPoint(playerPos, targetPos, combinedHitbox + DefaultRangedStopRangeYalms - 1.0f);
                    if (hasAllyAnchor && HorizontalDistance(desiredDest, allyPos) > HealerTankEnterRangeYalms - 1.0f)
                        desiredDest = ClampToRadius(desiredDest, allyPos, HealerTankEnterRangeYalms - 1.0f);
                    effectiveStopRange = DefaultRangedStopRangeYalms;
                    goalMinRange = 0f;
                    goalMaxRange = combinedHitbox + DefaultRangedStopRangeYalms;
                    useMeleeRingGoal = false;
                    reason = "healer_engage";
                }
                else
                {
                    _healerIntent = HealerMoveIntent.None;
                    needMoveToStart = false;
                    satisfiedToStop = true;
                    desiredDest = ComputeStandPoint(playerPos, targetPos, combinedHitbox + DefaultRangedStopRangeYalms - 1.0f);
                    effectiveStopRange = DefaultRangedStopRangeYalms;
                    goalMinRange = 0f;
                    goalMaxRange = combinedHitbox + DefaultRangedStopRangeYalms;
                    useMeleeRingGoal = false;
                    reason = "healer_engage";
                }
                break;
            }

            default:
            {
                needMoveToStart = targetHitboxDist > DefaultRangedEnterRangeYalms;
                satisfiedToStop = targetHitboxDist <= DefaultRangedStopRangeYalms;
                desiredDest = ComputeStandPoint(playerPos, targetPos, combinedHitbox + DefaultRangedStopRangeYalms - 1.0f);
                effectiveStopRange = DefaultRangedStopRangeYalms;
                goalMinRange = 0f;
                goalMaxRange = combinedHitbox + DefaultRangedStopRangeYalms;
                useMeleeRingGoal = false;
                reason = "default_engage";
                break;
            }
        }

        var isRangedLike = role is JobRole.MagicDps or JobRole.RangedDps or JobRole.Healer;
        // 若仅有超距反馈且视线通畅，但玩家已明显走入安全射程内，允许停步尝试施法（以自然清除反馈），防止 1.5s TTL 内把远程拉进近战贴脸。
        var effectiveOutOfRangeUrgent = feedbackOutOfRange
            && (!isRangedLike || targetHitboxDist > MathF.Max(8.0f, effectiveStopRange - 2.0f));
        var urgent = !losClear || effectiveOutOfRangeUrgent || feedbackLosBlocked;
        if (feedbackLosBlocked || !groundLosClear)
            reason = "los_blocked";
        else if (effectiveOutOfRangeUrgent)
            reason = "out_of_range";

        // 反馈触发超距或视线受阻且按射程已落点原地时，按职能安全推进：远程/法系/治疗绝不强拉至 2.0y 贴脸近战距。
        if (urgent && HorizontalDistance(playerPos, desiredDest) < 1.5f)
        {
            var urgentStandDist = isRangedLike
                ? (feedbackLosBlocked || !groundLosClear
                    ? combinedHitbox + MathF.Min(6.0f, MathF.Max(4.0f, goalMaxRange * 0.45f))
                    : combinedHitbox + MathF.Max(8.0f, effectiveStopRange - 3.0f))
                : combinedHitbox + MathF.Min(2.0f, goalMaxRange * 0.5f);
            desiredDest = ComputeStandPoint(playerPos, targetPos, urgentStandDist);
        }

        // 非首领持战期由战斗走位接管停稳；首领房内仅在实际进战后抑制 MacroNavex，避免开怪前进房途中被 WithinRange 拦在门口。
        var suppressMacroHold = dutyContext.IsNonBossCombatHold ? partyOrPlayerInCombat : localInCombat;

        // 3. 进出迟滞与 0.5s 停稳锁。
        if (!_isMoving)
        {
            if (!needMoveToStart && !urgent)
            {
                _healerIntent = HealerMoveIntent.None;
                _preferNavexActive = false;
                _hasLockedNavexDest = false;
                _hasLastSafeStandAngle = false;
                _goalChannel?.Clear();
                LastDiagnostics = MakeDiagnostics(true, hasCapturedFrame, liveHostiles.Length, partyOrPlayerInCombat, role, false, "WithinRange", reason, target.ObjectId, targetHitboxDist, Vector3.Zero, false, in dutyContext);
                return suppressMacroHold ? CombatPositioningRequest.HoldPosition("WithinRange") : CombatPositioningRequest.None;
            }

            if (!urgent && nowSec < _stopHoldUntilSec)
            {
                _healerIntent = HealerMoveIntent.None;
                _goalChannel?.Clear();
                LastDiagnostics = MakeDiagnostics(true, hasCapturedFrame, liveHostiles.Length, partyOrPlayerInCombat, role, false, "StopHoldLock", reason, target.ObjectId, targetHitboxDist, Vector3.Zero, false, in dutyContext);
                return suppressMacroHold ? CombatPositioningRequest.HoldPosition("StopHoldLock") : CombatPositioningRequest.None;
            }

            _isMoving = true;
        }
        else if (satisfiedToStop && !urgent)
        {
            _isMoving = false;
            _healerIntent = HealerMoveIntent.None;
            _preferNavexActive = false;
            _hasLockedNavexDest = false;
            _hasLastSafeStandAngle = false;
            _stopHoldUntilSec = nowSec + StopHoldDurationSec;
            _goalChannel?.Clear();
            LastDiagnostics = MakeDiagnostics(true, hasCapturedFrame, liveHostiles.Length, partyOrPlayerInCombat, role, false, "WithinRange", reason, target.ObjectId, targetHitboxDist, Vector3.Zero, false, in dutyContext);
            return suppressMacroHold ? CombatPositioningRequest.HoldPosition("WithinRange") : CombatPositioningRequest.None;
        }

        // 4. 拴绳钳位：绝不拉离当前节点/场地允许半径。
        if (dutyContext.LeashRadiusYalms > 0f && IsFinite(dutyContext.AnchorPosition))
            desiredDest = ClampToRadius(desiredDest, dutyContext.AnchorPosition, dutyContext.LeashRadiusYalms);

        var moveHorizontalDist = HorizontalDistance(playerPos, desiredDest);
        var heightDelta = MathF.Abs(desiredDest.Y - playerPos.Y);
        if (moveHorizontalDist <= MinEffectiveMoveDeltaYalms && heightDelta <= NavexHeightDeltaThresholdYalms && losClear)
        {
            _isMoving = false;
            _healerIntent = HealerMoveIntent.None;
            _preferNavexActive = false;
            _hasLockedNavexDest = false;
            _hasLastSafeStandAngle = false;
            _stopHoldUntilSec = nowSec + StopHoldDurationSec;
            _goalChannel?.Clear();
            LastDiagnostics = MakeDiagnostics(true, hasCapturedFrame, liveHostiles.Length, partyOrPlayerInCombat, role, false, "WithinMinDelta", reason, target.ObjectId, targetHitboxDist, desiredDest, false, in dutyContext);
            return suppressMacroHold ? CombatPositioningRequest.HoldPosition("WithinMinDelta") : CombatPositioningRequest.None;
        }

        // 5. 混合路由（带迟滞：>10.5y 进 Navex、<7.5y 且 LOS 连续清晰 >=0.35s 才退直行），并在 Navex 期锁定稳定锚点防自致重算风暴。
        var preferNavex = UpdatePreferNavexHysteresis(moveHorizontalDist, heightDelta, groundLosClear, feedbackLosBlocked, nowSec);
        if (preferNavex)
        {
            desiredDest = ResolveLockedNavexDestination(
                navexAnchorId,
                navexAnchorPos,
                desiredDest,
                in dutyContext,
                activeHazards,
                nowSec,
                prefMargin);
            moveHorizontalDist = HorizontalDistance(playerPos, desiredDest);
            heightDelta = MathF.Abs(desiredDest.Y - playerPos.Y);
        }
        else
        {
            _hasLockedNavexDest = false;
        }

        var hardMargin = float.IsFinite(hardHazardSafetyMarginYalms) && hardHazardSafetyMarginYalms >= 0f
            ? MathF.Min(prefMargin, hardHazardSafetyMarginYalms)
            : MathF.Min(prefMargin, HazardSafetyMarginYalms);

        var redirectedByHazard = false;
        if (activeHazards.Length > 0)
        {
            var playerXZ = new Vector2(playerPos.X, playerPos.Z);
            var destXZ = new Vector2(desiredDest.X, desiredDest.Z);
            var isPathSafe = !preferNavex
                ? IsDestinationAndSegmentSafe(activeHazards, playerXZ, destXZ, nowSec, prefMargin)
                : (!IsPointInsideAnyHazard(activeHazards, destXZ, nowSec, prefMargin)
                    && (!groundLosClear || IsDestinationAndSegmentSafe(activeHazards, playerXZ, destXZ, nowSec, prefMargin)));

            if (!isPathSafe)
            {
                var ringRadius = MathF.Max(combinedHitbox + 1.0f, HorizontalDistance(targetPos, desiredDest));
                if (TryFindSafeStandPoint(activeHazards, playerPos, targetPos, ringRadius, in dutyContext, nowSec, prefMargin, checkSegment: !preferNavex || groundLosClear, isPointWalkable, out var safeDest, out var chosenAngle)
                    || (hardMargin < prefMargin - 1e-3f
                        && TryFindSafeStandPoint(activeHazards, playerPos, targetPos, ringRadius, in dutyContext, nowSec, hardMargin, checkSegment: !preferNavex || groundLosClear, isPointWalkable, out safeDest, out chosenAngle)))
                {
                    desiredDest = safeDest;
                    _hasLastSafeStandAngle = true;
                    _lastSafeStandAngleRad = chosenAngle;
                    redirectedByHazard = true;

                    // 替换安全落点后必须重算距离/高度/视线并刷新 preferNavex，防止绕火落点远超 9y 或隔墙时以直行顶墙。
                    var safeDist = HorizontalDistance(playerPos, desiredDest);
                    var safeHeightDelta = MathF.Abs(desiredDest.Y - playerPos.Y);
                    var safeLosClear = hasLineOfSight is null || hasLineOfSight(playerPos, desiredDest);
                    preferNavex = UpdatePreferNavexHysteresis(safeDist, safeHeightDelta, safeLosClear && groundLosClear, feedbackLosBlocked, nowSec);
                    if (preferNavex)
                    {
                        _hasLockedNavexDest = true;
                        _lockedNavexDest = desiredDest;
                        _lockedNavexAnchorId = navexAnchorId;
                        _lockedNavexAnchorPos = navexAnchorPos;
                    }
                }
                else
                {
                    // 整个接敌环被 AoE 覆盖：绝不主动踩火，交由避险层接管或原地等待（抑制穿透到无避险意识的 MacroNavex）。
                    _goalChannel?.Clear();
                    LastDiagnostics = MakeDiagnostics(true, hasCapturedFrame, liveHostiles.Length, partyOrPlayerInCombat, role, false, "HazardBlocked", reason, target.ObjectId, targetHitboxDist, desiredDest, preferNavex, in dutyContext);
                    return CombatPositioningRequest.HoldPosition("HazardBlocked");
                }
            }
        }

        if (!redirectedByHazard)
            _hasLastSafeStandAngle = false;

        if (!preferNavex)
        {
            // 向避险求解器发布近距接敌 GoalSpec，使走廊躲 AoE 时顺带贴近攻击环。
            if (_goalChannel is not null)
            {
                var targetXZ = new Vector2(targetPos.X, targetPos.Z);
                var goal = useMeleeRingGoal
                    ? GoalSpec.CreateMeleeTargetRing(targetXZ, goalMinRange, goalMaxRange, uptimeWeight: 2.5f)
                    : GoalSpec.CreateRangedCircle(targetXZ, goalMaxRange, uptimeWeight: 1.5f);
                _goalChannel.Publish(in goal, sampledAtMs);
            }
        }
        else
        {
            _goalChannel?.Clear();
        }

        var arrivalTol = role is JobRole.Tank or JobRole.MeleeDps ? 0.45f : 0.65f;
        LastDiagnostics = MakeDiagnostics(true, hasCapturedFrame, liveHostiles.Length, partyOrPlayerInCombat, role, true, "Active", reason, target.ObjectId, targetHitboxDist, desiredDest, preferNavex, in dutyContext);
        return new CombatPositioningRequest(
            IsActive: true,
            Destination3D: desiredDest,
            ArrivalToleranceYalms: arrivalTol,
            PreferNavex: preferNavex,
            RequireCastProtection: isCastProtected,
            Reason: reason,
            SuppressMacroFallback: suppressMacroHold);
    }

    private CombatPositioningRequest TryBuildNpcTankFallback(
        in PlayerSnapshot player,
        JobRole role,
        Vector3 playerPos,
        ReadOnlySpan<PartyMemberSnapshot> party,
        bool hasAnyLiveHostile,
        int capturedHostileCount,
        bool localInCombat,
        bool partyOrPlayerInCombat,
        bool hasCapturedFrame,
        in CombatPositioningDutyContext dutyContext,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        Func<Vector3, Vector3, bool>? hasLineOfSight,
        float nowSec,
        long sampledAtMs,
        float prefMargin)
    {
        if (!dutyContext.IsNonBossCombatHold || (!hasAnyLiveHostile && !localInCombat))
        {
            Reset();
            LastDiagnostics = MakeDiagnostics(true, hasCapturedFrame, capturedHostileCount, partyOrPlayerInCombat, role, false, !dutyContext.IsNonBossCombatHold ? "NotCombatHold" : "NoTargetNoNpcTank", string.Empty, 0UL, float.NaN, Vector3.Zero, false, in dutyContext);
            return CombatPositioningRequest.None;
        }

        Vector3 npcTankPos = default;
        var npcTankId = 0UL;
        var foundNpcTank = false;
        for (var i = 0; i < party.Length; i++)
        {
            ref readonly var m = ref party[i];
            if (m.ObjectId == 0UL
                || m.ObjectId == player.ObjectId
                || !m.IsNpcBuddy
                || ResolveEffectiveRole(m.JobId, m.Role) != JobRole.Tank
                || m.IsDead == true
                || m.PositionYalms is not { } pos
                || !IsFinite(pos))
            {
                continue;
            }

            npcTankPos = pos;
            npcTankId = m.ObjectId;
            foundNpcTank = true;
            break;
        }

        if (!foundNpcTank)
        {
            Reset();
            LastDiagnostics = MakeDiagnostics(true, hasCapturedFrame, capturedHostileCount, partyOrPlayerInCombat, role, false, "NoTargetNoNpcTank", string.Empty, 0UL, float.NaN, Vector3.Zero, false, in dutyContext);
            return CombatPositioningRequest.None;
        }

        var distToTank = HorizontalDistance(playerPos, npcTankPos);
        // 非首领持战期由战斗走位接管停稳；首领房内仅在实际进战后抑制 MacroNavex，避免开怪前进房途中被 WithinRange 拦在门口。
        var suppressMacroHold = dutyContext.IsNonBossCombatHold ? partyOrPlayerInCombat : localInCombat;
        if (!_isMoving)
        {
            if (distToTank <= NpcTankFallbackDistanceYalms)
            {
                _preferNavexActive = false;
                _hasLockedNavexDest = false;
                _goalChannel?.Clear();
                LastDiagnostics = MakeDiagnostics(true, hasCapturedFrame, capturedHostileCount, partyOrPlayerInCombat, role, false, "WithinRange", "npc_tank_fallback", npcTankId, distToTank, Vector3.Zero, false, in dutyContext);
                return suppressMacroHold ? CombatPositioningRequest.HoldPosition("WithinRange") : CombatPositioningRequest.None;
            }

            if (nowSec < _stopHoldUntilSec)
            {
                _goalChannel?.Clear();
                LastDiagnostics = MakeDiagnostics(true, hasCapturedFrame, capturedHostileCount, partyOrPlayerInCombat, role, false, "StopHoldLock", "npc_tank_fallback", npcTankId, distToTank, Vector3.Zero, false, in dutyContext);
                return suppressMacroHold ? CombatPositioningRequest.HoldPosition("StopHoldLock") : CombatPositioningRequest.None;
            }

            _isMoving = true;
        }
        else if (distToTank <= NpcTankTrailOffsetYalms + 2.0f)
        {
            _isMoving = false;
            _preferNavexActive = false;
            _hasLockedNavexDest = false;
            _stopHoldUntilSec = nowSec + StopHoldDurationSec;
            _goalChannel?.Clear();
            LastDiagnostics = MakeDiagnostics(true, hasCapturedFrame, capturedHostileCount, partyOrPlayerInCombat, role, false, "WithinRange", "npc_tank_fallback", npcTankId, distToTank, Vector3.Zero, false, in dutyContext);
            return suppressMacroHold ? CombatPositioningRequest.HoldPosition("WithinRange") : CombatPositioningRequest.None;
        }

        var dest = ComputeStandPoint(playerPos, npcTankPos, NpcTankTrailOffsetYalms);
        if (dutyContext.LeashRadiusYalms > 0f && IsFinite(dutyContext.AnchorPosition))
            dest = ClampToRadius(dest, dutyContext.AnchorPosition, dutyContext.LeashRadiusYalms);

        var moveDist = HorizontalDistance(playerPos, dest);
        if (moveDist <= MinEffectiveMoveDeltaYalms)
        {
            _isMoving = false;
            _preferNavexActive = false;
            _hasLockedNavexDest = false;
            _stopHoldUntilSec = nowSec + StopHoldDurationSec;
            _goalChannel?.Clear();
            LastDiagnostics = MakeDiagnostics(true, hasCapturedFrame, capturedHostileCount, partyOrPlayerInCombat, role, false, "WithinMinDelta", "npc_tank_fallback", npcTankId, distToTank, dest, false, in dutyContext);
            return suppressMacroHold ? CombatPositioningRequest.HoldPosition("WithinMinDelta") : CombatPositioningRequest.None;
        }

        var losClear = hasLineOfSight is null || hasLineOfSight(playerPos, dest);
        var preferNavex = UpdatePreferNavexHysteresis(moveDist, MathF.Abs(dest.Y - playerPos.Y), losClear, feedbackLosBlocked: false, nowSec);
        if (preferNavex)
        {
            dest = ResolveLockedNavexDestination(
                npcTankId,
                npcTankPos,
                dest,
                in dutyContext,
                activeHazards,
                nowSec,
                prefMargin);
        }
        else
        {
            _hasLockedNavexDest = false;
        }

        if (activeHazards.Length > 0)
        {
            var playerXZ = new Vector2(playerPos.X, playerPos.Z);
            var destXZ = new Vector2(dest.X, dest.Z);
            var unsafeMove = !preferNavex
                ? !IsDestinationAndSegmentSafe(activeHazards, playerXZ, destXZ, nowSec, prefMargin)
                : IsPointInsideAnyHazard(activeHazards, destXZ, nowSec, prefMargin);
            if (unsafeMove)
            {
                _goalChannel?.Clear();
                LastDiagnostics = MakeDiagnostics(true, hasCapturedFrame, capturedHostileCount, partyOrPlayerInCombat, role, false, "HazardBlocked", "npc_tank_fallback", npcTankId, distToTank, dest, preferNavex, in dutyContext);
                return CombatPositioningRequest.HoldPosition("HazardBlocked");
            }
        }

        _goalChannel?.Clear();
        LastDiagnostics = MakeDiagnostics(true, hasCapturedFrame, capturedHostileCount, partyOrPlayerInCombat, role, true, "Active", "npc_tank_fallback", npcTankId, distToTank, dest, preferNavex, in dutyContext);
        return new CombatPositioningRequest(
            IsActive: true,
            Destination3D: dest,
            ArrivalToleranceYalms: 0.75f,
            PreferNavex: preferNavex,
            RequireCastProtection: role is JobRole.MagicDps or JobRole.Healer,
            Reason: "npc_tank_fallback",
            SuppressMacroFallback: suppressMacroHold);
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
        var maxSearchFromAnchor = dutyContext.LeashRadiusYalms > 0f
            ? dutyContext.LeashRadiusYalms + 25.0f
            : float.PositiveInfinity;
        var playerPos = player.PositionYalms!.Value;

        // 1. 当前目标优先（已进战/仇恨列表/锁队友或玩家已进战，且在搜索范围内）。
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

        // 2. 否则挑选最近的已进战/仇恨列表/锁队友敌对实体。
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
            var dSq = HorizontalDistanceSquared(playerPos, pos);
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
        if (HorizontalDistance(pos, playerPos) <= MaxSearchFromPlayerYalms)
            return true;
        if (!float.IsFinite(maxFromAnchor) || !IsFinite(dutyContext.AnchorPosition))
            return true;
        return HorizontalDistance(pos, dutyContext.AnchorPosition) <= maxFromAnchor;
    }

    private static bool IsEngagedHostile(
        in EntitySnapshot entity,
        ulong playerId,
        ReadOnlySpan<PartyMemberSnapshot> party,
        ReadOnlySpan<ulong> enemyListIds)
    {
        if (entity.InCombat == true)
            return true;
        if (ContainsObjectId(enemyListIds, entity.ObjectId))
            return true;
        return IsPartyObject(entity.CurrentTargetObjectId, playerId, party);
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

    private static bool ContainsObjectId(ReadOnlySpan<ulong> ids, ulong targetId)
    {
        if (targetId == 0UL)
            return false;
        for (var i = 0; i < ids.Length; i++)
        {
            if (ids[i] == targetId)
                return true;
        }
        return false;
    }

    private static CombatPositioningDiagnostics MakeDiagnostics(
        bool enabled,
        bool hasCapturedFrame,
        int capturedHostileCount,
        bool partyOrPlayerInCombat,
        JobRole effectiveRole,
        bool isActive,
        string skipReason,
        string reason,
        ulong selectedTargetId,
        float targetDistanceYalms,
        Vector3 destination3D,
        bool preferNavex,
        in CombatPositioningDutyContext dutyContext) => new(
            Enabled: enabled,
            HasCapturedFrame: hasCapturedFrame,
            CapturedHostileCount: capturedHostileCount,
            PartyOrPlayerInCombat: partyOrPlayerInCombat,
            EffectiveRole: effectiveRole,
            IsActive: isActive,
            SkipReason: skipReason,
            Reason: reason,
            SelectedTargetId: selectedTargetId,
            TargetDistanceYalms: targetDistanceYalms,
            Destination3D: destination3D,
            PreferNavex: preferNavex,
            DutyContext: dutyContext);

    private static bool IsPartyObject(ulong? objectId, ulong playerId, ReadOnlySpan<PartyMemberSnapshot> party)
    {
        if (objectId is not > 0UL)
            return false;
        var id = objectId.Value;
        if (id == playerId)
            return true;
        for (var i = 0; i < party.Length; i++)
        {
            if (party[i].ObjectId == id)
                return true;
        }
        return false;
    }

    private static bool TryGetHealerAllyAnchor(ReadOnlySpan<PartyMemberSnapshot> party, ulong playerId, out Vector3 anchor)
    {
        // 优先跟随存活的坦克队友。
        for (var i = 0; i < party.Length; i++)
        {
            ref readonly var m = ref party[i];
            if (m.ObjectId != 0UL && m.ObjectId != playerId && ResolveEffectiveRole(m.JobId, m.Role) == JobRole.Tank && m.IsDead != true && m.PositionYalms is { } pos && IsFinite(pos))
            {
                anchor = pos;
                return true;
            }
        }

        // 回退至全部存活非自身队友质心。
        var sum = Vector3.Zero;
        var count = 0;
        for (var i = 0; i < party.Length; i++)
        {
            ref readonly var m = ref party[i];
            if (m.ObjectId != 0UL && m.ObjectId != playerId && m.IsDead != true && m.PositionYalms is { } pos && IsFinite(pos))
            {
                sum += pos;
                count++;
            }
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
            if (HorizontalDistanceSquared(liveHostiles[i].PositionYalms!.Value, center) <= rSq)
                count++;
        }
        return count;
    }

    private static int CountEngagedClusterHostiles(
        ReadOnlySpan<EntitySnapshot> liveHostiles,
        ulong playerId,
        ReadOnlySpan<PartyMemberSnapshot> party,
        ReadOnlySpan<ulong> enemyListIds,
        Vector3 center,
        float radiusYalms)
    {
        var rSq = radiusYalms * radiusYalms;
        var count = 0;
        for (var i = 0; i < liveHostiles.Length; i++)
        {
            ref readonly var e = ref liveHostiles[i];
            if (!IsEngagedHostile(in e, playerId, party, enemyListIds))
                continue;
            if (HorizontalDistanceSquared(e.PositionYalms!.Value, center) <= rSq)
                count++;
        }
        return count;
    }

    private static bool TryComputePackCentroid(
        ReadOnlySpan<EntitySnapshot> liveHostiles,
        ulong playerId,
        ReadOnlySpan<PartyMemberSnapshot> party,
        ReadOnlySpan<ulong> enemyListIds,
        Vector3 seedPos,
        float radiusYalms,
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
            if (HorizontalDistanceSquared(pos, seedPos) <= rSq)
            {
                sum += pos;
                count++;
            }
        }

        if (count > 0)
        {
            centroid = sum / count;
            return true;
        }

        centroid = seedPos;
        return false;
    }

    private static void InspectActionRanges(
        ReadOnlySpan<ActionStateSnapshot> actions,
        JobRole role,
        out float primaryRange,
        out bool hasCloseAoe)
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

    private static Vector3 ComputeStandPoint(Vector3 playerPos, Vector3 anchorPos, float desiredCenterDistance)
    {
        var dx = playerPos.X - anchorPos.X;
        var dz = playerPos.Z - anchorPos.Z;
        var lenSq = (dx * dx) + (dz * dz);
        if (lenSq < 1e-6f)
            return anchorPos;

        var len = MathF.Sqrt(lenSq);
        if (len <= desiredCenterDistance)
            return playerPos;

        var scale = desiredCenterDistance / len;
        return new Vector3(anchorPos.X + (dx * scale), anchorPos.Y, anchorPos.Z + (dz * scale));
    }

    private static Vector3 ClampToRadius(Vector3 point, Vector3 center, float maxRadius)
    {
        var dx = point.X - center.X;
        var dz = point.Z - center.Z;
        var lenSq = (dx * dx) + (dz * dz);
        if (lenSq <= maxRadius * maxRadius || lenSq < 1e-6f)
            return point;

        var scale = maxRadius / MathF.Sqrt(lenSq);
        return new Vector3(center.X + (dx * scale), point.Y, center.Z + (dz * scale));
    }

    private bool UpdatePreferNavexHysteresis(
        float moveHorizontalDist,
        float heightDelta,
        bool groundLosClear,
        bool feedbackLosBlocked,
        float nowSec)
    {
        if (!groundLosClear || feedbackLosBlocked)
        {
            _losClearSinceSec = float.NegativeInfinity;
            _preferNavexActive = true;
            return true;
        }

        if (float.IsNegativeInfinity(_losClearSinceSec))
            _losClearSinceSec = nowSec;

        if (_preferNavexActive)
        {
            var losSustained = (nowSec - _losClearSinceSec) >= NavexLosClearExitHoldSec;
            if (moveHorizontalDist < NavexExitDistanceYalms
                && heightDelta <= NavexHeightDeltaThresholdYalms * 0.75f
                && losSustained)
            {
                _preferNavexActive = false;
            }
        }
        else if (moveHorizontalDist > NavexEnterDistanceYalms || heightDelta > NavexHeightDeltaThresholdYalms)
        {
            _preferNavexActive = true;
        }

        return _preferNavexActive;
    }

    private Vector3 ResolveLockedNavexDestination(
        ulong anchorId,
        Vector3 anchorPos,
        Vector3 freshDest,
        in CombatPositioningDutyContext dutyContext,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        float nowSec,
        float hazardMargin)
    {
        if (_hasLockedNavexDest && _lockedNavexAnchorId == anchorId)
        {
            var anchorMovedSq = HorizontalDistanceSquared(anchorPos, _lockedNavexAnchorPos);
            var anchorHeightDelta = MathF.Abs(anchorPos.Y - _lockedNavexAnchorPos.Y);
            var withinLeash = dutyContext.LeashRadiusYalms <= 0f
                || !IsFinite(dutyContext.AnchorPosition)
                || HorizontalDistance(_lockedNavexDest, dutyContext.AnchorPosition) <= dutyContext.LeashRadiusYalms + 0.5f;
            var destSafe = activeHazards.Length == 0
                || !IsPointInsideAnyHazard(activeHazards, new Vector2(_lockedNavexDest.X, _lockedNavexDest.Z), nowSec, hazardMargin);

            if (anchorMovedSq < NavexAnchorRecomputeMoveYalms * NavexAnchorRecomputeMoveYalms
                && anchorHeightDelta <= 1.0f
                && withinLeash
                && destSafe)
            {
                return _lockedNavexDest;
            }
        }

        _hasLockedNavexDest = true;
        _lockedNavexDest = freshDest;
        _lockedNavexAnchorId = anchorId;
        _lockedNavexAnchorPos = anchorPos;
        return freshDest;
    }

    private bool TryFindSafeStandPoint(
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector3 playerPos,
        Vector3 targetPos,
        float ringRadius,
        in CombatPositioningDutyContext dutyContext,
        float nowSec,
        float marginYalms,
        bool checkSegment,
        Func<Vector3, bool>? isPointWalkable,
        out Vector3 safeDest,
        out float chosenAngleRad)
    {
        const int Samples = 8;
        const float AngleStickinessBonusYalms = 1.5f;
        const float AngleStickinessWindowRad = 0.45f;

        var playerXZ = new Vector2(playerPos.X, playerPos.Z);
        var bestWalkableScore = float.PositiveInfinity;
        var foundWalkable = false;
        var bestWalkableDest = default(Vector3);
        var bestWalkableAngle = 0f;

        var bestFallbackScore = float.PositiveInfinity;
        var foundFallback = false;
        var bestFallbackDest = default(Vector3);
        var bestFallbackAngle = 0f;

        for (var i = 0; i < Samples; i++)
        {
            var angle = (MathF.PI * 2f * i) / Samples;
            var cand = new Vector3(
                targetPos.X + (MathF.Cos(angle) * ringRadius),
                targetPos.Y,
                targetPos.Z + (MathF.Sin(angle) * ringRadius));
            if (dutyContext.LeashRadiusYalms > 0f && IsFinite(dutyContext.AnchorPosition))
                cand = ClampToRadius(cand, dutyContext.AnchorPosition, dutyContext.LeashRadiusYalms);

            var candXZ = new Vector2(cand.X, cand.Z);
            var safe = checkSegment
                ? IsDestinationAndSegmentSafe(hazards, playerXZ, candXZ, nowSec, marginYalms)
                : !IsPointInsideAnyHazard(hazards, candXZ, nowSec, marginYalms);
            if (!safe)
                continue;

            var score = Vector2.Distance(playerXZ, candXZ);
            if (_hasLastSafeStandAngle && AngularDistanceRad(angle, _lastSafeStandAngleRad) <= AngleStickinessWindowRad)
                score = MathF.Max(0f, score - AngleStickinessBonusYalms);

            var walkable = isPointWalkable is null || isPointWalkable(cand);
            if (walkable)
            {
                if (score < bestWalkableScore)
                {
                    bestWalkableScore = score;
                    bestWalkableDest = cand;
                    bestWalkableAngle = angle;
                    foundWalkable = true;
                }
            }
            else if (score < bestFallbackScore)
            {
                bestFallbackScore = score;
                bestFallbackDest = cand;
                bestFallbackAngle = angle;
                foundFallback = true;
            }
        }

        if (foundWalkable)
        {
            safeDest = bestWalkableDest;
            chosenAngleRad = bestWalkableAngle;
            return true;
        }

        if (foundFallback && isPointWalkable is null)
        {
            safeDest = bestFallbackDest;
            chosenAngleRad = bestFallbackAngle;
            return true;
        }

        safeDest = default;
        chosenAngleRad = 0f;
        return false;
    }

    private static float AngularDistanceRad(float a, float b)
    {
        var diff = (a - b) % (MathF.PI * 2f);
        if (diff > MathF.PI)
            diff -= MathF.PI * 2f;
        else if (diff < -MathF.PI)
            diff += MathF.PI * 2f;
        return MathF.Abs(diff);
    }

    private static bool IsDestinationAndSegmentSafe(
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector2 startXZ,
        Vector2 destXZ,
        float nowSec,
        float marginYalms)
    {
        var dist = Vector2.Distance(startXZ, destXZ);
        var steps = Math.Clamp((int)MathF.Ceiling(dist / 0.5f), 2, 48);
        for (var s = 1; s <= steps; s++)
        {
            var t = s / (float)steps;
            var p = Vector2.Lerp(startXZ, destXZ, t);
            if (IsPointInsideAnyHazard(hazards, p, nowSec, marginYalms))
                return false;
        }
        return true;
    }

    private static bool IsPointInsideAnyHazard(
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector2 pointXZ,
        float nowSec,
        float marginYalms)
    {
        for (var i = 0; i < hazards.Length; i++)
        {
            ref readonly var h = ref hazards[i];
            if (h.DangerWeight <= 0f || h.EndSec <= nowSec)
                continue;
            var evalSec = MathF.Max(nowSec, h.StartSec);
            if (h.SignedDistanceAt(pointXZ, evalSec) < marginYalms)
                return true;
        }
        return false;
    }

    private static float HorizontalDistance(Vector3 a, Vector3 b) => MathF.Sqrt(HorizontalDistanceSquared(a, b));

    private static float HorizontalDistanceSquared(Vector3 a, Vector3 b)
    {
        var dx = a.X - b.X;
        var dz = a.Z - b.Z;
        return (dx * dx) + (dz * dz);
    }

    private static bool IsFinite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
