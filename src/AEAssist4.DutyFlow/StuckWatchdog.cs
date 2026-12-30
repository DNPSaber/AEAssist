using System.Numerics;

namespace AEAssist4.DutyFlow;

/// <summary>三段式合规防卡死自救所处阶段。</summary>
public enum StuckRecoveryStage : byte
{
    /// <summary>移动进展正常。</summary>
    Normal = 0,

    /// <summary>第一段：连续无进展触发微偏方向与可选合法跳跃。</summary>
    MicroDeflect = 1,

    /// <summary>第二段：微偏后仍无进展，触发宏观路径重算。</summary>
    NavexReplan = 2,

    /// <summary>第三段：达到超时上限仍卡死，请求优雅退本重排。</summary>
    AbortAndRequeue = 3
}

/// <summary>三段式合规防卡死看门狗配置参数（纯值类型）。</summary>
public readonly struct StuckWatchdogConfig
{
    /// <summary>默认配置（3s 微偏 → 7s 重算 → 180s 优雅中止）。</summary>
    public static StuckWatchdogConfig Default => new()
    {
        MinProgressYalms = 0.45f,
        DeflectAfterSec = 3.0f,
        ReplanAfterSec = 7.0f,
        ReplanCooldownSec = 6.0f,
        AbortAfterSec = 180.0f,
        DeflectAngleRadians = 0.61f,
        AllowJumpOnDeflect = true,
        JumpCooldownSec = 2.0f
    };

    /// <summary>视为产生有效位移的最小水平距离（yalms）。</summary>
    public float MinProgressYalms { get; init; }

    /// <summary>触发第一段微偏方向的连续无进展时长（秒）。</summary>
    public float DeflectAfterSec { get; init; }

    /// <summary>触发第二段路径重算的连续无进展时长（秒）。</summary>
    public float ReplanAfterSec { get; init; }

    /// <summary>第二段重算之间的冷却间隔（秒）。</summary>
    public float ReplanCooldownSec { get; init; }

    /// <summary>触发第三段优雅退本重排的总卡死超时（秒）。</summary>
    public float AbortAfterSec { get; init; }

    /// <summary>第一段微偏偏转角（弧度，默认约 35°）。</summary>
    public float DeflectAngleRadians { get; init; }

    /// <summary>第一段微偏时是否尝试一次合法跳跃。</summary>
    public bool AllowJumpOnDeflect { get; init; }

    /// <summary>合法跳跃尝试的冷却间隔（秒）。</summary>
    public float JumpCooldownSec { get; init; }
}

/// <summary>防卡死看门狗单帧评估决策。</summary>
public readonly record struct StuckRecoveryDecision(
    StuckRecoveryStage Stage,
    bool ShouldDeflect,
    Vector2 DeflectDirectionXZ,
    bool ShouldJump,
    bool ShouldReplan,
    bool ShouldAbortDuty,
    float StuckDurationSec);

/// <summary>防卡死看门狗只读运行态快照（零分配值类型）。</summary>
public readonly record struct StuckWatchdogSnapshot(
    StuckRecoveryStage Stage,
    Vector3 AnchorPos,
    bool HasAnchor,
    float StuckDurationSec,
    float RemainingToAbortSec,
    int DeflectCount,
    int ReplanCount,
    int JumpCount,
    int DeflectSign,
    StuckWatchdogConfig Config);

/// <summary>
/// 三段式合规防卡死看门狗（3s 微偏 → 7s 重算 → 180s 中止，确定性可测、零墙钟依赖、零堆分配）。
/// </summary>
public sealed class StuckWatchdog
{
    private const float TargetChangeThresholdSq = 4.0f;
    private const float AbortTargetChangeThresholdSq = 100.0f;
    private const float StuckBubbleEscapeRadiusYalms = 1.5f;
    private const float StuckPocketClearRadiusYalms = 3.0f;
    private const float ReplanDeflectBurstDurationSec = 1.2f;

    private StuckWatchdogConfig _config;
    private Vector3 _anchorPos;
    private bool _hasAnchor;
    private Vector3 _stuckOriginPos;
    private bool _hasStuckOrigin;
    private Vector3 _lastStuckPocketPos;
    private bool _hasLastStuckPocket;
    private Vector3 _trackedTargetPos;
    private bool _hasTrackedTarget;
    private float _bestDistToTarget = float.PositiveInfinity;
    private float _abortBestDistToTarget = float.PositiveInfinity;
    private float _lastProgressSec;
    private float _abortProgressSec;
    private float _lastEvalSec = float.NegativeInfinity;
    private float _lastReplanTriggerSec = float.NegativeInfinity;
    private float _lastJumpTriggerSec = float.NegativeInfinity;
    private float _replanDeflectUntilSec = float.NegativeInfinity;
    private int _deflectSign = 1;
    private int _deflectCount;
    private int _replanCount;
    private int _jumpCount;
    private StuckRecoveryStage _stage = StuckRecoveryStage.Normal;

    /// <summary>构造防卡死看门狗。</summary>
    public StuckWatchdog(StuckWatchdogConfig? config = null)
    {
        _config = NormalizeConfig(config ?? StuckWatchdogConfig.Default);
    }

    /// <summary>当前自救阶段。</summary>
    public StuckRecoveryStage Stage => _stage;

    /// <summary>当前生效配置。</summary>
    public StuckWatchdogConfig Config
    {
        get => _config;
        set => _config = NormalizeConfig(value);
    }

    /// <summary>重置卡死计时器与基准锚点（仅用于目标切换、节点推进、切图或中止）。</summary>
    public void Reset(Vector3 currentPos, float nowSec)
    {
        var safeNow = float.IsFinite(nowSec) ? nowSec : 0f;
        _anchorPos = currentPos;
        _hasAnchor = float.IsFinite(currentPos.X) && float.IsFinite(currentPos.Z);
        _stuckOriginPos = Vector3.Zero;
        _hasStuckOrigin = false;
        _lastStuckPocketPos = Vector3.Zero;
        _hasLastStuckPocket = false;
        _trackedTargetPos = Vector3.Zero;
        _hasTrackedTarget = false;
        _bestDistToTarget = float.PositiveInfinity;
        _abortBestDistToTarget = float.PositiveInfinity;
        _lastProgressSec = safeNow;
        _abortProgressSec = safeNow;
        _lastEvalSec = safeNow;
        _lastReplanTriggerSec = float.NegativeInfinity;
        _lastJumpTriggerSec = float.NegativeInfinity;
        _replanDeflectUntilSec = float.NegativeInfinity;
        _stage = StuckRecoveryStage.Normal;
    }

    /// <summary>
    /// 冻结外部暂停期间的时间流逝：平移各相对起始时间戳，
    /// 保留当前阶段、单调中止累计时长、偏转方向、卡死原点与目标高水位，绝不清空状态。
    /// </summary>
    public void Freeze(float nowSec)
    {
        if (!float.IsFinite(nowSec))
            return;

        if (!_hasAnchor)
        {
            _lastEvalSec = nowSec;
            return;
        }

        if (float.IsFinite(_lastEvalSec))
        {
            var delta = MathF.Max(0f, nowSec - _lastEvalSec);
            if (delta > 0f)
                ShiftTimers(delta);
        }

        _lastEvalSec = nowSec;
    }

    /// <summary>彻底清空锚点与计时状态。</summary>
    public void Clear()
    {
        _anchorPos = Vector3.Zero;
        _hasAnchor = false;
        _stuckOriginPos = Vector3.Zero;
        _hasStuckOrigin = false;
        _lastStuckPocketPos = Vector3.Zero;
        _hasLastStuckPocket = false;
        _trackedTargetPos = Vector3.Zero;
        _hasTrackedTarget = false;
        _bestDistToTarget = float.PositiveInfinity;
        _abortBestDistToTarget = float.PositiveInfinity;
        _lastProgressSec = 0f;
        _abortProgressSec = 0f;
        _lastEvalSec = float.NegativeInfinity;
        _lastReplanTriggerSec = float.NegativeInfinity;
        _lastJumpTriggerSec = float.NegativeInfinity;
        _replanDeflectUntilSec = float.NegativeInfinity;
        _deflectSign = 1;
        _deflectCount = 0;
        _replanCount = 0;
        _jumpCount = 0;
        _stage = StuckRecoveryStage.Normal;
    }

    /// <summary>获取当前只读运行态快照（零墙钟、零堆分配）。</summary>
    public StuckWatchdogSnapshot GetSnapshot(float nowSec)
    {
        var stuckSec = _hasAnchor && float.IsFinite(nowSec)
            ? MathF.Max(0f, nowSec - _lastProgressSec)
            : 0f;
        var abortElapsed = _hasAnchor && float.IsFinite(nowSec)
            ? MathF.Max(0f, nowSec - _abortProgressSec)
            : 0f;
        var effectiveStuckSec = MathF.Max(stuckSec, abortElapsed);
        var remaining = MathF.Max(0f, _config.AbortAfterSec - abortElapsed);
        return new StuckWatchdogSnapshot(
            _stage,
            _anchorPos,
            _hasAnchor,
            effectiveStuckSec,
            remaining,
            _deflectCount,
            _replanCount,
            _jumpCount,
            _deflectSign,
            _config);
    }

    /// <summary>评估当前帧是否卡死并产出对应阶段的脱困决策（外部合法暂停时冻结计时而不清空状态）。</summary>
    public StuckRecoveryDecision Evaluate(
        Vector3 currentPos,
        Vector3 desiredForwardOrToTarget,
        bool isSupposedToMove,
        float nowSec) =>
        Evaluate(currentPos, desiredForwardOrToTarget, isSupposedToMove, nowSec, isExternallyPaused: !isSupposedToMove);

    /// <summary>评估当前帧是否卡死并产出对应阶段的脱困决策，显式区分外部合法冻结、正常推进与宏观寻路持续失败。</summary>
    public StuckRecoveryDecision Evaluate(
        Vector3 currentPos,
        Vector3 desiredForwardOrToTarget,
        bool isSupposedToMove,
        float nowSec,
        bool isExternallyPaused,
        bool isMacroNavFailing = false)
    {
        if (!float.IsFinite(nowSec) || !float.IsFinite(currentPos.X) || !float.IsFinite(currentPos.Z))
        {
            if (float.IsFinite(nowSec))
                Freeze(nowSec);
            return NormalDecision(0f);
        }

        if (!isSupposedToMove || isExternallyPaused)
        {
            Freeze(nowSec);
            var frozenStuckSec = _hasAnchor ? MathF.Max(0f, nowSec - _lastProgressSec) : 0f;
            return NormalDecision(frozenStuckSec);
        }

        if (!_hasAnchor)
        {
            Reset(currentPos, nowSec);
            InitializeTargetTracking(currentPos, desiredForwardOrToTarget);
            return NormalDecision(0f);
        }

        _lastEvalSec = nowSec;

        var hasValidVec = float.IsFinite(desiredForwardOrToTarget.X) && float.IsFinite(desiredForwardOrToTarget.Z);
        var impliedTarget = hasValidVec ? currentPos + desiredForwardOrToTarget : currentPos;
        var distToTarget = hasValidVec ? MathF.Sqrt(DutyFlowGeometry.HorizontalDistanceSquared(currentPos, impliedTarget)) : 0f;

        if (!_hasTrackedTarget)
        {
            InitializeTargetTracking(currentPos, desiredForwardOrToTarget);
        }
        else if (hasValidVec)
        {
            var targetShiftSq = DutyFlowGeometry.HorizontalDistanceSquared(_trackedTargetPos, impliedTarget);
            if (targetShiftSq > AbortTargetChangeThresholdSq)
            {
                // 目标点发生大幅语义切换（跨节点/远距离重选）：同步刷新目标高水位与单调中止计时。
                Reset(currentPos, nowSec);
                InitializeTargetTracking(currentPos, desiredForwardOrToTarget);
                return NormalDecision(0f);
            }

            if (targetShiftSq > TargetChangeThresholdSq)
            {
                // 目标小幅漂移（2..10y，例如移动中 NPC 或抖动路径点）：仅重置局部偏转与进度锚点，保留 180s 单调中止计时。
                _anchorPos = currentPos;
                _stuckOriginPos = Vector3.Zero;
                _hasStuckOrigin = false;
                _lastStuckPocketPos = Vector3.Zero;
                _hasLastStuckPocket = false;
                _trackedTargetPos = impliedTarget;
                _bestDistToTarget = distToTarget;
                _lastProgressSec = nowSec;
                _lastReplanTriggerSec = float.NegativeInfinity;
                _lastJumpTriggerSec = float.NegativeInfinity;
                _replanDeflectUntilSec = float.NegativeInfinity;
                _stage = StuckRecoveryStage.Normal;
                return NormalDecision(MathF.Max(0f, nowSec - _abortProgressSec));
            }
        }

        // 1. 单调目标中止计时严格要求朝目标净距离缩短，防止兜圈/来回震荡重置 180s 中止保护。
        var distFromAnchor = MathF.Sqrt(DutyFlowGeometry.HorizontalDistanceSquared(currentPos, _anchorPos));
        var netTargetProgress = _bestDistToTarget - distToTarget;
        var netAbortProgress = _abortBestDistToTarget - distToTarget;
        var abortResetThreshold = _stage == StuckRecoveryStage.Normal
            ? _config.MinProgressYalms
            : MathF.Max(_config.MinProgressYalms * 3f, StuckBubbleEscapeRadiusYalms);
        if (netAbortProgress >= abortResetThreshold)
        {
            _abortBestDistToTarget = distToTarget;
            _abortProgressSec = nowSec;
        }

        var abortStuckSec = MathF.Max(0f, nowSec - _abortProgressSec);

        // 第三段：单调中止计时达到上限 → 请求优雅退本重排。
        if (abortStuckSec >= _config.AbortAfterSec)
        {
            _stage = StuckRecoveryStage.AbortAndRequeue;
            return new StuckRecoveryDecision(
                StuckRecoveryStage.AbortAndRequeue,
                ShouldDeflect: false,
                DeflectDirectionXZ: Vector2.Zero,
                ShouldJump: false,
                ShouldReplan: false,
                ShouldAbortDuty: true,
                StuckDurationSec: abortStuckSec);
        }

        // 2. 正常推进阶段：沿 Navex 绕 L/U 形拐角行走时物理位移本身即为有效进展，避免误判卡死把角色推向墙壁；
        // 但若角色刚从旧死胡同微偏脱离后又退回旧卡死气泡内且未缩短目标距离，不得误判为有效进展。
        if (_stage == StuckRecoveryStage.Normal)
        {
            var returningIntoOldPocket = _hasLastStuckPocket
                && DutyFlowGeometry.HorizontalDistanceSquared(currentPos, _lastStuckPocketPos)
                    < StuckBubbleEscapeRadiusYalms * StuckBubbleEscapeRadiusYalms;
            var hasPhysicalProgress = distFromAnchor >= _config.MinProgressYalms && !returningIntoOldPocket;
            var hasNetTargetProgress = netTargetProgress >= _config.MinProgressYalms;
            if (hasPhysicalProgress || hasNetTargetProgress)
            {
                _anchorPos = currentPos;
                if (distToTarget < _bestDistToTarget)
                    _bestDistToTarget = distToTarget;
                if (_hasLastStuckPocket
                    && (hasNetTargetProgress
                        || DutyFlowGeometry.HorizontalDistanceSquared(currentPos, _lastStuckPocketPos)
                            >= StuckPocketClearRadiusYalms * StuckPocketClearRadiusYalms))
                {
                    _hasLastStuckPocket = false;
                    _lastStuckPocketPos = Vector3.Zero;
                }
                _lastProgressSec = nowSec;
                _lastReplanTriggerSec = float.NegativeInfinity;
                _lastJumpTriggerSec = float.NegativeInfinity;
                _replanDeflectUntilSec = float.NegativeInfinity;
                return NormalDecision(0f);
            }
        }
        else
        {
            // 非 Normal 阶段仅在真正脱离卡死气泡（>= 1.5y）或净目标进展 >= 1.5y 时恢复，防止微小侧移反复重置计时。
            // 但当宏观 Navex 持续失败时，短暂 1.5y 微偏位移不得把阶段清零回 Normal 或重置连续卡死计时，
            // 否则会陷入“3s 停顿 -> 1.5y 微偏 -> 回 Normal -> 再次 3s 停顿”的尺蠖循环；仅推进卡死原点以保持持续脱困与正常升阶。
            var distFromStuckOrigin = _hasStuckOrigin
                ? MathF.Sqrt(DutyFlowGeometry.HorizontalDistanceSquared(currentPos, _stuckOriginPos))
                : 0f;
            if (distFromStuckOrigin >= StuckBubbleEscapeRadiusYalms || netTargetProgress >= StuckBubbleEscapeRadiusYalms)
            {
                if (isMacroNavFailing)
                {
                    _anchorPos = currentPos;
                    _stuckOriginPos = currentPos;
                    _hasStuckOrigin = true;
                    if (distToTarget < _bestDistToTarget)
                        _bestDistToTarget = distToTarget;
                }
                else
                {
                    var wasMicroDeflect = _stage == StuckRecoveryStage.MicroDeflect;
                    var escapedPocket = _hasStuckOrigin ? _stuckOriginPos : _anchorPos;
                    _anchorPos = currentPos;
                    if (distToTarget < _bestDistToTarget)
                        _bestDistToTarget = distToTarget;
                    _lastProgressSec = nowSec;
                    _lastReplanTriggerSec = float.NegativeInfinity;
                    _lastJumpTriggerSec = float.NegativeInfinity;
                    _replanDeflectUntilSec = float.NegativeInfinity;
                    _lastStuckPocketPos = escapedPocket;
                    _hasLastStuckPocket = true;
                    _stuckOriginPos = Vector3.Zero;
                    _hasStuckOrigin = false;
                    _stage = StuckRecoveryStage.Normal;

                    if (wasMicroDeflect)
                    {
                        // 微偏脱离气泡后强制发一次性重算，避免旧缓存路点立刻将角色拉回原死胡同形成 3s 乒乓死循环。
                        _replanCount++;
                        return new StuckRecoveryDecision(
                            StuckRecoveryStage.Normal,
                            ShouldDeflect: false,
                            DeflectDirectionXZ: Vector2.Zero,
                            ShouldJump: false,
                            ShouldReplan: true,
                            ShouldAbortDuty: false,
                            StuckDurationSec: 0f);
                    }

                    return NormalDecision(0f);
                }
            }
        }

        var stuckSec = MathF.Max(0f, nowSec - _lastProgressSec);

        // 第二段：微偏无效 → 周期性触发宏观路径重算，并附带 1.2s 交替侧向微偏 + 跳跃以脱离墙角凸缘。
        if (stuckSec >= _config.ReplanAfterSec)
        {
            var wasReplan = _stage == StuckRecoveryStage.NavexReplan;
            if (_stage == StuckRecoveryStage.Normal)
            {
                _stuckOriginPos = currentPos;
                _hasStuckOrigin = true;
            }
            _stage = StuckRecoveryStage.NavexReplan;

            var shouldReplan = !wasReplan || (nowSec - _lastReplanTriggerSec) >= _config.ReplanCooldownSec;
            if (shouldReplan)
            {
                _lastReplanTriggerSec = nowSec;
                _replanDeflectUntilSec = nowSec + ReplanDeflectBurstDurationSec;
                _deflectSign = -_deflectSign;
                _replanCount++;
            }

            var inDeflectBurst = !float.IsNegativeInfinity(_replanDeflectUntilSec)
                && nowSec >= _lastReplanTriggerSec
                && nowSec < _replanDeflectUntilSec;
            var deflectDir = inDeflectBurst
                ? ComputeDeflectedDirectionXZ(desiredForwardOrToTarget, _deflectSign * _config.DeflectAngleRadians)
                : Vector2.Zero;
            var shouldJump = inDeflectBurst
                && _config.AllowJumpOnDeflect
                && (nowSec - _lastJumpTriggerSec) >= _config.JumpCooldownSec;
            if (shouldJump)
            {
                _lastJumpTriggerSec = nowSec;
                _jumpCount++;
            }

            return new StuckRecoveryDecision(
                StuckRecoveryStage.NavexReplan,
                ShouldDeflect: inDeflectBurst,
                DeflectDirectionXZ: deflectDir,
                ShouldJump: shouldJump,
                ShouldReplan: shouldReplan,
                ShouldAbortDuty: false,
                StuckDurationSec: stuckSec);
        }

        // 第一段：初次连续无进展 → 微偏方向 + 可选合法跳跃。
        if (stuckSec >= _config.DeflectAfterSec)
        {
            if (_stage == StuckRecoveryStage.Normal)
            {
                _stuckOriginPos = currentPos;
                _hasStuckOrigin = true;
                _deflectSign = -_deflectSign;
                _deflectCount++;
            }
            _stage = StuckRecoveryStage.MicroDeflect;

            var deflectDir = ComputeDeflectedDirectionXZ(desiredForwardOrToTarget, _deflectSign * _config.DeflectAngleRadians);
            var shouldJump = _config.AllowJumpOnDeflect && (nowSec - _lastJumpTriggerSec) >= _config.JumpCooldownSec;
            if (shouldJump)
            {
                _lastJumpTriggerSec = nowSec;
                _jumpCount++;
            }

            return new StuckRecoveryDecision(
                StuckRecoveryStage.MicroDeflect,
                ShouldDeflect: true,
                DeflectDirectionXZ: deflectDir,
                ShouldJump: shouldJump,
                ShouldReplan: false,
                ShouldAbortDuty: false,
                StuckDurationSec: stuckSec);
        }

        _stage = StuckRecoveryStage.Normal;
        return NormalDecision(stuckSec);
    }

    private void ShiftTimers(float delta)
    {
        _lastProgressSec += delta;
        _abortProgressSec += delta;
        if (!float.IsNegativeInfinity(_lastReplanTriggerSec) && float.IsFinite(_lastReplanTriggerSec))
            _lastReplanTriggerSec += delta;
        if (!float.IsNegativeInfinity(_lastJumpTriggerSec) && float.IsFinite(_lastJumpTriggerSec))
            _lastJumpTriggerSec += delta;
        if (!float.IsNegativeInfinity(_replanDeflectUntilSec) && float.IsFinite(_replanDeflectUntilSec))
            _replanDeflectUntilSec += delta;
    }

    private void InitializeTargetTracking(Vector3 currentPos, Vector3 desiredForwardOrToTarget)
    {
        if (!float.IsFinite(desiredForwardOrToTarget.X) || !float.IsFinite(desiredForwardOrToTarget.Z))
        {
            _trackedTargetPos = currentPos;
            _hasTrackedTarget = false;
            _bestDistToTarget = float.PositiveInfinity;
            _abortBestDistToTarget = float.PositiveInfinity;
            return;
        }

        _trackedTargetPos = currentPos + desiredForwardOrToTarget;
        _hasTrackedTarget = true;
        var dist = MathF.Sqrt(DutyFlowGeometry.HorizontalDistanceSquared(currentPos, _trackedTargetPos));
        _bestDistToTarget = dist;
        _abortBestDistToTarget = dist;
    }

    private static StuckRecoveryDecision NormalDecision(float stuckSec) =>
        new(
            StuckRecoveryStage.Normal,
            ShouldDeflect: false,
            DeflectDirectionXZ: Vector2.Zero,
            ShouldJump: false,
            ShouldReplan: false,
            ShouldAbortDuty: false,
            StuckDurationSec: stuckSec);

    private static Vector2 ComputeDeflectedDirectionXZ(Vector3 baseDir, float angleRad)
    {
        var flat = new Vector2(baseDir.X, baseDir.Z);
        var lenSq = flat.LengthSquared();
        var unit = float.IsFinite(lenSq) && lenSq > 1e-6f ? flat / MathF.Sqrt(lenSq) : new Vector2(1f, 0f);
        var cos = MathF.Cos(angleRad);
        var sin = MathF.Sin(angleRad);
        return new Vector2((unit.X * cos) - (unit.Y * sin), (unit.X * sin) + (unit.Y * cos));
    }

    private static StuckWatchdogConfig NormalizeConfig(in StuckWatchdogConfig cfg)
    {
        var minProg = float.IsFinite(cfg.MinProgressYalms) ? Math.Clamp(cfg.MinProgressYalms, 0.1f, 5f) : 0.45f;
        var deflect = float.IsFinite(cfg.DeflectAfterSec) ? Math.Clamp(cfg.DeflectAfterSec, 0.5f, 30f) : 3.0f;
        var replan = float.IsFinite(cfg.ReplanAfterSec) ? Math.Clamp(cfg.ReplanAfterSec, deflect + 0.5f, 60f) : MathF.Max(deflect + 2f, 7.0f);
        var cooldown = float.IsFinite(cfg.ReplanCooldownSec) ? Math.Clamp(cfg.ReplanCooldownSec, 1f, 60f) : 6.0f;
        var abort = float.IsFinite(cfg.AbortAfterSec) ? Math.Clamp(cfg.AbortAfterSec, replan + 1f, 600f) : 180.0f;
        var angle = float.IsFinite(cfg.DeflectAngleRadians) ? Math.Clamp(cfg.DeflectAngleRadians, 0.15f, 1.4f) : 0.61f;
        var jumpCd = float.IsFinite(cfg.JumpCooldownSec) ? Math.Clamp(cfg.JumpCooldownSec, 0.5f, 30f) : 2.0f;
        return new StuckWatchdogConfig
        {
            MinProgressYalms = minProg,
            DeflectAfterSec = deflect,
            ReplanAfterSec = replan,
            ReplanCooldownSec = cooldown,
            AbortAfterSec = abort,
            DeflectAngleRadians = angle,
            AllowJumpOnDeflect = cfg.AllowJumpOnDeflect,
            JumpCooldownSec = jumpCd
        };
    }
}
