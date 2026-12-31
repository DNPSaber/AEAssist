using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Monk;
using static AEAssist4.Jobs.Monk.MonkActions;
using static AEAssist4.Jobs.Monk.MonkJobFacts;

namespace AEAssist.ACR.MonkAI;

/// <summary>待定必杀技目标种类，用于在量谱命轮尚未回包时推算太阴/太阳开启状态。</summary>
internal enum BlitzTargetKind : byte
{
    None = 0,
    Lunar = 1,
    Solar = 2,
    Phantom = 3,
    Celestial = 4
}

/// <summary>武僧跨帧追踪器只读快照：携带进战起点、自身爆发节拍、交战 GCD 计数与阴阳命轮补偿状态（零堆分配）。</summary>
internal readonly record struct MonkTrackerSnapshot(
    bool InCombat,
    long CombatStartSampledAtMs,
    bool LunarOpen,
    bool SolarOpen,
    MonkNadi PrevNadi,
    BlitzTargetKind PendingBlitzKind,
    long RangedChakraStallStartMs,
    SelfBurstCadenceSnapshot BurstCadence,
    int EngagementGcdCount,
    int OpenerBlitzCount,
    MeleeEngagementSnapshot MeleeEngagement = default)
{
    /// <summary>判断太阴命轮是否开启（优先读取量谱真实值，空缺时回退跨帧补偿）。</summary>
    public bool IsLunarNadiOpen(in MonkGauge gauge) =>
        gauge.Nadi != MonkNadi.None ? (gauge.Nadi & MonkNadi.Lunar) != 0 : LunarOpen;

    /// <summary>判断太阳命轮是否开启（优先读取量谱真实值，空缺时回退跨帧补偿）。</summary>
    public bool IsSolarNadiOpen(in MonkGauge gauge) =>
        gauge.Nadi != MonkNadi.None ? (gauge.Nadi & MonkNadi.Solar) != 0 : SolarOpen;

    /// <summary>计算当前处于远距满斗气停滞状态的持续时长（毫秒）。</summary>
    public long RangedChakraStallMs(ICombatFrame frame) =>
        RangedChakraStallStartMs != long.MinValue
            ? Math.Max(0, frame.Header.SampledAtMs - RangedChakraStallStartMs)
            : 0;

    /// <summary>计算当前时间轴参考时刻（毫秒）；无战斗经过时长时回退本地进战采样差。</summary>
    public long TimelineNowMs(ICombatFrame frame)
    {
        if (frame.Encounter.InCombat != true)
            return 0;
        if (frame.Encounter.CombatElapsedMs is > 0 and { } elapsed)
            return elapsed;
        return CombatStartSampledAtMs != long.MinValue
            ? Math.Max(0, frame.Header.SampledAtMs - CombatStartSampledAtMs)
            : 0;
    }
}

/// <summary>
/// 武僧跨帧状态追踪器：由 <see cref="Observe"/>、执行事件回调与外层提交后钩子维护
/// 会话归属、进战时间与阴阳命轮补偿，向纯求值阶段提供不可变值快照。
/// </summary>
internal sealed class MonkTracker
{
    // 同一发必杀技会同时经过 GCD 决策与 Submitted 事件，3 秒去抖避免重复计数；连续两发必杀技至少相隔 4 个 GCD。
    private const long OpenerBlitzCountDebounceMs = 3_000;

    private bool _hasObservedSession;
    private uint _territoryId;
    private ulong _runtimeSessionId;
    private bool _inCombat;
    private long _combatStartSampledAtMs = long.MinValue;
    private bool _lunarOpen;
    private bool _solarOpen;
    private MonkNadi _prevNadi;
    private BlitzTargetKind _pendingBlitzKind;
    private long _rangedChakraStallStartMs = long.MinValue;
    private SelfBurstCadenceTracker _burstCadence;
    private int _engagementGcdCount;
    private long _lastEngagementActiveSampledAtMs = long.MinValue;
    private long _lastGcdCountedAtMs = long.MinValue;
    private int _openerBlitzCount;
    private long _lastOpenerBlitzCountedAtMs = long.MinValue;
    private MeleeEngagementTracker _meleeEngagement;

    /// <summary>获取当前帧跨帧追踪器只读快照。</summary>
    public MonkTrackerSnapshot Snapshot => new(
        _inCombat,
        _combatStartSampledAtMs,
        _lunarOpen,
        _solarOpen,
        _prevNadi,
        _pendingBlitzKind,
        _rangedChakraStallStartMs,
        _burstCadence.Snapshot,
        _engagementGcdCount,
        _openerBlitzCount,
        _meleeEngagement.Snapshot);

    /// <summary>判断当前帧是否切换了地图或运行时会话。</summary>
    public bool NeedsSessionReset(ICombatFrame frame) =>
        _hasObservedSession
        && (frame.Header.TerritoryId != _territoryId || frame.Header.RuntimeSessionId != _runtimeSessionId);

    /// <summary>重置所有跨帧追踪状态。</summary>
    public void Reset()
    {
        _hasObservedSession = false;
        _territoryId = 0;
        _runtimeSessionId = 0;
        _inCombat = false;
        _combatStartSampledAtMs = long.MinValue;
        _lunarOpen = false;
        _solarOpen = false;
        _prevNadi = MonkNadi.None;
        _pendingBlitzKind = BlitzTargetKind.None;
        _rangedChakraStallStartMs = long.MinValue;
        _burstCadence.Reset();
        _engagementGcdCount = 0;
        _lastEngagementActiveSampledAtMs = long.MinValue;
        _lastGcdCountedAtMs = long.MinValue;
        _openerBlitzCount = 0;
        _lastOpenerBlitzCountedAtMs = long.MinValue;
        _meleeEngagement.Reset();
    }

    /// <summary>先于停滞判定推进近战接敌速度追踪（同帧幂等）。</summary>
    public void ObserveMeleeEngagement(ICombatFrame frame, EntitySnapshot? target) =>
        _meleeEngagement.Observe(frame, target, MeleeRange);

    /// <summary>在每帧更新时推进会话、进战起止、相对爆发锚点、交战 GCD 计数、远距满斗气停滞计时与阴阳命轮补偿状态。</summary>
    public void Observe(
        ICombatFrame frame,
        bool isRangedChakraStalled = false,
        AcrTimelineView? timeline = null,
        EntitySnapshot? target = null)
    {
        _hasObservedSession = true;
        _territoryId = frame.Header.TerritoryId;
        _runtimeSessionId = frame.Header.RuntimeSessionId;

        var inCombat = frame.Encounter.InCombat == true;
        if (inCombat && !_inCombat)
        {
            _combatStartSampledAtMs = frame.Header.SampledAtMs;
            _openerBlitzCount = 0;
            _lastOpenerBlitzCountedAtMs = long.MinValue;
        }
        else if (!inCombat)
        {
            _combatStartSampledAtMs = long.MinValue;
            _engagementGcdCount = 0;
            _lastEngagementActiveSampledAtMs = long.MinValue;
            _lastGcdCountedAtMs = long.MinValue;
            _openerBlitzCount = 0;
            _lastOpenerBlitzCountedAtMs = long.MinValue;
        }
        _inCombat = inCombat;

        if (inCombat)
        {
            var timelineNowMs = frame.Encounter.CombatElapsedMs is > 0 and { } elapsed
                ? elapsed
                : (_combatStartSampledAtMs != long.MinValue
                    ? Math.Max(0, frame.Header.SampledAtMs - _combatStartSampledAtMs)
                    : 0);
            var inDowntime = timeline?.IsGlobalDowntimeAt(timelineNowMs, target is not null) == true;
            if (frame.Player.IsDead != true && target is not null && !inDowntime)
            {
                if (_lastEngagementActiveSampledAtMs != long.MinValue
                    && frame.Header.SampledAtMs - _lastEngagementActiveSampledAtMs > 6_000)
                {
                    _engagementGcdCount = 0;
                }

                _lastEngagementActiveSampledAtMs = frame.Header.SampledAtMs;
            }

            var hasBrotherhood = RoutineGuard.TryActiveLevel(frame, JobId.Monk, MinLevel, MaxLevel, out var level)
                && level >= BrotherhoodLevel;
            var ownBurstActive = hasBrotherhood
                ? FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, BrotherhoodStatus) is > 0
                : FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, RiddleOfFireStatus) is > 0;
            _burstCadence.ObserveOwnBurst(frame, ownBurstActive);
        }
        else
        {
            _burstCadence.ObserveOwnBurst(frame, false);
        }

        if (isRangedChakraStalled)
        {
            if (_rangedChakraStallStartMs == long.MinValue)
                _rangedChakraStallStartMs = frame.Header.SampledAtMs;
        }
        else
        {
            _rangedChakraStallStartMs = long.MinValue;
        }

        if (frame.JobGauge?.Monk is { } gauge)
            UpdateNadiTracking(frame, in gauge);

        _meleeEngagement.Observe(frame, target, MeleeRange);
    }

    /// <summary>响应宿主执行事件：必杀技进入 Submitted 或 Confirmed 时结合解析 ID 记录待定必杀技种类，并在 Submitted 时计入起手必杀技数。</summary>
    public void OnExecutionEvent(ExecutionEvent executionEvent, ICombatFrame frame)
    {
        if (executionEvent.Kind != ExecutionEventKind.AttemptTransition
            || executionEvent.AttemptState is not (ActionAttemptState.Submitted or ActionAttemptState.Confirmed)
            || executionEvent.AttemptId is not { } attemptId)
        {
            return;
        }

        var entries = frame.ExecutionHistory.Entries.Span;
        for (var i = entries.Length - 1; i >= 0; i--)
        {
            ref readonly var entry = ref entries[i];
            if (entry.AttemptId != attemptId)
                continue;

            var kind = ClassifyExecutionEntry(frame, in entry);
            if (kind != BlitzTargetKind.None)
            {
                _pendingBlitzKind = kind;
                if (executionEvent.AttemptState == ActionAttemptState.Submitted)
                    CountOpenerBlitz(frame, kind);
            }
            return;
        }
    }

    /// <summary>兼容无事件回调的直接 GCD 调用路径：在非前瞻决策返回后记录刚提交的交战 GCD 与必杀技预期种类。</summary>
    public void TrackGcdSubmission(ICombatFrame frame, in ResolverResult result)
    {
        if (result.Outcome != ResolverOutcome.Execute || result.Intent.Kind != ActionKind.Gcd)
            return;

        if (frame.Encounter.InCombat == true)
        {
            if (_lastGcdCountedAtMs == long.MinValue
                || frame.Header.SampledAtMs - _lastGcdCountedAtMs >= 1_200)
            {
                _engagementGcdCount++;
                _lastGcdCountedAtMs = frame.Header.SampledAtMs;
            }
        }

        var key = result.Intent.ActionKey;
        var kind = key == MasterfulBlitz.Key
            ? ClassifyBlitzId(FrameQuery.Action(frame, MasterfulBlitz.Key)?.ResolvedId ?? 0)
            : ClassifyBlitzKey(key);
        if (kind != BlitzTargetKind.None)
        {
            _pendingBlitzKind = kind;
            CountOpenerBlitz(frame, kind);
        }
    }

    private void CountOpenerBlitz(ICombatFrame frame, BlitzTargetKind kind)
    {
        if (kind == BlitzTargetKind.None)
            return;
        if (_lastOpenerBlitzCountedAtMs != long.MinValue
            && frame.Header.SampledAtMs - _lastOpenerBlitzCountedAtMs < OpenerBlitzCountDebounceMs)
        {
            return;
        }

        _openerBlitzCount++;
        _lastOpenerBlitzCountedAtMs = frame.Header.SampledAtMs;
    }

    private void UpdateNadiTracking(ICombatFrame frame, in MonkGauge gauge)
    {
        if (frame.Player.IsDead == true)
        {
            _lunarOpen = false;
            _solarOpen = false;
            _prevNadi = MonkNadi.None;
            _pendingBlitzKind = BlitzTargetKind.None;
            _openerBlitzCount = 0;
            _lastOpenerBlitzCountedAtMs = long.MinValue;
            return;
        }

        var blitzResolved = FrameQuery.Action(frame, MasterfulBlitz.Key)?.ResolvedId ?? 0;
        if (blitzResolved is PhantomRushId or TornadoKickId)
        {
            _lunarOpen = true;
            _solarOpen = true;
        }
        else if (gauge.Nadi != MonkNadi.None)
        {
            _lunarOpen = (gauge.Nadi & MonkNadi.Lunar) != 0;
            _solarOpen = (gauge.Nadi & MonkNadi.Solar) != 0;
            _pendingBlitzKind = BlitzTargetKind.None;
        }
        else
        {
            var pendingKind = _pendingBlitzKind != BlitzTargetKind.None
                ? _pendingBlitzKind
                : ResolveRecentMasterfulBlitzKind(frame);
            var recentMasterfulBlitz = FrameQuery.RecentlyUsedAction(frame, MasterfulBlitz.Key, 1_500);
            var consumedBoth = ((_prevNadi & MonkNadi.Lunar) != 0 && (_prevNadi & MonkNadi.Solar) != 0)
                || FrameQuery.RecentlyUsedAction(frame, PhantomRush.Key, 1_500)
                || FrameQuery.RecentlyUsedAction(frame, TornadoKick.Key, 1_500)
                || (pendingKind == BlitzTargetKind.Phantom && recentMasterfulBlitz);
            if (consumedBoth)
            {
                _lunarOpen = false;
                _solarOpen = false;
                _pendingBlitzKind = BlitzTargetKind.None;
            }
            else if (_prevNadi == MonkNadi.Lunar
                && (FrameQuery.RecentlyUsedAction(frame, RisingPhoenix.Key, 1_500)
                    || FrameQuery.RecentlyUsedAction(frame, FlintStrike.Key, 1_500)
                    || FrameQuery.RecentlyUsedAction(frame, CelestialRevolution.Key, 1_500)
                    || (pendingKind is BlitzTargetKind.Solar or BlitzTargetKind.Celestial && recentMasterfulBlitz)))
            {
                _lunarOpen = true;
                _solarOpen = true;
                _pendingBlitzKind = BlitzTargetKind.None;
            }
            else if (_prevNadi == MonkNadi.Solar
                && (FrameQuery.RecentlyUsedAction(frame, ElixirBurst.Key, 1_500)
                    || FrameQuery.RecentlyUsedAction(frame, ElixirField.Key, 1_500)
                    || FrameQuery.RecentlyUsedAction(frame, CelestialRevolution.Key, 1_500)
                    || (pendingKind is BlitzTargetKind.Lunar or BlitzTargetKind.Celestial && recentMasterfulBlitz)))
            {
                _lunarOpen = true;
                _solarOpen = true;
                _pendingBlitzKind = BlitzTargetKind.None;
            }
            else if (_prevNadi is MonkNadi.Lunar or MonkNadi.Solar)
            {
                _lunarOpen = false;
                _solarOpen = false;
                _pendingBlitzKind = BlitzTargetKind.None;
            }
            else if (MonkPolicy.CountBeastChakras(in gauge) == 0)
            {
                // 兽形查克拉超时过期时仅清理待定必杀技标记，不抹除已开启的命轮。
                _pendingBlitzKind = BlitzTargetKind.None;
            }
        }

        _prevNadi = gauge.Nadi;
    }

    private static BlitzTargetKind ClassifyExecutionEntry(ICombatFrame frame, in ExecutionHistoryEntry entry)
    {
        if (entry.ActionKey == MasterfulBlitz.Key)
        {
            var actualKind = ClassifyBlitzId(entry.ActualId);
            return actualKind != BlitzTargetKind.None
                ? actualKind
                : ClassifyBlitzId(FrameQuery.Action(frame, MasterfulBlitz.Key)?.ResolvedId ?? 0);
        }

        return ClassifyBlitzKey(entry.ActionKey);
    }

    private static BlitzTargetKind ResolveRecentMasterfulBlitzKind(ICombatFrame frame)
    {
        var use = RecentActionUse.Find(frame.ExecutionHistory, MasterfulBlitz.Key, frame.Header.SampledAtMs - 1_500);
        if (use.Confirmed is { } confirmed)
        {
            var kind = ClassifyBlitzId(confirmed.ActualId);
            if (kind != BlitzTargetKind.None)
                return kind;
        }

        if (use.Submitted is { } submitted)
        {
            var kind = ClassifyBlitzId(submitted.ActualId);
            if (kind != BlitzTargetKind.None)
                return kind;
        }

        return BlitzTargetKind.None;
    }

    private static BlitzTargetKind ClassifyBlitzId(uint resolvedId) => resolvedId switch
    {
        PhantomRushId or TornadoKickId => BlitzTargetKind.Phantom,
        RisingPhoenixId or FlintStrikeId => BlitzTargetKind.Solar,
        ElixirBurstId or ElixirFieldId => BlitzTargetKind.Lunar,
        CelestialRevolutionId => BlitzTargetKind.Celestial,
        _ => BlitzTargetKind.None
    };

    private static BlitzTargetKind ClassifyBlitzKey(ActionCatalogKey key)
    {
        if (key == PhantomRush.Key || key == TornadoKick.Key)
            return BlitzTargetKind.Phantom;
        if (key == ElixirBurst.Key || key == ElixirField.Key)
            return BlitzTargetKind.Lunar;
        if (key == RisingPhoenix.Key || key == FlintStrike.Key)
            return BlitzTargetKind.Solar;
        if (key == CelestialRevolution.Key)
            return BlitzTargetKind.Celestial;
        return BlitzTargetKind.None;
    }
}
