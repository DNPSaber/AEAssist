using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Bard;

namespace AEAssist.ACR.BardAI.Core;

/// <summary>
/// 诗人单帧栈上求值上下文（<c>readonly ref struct</c>）：仅承载轻量帧核、控制面、
/// 时间轴视图、运行态与目标分析快照，其余量谱、状态与爆发条件均按需通过 <c>readonly</c> 属性零堆分配计算。
/// </summary>
public readonly ref struct BardContext
{
    private static readonly uint[] BarrageFollowUpIds = [BardActionIds.RefulgentArrow, BardActionIds.Shadowbite];

    private readonly BardGauge _gauge;
    private readonly BardSettingsSnapshot _settings;

    /// <summary>构造当前帧轻量求值上下文。</summary>
    public BardContext(
        ICombatFrame frame,
        ICallbackContext? resolverContext,
        BardControl control,
        AcrTimelineView timeline,
        BardRuntimeState runtime,
        BardTargetInfo targets,
        BardSettingsSnapshot settings,
        bool forecast = false)
    {
        Frame = frame;
        ResolverContext = resolverContext;
        Control = control;
        Timeline = timeline;
        Runtime = runtime;
        Targets = targets;
        _settings = settings;
        _gauge = frame.JobGauge?.Bard ?? default;
        SampledAtMs = frame.Header.SampledAtMs;
        TimelineNowMs = runtime.GetTimelineNowMs(frame);
        Forecast = forecast;
    }

    public ICombatFrame Frame { get; }
    public ICallbackContext? ResolverContext { get; }
    public bool Forecast { get; }
    public BardControl Control { get; }
    public AcrTimelineView Timeline { get; }
    public BardRuntimeState Runtime { get; }
    public BardTargetInfo Targets { get; }

    public long SampledAtMs { get; }
    public long TimelineNowMs { get; }

    public BardSong ActiveSong => _gauge.ActiveSong;
    public long SongRemainingMs => _gauge.SongRemainingMs;
    public byte Repertoire => _gauge.Repertoire;
    public byte SoulVoice => _gauge.SoulVoice;
    public int CodaCount => _gauge.CodaCount();

    public long RagingRemainingMs => OwnedStatusMs(BardJobStatusIds.RagingStrikes);
    public long BattleVoiceRemainingMs => OwnedStatusMs(BardJobStatusIds.BattleVoice);
    public long RadiantFinaleRemainingMs => OwnedStatusMs(BardJobStatusIds.RadiantFinale);
    public long TeammateRaidBuffRemainingMs => Math.Max(
        Math.Max(0, RaidBuffQuery.ActiveRemainingMs(
            Frame,
            Targets.HasPrimary ? Targets.Primary.ObjectId : null,
            excludePlayerSource: true)),
        Frame.WorldHints is { IsAvailable: true, NextVulnerableInMs: 0, NextVulnerableEndInMs: > 0 and var vulnEnd }
            ? vulnEnd
            : 0L);
    public long AnyRaidBuffRemainingMs => Math.Max(Math.Max(BattleVoiceRemainingMs, RadiantFinaleRemainingMs), TeammateRaidBuffRemainingMs);
    public bool HasRaidBuffActive => AnyRaidBuffRemainingMs > 0;
    public bool HasPotionBuff => OwnedStatusMs(BardJobStatusIds.Potion) > 0;

    public long BlastArrowRemainingMs => OwnedStatusMs(BardJobStatusIds.BlastArrowReady);
    public long ResonantArrowRemainingMs => OwnedStatusMs(BardJobStatusIds.ResonantArrowReady);
    public long RadiantEncoreRemainingMs => OwnedStatusMs(BardJobStatusIds.RadiantEncoreReady);
    public byte RadiantEncoreStacks
    {
        get
        {
            var stacks = StatusQuery.OwnedStacks(Frame, Frame.Player.ObjectId, BardJobStatusIds.RadiantEncoreReady);
            return stacks > 0 ? (byte)stacks : (byte)(RadiantEncoreRemainingMs > 0 ? 1 : 0);
        }
    }
    public long BarrageRemainingMs => OwnedStatusMs(BardJobStatusIds.Barrage);
    public bool HasBarrage => BarrageRemainingMs > 0;
    public bool IsBarragePending =>
        !HasBarrage
        && PendingEffectQuery.IsTransitionPending(
            Frame,
            BardActions.Of(BardAction.Barrage).Key,
            1_500,
            BarrageFollowUpIds);
    public bool HasHawksEye => OwnedStatusMs(BardJobStatusIds.HawksEye) > 0;

    public bool BurstBlocked => Frame.BurstDisabled || Control.BurstBlocked;
    public bool DotBlocked => !_settings.DotEnabled || Control.DotBlocked;
    public bool SecondaryDotBlocked => !_settings.DotEnabled || Control.SecondaryDotBlocked;
    public bool AutoPotionEnabled => Frame.AutoPotionEnabled;
    public bool AutoMitigationEnabled => Frame.AutoMitigationEnabled;
    public bool AutoCleanseEnabled => _settings.AutoCleanseEnabled;
    public bool HoldApex => Control.HoldApex;
    public bool DungeonSaveBurst => !Frame.DungeonSaveBurstDisabled;
    public bool SaveBurstOnDyingTrash => Targets.HasPrimary
        && DungeonTrashQuery.IsDyingDungeonPackOrBoss(Frame, Targets.Primary, Targets.Pack, FightRemainingMs);
    public bool SkipDotOnLargeTrashPack => !Frame.AoeDisabled && Targets.Pack.IsDungeonTrash && DungeonSaveBurst && Targets.Pack.AliveCombatEnemies >= 4;
    public long IronJawsSafetyMs => _settings.IronJawsSafetyMs;
    public byte BurstStartGcd => Control.OpenerOverride ?? _settings.BurstStartGcd;
    public bool IsCompress1GActive =>
        Control.BurstMode == BardBurstMode.Compress1G
        || (BurstStartGcd == 1 && !Runtime.HasOpenedBurstOnce && TimelineNowMs < 15_000);
    public bool TimelineBurstAllowed => Timeline.BurstAllowanceAt(TimelineNowMs) is not false;

    public long FightRemainingMs => Timeline.FightRemainingMs(TimelineNowMs);

    public long NextDowntimeInMs
    {
        get
        {
            var timelineDowntime = Timeline.NextUntargetableStartMs(TimelineNowMs) is { } nextDowntime
                ? Math.Max(0L, nextDowntime - TimelineNowMs)
                : long.MaxValue;
            var ignoreCurrentUntargetable = Targets.HasPrimary
                && Timeline.IsUntargetableAt(TimelineNowMs)
                && !Timeline.IsActionLockedAt(TimelineNowMs);
            var hintDowntime = Frame.WorldHints is { IsAvailable: true, NextDowntimeInMs: >= 0 and var hintMs }
                ? (hintMs == 0 && ignoreCurrentUntargetable ? long.MaxValue : hintMs)
                : long.MaxValue;
            return Math.Min(timelineDowntime, hintDowntime);
        }
    }

    public bool BattleVoiceSettled => IsBurstBuffSettled(BattleVoiceRemainingMs, BardAction.BattleVoice);
    public bool RadiantFinaleSettled => CodaCount == 0 || IsBurstBuffSettled(RadiantFinaleRemainingMs, BardAction.RadiantFinale);
    public bool InFullBurst => RagingRemainingMs > 0 && BattleVoiceSettled && RadiantFinaleSettled;

    public bool BurstHeadPending
    {
        get
        {
            if (SaveBurstOnDyingTrash)
                return false;

            var ragingOpening = RagingRemainingMs >= 12_000
                || (!BurstBlocked && FrameQuery.RecentlyUsedAction(Frame, BardActions.Of(BardAction.RagingStrikes).Key, 1_500));
            if (ragingOpening && !(BattleVoiceSettled && RadiantFinaleSettled))
                return true;

            if (IsCompress1GActive)
            {
                var bvOpening = BattleVoiceRemainingMs >= 12_000
                    || (!BurstBlocked && FrameQuery.RecentlyUsedAction(Frame, BardActions.Of(BardAction.BattleVoice).Key, 1_500));
                var ragingSettled = IsBurstBuffSettled(RagingRemainingMs, BardAction.RagingStrikes);
                if (bvOpening && !(ragingSettled && RadiantFinaleSettled))
                    return true;
            }

            return false;
        }
    }

    public long TimeToNextBurstMs => ComputeTimeToNextBurstMs();

    public bool IsPrePull => Frame.ExecutionWindow.PrePullOpenMs is > 0;
    public long? PrePullOpenMs => Frame.ExecutionWindow.PrePullOpenMs;
    public bool CanSubmitGcd => Frame.ExecutionWindow.CanSubmitGcd;
    public bool CanSubmitOgcd => Frame.ExecutionWindow.CanSubmitOgcd;
    public bool CanSubmitIdleOgcd => Frame.ExecutionWindow.CanSubmitIdleOgcd;
    public long GcdDurationMs => Math.Max(BardJobFacts.GcdSlotMs, Frame.ExecutionWindow.GcdDurationMs ?? BardJobFacts.GcdSlotMs);
    public long OpenerRagingDelayMs => Control.BurstMode == BardBurstMode.Compress1G
        ? 0L
        : Math.Max(0L, (BurstStartGcd - 2) * GcdDurationMs);
    public BurstWindowSnapshot BurstClock => Runtime.ReadBurstWindow(
        Frame,
        Targets.HasPrimary ? Targets.Primary : (EntitySnapshot?)null,
        Timeline,
        TimelineNowMs,
        AnyRaidBuffRemainingMs);

    /// <summary>动作是否未被控制面屏蔽。</summary>
    public bool IsBlocked(BardAction action) =>
        Control.IsBlocked(action, SampledAtMs, Frame.BurstDisabled);

    /// <summary>动作在当前帧是否就绪、未受屏蔽且兼容原生目标回退。</summary>
    public bool IsReady(BardAction action, ulong? targetOverrideObjectId = null) =>
        IsReadyCore(action, targetOverrideObjectId, ignoreHold: false);

    /// <summary>动作在忽略命令层单技能暂缓时是否就绪（供显式命令如 <c>bard.cut_song</c> 使用）。</summary>
    public bool IsReadyIgnoringHold(BardAction action, ulong? targetOverrideObjectId = null) =>
        IsReadyCore(action, targetOverrideObjectId, ignoreHold: true);

    private bool IsReadyCore(BardAction action, ulong? targetOverrideObjectId, bool ignoreHold)
    {
        var blocked = ignoreHold
            ? Control.IsBlockedIgnoringHold(action, SampledAtMs, Frame.BurstDisabled)
            : IsBlocked(action);
        if (blocked)
            return false;

        ref readonly var entry = ref BardActions.EntryOf(action);
        if (entry.TargetCompatibility == ActionTargetCompatibility.Hostile)
        {
            var reachTargetId = targetOverrideObjectId ?? (Targets.HasPrimary ? Targets.Primary.ObjectId : 0UL);
            if (reachTargetId != 0 && !TargetQuery.IsReachableOrUnknown(Frame, entry.Key, reachTargetId))
                return false;
        }

        var state = FrameQuery.Action(Frame, entry.Key);
        var nativeTarget = targetOverrideObjectId is null ? Targets.NativeTargetObjectId : null;
        if (Forecast && entry.Kind == ActionKind.Gcd)
        {
            return ActionReadyQuery.TryReadyByResolved(
                    state,
                    in entry,
                    Math.Max(0L, Frame.ExecutionWindow.GcdRemainingMs ?? 0),
                    Frame.AoeDisabled,
                    out var forecastId,
                    nativeTarget)
                && forecastId == entry.CanonicalId;
        }

        var targetId = targetOverrideObjectId ?? (Targets.HasPrimary ? Targets.Primary.ObjectId : (ulong?)null);
        return ActionReadyQuery.TryReadyResolved(
                Frame,
                state,
                in entry,
                Frame.AoeDisabled,
                out var resolvedId,
                targetObjectId: targetId,
                ignoreGcdRetryDeferral: Forecast)
            && resolvedId == entry.CanonicalId
            && ActionReadyQuery.AcceptsNativeTarget(state, nativeTarget);
    }

    /// <summary>读取指定动作当前冷却剩余毫秒；未声明或未知时返回 <paramref name="fallback"/>。</summary>
    public long CooldownRemainingMs(BardAction action, long fallback = long.MaxValue) =>
        ReadCooldownMs(Frame, action, fallback);

    /// <summary>构造针对指定目标的 GCD 提交意图。</summary>
    public ResolverResult Gcd(BardAction action, ulong targetObjectId, bool prePull = false)
    {
        ref readonly var entry = ref BardActions.EntryOf(action);
        return IntentBuild.Gcd(entry.Key, ActionTarget.ForObjectId(targetObjectId), prePull);
    }

    /// <summary>构造针对自身或主目标的 oGCD 提交意图。</summary>
    public ResolverResult Ogcd(BardAction action, ActionTarget target)
    {
        ref readonly var entry = ref BardActions.EntryOf(action);
        return IntentBuild.Ogcd(entry.Key, target: target);
    }

    private long OwnedStatusMs(uint statusId) =>
        Math.Max(0, FrameQuery.OwnedStatusRemaining(Frame, Frame.Player.ObjectId, statusId) ?? 0);

    private bool IsBurstBuffSettled(long remainingMs, BardAction action) =>
        remainingMs > 0
        || IsBlocked(action)
        || (ReadCooldownMs(Frame, action) > 5_000
            && !FrameQuery.RecentlyUsedAction(Frame, BardActions.Of(action).Key, 1_500));

    private static long ReadCooldownMs(ICombatFrame frame, BardAction action, long fallback = long.MaxValue)
    {
        ref readonly var entry = ref BardActions.EntryOf(action);
        var state = FrameQuery.Action(frame, entry.Key);
        return state is { Availability: Availability.Available, IsUnlocked: true, CooldownRemainingMs: { } cd }
            ? Math.Max(0, cd)
            : fallback;
    }

    private long ComputeTimeToNextBurstMs()
    {
        if (BurstBlocked
            || SaveBurstOnDyingTrash
            || Runtime.IsBurstLockedForRecovery(SampledAtMs)
            || IsBlocked(BardAction.RagingStrikes))
        {
            return long.MaxValue;
        }

        if (RagingRemainingMs > 0)
            return 0L;

        var rsCooldownMs = ReadCooldownMs(Frame, BardAction.RagingStrikes);
        if (rsCooldownMs == long.MaxValue)
            return long.MaxValue;

        var timelineNowMs = TimelineNowMs;
        var waitMs = rsCooldownMs;
        if (!Timeline.HasBurstWindows || timelineNowMs < 15_000)
        {
            var burst = BurstClock;
            waitMs = Math.Max(waitMs, Runtime.RemainingOpenerDelayMs(Frame, OpenerRagingDelayMs, in burst));
        }

        if (Timeline.HasBurstWindows)
        {
            var currentWindowValid = TimelineBurstAllowed
                && (Timeline.CurrentAllowedBurstEndMs(timelineNowMs) is not { } winEnd || winEnd - timelineNowMs >= 8_000);
            if (!currentWindowValid)
            {
                if (Timeline.NextAllowedBurstStartMs(timelineNowMs) is { } nextWinStart)
                    waitMs = Math.Max(waitMs, nextWinStart - timelineNowMs);
                else
                    return long.MaxValue;
            }
        }

        var fightRemainingMs = FightRemainingMs;
        if (fightRemainingMs != long.MaxValue && fightRemainingMs <= waitMs + 4_000)
            return long.MaxValue;

        return waitMs;
    }
}
