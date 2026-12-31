using System.Numerics;
using System.Runtime.CompilerServices;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>
/// 运行时单局在线场边即死圈自学习兜底器（严格单线程、热路径零堆分配）：
/// 在无脚本开荒或脚本边界偏宽的首领战中，监听全队 8 名成员的无归因外缘死亡与场边 DoT 施加，
/// 实时收紧临时逻辑即死边界并在健康队友持续安全越界时自愈撤销。
/// </summary>
public sealed class RuntimeDeathwallLearner
{
    /// <summary>触边点向内保守收缩的默认安全余量（yalms）。</summary>
    public const float DefaultSafetyInsetYalms = 0.8f;

    /// <summary>学习到的圆形半径或矩形半宽下限（yalms），防止异常数据过度塌缩。</summary>
    public const float MinLearnedRadiusYalms = 5.0f;

    /// <summary>排除近期敌方直接攻击归因的时间窗口（秒）。</summary>
    public const float RecentEnemyAttackWindowSec = 1.5f;

    /// <summary>同一小队成员触发触边收紧的冷却间隔（秒）。</summary>
    public const float MemberHitCooldownSec = 2.0f;

    /// <summary>触发健康队友越界自愈的外越边距（yalms）。</summary>
    public const float SelfHealOutsideMarginYalms = 1.2f;

    /// <summary>常规情况下健康队友持续安全越界触发自愈的时长（秒）。</summary>
    public const float SelfHealSustainedSec = 1.0f;

    /// <summary>近期发生 MapEffect 后健康队友安全越界触发自愈的快速时长（秒）。</summary>
    public const float SelfHealPostMapEffectSec = 0.5f;

    private const float PostMapEffectWindowSec = 8.0f;
    private const float OuterGateRatio = 0.78f;
    private const int MinSafeSamplesForOuterGate = 8;
    private const int MaxTrackedMembers = 8;
    private const int MaxActiveDotsPerMember = 4;
    private const ulong InvalidObjectId = 0xE000_0000UL;

    private readonly MemberTrackState[] _members = new MemberTrackState[MaxTrackedMembers];

    private bool _hasBossInitialCenter;
    private Vector2 _bossInitialCenterXZ;

    private int _safeSampleCount;
    private float _safeMinX;
    private float _safeMaxX;
    private float _safeMinZ;
    private float _safeMaxZ;
    private float _maxSafeRadiusFromCenter;
    private float _maxSafeHalfExtentU;
    private float _maxSafeHalfExtentV;

    private bool _isRectMode;
    private float _learnedRotationRad;
    private float _learnedHalfWidth;
    private float _learnedHalfLength;
    private bool _hasLearnedWidthSide;
    private bool _hasLearnedLengthSide;

    private bool _hasMapEffect;
    private float _lastMapEffectSec;
    private bool _hasOutsideHealTracker;
    private float _outsideHealStartSec;

    /// <summary>当前是否存在有效的运行时学习即死边界。</summary>
    public bool HasLearnedBounds { get; private set; }

    /// <summary>当前学习到的临时逻辑即死边界（未学习时为 Unbounded）。</summary>
    public ArenaBounds LearnedBounds { get; private set; } = ArenaBounds.CreateUnbounded();

    /// <summary>学习边界版本号（每次新增、收紧或自愈清除时递增）。</summary>
    public uint LearnedVersion { get; private set; }

    /// <summary>本局累计触发的有效触边学习次数。</summary>
    public int WallHitCount { get; private set; }

    /// <summary>当前用于学习判定的估算场地中心（XZ 平面）。</summary>
    public Vector2 EstimatedCenterXZ { get; private set; }

    /// <summary>判定指定状态 ID 是否属于典型场边持续伤害或即死白名单（与离线挖掘器同步）。</summary>
    public static bool IsBoundaryDotStatus(uint statusId) => statusId switch
    {
        // Burns（火伤）
        250u or 267u or 284u or 503u or 530u or 619u or 1787u or 2082u or 2194u or 2199u or 2401u
            or 2916u or 2945u or 3065u or 3066u or 3218u or 3266u or 3267u or 3537u or 4503u or 4511u => true,
        // Bleed（出血）
        273u or 320u or 339u or 343u or 642u or 643u or 940u or 1714u or 2088u or 2389u or 2399u
            or 2922u or 2951u or 3077u or 3078u or 4068u or 4137u or 4138u => true,
        // Electrocution（感电，含天青斗场/ARR-SB 地面电圈 288u）
        271u or 288u or 533u or 666u or 1328u or 1899u or 2086u or 2200u or 2646u
            or 2920u or 2949u or 3073u or 3074u or 4504u => true,
        // Frostbite（冻伤）
        268u or 285u or 535u or 605u or 1788u or 2083u or 2917u or 2946u or 3067u or 3068u => true,
        // Dropsy（水毒）
        272u or 283u or 289u or 485u or 531u or 1736u or 2087u or 2774u
            or 2921u or 2950u or 3075u or 3076u or 3777u or 3778u or 3797u or 3798u => true,
        // Sludge（污泥）
        270u or 287u or 534u or 1386u or 1474u or 2085u or 2919u or 2948u or 3071u or 3072u or 3086u => true,
        // Windburn（裂伤）
        235u or 269u or 286u or 532u or 1508u or 2084u or 2918u or 2947u or 3069u or 3070u or 3705u or 3706u => true,
        // Doom（死亡宣告）
        210u or 910u or 1769u or 1970u or 2519u or 3364u => true,
        _ => false,
    };

    /// <summary>清空全部成员追踪、正样本统计、学习边界与自愈状态。</summary>
    public void Reset()
    {
        Array.Clear(_members);
        _hasBossInitialCenter = false;
        _bossInitialCenterXZ = Vector2.Zero;

        _safeSampleCount = 0;
        _safeMinX = 0f;
        _safeMaxX = 0f;
        _safeMinZ = 0f;
        _safeMaxZ = 0f;
        _maxSafeRadiusFromCenter = 0f;
        _maxSafeHalfExtentU = 0f;
        _maxSafeHalfExtentV = 0f;

        _isRectMode = false;
        _learnedRotationRad = 0f;
        _learnedHalfWidth = 0f;
        _learnedHalfLength = 0f;
        _hasLearnedWidthSide = false;
        _hasLearnedLengthSide = false;

        _hasMapEffect = false;
        _lastMapEffectSec = 0f;
        _hasOutsideHealTracker = false;
        _outsideHealStartSec = 0f;

        HasLearnedBounds = false;
        LearnedBounds = ArenaBounds.CreateUnbounded();
        LearnedVersion = 0u;
        WallHitCount = 0;
        EstimatedCenterXZ = Vector2.Zero;
    }

    /// <summary>
    /// 单帧观测全队 8 名成员与战斗事件，按需学习/收紧或自愈撤销临时即死边界。
    /// 返回 <c>true</c> 表示本帧边界发生变更。
    /// </summary>
    public bool Observe(
        in CombatFrame frame,
        in ArenaBounds scriptArena,
        DynamicFloorGrid? floorGrid,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        Vector2 localPlayerXZ,
        float nowSec,
        bool inCombat,
        bool bossEngaged)
    {
        if (!inCombat || !bossEngaged || !float.IsFinite(nowSec))
            return false;

        // 重置本帧临时事件标记。
        for (var i = 0; i < MaxTrackedMembers; i++)
        {
            _members[i].PendingEnvDotEventThisFrame = false;
            _members[i].PendingEnemyDotEventThisFrame = false;
        }

        // 0. 提前确保本地玩家及当前小队成员占用追踪槽位（便于当帧事件匹配）。
        EnsureMemberSlots(in frame);

        // 1. 零分配扫描当帧事件流。
        var events = frame.Events.Events.Span;
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var ev = ref events[i];
            if (ev.Kind is CombatEventKind.MapEffect or CombatEventKind.LegacyMapEffect)
            {
                _hasMapEffect = true;
                _lastMapEffectSec = nowSec;
                continue;
            }

            var isEnvSource = IsEnvironmentObjectId(ev.ActorObjectId);
            var sourceIsAlly = !isEnvSource && FindMemberSlot(ev.ActorObjectId) >= 0;
            var isEnemyAttack = ev.Kind is CombatEventKind.ActionEffect or CombatEventKind.CastStarted && !sourceIsAlly && !isEnvSource;
            var isBoundaryDot = ev.Kind == CombatEventKind.StatusApplied && IsBoundaryDotStatus(ev.ActionId) && !sourceIsAlly;
            if (!isEnemyAttack && !isBoundaryDot)
                continue;

            var tgtSlot = ev.TargetObjectId is { } tgtId && tgtId != 0UL ? FindMemberSlot(tgtId) : -1;
            if (tgtSlot >= 0)
            {
                if (isEnemyAttack)
                {
                    _members[tgtSlot].HasEnemyAttack = true;
                    _members[tgtSlot].LastEnemyAttackSec = nowSec;
                }
                else if (isEnvSource)
                {
                    _members[tgtSlot].PendingEnvDotEventThisFrame = true;
                }
                else
                {
                    _members[tgtSlot].PendingEnemyDotEventThisFrame = true;
                }
            }

            // 覆盖 TargetObjectId 为 0 或指向他人的群体命中事件（TargetsLocalPlayer == true），避免误将敌方 AoE 致死学成即死墙。
            if (ev.TargetsLocalPlayer && frame.Player.ObjectId != 0UL)
            {
                var selfSlot = FindMemberSlot(frame.Player.ObjectId);
                if (selfSlot >= 0 && selfSlot != tgtSlot)
                {
                    if (isEnemyAttack)
                    {
                        _members[selfSlot].HasEnemyAttack = true;
                        _members[selfSlot].LastEnemyAttackSec = nowSec;
                    }
                    else if (isEnvSource)
                    {
                        _members[selfSlot].PendingEnvDotEventThisFrame = true;
                    }
                    else
                    {
                        _members[selfSlot].PendingEnemyDotEventThisFrame = true;
                    }
                }
            }
        }

        // 2. 更新并估算当前场地中心与形状先验。
        TryCaptureBossInitialCenter(in frame);
        var center = ResolveEstimatedCenter(in scriptArena, floorGrid);
        EstimatedCenterXZ = center;

        if (!scriptArena.IsUnbounded)
        {
            if (scriptArena.Kind == ArenaBoundsKind.Rect)
            {
                _isRectMode = true;
                _learnedRotationRad = scriptArena.RotationRadians;
            }
            else if (scriptArena.Kind == ArenaBoundsKind.Circle)
            {
                _isRectMode = false;
                _learnedRotationRad = 0f;
            }
        }
        else if (!_isRectMode && !HasLearnedBounds
            && floorGrid is { HasData: true, HasCompletedInitialScan: true }
            && floorGrid.ReachableCellCount > 0
            && floorGrid.TryGetReachableAabb(out var fMin, out var fMax))
        {
            // 无界场地完成初扫且可达台面呈高填充率矩形（方形 ≈1.0，圆台 ≈π/4≈0.785），优先采用矩形边界学习。
            var spanX = fMax.X - fMin.X;
            var spanZ = fMax.Y - fMin.Y;
            if (spanX is >= 10f and <= 58f && spanZ is >= 10f and <= 58f)
            {
                var cellArea = DynamicFloorGrid.CellSizeYalms * DynamicFloorGrid.CellSizeYalms;
                var fillRatio = (floorGrid.ReachableCellCount * cellArea) / (spanX * spanZ);
                if (fillRatio >= 0.88f)
                {
                    _isRectMode = true;
                    _learnedRotationRad = 0f;
                }
            }
        }

        // 3. 逐成员扫描存活/死亡/DoT 边沿并执行安全统计或触边收紧。
        var changed = false;
        var anyHealthyOutside = false;
        var statuses = frame.Statuses.Span;

        // 本地玩家
        if (frame.Player.ObjectId != 0UL)
        {
            var slot = FindOrAllocateMemberSlot(frame.Player.ObjectId);
            if (slot >= 0)
            {
                var hasPos = IsFinite(localPlayerXZ.X, localPlayerXZ.Y)
                    && (frame.Player.PositionYalms.HasValue || localPlayerXZ != Vector2.Zero);
                var isDead = frame.Player.IsDead == true;
                EvaluateMember(
                    ref _members[slot],
                    frame.Player.ObjectId,
                    hasPos,
                    localPlayerXZ,
                    isDead,
                    statuses,
                    in scriptArena,
                    center,
                    activeHazards,
                    nowSec,
                    ref changed,
                    ref anyHealthyOutside);
            }
        }

        // 小队其余成员
        var party = frame.Party.Span;
        for (var i = 0; i < party.Length; i++)
        {
            ref readonly var member = ref party[i];
            if (member.ObjectId == 0UL || member.ObjectId == frame.Player.ObjectId)
                continue;

            var slot = FindOrAllocateMemberSlot(member.ObjectId);
            if (slot < 0)
                continue;

            var hasPos = member.PositionYalms is { } mp && IsFinite(mp.X, mp.Z);
            var posXZ = hasPos ? new Vector2(member.PositionYalms!.Value.X, member.PositionYalms.Value.Z) : Vector2.Zero;
            var isDead = member.IsDead == true;
            EvaluateMember(
                ref _members[slot],
                member.ObjectId,
                hasPos,
                posXZ,
                isDead,
                statuses,
                in scriptArena,
                center,
                activeHazards,
                nowSec,
                ref changed,
                ref anyHealthyOutside);
        }

        // 4. 健康队友持续安全越界自愈（例如场地扩大、缩圈解除或误判收敛）。
        if (HasLearnedBounds)
        {
            if (anyHealthyOutside)
            {
                if (!_hasOutsideHealTracker)
                {
                    _hasOutsideHealTracker = true;
                    _outsideHealStartSec = nowSec;
                }
                else
                {
                    var threshold = _hasMapEffect && nowSec - _lastMapEffectSec <= PostMapEffectWindowSec
                        ? SelfHealPostMapEffectSec
                        : SelfHealSustainedSec;
                    if (nowSec - _outsideHealStartSec >= threshold)
                    {
                        ClearLearnedBounds();
                        changed = true;
                    }
                }
            }
            else
            {
                _hasOutsideHealTracker = false;
                _outsideHealStartSec = 0f;
            }
        }
        else
        {
            _hasOutsideHealTracker = false;
            _outsideHealStartSec = 0f;
        }

        return changed;
    }

    private void EvaluateMember(
        ref MemberTrackState state,
        ulong objectId,
        bool hasPos,
        Vector2 posXZ,
        bool isDeadNow,
        ReadOnlySpan<StatusSnapshot> statuses,
        in ArenaBounds scriptArena,
        Vector2 center,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        float nowSec,
        ref bool changed,
        ref bool anyHealthyOutside)
    {
        var effectivePos = hasPos ? posXZ : state.LastAlivePosXZ;
        var hasEffectivePos = hasPos || state.HasLastAlivePos;

        // 边沿检测白名单 DoT 施加状态，同时区分环境源（SourceObjectId 为空/0/InvalidObjectId）与敌方实体源。
        ActiveDotBuffer4 currDots = default;
        var currDotCount = 0;
        var hasAnyDotNow = false;
        var hasAnyEnvDotNow = false;
        var gainedNewEnvDotFromStatus = false;
        var gainedNewEnemyDotFromStatus = false;

        for (var i = 0; i < statuses.Length; i++)
        {
            ref readonly var st = ref statuses[i];
            if (st.TargetObjectId != objectId || !IsBoundaryDotStatus(st.StatusId))
                continue;

            var isEnvSource = !st.SourceObjectId.HasValue || IsEnvironmentObjectId(st.SourceObjectId.Value);
            if (!isEnvSource && FindMemberSlot(st.SourceObjectId!.Value) >= 0)
                continue;

            hasAnyDotNow = true;
            if (isEnvSource)
                hasAnyEnvDotNow = true;

            if (!ContainsDot(in state.ActiveDots, state.ActiveDotCount, st.StatusId))
            {
                if (isEnvSource)
                    gainedNewEnvDotFromStatus = true;
                else
                    gainedNewEnemyDotFromStatus = true;
            }

            if (currDotCount < MaxActiveDotsPerMember && !ContainsDot(in currDots, currDotCount, st.StatusId))
                currDots[currDotCount++] = st.StatusId;
        }

        var gainedNewEnvDot = state.PendingEnvDotEventThisFrame || gainedNewEnvDotFromStatus;
        var gainedNewEnemyDot = state.PendingEnemyDotEventThisFrame || gainedNewEnemyDotFromStatus;
        var hasPendingDotEvent = state.PendingEnvDotEventThisFrame || state.PendingEnemyDotEventThisFrame;
        var hasRecentEnemyAttack = state.HasEnemyAttack && (nowSec - state.LastEnemyAttackSec <= RecentEnemyAttackWindowSec);
        var inCooldown = state.HasWallHit && (nowSec - state.LastWallHitSec < MemberHitCooldownSec);

        // 存活且未持场边 DoT：累加以更新安全正样本与活人越界自愈检测。
        if (!isDeadNow && !hasAnyDotNow && !hasPendingDotEvent && hasPos)
        {
            RecordSafeSample(posXZ, center);
            if (HasLearnedBounds && LearnedBounds.SignedDistanceInside(posXZ, applyPlayerInset: false) < -SelfHealOutsideMarginYalms)
                anyHealthyOutside = true;
        }

        // 触边检测：
        // - 通道 1A（环境源场边 DoT）：Source 为环境（0/null）不受敌方普攻/读条 1.5s 窗与瞬时推挤 AoE 误屏蔽，
        //   且当尚未学会边界或仍滞留于已学安全区之外时允许在冷却后重试学习（走回已学安全区内则不再重复收紧）。
        // - 通道 1B（敌方实体源 DoT）与通道 2（无归因外缘死亡）：保留近期敌方攻击与活跃危险区防误判门控。
        if (hasEffectivePos && !inCooldown)
        {
            var envDotSustainedRetry = hasAnyEnvDotNow
                && (!HasLearnedBounds || LearnedBounds.SignedDistanceInside(effectivePos, applyPlayerInset: false) < -0.5f);
            var envDotTriggered = gainedNewEnvDot || envDotSustainedRetry;
            var justDied = state.Initialized && state.WasAlive && isDeadNow;
            var enemyChannelTriggered = !hasRecentEnemyAttack && (gainedNewEnemyDot || justDied);

            var shouldTighten = false;
            if (envDotTriggered
                && PassesOuterAndHazardGates(effectivePos, center, in scriptArena, activeHazards, nowSec, isDotChannel: true, bypassActiveHazardCheck: true))
            {
                shouldTighten = true;
            }
            else if (enemyChannelTriggered
                && PassesOuterAndHazardGates(effectivePos, center, in scriptArena, activeHazards, nowSec, isDotChannel: gainedNewEnemyDot, bypassActiveHazardCheck: false))
            {
                shouldTighten = true;
            }

            if (shouldTighten && TightenBounds(effectivePos, center, in scriptArena))
            {
                state.HasWallHit = true;
                state.LastWallHitSec = nowSec;
                changed = true;
            }
        }

        state.ActiveDots = currDots;
        state.ActiveDotCount = currDotCount;
        state.Initialized = true;
        state.WasAlive = !isDeadNow;
        if (!isDeadNow && hasPos)
        {
            state.LastAlivePosXZ = posXZ;
            state.HasLastAlivePos = true;
        }
    }

    private bool PassesOuterAndHazardGates(
        Vector2 hitPos,
        Vector2 center,
        in ArenaBounds scriptArena,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        float nowSec,
        bool isDotChannel,
        bool bypassActiveHazardCheck)
    {
        var rel = hitPos - center;
        var dist = rel.Length();
        if (!float.IsFinite(dist))
            return false;

        // 明确处在活跃 Boss 危险原语内部时，非环境源通道优先归因给机制 AoE，不误收紧场边墙。
        if (!bypassActiveHazardCheck && IsInsideAnyActiveHazard(hitPos, nowSec, activeHazards))
            return false;

        if (_isRectMode)
        {
            var (absU, absV) = ProjectLocalAbs(rel, _learnedRotationRad);
            var maxProj = MathF.Max(absU, absV);
            if (maxProj < MinLearnedRadiusYalms)
                return false;

            if (_safeSampleCount >= MinSafeSamplesForOuterGate)
            {
                var safeRef = MathF.Max(_maxSafeHalfExtentU, _maxSafeHalfExtentV);
                if (safeRef >= MinLearnedRadiusYalms)
                {
                    var gateRatio = isDotChannel ? 0.65f : OuterGateRatio;
                    if (maxProj < safeRef * gateRatio)
                        return false;
                }
            }

            if (!scriptArena.IsUnbounded && scriptArena.Kind == ArenaBoundsKind.Rect)
            {
                var maxScriptProj = MathF.Max(scriptArena.Param1, scriptArena.Param2);
                if (maxProj < maxScriptProj * 0.45f)
                    return false;
            }
            return true;
        }

        if (dist < MinLearnedRadiusYalms)
            return false;

        if (_safeSampleCount >= MinSafeSamplesForOuterGate && _maxSafeRadiusFromCenter >= MinLearnedRadiusYalms)
        {
            var gateRatio = isDotChannel ? 0.65f : OuterGateRatio;
            if (dist < _maxSafeRadiusFromCenter * gateRatio)
            {
                var maxSafeAxis = MathF.Max(_maxSafeHalfExtentU, _maxSafeHalfExtentV);
                var passesUnboundedRectAxisGate = scriptArena.IsUnbounded
                    && _maxSafeHalfExtentU >= MinLearnedRadiusYalms
                    && _maxSafeHalfExtentV >= MinLearnedRadiusYalms
                    && _maxSafeRadiusFromCenter > maxSafeAxis * 1.12f
                    && ((MathF.Abs(rel.X) >= MinLearnedRadiusYalms && MathF.Abs(rel.X) >= _maxSafeHalfExtentU * 0.92f)
                        || (MathF.Abs(rel.Y) >= MinLearnedRadiusYalms && MathF.Abs(rel.Y) >= _maxSafeHalfExtentV * 0.92f));
                if (!passesUnboundedRectAxisGate)
                    return false;
            }
        }

        if (!scriptArena.IsUnbounded && scriptArena.Kind == ArenaBoundsKind.Circle)
        {
            if (dist < scriptArena.Param1 * 0.45f)
                return false;
        }

        return true;
    }

    private bool TightenBounds(Vector2 hitPos, Vector2 center, in ArenaBounds scriptArena)
    {
        var rel = hitPos - center;

        // 无界场地若健康队友安全样本落在对角（半径显著大于坐标轴半宽）且本次触边发生在平直边，
        // 自动由圆形升格为矩形边界学习，防止圆形边界被对角活人误判自愈或过宽漏掉平直悬崖。
        if (scriptArena.IsUnbounded
            && !_isRectMode
            && _safeSampleCount >= MinSafeSamplesForOuterGate
            && _maxSafeHalfExtentU >= MinLearnedRadiusYalms
            && _maxSafeHalfExtentV >= MinLearnedRadiusYalms)
        {
            var relDist = rel.Length();
            var absX = MathF.Abs(rel.X);
            var absZ = MathF.Abs(rel.Y);
            var maxSafeAxis = MathF.Max(_maxSafeHalfExtentU, _maxSafeHalfExtentV);
            if (_maxSafeRadiusFromCenter > relDist + 1.0f
                && _maxSafeRadiusFromCenter > maxSafeAxis * 1.12f
                && ((absX >= absZ && absX >= _maxSafeHalfExtentU * 0.92f)
                    || (absZ > absX && absZ >= _maxSafeHalfExtentV * 0.92f)))
            {
                _isRectMode = true;
                _learnedRotationRad = 0f;
            }
        }

        if (_isRectMode)
        {
            var (absU, absV) = ProjectLocalAbs(rel, _learnedRotationRad);
            var refW = _hasLearnedWidthSide
                ? _learnedHalfWidth
                : (!scriptArena.IsUnbounded && scriptArena.Kind == ArenaBoundsKind.Rect
                    ? scriptArena.Param1
                    : MathF.Max(_maxSafeHalfExtentU, MinLearnedRadiusYalms));
            var refL = _hasLearnedLengthSide
                ? _learnedHalfLength
                : (!scriptArena.IsUnbounded && scriptArena.Kind == ArenaBoundsKind.Rect
                    ? scriptArena.Param2
                    : MathF.Max(_maxSafeHalfExtentV, MinLearnedRadiusYalms));

            var ratioU = absU / MathF.Max(refW, 1f);
            var ratioV = absV / MathF.Max(refL, 1f);
            var ratioMin = MathF.Min(ratioU, ratioV);
            var ratioMax = MathF.Max(ratioU, ratioV);
            // 仅当双轴同时逼近边界比例（>= 0.94）且初样不足时双轴绝对值相近（>= 0.92）才判为真角点撞边，防止平直边阵亡误削正交轴。
            var isUnboundedCornerHit = scriptArena.IsUnbounded
                && absU >= MinLearnedRadiusYalms
                && absV >= MinLearnedRadiusYalms
                && ratioMin >= ratioMax * 0.94f
                && (_safeSampleCount >= MinSafeSamplesForOuterGate
                    || MathF.Min(absU, absV) >= MathF.Max(absU, absV) * 0.92f);
            var tightenU = isUnboundedCornerHit || ratioU >= ratioV;
            var tightenV = isUnboundedCornerHit || ratioV > ratioU;

            var newW = _hasLearnedWidthSide ? _learnedHalfWidth : refW;
            var newL = _hasLearnedLengthSide ? _learnedHalfLength : refL;
            var updated = false;

            if (tightenU)
            {
                var candW = MathF.Max(MinLearnedRadiusYalms, absU - DefaultSafetyInsetYalms);
                var scriptCapW = !scriptArena.IsUnbounded && scriptArena.Kind == ArenaBoundsKind.Rect
                    ? scriptArena.Param1 - 0.1f
                    : float.PositiveInfinity;
                if ((!_hasLearnedWidthSide && candW < scriptCapW) || (_hasLearnedWidthSide && candW < newW - 0.05f))
                {
                    newW = _hasLearnedWidthSide ? MathF.Min(newW, candW) : candW;
                    _learnedHalfWidth = newW;
                    _hasLearnedWidthSide = true;
                    updated = true;
                }
            }

            if (tightenV)
            {
                var candL = MathF.Max(MinLearnedRadiusYalms, absV - DefaultSafetyInsetYalms);
                var scriptCapL = !scriptArena.IsUnbounded && scriptArena.Kind == ArenaBoundsKind.Rect
                    ? scriptArena.Param2 - 0.1f
                    : float.PositiveInfinity;
                if ((!_hasLearnedLengthSide && candL < scriptCapL) || (_hasLearnedLengthSide && candL < newL - 0.05f))
                {
                    newL = _hasLearnedLengthSide ? MathF.Min(newL, candL) : candL;
                    _learnedHalfLength = newL;
                    _hasLearnedLengthSide = true;
                    updated = true;
                }
            }

            if (updated)
            {
                if (!_hasLearnedLengthSide)
                {
                    newL = MathF.Max(refL, _maxSafeHalfExtentV + 1.5f);
                    if (!scriptArena.IsUnbounded && scriptArena.Kind == ArenaBoundsKind.Rect)
                        newL = scriptArena.Param2;
                    _learnedHalfLength = newL;
                }
                if (!_hasLearnedWidthSide)
                {
                    newW = MathF.Max(refW, _maxSafeHalfExtentU + 1.5f);
                    if (!scriptArena.IsUnbounded && scriptArena.Kind == ArenaBoundsKind.Rect)
                        newW = scriptArena.Param1;
                    _learnedHalfWidth = newW;
                }
            }

            if (!updated)
                return false;

            LearnedBounds = ArenaBounds.CreateRect(center, _learnedHalfWidth, _learnedHalfLength, _learnedRotationRad);
            HasLearnedBounds = true;
            WallHitCount++;
            LearnedVersion++;
            _hasOutsideHealTracker = false;
            return true;
        }

        // 圆形启发式收紧
        var dist = rel.Length();
        var candR = MathF.Max(MinLearnedRadiusYalms, dist - DefaultSafetyInsetYalms);

        if (!scriptArena.IsUnbounded && scriptArena.Kind == ArenaBoundsKind.Circle && candR >= scriptArena.Param1 - 0.1f)
            return false;

        if (HasLearnedBounds && LearnedBounds.Kind == ArenaBoundsKind.Circle && candR >= LearnedBounds.Param1 - 0.05f)
            return false;

        var finalR = HasLearnedBounds && LearnedBounds.Kind == ArenaBoundsKind.Circle
            ? MathF.Min(LearnedBounds.Param1, candR)
            : candR;

        LearnedBounds = ArenaBounds.CreateCircle(center, finalR);
        HasLearnedBounds = true;
        WallHitCount++;
        LearnedVersion++;
        _hasOutsideHealTracker = false;
        return true;
    }

    private void ClearLearnedBounds()
    {
        HasLearnedBounds = false;
        LearnedBounds = ArenaBounds.CreateUnbounded();
        _hasLearnedWidthSide = false;
        _hasLearnedLengthSide = false;
        _learnedHalfWidth = 0f;
        _learnedHalfLength = 0f;
        _hasOutsideHealTracker = false;
        _outsideHealStartSec = 0f;
        LearnedVersion++;
    }

    private void RecordSafeSample(Vector2 posXZ, Vector2 center)
    {
        if (_safeSampleCount == 0)
        {
            _safeMinX = _safeMaxX = posXZ.X;
            _safeMinZ = _safeMaxZ = posXZ.Y;
        }
        else
        {
            if (posXZ.X < _safeMinX) _safeMinX = posXZ.X;
            if (posXZ.X > _safeMaxX) _safeMaxX = posXZ.X;
            if (posXZ.Y < _safeMinZ) _safeMinZ = posXZ.Y;
            if (posXZ.Y > _safeMaxZ) _safeMaxZ = posXZ.Y;
        }

        _safeSampleCount++;
        var rel = posXZ - center;
        var r = rel.Length();
        if (r > _maxSafeRadiusFromCenter)
            _maxSafeRadiusFromCenter = r;

        var (absU, absV) = ProjectLocalAbs(rel, _learnedRotationRad);
        if (absU > _maxSafeHalfExtentU) _maxSafeHalfExtentU = absU;
        if (absV > _maxSafeHalfExtentV) _maxSafeHalfExtentV = absV;
    }

    private void TryCaptureBossInitialCenter(in CombatFrame frame)
    {
        if (_hasBossInitialCenter)
            return;

        var entities = frame.Entities.Span;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var e = ref entities[i];
            if (e.Category == CombatEntityCategory.Hostile && e.IsBoss == true && e.PositionYalms is { } bp && IsFinite(bp.X, bp.Z))
            {
                _bossInitialCenterXZ = SnapCanonicalCenter(new Vector2(bp.X, bp.Z), tolerance: 3.0f);
                _hasBossInitialCenter = true;
                return;
            }
        }
    }

    private Vector2 ResolveEstimatedCenter(in ArenaBounds scriptArena, DynamicFloorGrid? floorGrid)
    {
        if (!scriptArena.IsUnbounded)
            return scriptArena.Center;

        if (floorGrid is { HasData: true, HasCompletedInitialScan: true } && floorGrid.TryGetReachableAabb(out var min, out var max))
        {
            var spanX = max.X - min.X;
            var spanZ = max.Y - min.Y;
            if (spanX is >= 10f and <= 58f && spanZ is >= 10f and <= 58f)
                return SnapCanonicalCenter((min + max) * 0.5f, tolerance: 2.0f);
        }

        if (_hasBossInitialCenter)
            return _bossInitialCenterXZ;

        if (_safeSampleCount > 0)
            return SnapCanonicalCenter(new Vector2((_safeMinX + _safeMaxX) * 0.5f, (_safeMinZ + _safeMaxZ) * 0.5f), tolerance: 2.0f);

        return Vector2.Zero;
    }

    private static Vector2 SnapCanonicalCenter(Vector2 raw, float tolerance)
    {
        var hundred = new Vector2(100f, 100f);
        if (Vector2.Distance(raw, hundred) <= tolerance)
            return hundred;
        if (Vector2.Distance(raw, Vector2.Zero) <= tolerance)
            return Vector2.Zero;
        return raw;
    }

    private static bool IsInsideAnyActiveHazard(Vector2 point, float nowSec, ReadOnlySpan<HazardPrimitive> hazards)
    {
        for (var i = 0; i < hazards.Length; i++)
        {
            ref readonly var h = ref hazards[i];
            if (nowSec < h.StartSec - 0.5f || nowSec > h.EndSec + 0.5f)
                continue;
            if (h.SignedDistanceAt(point, nowSec) <= 0.5f)
                return true;
        }
        return false;
    }

    private void EnsureMemberSlots(in CombatFrame frame)
    {
        if (frame.Player.ObjectId != 0UL)
            FindOrAllocateMemberSlot(frame.Player.ObjectId);

        var party = frame.Party.Span;
        for (var i = 0; i < party.Length; i++)
        {
            var id = party[i].ObjectId;
            if (id != 0UL && id != frame.Player.ObjectId)
                FindOrAllocateMemberSlot(id);
        }
    }

    private int FindMemberSlot(ulong objectId)
    {
        for (var i = 0; i < MaxTrackedMembers; i++)
        {
            if (_members[i].ObjectId == objectId)
                return i;
        }
        return -1;
    }

    private int FindOrAllocateMemberSlot(ulong objectId)
    {
        var freeIdx = -1;
        for (var i = 0; i < MaxTrackedMembers; i++)
        {
            if (_members[i].ObjectId == objectId)
                return i;
            if (freeIdx < 0 && _members[i].ObjectId == 0UL)
                freeIdx = i;
        }
        if (freeIdx >= 0)
            _members[freeIdx].ObjectId = objectId;
        return freeIdx;
    }

    private static bool ContainsDot(in ActiveDotBuffer4 buffer, int count, uint statusId)
    {
        for (var i = 0; i < count; i++)
        {
            if (buffer[i] == statusId)
                return true;
        }
        return false;
    }

    private static (float AbsU, float AbsV) ProjectLocalAbs(Vector2 rel, float angle)
    {
        var cos = MathF.Cos(angle);
        var sin = MathF.Sin(angle);
        return (MathF.Abs((rel.X * cos) + (rel.Y * sin)), MathF.Abs((-rel.X * sin) + (rel.Y * cos)));
    }

    private static bool IsFinite(float a, float b) => float.IsFinite(a) && float.IsFinite(b);

    private static bool IsEnvironmentObjectId(ulong objectId) => objectId is 0UL or InvalidObjectId;

    [InlineArray(MaxActiveDotsPerMember)]
    private struct ActiveDotBuffer4
    {
        private uint _element0;
    }

    private struct MemberTrackState
    {
        public ulong ObjectId;
        public bool Initialized;
        public bool WasAlive;
        public bool HasLastAlivePos;
        public Vector2 LastAlivePosXZ;
        public bool HasEnemyAttack;
        public float LastEnemyAttackSec;
        public bool HasWallHit;
        public float LastWallHitSec;
        public bool PendingEnvDotEventThisFrame;
        public bool PendingEnemyDotEventThisFrame;
        public ActiveDotBuffer4 ActiveDots;
        public int ActiveDotCount;
    }
}
