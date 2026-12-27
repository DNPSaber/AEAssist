using System.Numerics;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist.ACR.BlackMageAI;

/// <summary>黑魔双点实验（第二锚点/延迟开纹）的只读证据：记录两处锚点的有效区间、实际位移与按段收益估算。</summary>
internal readonly record struct DoubleLeyLinesProof(
    long FirstAnchorObservedAtMs,
    long SecondAnchorObservedAtMs,
    int FirstAnchorDwellMs,
    int FirstAnchorDeadlineMs,
    int SecondAnchorDwellMs,
    int SecondAnchorDeadlineMs,
    int TransferDisplacedMs,
    float FirstAnchorDistanceFromSecondYalms,
    int UsefulHastedGcds,
    int EstimatedSavedMs,
    float AnchorAX,
    float AnchorAZ,
    float AnchorBX,
    float AnchorBZ);

/// <summary>
/// B15b 黑魔独立实验状态：默认关闭的“30s 双点黑魔纹/第二锚点延迟开纹”。
/// 只有在两处锚点各自具备可证明的有效停留区间、实际位移/落点证据与至少 4 个加速 GCD 的按段收益时才允许
/// 第二层充能在第二锚点开启；任何证据缺失都回退原规则。不改变默认循环、旧轴与人工覆写。
/// </summary>
internal sealed class BlackMageExperimentState
{
    public const string StrategyOff = "off";
    public const string StrategyDoubleLeyLines = "double-anchor-second-ley-lines";

    /// <summary>两次开纹间隔上限（30s 双点窗口）。</summary>
    public const long DoubleLeyLinesWindowMs = 30_000L;
    public const int AnchorMinDwellMs = 6_000;
    public const int AnchorSettleDebounceMs = 1_500;
    public const int TransferDisplacedMinMs = 1_500;
    public const float TransferMinDistanceYalms = 1.0f;
    public const int ExitReserveMs = 350;
    public const int MinUsefulHastedGcds = 4;
    public const float HasteMultiplier = 0.85f;
    public const float MinDwellProbability = 0.65f;

    public long DoubleLeyLinesTriggers { get; private set; }
    public DoubleLeyLinesProof LastProof { get; private set; }
    public int LastUsefulHastedGcds { get; private set; }
    public int LastEstimatedSavedMs { get; private set; }

    private bool _llActive;
    private long _episodeStartAtMs = long.MinValue;
    private int _anchorADwellMs;
    private int _anchorADeadlineMs = -1;
    private Vector3 _anchorAPosition;
    private long _lastTriggerAtMs = long.MinValue;

    public void Reset()
    {
        DoubleLeyLinesTriggers = 0;
        LastProof = default;
        LastUsefulHastedGcds = 0;
        LastEstimatedSavedMs = 0;
        _llActive = false;
        _episodeStartAtMs = long.MinValue;
        _anchorADwellMs = 0;
        _anchorADeadlineMs = -1;
        _anchorAPosition = default;
        _lastTriggerAtMs = long.MinValue;
    }

    /// <summary>按帧观测黑魔纹（状态 737）起止：记录第一锚点时刻、有效停留区间与实际站位。</summary>
    public void Observe(ICombatFrame frame, int playerBuffMask)
    {
        var active = (playerBuffMask & BlackMagePolicy.BuffLeyLines) != 0;
        if (active && !_llActive)
        {
            _llActive = true;
            _episodeStartAtMs = frame.Header.SampledAtMs;
            var mob = frame.WorldHints.CasterMobility;
            _anchorADwellMs = mob.IsAvailable ? Math.Max(0, mob.ExpectedSafeDwellAtCurrentMs) : 0;
            _anchorADeadlineMs = mob.IsAvailable ? mob.UpcomingMoveDeadlineMs : -1;
            _anchorAPosition = frame.Player.PositionYalms ?? default;
        }
        else if (!active && _llActive)
        {
            _llActive = false;
        }
    }

    /// <summary>
    /// 尝试证明第二锚点：30s 窗口内第一锚点已结束、第一锚点有效区间足够、当前处于新锚点（已观测实际位移且
    /// 站位变化 ≥1y、停稳 ≥1.5s）、第二锚点安全停留/截止充足且按段收益达至少 4 个加速 GCD。
    /// 任一项不可证即返回 false（回退原规则，不提前消耗第二层充能）。
    /// </summary>
    public bool TryProveSecondAnchor(in BlackMageContext ctx, out DoubleLeyLinesProof proof)
    {
        proof = default;
        var frame = ctx.Frame;
        var now = frame.Header.SampledAtMs;
        if (ctx.IsDungeonTrash || _llActive || ctx.LeyLinesActive)
            return false;
        if (_episodeStartAtMs == long.MinValue || now < _episodeStartAtMs)
            return false;
        if (now - _episodeStartAtMs > DoubleLeyLinesWindowMs)
            return false;
        if (_anchorADwellMs < AnchorMinDwellMs)
            return false;
        if (_anchorADeadlineMs >= 0 && _anchorADeadlineMs < AnchorMinDwellMs)
            return false;
        if (ctx.Moving || frame.HoldCasts || FrameQuery.IsPositionUnsafe(frame))
            return false;
        if (!ctx.TrackerSnapshot.IsSettled(frame, AnchorSettleDebounceMs))
            return false;

        var mob = frame.WorldHints.CasterMobility;
        if (!mob.IsAvailable)
            return false;
        if (mob.StationDisplacedDurationMs < TransferDisplacedMinMs)
            return false;
        if (mob.ExpectedSafeDwellAtCurrentMs < AnchorMinDwellMs)
            return false;
        if (mob.UpcomingMoveDeadlineMs is > 0 and < AnchorMinDwellMs)
            return false;
        if (mob.TimeUntilMandatoryMoveMs is > 0 and < AnchorMinDwellMs)
            return false;
        if (mob.HasStochasticPrior && mob.StochasticStationDwellProb < MinDwellProbability)
            return false;

        var currentPosition = frame.Player.PositionYalms ?? default;
        var deltaX = currentPosition.X - _anchorAPosition.X;
        var deltaZ = currentPosition.Z - _anchorAPosition.Z;
        var movedDistance = MathF.Sqrt(deltaX * deltaX + deltaZ * deltaZ);
        if (movedDistance < TransferMinDistanceYalms)
            return false;

        var gcdMs = ctx.GcdMs;
        var hastedGcdMs = Math.Max(1L, (long)Math.Round(gcdMs * HasteMultiplier));
        var validMs = mob.ExpectedSafeDwellAtCurrentMs;
        if (mob.UpcomingMoveDeadlineMs > 0)
            validMs = Math.Min(validMs, mob.UpcomingMoveDeadlineMs);
        if (mob.TimeUntilMandatoryMoveMs > 0)
            validMs = Math.Min(validMs, mob.TimeUntilMandatoryMoveMs);
        validMs -= ExitReserveMs;
        if (validMs <= 0)
            return false;
        var usefulGcds = (int)(validMs / hastedGcdMs);
        if (usefulGcds < MinUsefulHastedGcds)
            return false;
        var savedMs = (int)(usefulGcds * (gcdMs - hastedGcdMs));

        proof = new DoubleLeyLinesProof(
            FirstAnchorObservedAtMs: _episodeStartAtMs,
            SecondAnchorObservedAtMs: now,
            FirstAnchorDwellMs: _anchorADwellMs,
            FirstAnchorDeadlineMs: _anchorADeadlineMs,
            SecondAnchorDwellMs: mob.ExpectedSafeDwellAtCurrentMs,
            SecondAnchorDeadlineMs: mob.UpcomingMoveDeadlineMs,
            TransferDisplacedMs: mob.StationDisplacedDurationMs,
            FirstAnchorDistanceFromSecondYalms: movedDistance,
            UsefulHastedGcds: usefulGcds,
            EstimatedSavedMs: savedMs,
            AnchorAX: _anchorAPosition.X,
            AnchorAZ: _anchorAPosition.Z,
            AnchorBX: currentPosition.X,
            AnchorBZ: currentPosition.Z);
        return true;
    }

    /// <summary>记录第二锚点开纹触发（同帧多条候选求值只计一次机会）。</summary>
    public void NoteDoubleLeyLinesTrigger(in BlackMageContext ctx, in DoubleLeyLinesProof proof)
    {
        var now = ctx.Frame.Header.SampledAtMs;
        if (_lastTriggerAtMs == now)
            return;
        _lastTriggerAtMs = now;
        DoubleLeyLinesTriggers++;
        LastProof = proof;
        LastUsefulHastedGcds = proof.UsefulHastedGcds;
        LastEstimatedSavedMs = proof.EstimatedSavedMs;
    }
}
