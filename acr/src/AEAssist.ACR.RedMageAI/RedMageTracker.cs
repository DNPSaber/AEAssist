using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.RedMage.RedMageActions;
using static AEAssist4.Jobs.RedMage.RedMageJobFacts;

namespace AEAssist.ACR.RedMageAI;

/// <summary>赤魔法师跨帧追踪器只读快照：携带进战时间、倒计时开怪标记与连续咏唱待生效窗口。</summary>
internal readonly record struct RedMageTrackerSnapshot(
    bool InCombat,
    bool CountdownPull,
    bool FirstBlade,
    long DualcastPendingUntilMs,
    long CombatStartSampledAtMs)
{
    /// <summary>判断当前帧是否仍处于硬读条结束后的连续咏唱等待窗口内。</summary>
    public bool IsDualcastPending(long sampledAtMs) => sampledAtMs < DualcastPendingUntilMs;

    /// <summary>判断是否已进入持续战斗阶段（开战满 30 秒）。</summary>
    public bool IsSustained(long sampledAtMs, long elapsed) =>
        elapsed >= 30_000 || (CombatStartSampledAtMs != long.MinValue && sampledAtMs - CombatStartSampledAtMs >= 30_000);

    /// <summary>判断是否已进入可对齐双决断的后续爆发循环窗口（满级且开战满 60 秒）。</summary>
    public bool IsRepeatBurst(byte level, long sampledAtMs, long elapsed) =>
        level >= ResolutionLevel
        && (elapsed >= 60_000 || (CombatStartSampledAtMs != long.MinValue && sampledAtMs - CombatStartSampledAtMs >= 60_000));

    /// <summary>计算当前时间轴参考时刻（毫秒）；无时间轴事实时回退本地进战经过时长。</summary>
    public long TimelineNowMs(ICombatFrame frame, bool hasTimelineFacts)
    {
        if (frame.Encounter.InCombat != true)
            return 0;

        var localElapsed = CombatStartSampledAtMs != long.MinValue
            ? Math.Max(0, frame.Header.SampledAtMs - CombatStartSampledAtMs)
            : 0;
        if (frame.Encounter.CombatElapsedMs is { } elapsed)
            return !hasTimelineFacts && elapsed == 0 ? localElapsed : Math.Max(0, elapsed);

        return localElapsed;
    }
}

/// <summary>赤魔法师跨帧状态追踪器：记录进战时间戳、倒计时起手状态、近战首剑标记与连续咏唱待生效窗口。</summary>
internal sealed class RedMageTracker
{
    private bool _inCombat;
    private bool _countdownPull;
    private bool _firstBlade;
    private bool _wasHardcasting;
    private long _dualcastPendingUntilMs = long.MinValue;
    private long _combatStartSampledAtMs = long.MinValue;

    /// <summary>获取当前帧只读追踪快照。</summary>
    public RedMageTrackerSnapshot Snapshot => new(
        _inCombat,
        _countdownPull,
        _firstBlade,
        _dualcastPendingUntilMs,
        _combatStartSampledAtMs);

    /// <summary>重置所有跨帧追踪状态。</summary>
    public void Reset()
    {
        _inCombat = false;
        _countdownPull = false;
        _firstBlade = false;
        _wasHardcasting = false;
        _dualcastPendingUntilMs = long.MinValue;
        _combatStartSampledAtMs = long.MinValue;
    }

    /// <summary>在每帧更新时观测连续咏唱结算、近战首剑起手、进战时间与倒计时开怪开关。</summary>
    public void Observe(ICombatFrame frame, ICallbackContext? context = null)
    {
        var inCombat = frame.Encounter.InCombat == true;
        if (!inCombat)
        {
            if (_inCombat)
                _countdownPull = false;
            if (frame.Encounter.CountdownRemainingMs > 0)
            {
                _countdownPull = SettingQuery.ReadBoolOrDefault(context, RedMageSettings.AutoPull, true)
                    && SettingQuery.ReadBoolOrDefault(context, RedMageSettings.CustomOpener, true);
            }

            _firstBlade = false;
        }
        else if (frame.Player.Combo is { RemainingMs: > 0, LastActionId: var last }
            && (NormalizeBlade(last) == EnchantedRiposte.CanonicalId || last == Riposte.CanonicalId))
        {
            _firstBlade = true;
        }

        if (inCombat && !_inCombat)
            _combatStartSampledAtMs = frame.Header.SampledAtMs;
        else if (!inCombat)
            _combatStartSampledAtMs = long.MinValue;
        _inCombat = inCombat;

        var dualcastActive = (FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, DualcastStatus) ?? 0) > 0;
        if (dualcastActive)
        {
            _wasHardcasting = false;
            _dualcastPendingUntilMs = long.MinValue;
        }
        else if (frame.Player.IsCasting == true && frame.Player.IsMoving != true && frame.Player.CastActionId is > 0)
        {
            _wasHardcasting = true;
        }
        else if (_wasHardcasting)
        {
            _wasHardcasting = false;
            if (frame.Player.IsMoving != true && frame.Player.IsDead != true)
                _dualcastPendingUntilMs = frame.Header.SampledAtMs + 350;
        }
    }
}
