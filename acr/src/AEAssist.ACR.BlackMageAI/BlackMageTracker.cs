using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.BlackMage.BlackMageActions;
using static AEAssist4.Jobs.BlackMage.BlackMageJobFacts;

namespace AEAssist.ACR.BlackMageAI;

/// <summary>黑魔法师跨帧追踪器的只读值快照，供纯求值阶段零可变写入地读取。</summary>
internal readonly record struct BlackMageTrackerSnapshot(
    long CombatStartSampledAtMs,
    long IceMpRestorePendingUntilMs,
    long TransposePendingUntilMs,
    long TargetLostDurationMs,
    long StationaryDurationMs)
{
    private const long TransposeEffectGraceMs = 800;

    /// <summary>计算当前时间轴推进毫秒数。</summary>
    public long TimelineNowMs(ICombatFrame frame)
    {
        if (frame.Encounter.InCombat != true)
            return 0;
        if (frame.Encounter.CombatElapsedMs is { } elapsed)
            return Math.Max(0, elapsed);
        return CombatStartSampledAtMs != long.MinValue
            ? Math.Max(0, frame.Header.SampledAtMs - CombatStartSampledAtMs)
            : 0;
    }

    /// <summary>判断灵极冰 3 层刚咏唱冰澈/玄冰后的回蓝事件是否仍在宽限期内。</summary>
    public bool IsIceMpPending(ICombatFrame frame, in BlackMageGauge gauge) =>
        gauge.UmbralIceStacks >= ElementStackCap
        && frame.Header.SampledAtMs <= IceMpRestorePendingUntilMs;

    /// <summary>判断星灵移位切火状态是否仍在服务端回包宽限期内。</summary>
    public bool IsTransposeEffectPending(ICombatFrame frame, byte level, in BlackMageGauge gauge, bool iceMpPending)
    {
        if (!gauge.InUmbralIce)
            return false;
        if (frame.Header.SampledAtMs <= TransposePendingUntilMs)
            return true;
        return (gauge.UmbralIceStacks >= ElementStackCap || (level < BlizzardIIILevel && frame.Player.CurrentMp >= 9_000))
            && (frame.Player.CurrentMp >= 9_000 || iceMpPending)
            && FrameQuery.Action(frame, Transpose.Key) is { CooldownDurationMs: > 0, CooldownRemainingMs: > 0 } tr
            && tr.CooldownDurationMs - tr.CooldownRemainingMs <= TransposeEffectGraceMs;
    }

    /// <summary>判断玩家当前是否已停稳且连续静止达到指定阈值。</summary>
    public bool IsSettled(ICombatFrame frame, long minStationaryMs) =>
        frame.Player.IsMoving != true && StationaryDurationMs >= minStationaryMs;
}

/// <summary>
/// 黑魔法师跨帧运行态追踪器：由 <see cref="Observe"/> 与提交后钩子维护星灵移位宽限、
/// 冰相回蓝待生效窗口、战斗起始基准与移动/失目标时长，向求值阶段提供不可变值快照。
/// </summary>
internal sealed class BlackMageTracker
{
    private const long TransposeEffectGraceMs = 800;
    private const long IceMpRestorePendingMs = 2_500;

    private readonly MotionStateTracker _motion = new();
    private bool _inCombat;
    private long _combatStartSampledAtMs = long.MinValue;
    private byte _lastUmbralHearts;
    private uint? _lastCastActionId;
    private long _lastCastRemainingMs = long.MaxValue;
    private long _iceMpRestorePendingUntilMs = long.MinValue;
    private long _transposePendingUntilMs = long.MinValue;

    /// <summary>重置所有跨帧追踪状态。</summary>
    public void Reset()
    {
        _motion.Reset();
        _inCombat = false;
        _combatStartSampledAtMs = long.MinValue;
        _lastUmbralHearts = 0;
        _lastCastActionId = null;
        _lastCastRemainingMs = long.MaxValue;
        _iceMpRestorePendingUntilMs = long.MinValue;
        _transposePendingUntilMs = long.MinValue;
    }

    /// <summary>在每帧更新时观测战斗起止、冰相回蓝窗口、星灵移位回落与移动/失目标状态。</summary>
    public void Observe(ICombatFrame frame, bool hasAttackTarget)
    {
        var inCombat = frame.Encounter.InCombat == true;
        if (inCombat && !_inCombat)
            _combatStartSampledAtMs = frame.Header.SampledAtMs;
        else if (!inCombat)
            _combatStartSampledAtMs = long.MinValue;
        _inCombat = inCombat;

        var gauge = frame.JobGauge?.BlackMage;
        var nowMs = frame.Header.SampledAtMs;
        var mp = frame.Player.CurrentMp;
        var ui = gauge?.UmbralIceStacks ?? 0;
        var uh = gauge?.UmbralHearts ?? 0;
        if (gauge is not { InUmbralIce: true })
            _transposePendingUntilMs = long.MinValue;

        if (gauge is not { InUmbralIce: true } || ui < ElementStackCap || mp >= 9_000)
        {
            _iceMpRestorePendingUntilMs = long.MinValue;
        }
        else if ((uh >= UmbralHeartCap && _lastUmbralHearts < UmbralHeartCap)
            || (_lastCastActionId is { } prevCast
                && (prevCast == BlizzardIV.CanonicalId || prevCast == Freeze.CanonicalId)
                && frame.Player.IsCasting != true
                && _lastCastRemainingMs <= 500)
            || (frame.Player.IsCasting != true && HasIceMpRestoreEvent(frame)))
        {
            _iceMpRestorePendingUntilMs = nowMs + IceMpRestorePendingMs;
        }

        _lastUmbralHearts = uh;
        _lastCastActionId = frame.Player.IsCasting == true ? frame.Player.CastActionId : null;
        _lastCastRemainingMs = frame.Player.IsCasting == true
            ? frame.Player.CastRemainingMs ?? long.MaxValue
            : long.MaxValue;

        _motion.Observe(frame, hasAttackTarget);
    }

    /// <summary>在决策提交后记录灵极冰下刚发出的星灵移位待生效窗口。</summary>
    public void TrackTransposePending(ICombatFrame frame, in ResolverResult result)
    {
        if (result.Outcome == ResolverOutcome.Execute
            && result.Intent.ActionKey == Transpose.Key
            && frame.JobGauge?.BlackMage is { UmbralIceStacks: > 0 })
        {
            _transposePendingUntilMs = frame.Header.SampledAtMs + TransposeEffectGraceMs;
        }
    }

    /// <summary>采集当前帧只读追踪器快照（纯函数，不修改任何内部状态）。</summary>
    public BlackMageTrackerSnapshot CaptureSnapshot(ICombatFrame frame) =>
        new(
            _combatStartSampledAtMs,
            _iceMpRestorePendingUntilMs,
            _transposePendingUntilMs,
            _motion.TargetLostDurationMs(frame),
            _motion.StationaryDurationMs(frame));

    private static bool HasIceMpRestoreEvent(ICombatFrame frame)
    {
        var events = frame.Events.Events.Span;
        var playerId = frame.Player.ObjectId;
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var e = ref events[i];
            if (e.Kind == CombatEventKind.ActionEffect
                && e.ErrorCode == ErrorCode.None
                && e.ActorObjectId == playerId
                && (e.ActionId == BlizzardIV.CanonicalId || e.ActionId == Freeze.CanonicalId))
                return true;
        }
        return false;
    }
}
