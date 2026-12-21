using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Bard;

namespace AEAssist.ACR.BardAI.Core;

/// <summary>
/// 诗人轻量跨帧运行态：战歌周期锚点、爆发药防重交保护、死亡边沿检测与复活爆发锁、
/// 以及零分配决策轨迹环。不保存帧引用或借用集合。
/// </summary>
public sealed class BardRuntimeState
{
    /// <summary>爆发药防重交窗口（毫秒）：避免网络确认前连按两帧重复消耗或卡死。</summary>
    public const long PotionHoldMs = 2_000;

    /// <summary>切歌提前量（毫秒）：在战歌周期切点前一个织入预算提前切歌。</summary>
    public const long SongCutWeaveLeadMs = 500;

    /// <summary>放浪神 / 贤者切歌提前量（45s - 43s = 2s）。</summary>
    public const long StandardSongCutLeadMs = 2_000;

    /// <summary>军神切歌提前量（45s - 34s = 11s）。</summary>
    public const long ArmysSongCutLeadMs = 11_000;

    private const long NeverMs = long.MinValue;
    private const long SongSubmitGuardMs = 1_000;
    private const long ResyncThresholdMs = 15_000;

    private long? _lastEpoch;
    private long _lastSampledAtMs = NeverMs;
    private uint _lastTerritoryId;
    private ulong _lastRuntimeSessionId;

    private bool _inCombat;
    private long _combatStartSampledAtMs = NeverMs;

    private BardSong _observedSong = BardSong.None;
    private BardSong _lastNonEmptySong = BardSong.None;
    private long _songCycleAnchorMs = NeverMs;
    private long _lastSongSubmittedAtMs = NeverMs;

    private long _lastPotionSubmittedAtMs = NeverMs;
    private long _lastIronJawsSubmittedAtMs = NeverMs;
    private long _lastApexSubmittedAtMs = NeverMs;
    private bool _hasOpenedBurstOnce;
    private long _lastBurstAnchorMs = NeverMs;
    private SelfBurstCadenceTracker _burstCadence;
    private static readonly BurstWindowOptions BurstOptions = new();

    private bool _wasDead;
    private long _lastLiveBurstRemainingMs;
    private long _diedTimelineMs = NeverMs;
    private long _recoveryBurstLockUntilMs = NeverMs;
    private int _deathCount;
    private int _resurrectionCount;

    // 调试面板与事实发布共用的轻量化标量快照（仅值类型字段，零堆分配）。
    private BardLiveMetrics _live;

    /// <summary>最近决策轨迹缓冲区（固定容量 64，零堆分配）。</summary>
    public DecisionTraceRing Trace { get; } = new(64);

    /// <summary>是否暂停向 <see cref="Trace"/> 写入新的决策轨迹条目（供调试面板开关控制）。</summary>
    public bool TraceCapturePaused { get; set; }

    /// <summary>最近一次观察到的非空战歌（无歌时用于衔接下一首顺序）。</summary>
    public BardSong LastNonEmptySong => _lastNonEmptySong;

    /// <summary>当前周期是否已经历过至少一次爆发开启。</summary>
    public bool HasOpenedBurstOnce => _hasOpenedBurstOnce;

    /// <summary>累计死亡次数。</summary>
    public int DeathCount => _deathCount;

    /// <summary>累计复活次数。</summary>
    public int ResurrectionCount => _resurrectionCount;

    /// <summary>最近一次提交伶牙俐齿的帧时刻。</summary>
    public long LastIronJawsSubmittedAtMs => _lastIronJawsSubmittedAtMs;

    /// <summary>最近一次提交绝峰箭的帧时刻。</summary>
    public long LastApexSubmittedAtMs => _lastApexSubmittedAtMs;

    /// <summary>最近采样帧时刻（未观测时为 <see cref="long.MinValue"/>）。</summary>
    public long LastSampledAtMs => _lastSampledAtMs;

    /// <summary>当前轻量实时标量快照（只读值复制）。</summary>
    public BardLiveMetrics Live => _live;

    /// <summary>当前激活战歌。</summary>
    public BardSong ActiveSong => _live.ActiveSong;

    /// <summary>当前战歌剩余毫秒数。</summary>
    public long SongRemainingMs => _live.SongRemainingMs;

    /// <summary>当前灵魂之声读数（0-100）。</summary>
    public byte SoulVoice => _live.SoulVoice;

    /// <summary>当前诗心层数。</summary>
    public byte Repertoire => _live.Repertoire;

    /// <summary>当前战歌尾音数（0-3）。</summary>
    public int CodaCount => _live.CodaCount;

    /// <summary>猛者强击剩余毫秒数。</summary>
    public long RagingRemainingMs => _live.RagingRemainingMs;

    /// <summary>战斗之声剩余毫秒数。</summary>
    public long BattleVoiceRemainingMs => _live.BattleVoiceRemainingMs;

    /// <summary>光明神的最终乐章剩余毫秒数。</summary>
    public long RadiantFinaleRemainingMs => _live.RadiantFinaleRemainingMs;

    /// <summary>猛者强击冷却剩余毫秒数。</summary>
    public long RagingCooldownMs => _live.RagingCooldownMs;

    /// <summary>当前是否处于任一爆发增伤窗口内。</summary>
    public bool InBurst => _live.InBurst;

    /// <summary>当前是否有有效主目标。</summary>
    public bool HasPrimaryTarget => _live.HasPrimaryTarget;

    /// <summary>主目标烈毒咬箭剩余毫秒数。</summary>
    public long PrimaryCausticRemainingMs => _live.PrimaryCausticRemainingMs;

    /// <summary>主目标狂风蚀箭剩余毫秒数。</summary>
    public long PrimaryStormRemainingMs => _live.PrimaryStormRemainingMs;

    /// <summary>当前是否有第二焦点 DoT 目标。</summary>
    public bool HasSecondaryDotTarget => _live.HasSecondaryDotTarget;

    /// <summary>第二焦点目标烈毒咬箭剩余毫秒数。</summary>
    public long SecondaryCausticRemainingMs => _live.SecondaryCausticRemainingMs;

    /// <summary>第二焦点目标狂风蚀箭剩余毫秒数。</summary>
    public long SecondaryStormRemainingMs => _live.SecondaryStormRemainingMs;

    /// <summary>清空全部跨帧状态（进退循环或会话重建时调用）。</summary>
    public void Reset()
    {
        _lastEpoch = null;
        _lastSampledAtMs = NeverMs;
        _lastTerritoryId = 0;
        _lastRuntimeSessionId = 0;
        ResetSession();
    }

    private void ResetSession()
    {
        _inCombat = false;
        _combatStartSampledAtMs = NeverMs;
        _observedSong = BardSong.None;
        _lastNonEmptySong = BardSong.None;
        _songCycleAnchorMs = NeverMs;
        _lastSongSubmittedAtMs = NeverMs;
        _lastPotionSubmittedAtMs = NeverMs;
        _lastIronJawsSubmittedAtMs = NeverMs;
        _lastApexSubmittedAtMs = NeverMs;
        _hasOpenedBurstOnce = false;
        _lastBurstAnchorMs = NeverMs;
        _burstCadence.Reset();
        _wasDead = false;
        _lastLiveBurstRemainingMs = 0;
        _diedTimelineMs = NeverMs;
        _recoveryBurstLockUntilMs = NeverMs;
        _deathCount = 0;
        _resurrectionCount = 0;
        _live = default;
        Trace.Clear();
    }

    /// <summary>每帧同步执行会话与跨帧状态（必须在双路决策前调用）；发生会话或团灭脱战重置时返回 <c>true</c>。</summary>
    public bool ObserveFrame(ICombatFrame frame, long executionEpoch, AcrTimelineView timeline)
    {
        var resetOccurred = false;
        if (_lastEpoch != executionEpoch)
        {
            var hadEpoch = _lastEpoch is not null;
            _lastEpoch = executionEpoch;
            ResetSession();
            if (hadEpoch)
                resetOccurred = true;
        }

        var territoryId = frame.Header.TerritoryId != 0
            ? frame.Header.TerritoryId
            : frame.Encounter.TerritoryId ?? 0u;
        if (_lastTerritoryId != 0 && territoryId != 0 && territoryId != _lastTerritoryId)
        {
            ResetSession();
            resetOccurred = true;
        }
        if (territoryId != 0)
            _lastTerritoryId = territoryId;

        var runtimeSessionId = frame.Header.RuntimeSessionId;
        if (_lastRuntimeSessionId != 0 && runtimeSessionId != 0 && runtimeSessionId != _lastRuntimeSessionId)
        {
            ResetSession();
            resetOccurred = true;
        }
        if (runtimeSessionId != 0)
            _lastRuntimeSessionId = runtimeSessionId;

        var nowMs = frame.Header.SampledAtMs;
        if (_lastSampledAtMs != NeverMs && nowMs < _lastSampledAtMs)
        {
            ResetSession();
            resetOccurred = true;
        }
        _lastSampledAtMs = nowMs;

        UpdateCombatClock(frame, nowMs, ref resetOccurred);
        var timelineNowMs = GetTimelineNowMs(frame);

        UpdateDeathAndRecovery(frame, timeline, nowMs, timelineNowMs);
        if (frame.Player.IsDead == true)
        {
            _live = _live.WithoutPlayerState();
            return resetOccurred;
        }

        UpdateSongTracking(frame, nowMs);
        UpdateBurstTracking(frame, nowMs);
        if (frame.Encounter.InCombat == true)
        {
            var ownBurstActive = _live.RagingRemainingMs > 0 || _live.BattleVoiceRemainingMs > 0 || _live.RadiantFinaleRemainingMs > 0;
            _burstCadence.ObserveOwnBurst(frame, ownBurstActive);
        }
        else
        {
            _burstCadence.ObserveOwnBurst(frame, false);
        }
        return resetOccurred;
    }

    /// <summary>同步本帧目标分析结果到轻量标量快照供调试面板只读展示（零堆分配）。</summary>
    public void ObserveTargets(in BardTargetInfo targets)
    {
        _live = _live with
        {
            HasPrimaryTarget = targets.HasPrimary,
            PrimaryCausticRemainingMs = targets.PrimaryCausticRemainingMs,
            PrimaryStormRemainingMs = targets.PrimaryStormRemainingMs,
            HasSecondaryDotTarget = targets.HasSecondaryDotTarget,
            SecondaryCausticRemainingMs = targets.SecondaryCausticRemainingMs,
            SecondaryStormRemainingMs = targets.SecondaryStormRemainingMs,
        };
    }

    /// <summary>读取当前帧统一爆发窗口快照（零堆分配）。</summary>
    public BurstWindowSnapshot ReadBurstWindow(
        ICombatFrame frame,
        EntitySnapshot? target,
        AcrTimelineView? timeline,
        long timelineNowMs,
        long activeRaidRemainingMs)
    {
        var ownActive = _live.RagingRemainingMs > 0 || _live.BattleVoiceRemainingMs > 0 || _live.RadiantFinaleRemainingMs > 0;
        long? ownCycleCd = _live.RagingCooldownMs is >= 0 and < long.MaxValue ? _live.RagingCooldownMs : null;
        return BurstWindowSnapshot.Read(
            frame,
            target,
            timeline,
            timelineNowMs,
            _burstCadence.Snapshot,
            ownActive,
            ownCycleCd,
            in BurstOptions,
            cachedRaidRemainingMs: activeRaidRemainingMs);
    }

    /// <summary>基于进战相对时钟与自身爆发节拍判定起手猛者延迟是否已就绪（不依赖绝对周期取模或时间轴合成计数）。</summary>
    public bool IsOpenerDelayReady(ICombatFrame frame, long delayMs, in BurstWindowSnapshot burst)
    {
        if (delayMs <= 0 || _hasOpenedBurstOnce || _burstCadence.Snapshot.OwnBurstCount > 0)
            return true;

        if (frame.Encounter.InCombat != true)
            return false;

        return OpenerElapsedMs(frame) >= delayMs;
    }

    /// <summary>计算距起手猛者延迟就绪的剩余毫秒数。</summary>
    public long RemainingOpenerDelayMs(ICombatFrame frame, long delayMs, in BurstWindowSnapshot burst)
    {
        if (IsOpenerDelayReady(frame, delayMs, in burst))
            return 0L;

        return Math.Max(0L, delayMs - OpenerElapsedMs(frame));
    }

    private long OpenerElapsedMs(ICombatFrame frame)
    {
        var localElapsed = _combatStartSampledAtMs == NeverMs
            ? 0L
            : Math.Max(0L, frame.Header.SampledAtMs - _combatStartSampledAtMs);
        var encounterElapsed = frame.Encounter.CombatElapsedMs is { } elapsed
            ? Math.Max(0L, elapsed)
            : 0L;
        return Math.Max(localElapsed, encounterElapsed);
    }

    /// <summary>获取以战斗开始为原点的单调毫秒（未进战时返回 0）。</summary>
    public long GetTimelineNowMs(ICombatFrame frame)
    {
        if (frame.Encounter.InCombat != true)
            return 0;

        if (frame.Encounter.CombatElapsedMs is { } elapsed)
            return Math.Max(0, elapsed);

        return _combatStartSampledAtMs == NeverMs
            ? 0
            : Math.Max(0, frame.Header.SampledAtMs - _combatStartSampledAtMs);
    }

    /// <summary>爆发药是否仍处于本地防重交窗口内。</summary>
    public bool IsPotionOnHold(long nowMs) =>
        _lastPotionSubmittedAtMs != NeverMs && nowMs - _lastPotionSubmittedAtMs < PotionHoldMs;

    /// <summary>是否刚提交过切歌动作，避免服务器确认前连续两帧切走两首歌。</summary>
    public bool RecentlySubmittedSong(long nowMs) =>
        _lastSongSubmittedAtMs != NeverMs && nowMs - _lastSongSubmittedAtMs < SongSubmitGuardMs;

    /// <summary>复活后是否因错过当轮爆发窗头而被暂时锁定爆发。</summary>
    public bool IsBurstLockedForRecovery(long nowMs) =>
        _recoveryBurstLockUntilMs != NeverMs && nowMs < _recoveryBurstLockUntilMs;

    /// <summary>判断当前正在唱的战歌是否已到预定切歌点（综合剩余时长与绝对 120s 周期锚点）。</summary>
    public bool IsSongCutDue(BardSong activeSong, long songRemainingMs, long nowMs, long extraLeadMs = 0)
    {
        if (activeSong == BardSong.None)
            return false;

        var cutLead = activeSong == BardSong.ArmysPaeon ? ArmysSongCutLeadMs : StandardSongCutLeadMs;
        if (songRemainingMs <= cutLead + extraLeadMs)
            return true;

        if (_songCycleAnchorMs == NeverMs)
            return false;

        var expectedCutAt = _songCycleAnchorMs + activeSong switch
        {
            BardSong.WanderersMinuet => 43_000L,
            BardSong.MagesBallad => 86_000L,
            BardSong.ArmysPaeon => 120_000L,
            _ => 43_000L,
        };

        return nowMs + SongCutWeaveLeadMs + extraLeadMs >= expectedCutAt;
    }

    /// <summary>判断当前正在唱的战歌是否已到预定切歌点（支持自定义阶段战歌时长）。</summary>
    public bool IsSongCutDue(
        BardSong activeSong,
        long songRemainingMs,
        long nowMs,
        BardControl control,
        long extraLeadMs = 0)
    {
        if (!control.HasCustomSongDurations)
            return IsSongCutDue(activeSong, songRemainingMs, nowMs, extraLeadMs);

        if (activeSong == BardSong.None)
            return false;

        var targetDurationMs = activeSong switch
        {
            BardSong.WanderersMinuet => control.WanderersDurationMs,
            BardSong.MagesBallad => control.MagesDurationMs,
            BardSong.ArmysPaeon => control.ArmysDurationMs,
            _ => control.WanderersDurationMs,
        };
        var cutLead = Math.Max(0L, BardJobFacts.SongDurationMs - targetDurationMs);
        var effectiveLead = cutLead == 0 ? SongCutWeaveLeadMs : cutLead;
        return songRemainingMs <= effectiveLead + extraLeadMs;
    }

    /// <summary>记录一次规则匹配与提交结果（更新轨迹环及药水/切歌/爆发记忆）。</summary>
    public void RecordDecision(long sampledAtMs, ResolverLane lane, string? ruleId, in ResolverResult result)
    {
        if (ruleId is null)
            return;

        if (result.Outcome == ResolverOutcome.Execute)
        {
            var key = result.Intent.ActionKey;
            if (!TraceCapturePaused)
                Trace.Record(sampledAtMs, lane, ruleId, key);

            if (key == BardActions.PotionKey)
                _lastPotionSubmittedAtMs = sampledAtMs;
            else if (key == BardActions.Of(BardAction.IronJaws).Key)
                _lastIronJawsSubmittedAtMs = sampledAtMs;
            else if (key == BardActions.Of(BardAction.ApexArrow).Key)
                _lastApexSubmittedAtMs = sampledAtMs;
            else if (key == BardActions.Of(BardAction.WanderersMinuet).Key
                || key == BardActions.Of(BardAction.MagesBallad).Key
                || key == BardActions.Of(BardAction.ArmysPaeon).Key)
                _lastSongSubmittedAtMs = sampledAtMs;
            else if (key == BardActions.Of(BardAction.RagingStrikes).Key)
            {
                _hasOpenedBurstOnce = true;
                _lastBurstAnchorMs = sampledAtMs;
            }
        }
        else if (result.Outcome != ResolverOutcome.NoDecision && !TraceCapturePaused)
        {
            Trace.Record(sampledAtMs, lane, ruleId, default);
        }
    }

    private void UpdateCombatClock(ICombatFrame frame, long nowMs, ref bool resetOccurred)
    {
        var inCombat = frame.Encounter.InCombat == true;
        var isDead = frame.Player.IsDead == true;
        var song = frame.JobGauge?.Bard?.ActiveSong ?? BardSong.None;

        if (inCombat && !_inCombat)
        {
            _combatStartSampledAtMs = nowMs;
        }
        else if (!inCombat && _inCombat)
        {
            _combatStartSampledAtMs = NeverMs;
            ResetPullScopedState(song, songsOffCooldown: AreAllSongsOffCooldown(frame), isDead);
            resetOccurred = true;
        }
        else if (!inCombat && song == BardSong.None && AreAllSongsOffCooldown(frame) && HasDirtyPullState(isDead))
        {
            ResetPullScopedState(song, songsOffCooldown: true, isDead);
            resetOccurred = true;
        }

        _inCombat = inCombat;
    }

    private bool HasDirtyPullState(bool isDead) =>
        _recoveryBurstLockUntilMs != NeverMs
        || _lastNonEmptySong != BardSong.None
        || _observedSong != BardSong.None
        || _songCycleAnchorMs != NeverMs
        || _hasOpenedBurstOnce
        || _lastBurstAnchorMs != NeverMs
        || (_wasDead && !isDead);

    private void ResetPullScopedState(BardSong activeSong, bool songsOffCooldown, bool isDead)
    {
        _recoveryBurstLockUntilMs = NeverMs;
        _lastLiveBurstRemainingMs = 0;
        _diedTimelineMs = NeverMs;
        _hasOpenedBurstOnce = false;
        _lastBurstAnchorMs = NeverMs;
        _burstCadence.Reset();
        if (!isDead)
            _wasDead = false;

        if (activeSong == BardSong.None)
        {
            _observedSong = BardSong.None;
            _songCycleAnchorMs = NeverMs;
            if (songsOffCooldown)
                _lastNonEmptySong = BardSong.None;
        }
    }

    private static bool AreAllSongsOffCooldown(ICombatFrame frame) =>
        IsSongOffCooldown(frame, BardAction.WanderersMinuet)
        && IsSongOffCooldown(frame, BardAction.MagesBallad)
        && IsSongOffCooldown(frame, BardAction.ArmysPaeon);

    private static bool IsSongOffCooldown(ICombatFrame frame, BardAction songAction) =>
        FrameQuery.Action(frame, BardActions.Of(songAction).Key) is not
        {
            IsOffCooldown: false,
            CooldownRemainingMs: > 0
        };

    private void UpdateSongTracking(ICombatFrame frame, long nowMs)
    {
        var gauge = frame.JobGauge?.Bard;
        var song = gauge?.ActiveSong ?? BardSong.None;
        var remainingMs = Math.Max(0L, gauge?.SongRemainingMs ?? 0);

        _live = _live with
        {
            ActiveSong = song,
            SongRemainingMs = song == BardSong.None ? 0L : remainingMs,
            SoulVoice = gauge?.SoulVoice ?? 0,
            Repertoire = gauge?.Repertoire ?? 0,
            CodaCount = gauge is { } g ? g.CodaCount() : 0,
        };

        if (song != BardSong.None)
            _lastNonEmptySong = song;

        if (song != _observedSong)
        {
            if (song == BardSong.WanderersMinuet)
            {
                if (_songCycleAnchorMs == NeverMs || Math.Abs(nowMs - (_songCycleAnchorMs + BardJobFacts.SongCycleMs)) > ResyncThresholdMs)
                    _songCycleAnchorMs = nowMs - Math.Max(0, BardJobFacts.SongDurationMs - remainingMs);
                else
                    _songCycleAnchorMs += BardJobFacts.SongCycleMs;
            }
            else if (_songCycleAnchorMs == NeverMs && song != BardSong.None)
            {
                var baseOffset = song == BardSong.MagesBallad ? 43_000L : 86_000L;
                var elapsedInSong = Math.Max(0, BardJobFacts.SongDurationMs - remainingMs);
                _songCycleAnchorMs = nowMs - baseOffset - elapsedInSong;
            }

            _observedSong = song;
        }
        else if (song == BardSong.None && _songCycleAnchorMs != NeverMs && nowMs - _songCycleAnchorMs > BardJobFacts.SongCycleMs + ResyncThresholdMs)
        {
            _songCycleAnchorMs = NeverMs;
        }
    }

    private void UpdateBurstTracking(ICombatFrame frame, long nowMs)
    {
        var ragingMs = Math.Max(0L, FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, BardJobStatusIds.RagingStrikes) ?? 0);
        var bvMs = Math.Max(0L, FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, BardJobStatusIds.BattleVoice) ?? 0);
        var rfMs = Math.Max(0L, FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, BardJobStatusIds.RadiantFinale) ?? 0);

        var ragingState = FrameQuery.Action(frame, BardActions.Of(BardAction.RagingStrikes).Key);
        var ragingCooldownMs = ragingState is { Availability: Availability.Available, IsUnlocked: true, CooldownRemainingMs: { } cd }
            ? Math.Max(0L, cd)
            : 0L;

        _live = _live with
        {
            RagingRemainingMs = ragingMs,
            BattleVoiceRemainingMs = bvMs,
            RadiantFinaleRemainingMs = rfMs,
            RagingCooldownMs = ragingCooldownMs,
        };

        if (ragingMs > 0 || bvMs > 0 || rfMs > 0)
        {
            _hasOpenedBurstOnce = true;
            if (_lastBurstAnchorMs == NeverMs || nowMs - _lastBurstAnchorMs > 60_000)
                _lastBurstAnchorMs = nowMs;
        }

        _lastLiveBurstRemainingMs = Math.Max(ragingMs, Math.Max(bvMs, rfMs));
    }

    private void UpdateDeathAndRecovery(ICombatFrame frame, AcrTimelineView timeline, long nowMs, long timelineNowMs)
    {
        var isDead = frame.Player.IsDead == true;

        if (isDead && !_wasDead)
        {
            _wasDead = true;
            _deathCount++;
            _diedTimelineMs = timelineNowMs;
            _observedSong = BardSong.None;
            _songCycleAnchorMs = NeverMs;

            var burstWasActiveOrPartial = _lastLiveBurstRemainingMs > 0 || HasPartialBurstCooldown(frame);
            if (burstWasActiveOrPartial)
            {
                _recoveryBurstLockUntilMs = _lastBurstAnchorMs != NeverMs
                    ? _lastBurstAnchorMs + 115_000
                    : nowMs + 90_000;
            }
            else if (timeline.CurrentAllowedBurstEndMs(timelineNowMs) is { } winEnd && winEnd - timelineNowMs < 10_000)
            {
                _recoveryBurstLockUntilMs = nowMs + (winEnd - timelineNowMs);
            }

            return;
        }

        if (!isDead && _wasDead)
        {
            _wasDead = false;
            _resurrectionCount++;

            if (timeline.CurrentAllowedBurstEndMs(timelineNowMs) is { } winEnd && winEnd - timelineNowMs < 10_000)
            {
                var tailLockUntil = nowMs + (winEnd - timelineNowMs);
                if (_recoveryBurstLockUntilMs == NeverMs || tailLockUntil > _recoveryBurstLockUntilMs)
                    _recoveryBurstLockUntilMs = tailLockUntil;
            }
        }

        if (_recoveryBurstLockUntilMs != NeverMs)
        {
            if (nowMs >= _recoveryBurstLockUntilMs)
            {
                _recoveryBurstLockUntilMs = NeverMs;
                return;
            }

            if (timeline.HasBurstWindows
                && timeline.BurstAllowanceAt(timelineNowMs) == true
                && timeline.CurrentAllowedBurstEndMs(timelineNowMs) is { } currentEnd
                && currentEnd - timelineNowMs >= 10_000
                && !HasPartialBurstCooldown(frame))
            {
                _recoveryBurstLockUntilMs = NeverMs;
            }
        }
    }

    private static bool HasPartialBurstCooldown(ICombatFrame frame)
    {
        var rs = FrameQuery.Action(frame, BardActions.Of(BardAction.RagingStrikes).Key);
        var bv = FrameQuery.Action(frame, BardActions.Of(BardAction.BattleVoice).Key);
        var rf = FrameQuery.Action(frame, BardActions.Of(BardAction.RadiantFinale).Key);

        var rsOnLongCd = rs is { IsOffCooldown: false, CooldownRemainingMs: > 25_000 };
        var bvOnLongCd = bv is { IsOffCooldown: false, CooldownRemainingMs: > 25_000 };
        var rfOnLongCd = rf is { IsOffCooldown: false, CooldownRemainingMs: > 25_000 };

        var anyOnLongCd = rsOnLongCd || bvOnLongCd || rfOnLongCd;
        var anyReady = rs is { IsOffCooldown: true } || bv is { IsOffCooldown: true } || rf is { IsOffCooldown: true };
        return anyOnLongCd && anyReady;
    }
}
