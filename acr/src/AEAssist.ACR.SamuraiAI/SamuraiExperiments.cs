using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using static AEAssist.ACR.SamuraiAI.SamuraiPolicy;
using static AEAssist4.Jobs.Samurai.SamuraiActions;
using static AEAssist4.Jobs.Samurai.SamuraiJobFacts;

namespace AEAssist.ACR.SamuraiAI;

/// <summary>
/// B15b 武士独立实验状态：回返预留、自动默想、夜天分别由独立开关控制，全部默认关闭。
/// 记录启用策略名与真实触发次数/每跳收益，供事实面与自动化验收读取；不改变默认循环。
/// </summary>
internal sealed class SamuraiExperimentState
{
    public const string StrategyOff = "off";
    public const string StrategyKaeshiReserve = "reserve-kaeshi-before-movement";
    public const string StrategyMeditate = "auto-meditate-idle-window";
    public const string StrategyYaten = "yaten-gated-backdash";

    /// <summary>默想每跳间隔与单次引导最多跳数（7.58：15s 内每 3s 一跳，每跳 +10 剑气、+1 剑压，剑压上限 3、剑气最多 5 跳）。</summary>
    public const long MeditateTickIntervalMs = 3_000L;
    public const int MeditateMaxTicks = 5;
    public const long MeditateCancelReserveMs = 200L;
    public const long MeditateClaimGraceMs = 1_500L;

    /// <summary>回返预留窗口：移动开始前最多 2 个 GCD 观察；过期余量 500ms。</summary>
    public const int KaeshiReserveExpiryMarginMs = 500;
    public const int KaeshiReserveBurstMarginMs = 2_000;

    public bool KaeshiReserveEnabled { get; private set; }
    public bool MeditateEnabled { get; private set; }
    public bool YatenEnabled { get; private set; }

    public long KaeshiReserveTriggers { get; private set; }
    public long MeditateTriggers { get; private set; }
    public long MeditateTicks { get; private set; }
    public long MeditateExits { get; private set; }
    public long YatenTriggers { get; private set; }

    public string KaeshiReserveStrategy => KaeshiReserveEnabled ? StrategyKaeshiReserve : StrategyOff;
    public string MeditateStrategy => MeditateEnabled ? StrategyMeditate : StrategyOff;
    public string YatenStrategy => YatenEnabled ? StrategyYaten : StrategyOff;

    public long LastMeditateUsefulTicks { get; private set; }
    public long LastMeditateTickGainKenki { get; private set; }

    // ── 回返预留 ──
    private bool _kaeshiReserveActive;

    // ── 自动默想 ──
    private long _meditateSelectedAtMs = long.MinValue;
    private long _meditateClaimedAtMs = long.MinValue;
    private bool _meditateHeld;
    private bool _meditateStatusSeen;
    private bool _meditateExitRequested;
    private int _meditateKenkiAtStart;
    private int _meditateMeditationAtStart;
    private int _meditateLastKenki;
    private int _meditateLastMeditation;

    // ── 夜天 ──
    private bool _yatenActive;

    private SamuraiPolicy? _policy;

    public void Reset()
    {
        KaeshiReserveEnabled = false;
        MeditateEnabled = false;
        YatenEnabled = false;
        KaeshiReserveTriggers = 0;
        MeditateTriggers = 0;
        MeditateTicks = 0;
        MeditateExits = 0;
        YatenTriggers = 0;
        LastMeditateUsefulTicks = 0;
        LastMeditateTickGainKenki = 0;
        _kaeshiReserveActive = false;
        _meditateSelectedAtMs = long.MinValue;
        _meditateClaimedAtMs = long.MinValue;
        _meditateHeld = false;
        _meditateStatusSeen = false;
        _meditateExitRequested = false;
        _meditateKenkiAtStart = 0;
        _meditateMeditationAtStart = 0;
        _meditateLastKenki = 0;
        _meditateLastMeditation = 0;
        _yatenActive = false;
    }

    /// <summary>自动默想是否正由本实验保持（含已发出但状态尚未落地的确认窗）。</summary>
    public bool IsAutoMeditateHeld => _meditateHeld || _meditateSelectedAtMs != long.MinValue;

    /// <summary>自动默想是否已请求退出（释放通道守卫，等待实际动作/移动结束引导）。</summary>
    public bool IsAutoMeditateExitRequested => _meditateExitRequested;

    /// <summary>每帧更新实验开关、自动默想状态机与回返预留/夜天触发边沿（纯标量，零分配）。</summary>
    public void Observe(ICombatFrame frame, ICallbackContext? context)
    {
        KaeshiReserveEnabled = SettingQuery.ReadBoolOrDefault(context, SamuraiSettings.ExperimentKaeshiReserve, false);
        MeditateEnabled = SettingQuery.ReadBoolOrDefault(context, SamuraiSettings.ExperimentMeditate, false);
        YatenEnabled = SettingQuery.ReadBoolOrDefault(context, SamuraiSettings.ExperimentYaten, false);

        ObserveAutoMeditate(frame);
    }

    /// <summary>绑定拥有本状态的策略实例，供自动默想读取同一时间轴快照。</summary>
    public void BindPolicy(SamuraiPolicy policy) => _policy = policy;

    private void ObserveAutoMeditate(ICombatFrame frame)
    {
        var now = frame.Header.SampledAtMs;
        var gauge = frame.JobGauge?.Samurai ?? default;
        var statusActive = ChannelGuard.IsChanneling(frame, ChannelGuard.SamuraiMeditateStatus);

        if (!_meditateHeld && _meditateSelectedAtMs != long.MinValue)
        {
            var submitted = HasMeditateAttempt(frame, _meditateSelectedAtMs);
            if ((statusActive || submitted) && now - _meditateSelectedAtMs <= MeditateClaimGraceMs)
            {
                _meditateHeld = true;
                _meditateClaimedAtMs = now;
                MeditateTriggers++;
                _meditateKenkiAtStart = gauge.Kenki;
                _meditateMeditationAtStart = gauge.MeditationStacks;
                _meditateLastKenki = gauge.Kenki;
                _meditateLastMeditation = gauge.MeditationStacks;
                _meditateExitRequested = false;
                _meditateStatusSeen = statusActive;
            }
            else if (now - _meditateSelectedAtMs > MeditateClaimGraceMs)
            {
                // 未被受理或从未落地：清掉选择记录，允许后续机会重新尝试。
                _meditateSelectedAtMs = long.MinValue;
                _meditateExitRequested = false;
            }
        }

        if (_meditateHeld)
        {
            if (statusActive)
            {
                _meditateStatusSeen = true;
                if (!_meditateExitRequested && ShouldExitAutoMeditate(frame, now))
                {
                    _meditateExitRequested = true;
                    MeditateExits++;
                }

                _meditateLastKenki = gauge.Kenki;
                _meditateLastMeditation = gauge.MeditationStacks;
            }
            else if (_meditateStatusSeen || now - _meditateClaimedAtMs > MeditateClaimGraceMs)
            {
                // 引导已实际结束（动作打断/位移取消/到期）：按观测到的资源增量结算每跳收益，绝不虚构。
                var gainedKenki = Math.Max(0, _meditateLastKenki - _meditateKenkiAtStart);
                var gainedMeditation = Math.Max(0, _meditateLastMeditation - _meditateMeditationAtStart);
                var observedTicks = Math.Max(gainedMeditation, gainedKenki / 10);
                if (observedTicks > 0)
                {
                    MeditateTicks += observedTicks;
                    LastMeditateUsefulTicks = observedTicks;
                    LastMeditateTickGainKenki = gainedKenki;
                }

                _meditateHeld = false;
                _meditateStatusSeen = false;
                _meditateExitRequested = false;
                _meditateSelectedAtMs = long.MinValue;
                _meditateClaimedAtMs = long.MinValue;
            }
            else if (!_meditateExitRequested && ShouldExitAutoMeditate(frame, now))
            {
                // 状态尚未落地但目标已提前恢复/必须移动：立即释放旧启动防抖，避免阻塞退出后的首个合法动作。
                _meditateExitRequested = true;
                MeditateExits++;
            }
        }
    }

    private bool ShouldExitAutoMeditate(ICombatFrame frame, long now)
    {
        if (!MeditateEnabled)
            return true;

        if (TargetQuery.TryAttackTarget(frame, out _, out _) || AnyAttackableHostile(frame))
            return true;

        if (frame.Player.IsMoving == true
            || frame.Player.IsCasting == true
            || frame.HoldCasts)
        {
            return true;
        }

        var hints = frame.WorldHints;
        if (hints.IsPositionSafe == false
            || hints.ImminentSpecialMode != WorldSpecialMode.None)
        {
            return true;
        }

        var gauge = frame.JobGauge?.Samurai ?? default;
        if (gauge.Kenki >= KenkiCap && gauge.MeditationStacks >= MeditationCap)
            return true;

        // 再等一跳会越过截止（最早可攻击/必须移动/团队任务/终战，扣除取消恢复与延迟余量）→ 立即释放保持。
        if (TryGetExitDeadlineAtMs(frame, out var deadlineAtMs))
        {
            var nextTickAtMs = _meditateClaimedAtMs + (ObservedChannelTicks(now) + 1) * MeditateTickIntervalMs;
            if (nextTickAtMs > deadlineAtMs - MeditateExitReserveMs(frame))
                return true;
        }

        return false;
    }

    private long ObservedChannelTicks(long now)
    {
        if (_meditateClaimedAtMs == long.MinValue || now <= _meditateClaimedAtMs)
            return 0;
        var ticks = (now - _meditateClaimedAtMs) / MeditateTickIntervalMs;
        return ticks > MeditateMaxTicks ? MeditateMaxTicks : ticks;
    }

    private static bool AnyAttackableHostile(ICombatFrame frame)
    {
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (TargetQuery.CanBeHitByAoe(entity))
                return true;
        }

        return false;
    }

    private static long MeditateExitReserveMs(ICombatFrame frame)
    {
        var window = frame.ExecutionWindow;
        var latency = Math.Clamp(window.EstimatedLatencyMs ?? 0L, 0L, 1_000L);
        var safety = Math.Clamp(window.SafetyMarginMs ?? 0L, 0L, 1_000L);
        return MeditateCancelReserveMs + latency + safety;
    }

    private static bool HasMeditateAttempt(ICombatFrame frame, long sinceMs)
    {
        var entries = frame.ExecutionHistory.Entries.Span;
        for (var i = entries.Length - 1; i >= 0; i--)
        {
            ref readonly var entry = ref entries[i];
            if (entry.OccurredAtMs < sinceMs - 50)
                break;
            var isMeditate = entry.ActualId == Meditate.CanonicalId
                || entry.ActionKey.Value == Meditate.Key.Value;
            if (!isMeditate)
                continue;
            if (entry.State is ExecutionHistoryState.Submitted or ExecutionHistoryState.Confirmed)
                return true;
        }

        return false;
    }

    // ── 自动默想准入 ──

    /// <summary>
    /// 判断当前帧是否可启动自动默想：无任何合法目标、已知无目标窗口、扣除取消恢复排队与延迟余量后
    /// 至少有一跳有效且未溢出的收益、可安全结束且实验开关开启。任何不确定条件都拒绝启动。
    /// </summary>
    public bool TryBuildAutoMeditate(in SamuraiContext ctx, out ResolverResult result, out int usefulTicks)
    {
        result = ResolverResult.NoDecision;
        usefulTicks = 0;
        if (!MeditateEnabled || ctx.EvalMode != GcdEvalMode.Execute || !ctx.IsOgcd)
            return false;
        if (!ctx.InCombat || ctx.Level < MeditateLevel)
            return false;
        if (ctx.Frame.ExecutionWindow is not { CanSubmitOgcd: false, CanSubmitIdleOgcd: true })
            return false;
        if (_meditateHeld || _meditateSelectedAtMs != long.MinValue)
            return false;

        var frame = ctx.Frame;
        if (ctx.HasTarget || ctx.HasAnyAttackableHostile)
            return false;
        if (frame.Player.IsMoving == true || frame.Player.IsCasting == true || frame.HoldCasts)
            return false;
        if (frame.Player.IsDead == true)
            return false;
        if (ChannelGuard.HoldIfChannelingOrStarting(frame, ChannelGuard.SamuraiMeditateStatus, Meditate.Key) is not null)
            return false;
        if (PendingEffectQuery.WasActionRecentlyRejected(frame, Meditate.Key, 500))
            return false;
        if (!Ready(frame, Meditate))
            return false;

        var hints = frame.WorldHints;
        if (hints.ImminentSpecialMode != WorldSpecialMode.None || hints.IsPositionSafe == false)
            return false;

        // 需要已知的无目标窗口（最早可攻击）；未知不启动。
        var now = frame.Header.SampledAtMs;
        if (!TryGetTargetReturnInMs(frame, ctx.Policy, out var returnInMs))
            return false;

        var exitAtMs = now + returnInMs;
        if (hints.NextGuaranteedSelfDamageInMs is > 0 and var damageInMs)
            exitAtMs = Math.Min(exitAtMs, now + damageInMs);
        if (hints.NextMitigationInMs is > 0 and var mitigationInMs)
            exitAtMs = Math.Min(exitAtMs, now + mitigationInMs);
        if (hints.MaxStationaryMs is { } maxStationary)
        {
            if (maxStationary < 0)
                return false;
            exitAtMs = Math.Min(exitAtMs, now + maxStationary);
        }

        var fightRemainingMs = ctx.FightRemainingMs;
        if (fightRemainingMs != long.MaxValue)
            exitAtMs = Math.Min(exitAtMs, now + fightRemainingMs);

        var exitReserveMs = MeditateExitReserveMs(frame);
        var firstTickAtMs = now + MeditateTickIntervalMs;
        if (exitAtMs - exitReserveMs < firstTickAtMs)
            return false;
        var ticksThatFit = (int)((exitAtMs - exitReserveMs - firstTickAtMs) / MeditateTickIntervalMs) + 1;
        if (ticksThatFit > MeditateMaxTicks)
            ticksThatFit = MeditateMaxTicks;

        var gauge = frame.JobGauge?.Samurai ?? default;
        usefulTicks = CountUsefulMeditateTicks(gauge.Kenki, gauge.MeditationStacks, ticksThatFit);
        if (usefulTicks < 1)
            return false;

        result = ResolverResult.Execute(
            IntentBuild.Ogcd(Meditate.Key, target: ActionTarget.Self).Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle });
        if (_meditateSelectedAtMs == long.MinValue)
            _meditateSelectedAtMs = now;
        LastMeditateUsefulTicks = usefulTicks;
        return true;
    }

    private static int CountUsefulMeditateTicks(int kenki, int meditationStacks, int ticksThatFit)
    {
        var useful = 0;
        var k = kenki;
        var m = meditationStacks;
        for (var i = 0; i < ticksThatFit; i++)
        {
            var kenkiGain = k < KenkiCap ? Math.Min(MeditateKenkiPerTick, KenkiCap - k) : 0;
            var meditationGain = m < MeditationCap ? 1 : 0;
            if (kenkiGain <= 0 && meditationGain <= 0)
                break;
            k += kenkiGain;
            m += meditationGain;
            useful++;
        }

        return useful;
    }

    /// <summary>读取已知的目标恢复可攻击剩余毫秒（停手窗口结束时刻）；未知、非停手窗口或已可攻击返回 false。</summary>
    public static bool TryGetTargetReturnInMs(ICombatFrame frame, SamuraiPolicy policy, out long remainingMs)
    {
        long? best = null;
        var hints = frame.WorldHints;
        if (hints.IsAvailable)
        {
            if (hints.NextDowntimeInMs is null or 0 && hints.NextDowntimeEndInMs is > 0 and var worldEnd)
                best = Min(best, worldEnd);
        }

        var now = policy.TrackerSnapshot.TimelineNowMs(frame);
        var timelineNext = policy.TimelineNextDowntimeInMs(now);
        if (timelineNext == 0)
        {
            if (policy.TimelineDowntimeEndMs(now) is { } end && end > now)
                best = Min(best, end - now);
        }

        if (best is > 0)
        {
            remainingMs = best.Value;
            return true;
        }

        remainingMs = 0;
        return false;
    }

    private bool TryGetExitDeadlineAtMs(ICombatFrame frame, out long deadlineAtMs)
    {
        var now = frame.Header.SampledAtMs;
        long? best = null;
        var hints = frame.WorldHints;
        if (hints.IsAvailable)
        {
            if (hints.MaxStationaryMs is > 0 and var dwell)
                best = Min(best, now + dwell);
            if (hints.NextGuaranteedSelfDamageInMs is > 0 and var damage)
                best = Min(best, now + damage);
            if (hints.NextMitigationInMs is > 0 and var mitigation)
                best = Min(best, now + mitigation);
        }

        if (_policy is { } policy && TryGetTargetReturnInMs(frame, policy, out var returnInMs))
            best = Min(best, now + returnInMs);

        if (best is { } value)
        {
            deadlineAtMs = value;
            return true;
        }

        deadlineAtMs = 0;
        return false;
    }

    private static long Min(long? current, long candidate) => current is { } existing ? Math.Min(existing, candidate) : candidate;

    /// <summary>
    /// 通道守卫判定：手动默想与未请求退出的自动默想保持原有引导保护；自动实验已请求退出时释放守卫，
    /// 让目标恢复后的首个合法 GCD/oGCD 立即出手并自然结束引导（旧启动防抖不再阻塞）。
    /// </summary>
    public bool ShouldHoldMeditateChannel(ICombatFrame frame)
    {
        var statusActive = ChannelGuard.IsChanneling(frame, ChannelGuard.SamuraiMeditateStatus);
        var starting = PendingEffectQuery.IsActionOnDebounce(frame, Meditate.Key, 1_200);
        if (!statusActive && !starting)
            return false;

        if (_meditateHeld && _meditateExitRequested)
            return false;
        if (!_meditateHeld && _meditateSelectedAtMs != long.MinValue
            && _meditateExitRequested
            && frame.Header.SampledAtMs - _meditateSelectedAtMs <= MeditateClaimGraceMs)
        {
            return false;
        }

        return true;
    }

    /// <summary>必要减伤请求到达时，自动实验默想立即让权（手动默想不受影响，继续由 ChannelGuard 保护）。</summary>
    public bool RequestExitForMitigation()
    {
        if (!_meditateHeld)
            return false;
        if (!_meditateExitRequested)
        {
            _meditateExitRequested = true;
            MeditateExits++;
        }

        return true;
    }

    // ── 回返预留 ──

    /// <summary>
    /// 判断是否应把已就绪回返保留到即将到来的移动期：需要已知确定性移动段（1–2 GCD 内开始）、
    /// 回返在移动段结束前仍有效、移动后仍在射程内、不冲突当前/即将到来的爆发窗、且存在合法非回返填充 GCD。
    /// 无法证明时返回 false（按原顺序及时用掉，不空等）。
    /// </summary>
    public bool ShouldReserveKaeshi(in SamuraiContext ctx)
    {
        if (!KaeshiReserveEnabled || ctx.EvalMode != GcdEvalMode.Execute)
            return false;
        if (!ctx.InCombat || ctx.Moving || ctx.Frame.Player.IsMoving == true || ctx.Frame.BurstDisabled)
            return false;
        if (!ctx.HasTarget || ctx.Target is not { } target)
            return false;

        var frame = ctx.Frame;
        var plan = frame.WorldHints.MovementPlan;
        if (!plan.IsAvailable || plan.SegmentCount <= 0)
            return false;

        // 目前必须确实有可立即使用的回返，否则不存在“预留”语义。
        if (!TryReadyKaeshi(ctx, target, out var kaeshiRangeYalms, out var remainingMs))
            return false;

        // 存在合法非回返填充：无法证明时按原顺序及时用掉，不空等。
        if (!HasNonKaeshiFiller(ctx))
            return false;

        // 不冲突当前或即将到来的爆发窗/停手/终战。
        var burst = ctx.BurstClock;
        if (burst.RemainingMs > 0 || ctx.ExpectedSoon || ctx.DumpBeforeFightEnd)
            return false;

        var gcdMs = ctx.GcdMs;
        var maxLookaheadMs = 2 * gcdMs;
        for (var i = 0; i < plan.SegmentCount; i++)
        {
            var segment = plan.GetSegment(i);
            if ((segment.Flags & MovementSegmentFlags.IsStochastic) != 0)
                continue;
            if ((segment.Flags & MovementSegmentFlags.IsFutureLookahead) != 0)
                continue;
            if (segment.StartEarliestMs < 0 || segment.StartEarliestMs > maxLookaheadMs)
                continue;
            if (segment.DeadlineMs <= segment.StartEarliestMs)
                continue;
            if (segment.DistanceYalms < 0f)
                continue;

            // 回返须在移动窗口结束前仍有效（不过期、不丢次数）。
            if (remainingMs <= segment.DeadlineMs + KaeshiReserveExpiryMarginMs)
                continue;

            // 移动后仍须在回返射程内（移动距离按保守相加估算）。
            if (ctx.Distance is not { } distance
                || distance + segment.DistanceYalms > kaeshiRangeYalms + 0.01f)
            {
                continue;
            }

            // 目标必须在移动窗口结束前保持可攻击。
            if (ctx.GlobalDowntimeInMs != long.MaxValue
                && ctx.GlobalDowntimeInMs <= segment.DeadlineMs + KaeshiReserveExpiryMarginMs)
            {
                continue;
            }

            // 不冲突爆发窗：移动窗口结束前不进入/不临近新的团辅或自身爆发。
            if (burst.ExpectedInMs is { } expectedIn
                && expectedIn <= segment.DeadlineMs + KaeshiReserveBurstMarginMs)
            {
                continue;
            }

            return true;
        }

        return false;
    }

    private static bool TryReadyKaeshi(in SamuraiContext ctx, EntitySnapshot target, out float rangeYalms, out long remainingMs)
    {
        rangeYalms = 0f;
        remainingMs = 0L;
        var frame = ctx.Frame;
        var playerId = frame.Player.ObjectId;

        if (ctx.Kaeshi == SamuraiKaeshi.Namikiri)
            return false; // 斩浪回返无独立可读剩余时长，无法证明移动前不过期 → 不预留、及时用掉。

        if (ctx.HasKaeshiGokenReady && !frame.AoeDisabled && ctx.GokenHits >= 3)
        {
            if (ReadyOnTarget(frame, TendoKaeshiGoken, target, withinRange: ctx.GokenHits >= 3, forecast: false))
            {
                rangeYalms = GokenRadius;
                remainingMs = ReadyKaeshiRemainingMs(frame, playerId, TendoKaeshiGokenReadyStatus, KaeshiGokenReadyStatus);
                return remainingMs > 0;
            }

            if (ReadyOnTarget(frame, KaeshiGoken, target, withinRange: ctx.GokenHits >= 3, forecast: false))
            {
                rangeYalms = GokenRadius;
                remainingMs = ReadyKaeshiRemainingMs(frame, playerId, TendoKaeshiGokenReadyStatus, KaeshiGokenReadyStatus);
                return remainingMs > 0;
            }
        }

        if (ctx.HasKaeshiSetsugekkaReady)
        {
            if (ReadyOnTarget(frame, TendoKaeshiSetsugekka, target, ctx.Distance is <= IaijutsuRange, forecast: false))
            {
                rangeYalms = IaijutsuRange;
                remainingMs = ReadyKaeshiRemainingMs(frame, playerId, TendoKaeshiSetsugekkaReadyStatus, TsubameGaeshiReadyStatus);
                return remainingMs > 0;
            }

            if (ReadyOnTarget(frame, KaeshiSetsugekka, target, ctx.Distance is <= IaijutsuRange, forecast: false))
            {
                rangeYalms = IaijutsuRange;
                remainingMs = ReadyKaeshiRemainingMs(frame, playerId, TendoKaeshiSetsugekkaReadyStatus, TsubameGaeshiReadyStatus);
                return remainingMs > 0;
            }
        }

        if (ctx.HasKaeshiGokenReady && !frame.AoeDisabled && ctx.GokenHits > 0)
        {
            if (ReadyOnTarget(frame, TendoKaeshiGoken, target, withinRange: true, forecast: false)
                || ReadyOnTarget(frame, KaeshiGoken, target, withinRange: true, forecast: false))
            {
                rangeYalms = GokenRadius;
                remainingMs = ReadyKaeshiRemainingMs(frame, playerId, TendoKaeshiGokenReadyStatus, KaeshiGokenReadyStatus);
                return remainingMs > 0;
            }
        }

        return false;
    }

    private static long ReadyKaeshiRemainingMs(ICombatFrame frame, ulong playerId, uint firstStatus, uint secondStatus)
    {
        var first = FrameQuery.OwnedStatusRemaining(frame, playerId, firstStatus) ?? 0L;
        if (first > 0)
            return first;
        return FrameQuery.OwnedStatusRemaining(frame, playerId, secondStatus) ?? 0L;
    }

    private static bool HasNonKaeshiFiller(in SamuraiContext ctx)
    {
        // 普通连击/明镜/燕飞任一可用即视为有填充（会被同一优先级链在回返被抑制后选中）。
        if (ctx.HasMeikyo)
            return true;
        if (Ready(ctx.Frame, Hakaze))
            return true;
        if (ctx.HasTarget && ReadyOnTarget(ctx.Frame, Enpi, ctx.Target, ctx.Distance is <= EnpiRange))
            return true;
        return false;
    }

    /// <summary>记录回返预留触发（按连续预留片段去重，一次窗口只计一次机会）。</summary>
    public void NoteKaeshiReserveEdge(in SamuraiContext ctx)
    {
        if (ctx.EvalMode != GcdEvalMode.Execute)
            return;
        var active = ShouldReserveKaeshi(in ctx);
        if (active && !_kaeshiReserveActive)
        {
            _kaeshiReserveActive = true;
            KaeshiReserveTriggers++;
        }
        else if (!active)
        {
            _kaeshiReserveActive = false;
        }
    }

    // ── 夜天 ──

    /// <summary>
    /// 夜天实验门控：有效敌方目标、5y 内、后跳落点安全（显式 IsBackdashSafe=true）、10 剑气（在途支出后）、
    /// 双动作预算（夜天 + 回场晓天共 20 剑气）、两插槽且动画锁放得下、非移动/非禁移/非人工否决；
    /// 强化燕飞时序：目标后跳后仍在 20y 燕飞射程内且燕飞可用。默认关闭。
    /// </summary>
    public bool ShouldUseYaten(in SamuraiContext ctx)
    {
        if (!YatenEnabled || ctx.EvalMode != GcdEvalMode.Execute || !ctx.IsOgcd || !ctx.InCombat)
        {
            _yatenActive = false;
            return false;
        }

        var ok = false;
        var frame = ctx.Frame;
        var hints = frame.WorldHints;
        if (ctx.Level >= YatenLevel
            && ctx.HasTarget && ctx.Target is { } target
            && ctx.Distance is <= YatenRange
            && hints.IsBackdashSafe == true
            && hints.ImminentSpecialMode == WorldSpecialMode.None
            && frame.Player.IsMoving != true
            && frame.Player.IsCasting != true
            && !frame.HoldCasts
            && !frame.IsProactiveAttack
            && frame.ExecutionWindow.RemainingWeaveCapacity >= 2
            && frame.ExecutionWindow.GcdRemainingMs is null or 0 or >= 850
            && ctx.EffectiveKenki >= YatenCost + GyotenCost
            && !PendingEffectQuery.WasActionRecentlyRejected(frame, Yaten.Key, 500)
            && ReadyOnTarget(frame, Yaten, target, withinRange: true)
            && ctx.Distance <= EnpiRange
            && Ready(frame, Enpi))
        {
            ok = true;
        }

        if (!ok)
        {
            _yatenActive = false;
            return false;
        }

        return true;
    }

    /// <summary>记录夜天触发（连续门控片段去重）。</summary>
    public void NoteYatenEdge(in SamuraiContext ctx)
    {
        var active = ShouldUseYaten(in ctx);
        if (active && !_yatenActive)
        {
            _yatenActive = true;
            YatenTriggers++;
        }
        else if (!active)
        {
            _yatenActive = false;
        }
    }
}
