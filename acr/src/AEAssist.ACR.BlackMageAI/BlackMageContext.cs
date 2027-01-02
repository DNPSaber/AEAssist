using System.Numerics;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.BlackMage.BlackMageActions;
using static AEAssist4.Jobs.BlackMage.BlackMageJobFacts;

namespace AEAssist.ACR.BlackMageAI;

/// <summary>
/// 黑魔法师单帧栈上求值上下文（<c>readonly ref struct</c>）：仅急切装载 O(1) 轻量帧核，
/// 其余状态、AoE 命中、小怪健康度、团辅与星灵移位判定按需惰性计算并复用 <see cref="BlackMagePolicy"/> 的单帧切片缓存。
/// </summary>
internal readonly ref struct BlackMageContext
{
    private const long ManafontEffectGraceMs = 1_500;
    private const int DungeonBossFinishHpPercent = 5;
    internal const float PlayerMoveSpeedYps = 6.0f;
    internal const float SlidecastWindowSec = 0.45f;

    private const ushort FlagAutoLeyLines = 1 << 0;
    private const ushort FlagAutoRetrace = 1 << 1;
    private const ushort FlagAutoManafont = 1 << 2;
    private const ushort FlagAutoTriplecast = 1 << 3;
    private const ushort FlagAutoSwiftcast = 1 << 4;
    private const ushort FlagAutoMobility = 1 << 5;
    private const ushort FlagSavePolyglot = 1 << 6;
    private const ushort FlagExperimentDoubleLeyLines = 1 << 7;
    private const ushort FlagSwiftcastIceEntry = 1 << 8;
    private const ushort DefaultSettingFlags =
        FlagAutoLeyLines | FlagAutoRetrace | FlagAutoManafont | FlagAutoTriplecast | FlagAutoSwiftcast | FlagAutoMobility;

    private readonly BlackMageGauge _gauge;
    private readonly EntitySnapshot _target;
    private readonly ushort _settingFlags;
    private readonly BlackMageDowntimeBudget _downtime;

    /// <summary>构造当前帧黑魔法师轻量求值上下文。</summary>
    public BlackMageContext(
        ICombatFrame frame,
        ICallbackContext? resolverContext,
        BlackMagePolicy policy,
        AcrTimelineView timeline,
        byte level,
        in BlackMageGauge gauge,
        GcdEvalMode evalMode,
        bool ignoreWorldMaxCastTime,
        bool isOgcd,
        EntitySnapshot? aimedAt,
        int? circleHits,
        in BlackMageTrackerSnapshot trackerSnapshot)
    {
        Frame = frame;
        ResolverContext = resolverContext;
        Policy = policy;
        Timeline = timeline;
        Level = level;
        _gauge = gauge;
        EvalMode = evalMode;
        IgnoreWorldMaxCastTime = ignoreWorldMaxCastTime;
        IsOgcd = isOgcd;
        AimedAt = aimedAt;
        CircleHitsInput = circleHits;
        TrackerSnapshot = trackerSnapshot;
        _settingFlags = ReadSettingFlags(resolverContext);

        InCombat = frame.Encounter.InCombat == true;
        IsProactiveAttack = frame.IsProactiveAttack;
        IsPrecombat = !InCombat && !IsProactiveAttack;

        var hasTarget = false;
        EntitySnapshot target = default;
        ulong? nativeTarget = null;
        var precombatEngaging = false;
        var precombatOgcdBlocked = false;
        var precombatGcdBlocked = false;

        if (isOgcd && !InCombat)
        {
            if (IsProactiveAttack)
            {
                precombatOgcdBlocked = true;
            }
            else if (!OpenerAndManualRecoveryPolicy.WaitingForPull(frame))
            {
                if (BlackMagePolicy.TryAttackTarget(frame, aimedAt, out target, out nativeTarget)
                    && target.InCombat == true)
                {
                    hasTarget = true;
                    precombatEngaging = true;
                }
                else
                {
                    target = default;
                    nativeTarget = null;
                    precombatOgcdBlocked = true;
                }
            }
        }
        else if (!isOgcd && IsPrecombat)
        {
            if (frame.ExecutionWindow.PullWindowOpen && frame.ExecutionWindow.PrePullOpenMs is not > 0)
            {
                hasTarget = BlackMagePolicy.TryAttackTarget(frame, aimedAt, out target, out nativeTarget);
                precombatGcdBlocked = false;
            }
            else if (OpenerAndManualRecoveryPolicy.WaitingForPull(frame))
            {
                precombatGcdBlocked = true;
            }
            else if (BlackMagePolicy.TryAttackTarget(frame, aimedAt, out target, out nativeTarget)
                && target.InCombat == true)
            {
                hasTarget = true;
                precombatEngaging = true;
            }
            else
            {
                target = default;
                nativeTarget = null;
                precombatGcdBlocked = true;
            }
        }
        else
        {
            hasTarget = BlackMagePolicy.TryAttackTarget(frame, aimedAt, out target, out nativeTarget);
        }

        HasTarget = hasTarget;
        _target = target;
        NativeTarget = nativeTarget;
        PrecombatEngaging = precombatEngaging;
        PrecombatOgcdBlocked = precombatOgcdBlocked;
        PrecombatGcdBlocked = precombatGcdBlocked;
        _downtime = BlackMageDowntimeBudget.Resolve(frame, timeline, TrackerSnapshot.TimelineNowMs(frame), hasTarget);
        TargetDistanceYalms = hasTarget
            && frame.Player.PositionYalms is { } playerPos
            && target.PositionYalms is { } targetPos
            ? Vector3.Distance(playerPos, targetPos)
            : float.NaN;
    }

    public ICombatFrame Frame { get; }
    public ICallbackContext? ResolverContext { get; }
    public BlackMagePolicy Policy { get; }
    public AcrTimelineView Timeline { get; }
    public byte Level { get; }
    public BlackMageGauge Gauge => _gauge;
    public GcdEvalMode EvalMode { get; }
    public bool IgnoreWorldMaxCastTime { get; }
    public bool IsOgcd { get; }
    public EntitySnapshot? AimedAt { get; }
    public int? CircleHitsInput { get; }
    public BlackMageTrackerSnapshot TrackerSnapshot { get; }

    public bool AutoLeyLinesEnabled => (_settingFlags & FlagAutoLeyLines) != 0;
    public bool AutoRetraceEnabled => (_settingFlags & FlagAutoRetrace) != 0;
    public bool AutoManafontEnabled => (_settingFlags & FlagAutoManafont) != 0;
    public bool AutoTriplecastEnabled => (_settingFlags & FlagAutoTriplecast) != 0;
    public bool AutoSwiftcastEnabled => (_settingFlags & FlagAutoSwiftcast) != 0;
    public bool AutoMobilityEnabled => (_settingFlags & FlagAutoMobility) != 0;
    public bool SavePolyglotEnabled => (_settingFlags & FlagSavePolyglot) != 0;
    public bool ExperimentDoubleLeyLinesEnabled => (_settingFlags & FlagExperimentDoubleLeyLines) != 0;
    public bool SwiftcastIceEntryEnabled => (_settingFlags & FlagSwiftcastIceEntry) != 0;

    internal static ushort ReadSettingFlags(ICallbackContext? context)
    {
        if (context is null)
            return DefaultSettingFlags;

        ushort flags = 0;
        if (BlackMagePolicy.ReadBoolSetting(context, BlackMageSettings.AutoLeyLines, fallback: true))
            flags |= FlagAutoLeyLines;
        if (BlackMagePolicy.ReadBoolSetting(context, BlackMageSettings.AutoRetrace, fallback: true))
            flags |= FlagAutoRetrace;
        if (BlackMagePolicy.ReadBoolSetting(context, BlackMageSettings.AutoManafont, fallback: true))
            flags |= FlagAutoManafont;
        if (BlackMagePolicy.ReadBoolSetting(context, BlackMageSettings.AutoTriplecast, fallback: true))
            flags |= FlagAutoTriplecast;
        if (BlackMagePolicy.ReadBoolSetting(context, BlackMageSettings.AutoSwiftcast, fallback: true))
            flags |= FlagAutoSwiftcast;
        if (BlackMagePolicy.ReadBoolSetting(context, BlackMageSettings.AutoMobility, fallback: true))
            flags |= FlagAutoMobility;
        if (BlackMagePolicy.ReadBoolSetting(context, BlackMageSettings.SavePolyglot, fallback: false))
            flags |= FlagSavePolyglot;
        if (BlackMagePolicy.ReadBoolSetting(context, BlackMageSettings.ExperimentDoubleLeyLines, fallback: false))
            flags |= FlagExperimentDoubleLeyLines;
        if (BlackMagePolicy.ReadBoolSetting(context, BlackMageSettings.SwiftcastIceEntry, fallback: false))
            flags |= FlagSwiftcastIceEntry;
        return flags;
    }

    public bool InCombat { get; }
    public bool IsProactiveAttack { get; }
    public bool IsPrecombat { get; }
    public bool PrecombatOgcdBlocked { get; }
    public bool PrecombatGcdBlocked { get; }
    public bool PrecombatEngaging { get; }

    public bool HasTarget { get; }
    public EntitySnapshot Target => _target;
    public ulong? NativeTarget { get; }
    public float TargetDistanceYalms { get; }

    public bool Forecast => EvalMode != GcdEvalMode.Execute;
    public bool IsForecastLosslessInstant => EvalMode == GcdEvalMode.ForecastLosslessInstant;
    public bool IsForecastWithTransposeLookahead =>
        EvalMode is GcdEvalMode.ForecastConstrained or GcdEvalMode.ForecastUnconstrained;
    public bool HasCombatTarget => HasTarget && !PrecombatGcdBlocked;

    public uint? Mp => Frame.Player.CurrentMp;
    public bool Moving => Frame.Player.IsMoving == true;
    public byte MaxPolyglot => MaxPolyglotForLevel(Level);
    public uint NextFireIVCost => Gauge.UmbralHearts > 0 ? FireIVMpCost : FireIVMpCost * 2;

    private byte PlayerBuffs => Policy.GetPlayerBuffMask(Frame);
    public bool SwiftcastActive => (PlayerBuffs & BlackMagePolicy.BuffSwiftcast) != 0;
    public bool TriplecastActive => (PlayerBuffs & BlackMagePolicy.BuffTriplecast) != 0;
    public byte TriplecastStacks => (byte)((PlayerBuffs & BlackMagePolicy.TriplecastStacksMask) >> BlackMagePolicy.TriplecastStacksShift);
    public byte ActiveInstantStacks => (byte)((SwiftcastActive ? 1 : 0) + TriplecastStacks);
    public bool InstantReady => BlackMagePolicy.HasUsableInstantForNextGcd(Frame, PlayerBuffs);
    public bool InstantReadyAfterWeave => BlackMagePolicy.HasUsableInstantForNextGcd(Frame, PlayerBuffs, minLeadMs: 700L);
    public bool LeyLinesActive => (PlayerBuffs & BlackMagePolicy.BuffLeyLines) != 0;
    public bool CircleOfPowerActive => (PlayerBuffs & BlackMagePolicy.BuffCircleOfPower) != 0;
    public bool HasLeyLinesHaste =>
        CircleOfPowerActive
        || (LeyLinesActive && !Frame.WorldHints.CasterMobility.IsAvailable && !Policy.HasObservedCircleOfPowerStatus);
    public bool Thunderhead => (PlayerBuffs & BlackMagePolicy.BuffThunderhead) != 0;
    public bool Firestarter => (PlayerBuffs & BlackMagePolicy.BuffFirestarter) != 0;
    public bool FirestarterPending => !Firestarter && TrackerSnapshot.IsFirestarterPending(Frame, in _gauge);

    public bool HardcastRepeatedlyCancelled => TrackerSnapshot.IsHardcastRepeatedlyCancelled(Frame);

    public bool CannotHardcast =>
        IsForecastLosslessInstant
        || HardcastRepeatedlyCancelled
        || (IgnoreWorldMaxCastTime
            ? (Moving || Frame.HoldCasts)
            : (Frame.WorldHints.CasterMobility.IsAvailable
                ? (Moving || Frame.HoldCasts || !FrameQuery.IsTurretCastAllowed(Frame))
                : FrameQuery.CannotHardcast(Frame)));

    public long? WorldMaxCastTimeMs => IgnoreWorldMaxCastTime ? null : ReadWorldMaxCastTimeMs(Frame);

    public long NowMs => TrackerSnapshot.TimelineNowMs(Frame);
    public long FightRemainingMs => Timeline.FightRemainingMs(Frame, NowMs);

    /// <summary>本帧唯一停手预算（时间轴与世界提示取较早、排除撤回/不同目标/不同阶段；未知为 long.MaxValue）。</summary>
    public BlackMageDowntimeBudget Downtime => _downtime;

    public bool UsingWorldDowntime => _downtime.UsingWorldDowntime;

    public long NextDowntimeInMs => _downtime.NextDowntimeInMs;

    public long? CastLimitMs
    {
        get
        {
            var castLimitMs = WorldMaxCastTimeMs;
            if (!PrecombatEngaging && _downtime.IsImminent(GcdDowntimeDumpMsBudget))
            {
                var downtimeLimitMs = _downtime.NextDowntimeInMs;
                castLimitMs = castLimitMs is { } limit ? Math.Min(limit, downtimeLimitMs) : downtimeLimitMs;
            }
            return castLimitMs;
        }
    }

    public int GcdMs
    {
        get
        {
            if (Frame.ExecutionWindow.GcdDurationMs is > 0 and var raw)
                return (int)Math.Clamp(raw, 1_500L, 3_000L);
            return HasLeyLinesHaste ? 2_125 : 2_500;
        }
    }

    public long FightEndDumpMs => Math.Max(10_000L, GcdMs * 5L);
    public long GcdDowntimeDumpMsBudget => Math.Max(4_000L, GcdMs * 2L);
    public long OgcdDowntimeDumpMsBudget => Math.Max(4_500L, GcdMs * 2L + 200L);
    public BlackMageMiniState MiniState => BlackMageMicroRollout.FromContext(in this);

    public bool CastConstrained => CannotHardcast || CastLimitMs is not null;
    public bool FightEnding => FightRemainingMs <= FightEndDumpMs;

    public bool GcdDowntimeImminent => _downtime.IsImminent(GcdDowntimeDumpMsBudget);

    public bool OgcdDowntimeImminent => _downtime.IsImminent(OgcdDowntimeDumpMsBudget);

    public bool TimelineBurstHold => Policy.IsTimelineBurstHeld(NowMs, FightRemainingMs);
    public bool SaveBurst => !Frame.DungeonSaveBurstDisabled;

    public int CircleHits => HasTarget ? Policy.GetCircleHits(Frame, in _target, CircleHitsInput) : 0;
    public bool Aoe => HasTarget && CircleHits >= 3 && Level >= BlizzardIILevel;
    public bool Cleave2 => HasTarget && CircleHits >= 2;
    public bool AoeOrCleave => Aoe || (Cleave2 && Level >= FlareStarLevel);

    public long MedicatedRemainingMs => FrameQuery.OwnedStatusRemaining(Frame, Frame.Player.ObjectId, BurstPotionGuard.MedicatedStatusId) ?? 0;
    public bool HasMedicated => MedicatedRemainingMs > 0;
    public long LeyLinesRemainingMs => LeyLinesActive ? (FrameQuery.OwnedStatusRemaining(Frame, Frame.Player.ObjectId, LeyLinesStatus) ?? 0) : 0;
    public long? AmplifierCd =>
        Level >= AmplifierLevel
        && FrameQuery.Action(Frame, Amplifier.Key) is { IsUnlocked: true, CooldownRemainingMs: { } cd }
            ? Math.Max(0L, cd)
            : null;
    public bool InOwnBurst => LeyLinesActive || FrameQuery.RecentlyUsedAction(Frame, Amplifier.Key, 20_000);
    public BurstWindowSnapshot BurstWindow => HasTarget
        ? Policy.ReadBurstWindow(Frame, in _target, NowMs, TrackerSnapshot.BurstCadence, InOwnBurst, AmplifierCd)
        : default;
    public long RaidBuffLeftMs => BurstWindow.RemainingMs;
    public bool InHighBuff => BurstWindow.InActiveBurst;
    public bool InBurstOpenPhase =>
        !BurstWindow.IsTimelineForbidden
        && (BurstWindow.InActiveBurst
            || BurstWindow.SinceBurstStartMs is >= 0 and <= 12_000
            || BurstWindow.ExpectedWithin(2_500)
            || (!BurstWindow.HasOpenedBurst && BurstWindow.SinceBurstStartMs is null && NowMs < 15_000));
    public bool IsFreshBurstOpen =>
        !BurstWindow.IsTimelineForbidden
        && ((BurstWindow.SinceBurstStartMs is >= 0 and <= 12_000
                && (BurstWindow.InActiveBurst || !Timeline.HasBurstWindows))
            || (!BurstWindow.HasOpenedBurst && BurstWindow.SinceBurstStartMs is null && NowMs < 15_000));
    public bool InPotionBurstWindow =>
        !BurstWindow.IsTimelineForbidden
        && (BurstWindow.InActiveBurst
            || BurstWindow.SinceBurstStartMs is >= 0 and <= 22_000
            || BurstWindow.ExpectedWithin(2_500)
            || (!BurstWindow.HasOpenedBurst && BurstWindow.SinceBurstStartMs is null && NowMs < 22_000));
    public bool DotBlacklisted => HasTarget && Timeline.IsDotBlacklisted(Target.DataId);

    public long TargetAliveMs
    {
        get
        {
            if (!HasTarget)
                return 0;
            var targetDespawnMs = Timeline.TargetDespawnMs(Target.DataId, NowMs);
            return Math.Min(
                FightRemainingMs,
                targetDespawnMs is { } despawn ? Math.Max(0, despawn - NowMs) : long.MaxValue);
        }
    }

    public long DotRemainingMs => HasTarget ? Policy.GetDotRemainingMs(Frame, Target.ObjectId) : 0;
    public ActionCatalogEntry? ThunderAction
    {
        get
        {
            if (!HasTarget)
                return null;
            if (CircleHits == 2
                && Level >= HighThunderLevel
                && Policy.GetMaxSingleTargetThunderRemainingInCircleMs(Frame, in _target) > 9_000)
                return HighThunder;
            return BlackMagePolicy.ThunderFor(Level, CircleHits);
        }
    }
    public ActionCatalogEntry? PolyglotAction => HasTarget ? BlackMagePolicy.PolyglotFor(Level, Cleave2, Frame.AoeDisabled) : null;

    public bool IsDungeonTrash => HasTarget && DungeonTrashQuery.IsDungeonTrash(Frame, Target);

    private BlackMagePackState PackState =>
        HasTarget
            ? Policy.GetDungeonPackState(Frame, in _target, IsDungeonTrash, SaveBurst)
            : new(0, 100, 100, true, false);

    public int AliveCombatEnemies => PackState.AliveCombatEnemies;
    public int PackAvgHpPercent => PackState.PackAvgHpPercent;
    public int TargetHpPercent => PackState.TargetHpPercent;
    public bool HasHealthyPack => PackState.HasHealthyPack;
    public bool PackDying => PackState.PackDying;

    public bool IsUntimedDungeonBossFinish =>
        HasTarget
        && DungeonTrashQuery.IsDyingDungeonBoss(Frame, in _target, FightRemainingMs, DungeonBossFinishHpPercent);

    public bool SkipDotForDyingTrash =>
        HasTarget
        && IsDungeonTrash
        && SaveBurst
        && (CircleHits >= 2 ? PackAvgHpPercent <= 30 : TargetHpPercent <= 25);

    public bool IceMpPending => TrackerSnapshot.IsIceMpPending(Frame, in _gauge);
    public bool IceHeartsPending => TrackerSnapshot.IsIceHeartsPending(Frame, in _gauge);
    public uint PendingIceMpGain => TrackerSnapshot.GetPendingIceMpGain(Frame, in _gauge);
    public uint? EffectiveIceMp => Mp is { } rawMp ? Math.Min(MaxMp, rawMp + PendingIceMpGain) : null;
    public bool ElementTransitionPending => TrackerSnapshot.IsElementTransitionPending(Frame, in _gauge);
    public bool TransposePending =>
        TrackerSnapshot.IsTransposeEffectPending(Frame, Level, in _gauge, IceMpPending, EffectiveIceMp)
        || (NeedsLowLevelAoeIceEntry
            && (PendingEffectQuery.IsActionOnDebounce(Frame, Transpose.Key, BlackMageTrackerSnapshot.TransposeEffectGraceMs)
                || PendingEffectQuery.IsSingleChargeCooldownRecentlyStarted(Frame, Transpose.Key, BlackMageTrackerSnapshot.TransposeEffectGraceMs)));
    public bool StarSpiritEntryActive => TrackerSnapshot.IsStarSpiritEntryActive(Frame);

    // Before Aspect Mastery III, Blizzard II only clears fire. A second cast needs MP.
    public bool NeedsLowLevelAoeIceEntry =>
        Level is >= FireIILevel and < BlizzardIIILevel && InCombat && Gauge.InAstralFire && Mp < BlizzardIIMpCost && Aoe;

    public bool CanTransposeIntoLowLevelAoeIce =>
        !ElementTransitionPending && !ShouldWaitForManafont && !PendingEffectQuery.WasActionRecentlyRejected(Frame, Transpose.Key);

    public bool HoldForLowLevelAoeTranspose
    {
        get
        {
            if (!NeedsLowLevelAoeIceEntry)
                return false;

            // Keep Blizzard II out of the spell queue until the next weave or idle slot opens.
            var window = Frame.ExecutionWindow;
            return TransposePending || (Ready(Transpose) && CanTransposeIntoLowLevelAoeIce
                && (window.CanSubmitOgcd || window.CanSubmitIdleOgcd
                    || window.GcdRemainingMs > 0 || window.AnimationLockRemainingMs > 0));
        }
    }

    public bool IceReadyToLeave =>
        Gauge.UmbralIceStacks >= ElementStackCap
        && (EffectiveIceMp >= 9_000 || IceMpPending)
        && (Level < BlizzardIVLevel
            || Gauge.UmbralHearts >= UmbralHeartCap
            || IceHeartsPending
            || (!AoeOrCleave && BlackMageMicroRollout.ShouldLeaveIceEarlyWithoutBlizzardIV(MiniState)));

    public bool AoeIceReadyToLeave =>
        AoeOrCleave && Level >= FlareStarLevel
            ? Gauge.InUmbralIce
                && (Gauge.UmbralHearts >= UmbralHeartCap || IceHeartsPending)
                && (EffectiveIceMp >= 2_500 || IceMpPending)
            : IceReadyToLeave;

    public bool ShouldAoETranspose =>
        HasTarget
        && Gauge.InUmbralIce
        && (AoeOrCleave ? AoeIceReadyToLeave : IceReadyToLeave)
        && ((Aoe && Level >= FlareLevel) || (Cleave2 && !Aoe && Level >= FlareStarLevel))
        && Level >= TransposeLevel
        && BlackMagePolicy.Ready(Frame, Transpose);

    // 边缘目标仅命中小怪自身时（CircleHits < 2），检测是否存在可达且能命中 >=2 敌对的中心目标，防止火末跌进 SingleFire 硬读冰封。
    private bool HasReachableMultiTargetPack
    {
        get
        {
            if (!HasTarget || Frame.AoeDisabled || Level < FlareStarLevel || CircleHits >= 2)
                return false;

            var entities = Frame.Entities.Span;
            var currentId = Target.ObjectId;
            for (var i = 0; i < entities.Length; i++)
            {
                ref readonly var entity = ref entities[i];
                if (!TargetQuery.CanBeHitByAoe(entity)
                    || (entity.InCombat != true && entity.ObjectId != currentId)
                    || entity.PositionYalms is null
                    || !TargetQuery.CanReach(Frame, Freeze.Key, entity, AttackRange))
                {
                    continue;
                }

                if (TargetQuery.CountHostileInCircle(entities, entity.PositionYalms, SplashRadius) >= 2)
                    return true;
            }

            return false;
        }
    }

    public bool ShouldAoETransposeToIce =>
        HasTarget
        && InCombat
        && !PrecombatEngaging
        && (AoeOrCleave || HasReachableMultiTargetPack)
        && Level >= FlareStarLevel
        && Gauge.InAstralFire
        && Mp < FlareMinMp
        && Gauge.AstralSoulStacks < AstralSoulCap
        && !ShouldWaitForManafont
        && !ElementTransitionPending
        && !TransposePending
        && Level >= TransposeLevel
        && !PendingEffectQuery.IsActionOnDebounce(Frame, Transpose.Key, BlackMageTrackerSnapshot.TransposeEffectGraceMs)
        && BlackMagePolicy.Ready(Frame, Transpose);

    public long ManafontCooldownMs
    {
        get
        {
            if (Level < ManafontLevel)
                return long.MaxValue;
            if (BlackMagePolicy.Ready(Frame, Manafont))
                return 0;
            return FrameQuery.Action(Frame, Manafont.Key) is { IsUnlocked: true, CooldownRemainingMs: { } cd }
                ? Math.Max(0L, cd)
                : long.MaxValue;
        }
    }

    public long TransposeCooldownMs
    {
        get
        {
            if (Level < TransposeLevel)
                return long.MaxValue;
            if (BlackMagePolicy.Ready(Frame, Transpose))
                return 0;
            return FrameQuery.Action(Frame, Transpose.Key) is { IsUnlocked: true, ResolvedId: { } resolvedId, CooldownRemainingMs: { } cd }
                && resolvedId == Transpose.CanonicalId
                ? Math.Max(0L, cd)
                : long.MaxValue;
        }
    }

    public bool ManafontAllowedByEncounter =>
        AutoManafontEnabled
        && Level >= ManafontLevel
        && NextDowntimeInMs > 10_000
        && FightRemainingMs > 10_000
        && !IsUntimedDungeonBossFinish
        && !(IsDungeonTrash && SaveBurst && PackDying);

    public bool CanUseManafontNow => CanUseManafont(forecast: false);

    public bool ShouldDeferBlizzardIIIForManafont =>
        !Forecast
        && Level >= FlareStarLevel
        && Frame.ExecutionWindow is { CanSubmitGcd: true, GcdRemainingMs: > 0 }
        && !CastConstrained
        && !AoeOrCleave
        && ManafontAllowedByEncounter
        && CanUseManafont(forecast: true);

    private bool CanUseManafont(bool forecast) =>
        AutoManafontEnabled
        && HasTarget
        && InCombat
        && !IsManafontEffectPending(Frame)
        && ComputeCanUseManafont(
            Frame,
            Level,
            in _gauge,
            Mp,
            NextDowntimeInMs,
            FightRemainingMs,
            IsDungeonTrash,
            SaveBurst,
            CircleHits,
            AliveCombatEnemies,
            PackAvgHpPercent,
            forecast);

    public bool ShouldWaitForManafont =>
        HasTarget
        && InCombat
        && Level >= ManafontLevel
        && Mp < DespairMinMp
        && (IsManafontEffectPending(Frame) || CanUseManafontNow);

    public bool ShouldBridgeShortManafontInFire =>
        HasTarget
        && InCombat
        && !PrecombatEngaging
        && !AoeOrCleave
        && Gauge.InAstralFire
        && Mp < DespairMinMp
        && (Level < FlareStarLevel || Gauge.AstralSoulStacks < AstralSoulCap)
        && ManafontAllowedByEncounter
        && !IsManafontEffectPending(Frame)
        && ManafontCooldownMs is > 0 and <= 3_700
        && ManafontCooldownMs <= GcdMs + 1_200L;

    public bool HasZeroClipManafontFiller
    {
        get
        {
            if (!HasTarget || !Gauge.InAstralFire || Mp >= DespairMinMp
                || (Level >= FlareStarLevel && Gauge.AstralSoulStacks >= AstralSoulCap)
                || AoeOrCleave)
                return false;

            if ((!Moving || Gauge.AstralFireStacks < ElementStackCap) && Firestarter && Level >= ParadoxLevel && CanUse(FireIII))
                return true;

            if (Gauge.PolyglotStacks > 0 && PolyglotAction is { } poly && CanCast(poly))
                return true;

            var thunderRefreshMs = Math.Max(2_500L, (long)(GcdMs * BlackMageTuning.Active.ThunderRefreshGcdMult));
            if (Thunderhead && !DotBlacklisted && !SkipDotForDyingTrash
                && DotRemainingMs <= thunderRefreshMs
                && ThunderAction is { } th && CanUse(th))
                return true;

            return false;
        }
    }

    public bool ShouldEnterBeforeManafontMiniIce
    {
        get
        {
            if (!HasTarget
                || !InCombat
                || PrecombatEngaging
                || AoeOrCleave
                || Level < ParadoxLevel
                || !ManafontAllowedByEncounter
                || !Gauge.InAstralFire
                || Gauge.AstralFireStacks < ElementStackCap
                || Mp >= DespairMinMp
                || Gauge.AstralSoulStacks >= AstralSoulCap
                || IsManafontEffectPending(Frame))
                return false;

            var mfCd = ManafontCooldownMs;
            if (mfCd <= GcdMs + 1_200L || mfCd > (long)Math.Round(4.5 * GcdMs))
                return false;

            if (BlackMageMicroRollout.IsEndgameSearchActive(MiniState))
                return false;

            var miniIceThunder = !DotBlacklisted && !SkipDotForDyingTrash && DotRemainingMs <= 10_000;
            var polyArrivalHorizonMs = Math.Min(mfCd, (1L + Gauge.PolyglotStacks + (miniIceThunder ? 1 : 0)) * GcdMs);
            var extraPoly = (Gauge.EnochianRemainingMs > 0 && Gauge.EnochianRemainingMs <= polyArrivalHorizonMs && Gauge.PolyglotStacks < MaxPolyglot ? 1 : 0)
                + (Level >= AmplifierLevel && Ready(Amplifier) && Gauge.PolyglotStacks < MaxPolyglot ? 1 : 0);
            var uiFillers = 1 + (miniIceThunder ? 1 : 0) + Gauge.PolyglotStacks + extraPoly;
            var afFillers = Firestarter ? 1 : 0;
            return uiFillers >= 2 && mfCd <= (long)(uiFillers + afFillers) * GcdMs + 1_200L;
        }
    }

    public bool InBeforeManafontMiniIce
    {
        get
        {
            if (!HasTarget
                || !InCombat
                || PrecombatEngaging
                || AoeOrCleave
                || Level < ParadoxLevel
                || !ManafontAllowedByEncounter
                || !Gauge.InUmbralIce
                || Gauge.UmbralIceStacks >= ElementStackCap
                || EffectiveIceMp >= DespairMinMp)
                return false;

            var mfCd = ManafontCooldownMs;
            if (mfCd > (long)Math.Round(4.5 * GcdMs))
                return false;

            return Gauge.IsParadoxActive
                || BlackMagePolicy.Ready(Frame, Transpose)
                || (TransposeCooldownMs <= GcdMs * 2L
                    && (Gauge.PolyglotStacks > 0
                        || (Thunderhead && !DotBlacklisted && !SkipDotForDyingTrash && DotRemainingMs <= 12_000)));
        }
    }

    public bool ShouldTransposeIceExitWithoutFirestarter =>
        HasTarget
        && InCombat
        && !PrecombatEngaging
        && !AoeOrCleave
        && Level >= ParadoxLevel
        && Level >= TransposeLevel
        && Gauge.InUmbralIce
        && Gauge.UmbralIceStacks >= ElementStackCap
        && Gauge.UmbralHearts >= UmbralHeartCap
        && EffectiveIceMp >= 9_000
        && !Firestarter
        && !Gauge.IsParadoxActive
        && !PendingEffectQuery.IsActionOnDebounce(Frame, Transpose.Key, BlackMageTrackerSnapshot.TransposeEffectGraceMs)
        && BlackMagePolicy.Ready(Frame, Transpose);

    public bool ShouldTransposeIceExitWithFirestarter
    {
        get
        {
            if (!HasTarget
                || !InCombat
                || PrecombatEngaging
                || AoeOrCleave
                || Level < FireIIILevel
                || Level < TransposeLevel
                || !Gauge.InUmbralIce
                || !(EffectiveIceMp >= 9_000 || IceMpPending)
                || (Level >= ParadoxLevel && Gauge.IsParadoxActive)
                || !Firestarter
                || PendingEffectQuery.IsActionOnDebounce(Frame, Transpose.Key, BlackMageTrackerSnapshot.TransposeEffectGraceMs)
                || !BlackMagePolicy.Ready(Frame, Transpose))
            {
                return false;
            }

            var mini = MiniState;
            var fullIceReady = Gauge.UmbralIceStacks >= ElementStackCap
                && (Level < BlizzardIVLevel
                    || Gauge.UmbralHearts >= UmbralHeartCap
                    || IceHeartsPending
                    || BlackMageMicroRollout.ShouldLeaveIceEarlyWithoutBlizzardIV(in mini));
            var incompleteIceReady = Gauge.UmbralIceStacks < ElementStackCap
                && BlackMageMicroRollout.ShouldTransposeIncompleteIceWithFirestarter(in mini);
            return fullIceReady || incompleteIceReady;
        }
    }

    public bool HasZeroClipFirestarterTransposeFiller
    {
        get
        {
            if (!ShouldTransposeIceExitWithFirestarter)
                return false;

            if (Thunderhead && !DotBlacklisted && !SkipDotForDyingTrash
                && DotRemainingMs <= 6_000
                && ThunderAction is { } th && CanUse(th))
                return true;

            var polyFloor = Math.Max(TrackerSnapshot.TurretLease.CachedPolyFloor, SavePolyglotEnabled ? 1 : 0);
            return Gauge.PolyglotStacks > Math.Max(0, polyFloor)
                && PolyglotAction is { } poly
                && CanCast(poly);
        }
    }

    public bool HasZeroClipCleaveTransposeFiller
    {
        get
        {
            if (!Cleave2 || Aoe || Level < FlareStarLevel || !Gauge.InUmbralIce || !IceReadyToLeave)
                return false;

            if (Gauge.PolyglotStacks > 0 && PolyglotAction is { } poly && CanCast(poly))
                return true;

            var thunderRefreshMs = Math.Max(2_500L, (long)(GcdMs * BlackMageTuning.Active.ThunderRefreshGcdMult));
            if (Thunderhead && !DotBlacklisted && !SkipDotForDyingTrash
                && DotRemainingMs <= thunderRefreshMs
                && ThunderAction is { } th && CanUse(th))
                return true;

            return Level >= ParadoxLevel && Gauge.IsParadoxActive && CanUse(Paradox);
        }
    }

    public bool CanEnterIceViaTranspose
    {
        get
        {
            var minRemainingForFullIceMs = (long)Math.Round((BlackMageTuning.Active.EndgameSearchMaxGcds + 2.0) * GcdMs);
            return HasTarget
                && InCombat
                && !PrecombatEngaging
                && (!AoeOrCleave || (Cleave2 && !Aoe && Level >= FlareStarLevel && InstantReady))
                && Level >= BlizzardIIILevel
                && Level >= TransposeLevel
                && Gauge.InAstralFire
                && Gauge.AstralFireStacks >= ElementStackCap
                && Mp < DespairMinMp
                && (Level < FlareStarLevel || Gauge.AstralSoulStacks < AstralSoulCap)
                && !ShouldWaitForManafont
                && !ShouldBridgeShortManafontInFire
                && !ShouldEnterBeforeManafontMiniIce
                && !IsUntimedDungeonBossFinish
                && !(IsDungeonTrash && SaveBurst && PackDying)
                && FightRemainingMs > minRemainingForFullIceMs
                && (!Downtime.IsKnown || NextDowntimeInMs > minRemainingForFullIceMs)
                && !BlackMageMicroRollout.IsEndgameSearchActive(MiniState)
                && !PendingEffectQuery.IsActionOnDebounce(Frame, Transpose.Key, BlackMageTrackerSnapshot.TransposeEffectGraceMs)
                && BlackMagePolicy.Ready(Frame, Transpose);
        }
    }

    public bool PreserveFireMp
    {
        get
        {
            if (!HasTarget || InstantReady || !Gauge.InAstralFire
                || GcdDowntimeImminent
                || BlackMageMicroRollout.ShouldUseInstantFinisherForWindowEnd(MiniState))
                return false;

            var mainFireSpell = AoeOrCleave
                ? (Level >= FlareLevel ? Flare : (Level >= FireIILevel ? FireII : Fire))
                : (Level >= FireIVLevel ? FireIV : Fire);
            var fireCastBlocked = CannotHardcast
                || (CastLimitMs is not null && !IsCastAllowed(
                    Frame, Level, mainFireSpell, cannotHardcast: false, InstantReady, Firestarter, Thunderhead, CastLimitMs));
            if (!fireCastBlocked)
                return false;

            // 满 6 层星极魂时耀星 0 耗蓝，无需为炽炎保蓝（若已无火悖论，允许移动期先打瞬发绝望再接耀星）。
            if (Level >= FlareStarLevel && Gauge.AstralSoulStacks >= AstralSoulCap
                && (!Gauge.IsParadoxActive || Mp < ParadoxAfMpCost))
                return false;

            return (Level >= FlareStarLevel && Mp >= NextFireIVCost)
                || (AoeOrCleave && Level >= FlareLevel && Mp >= FlareMinMp);
        }
    }

    public bool HasFireCastAhead
    {
        get
        {
            if (!HasTarget || !Gauge.InAstralFire)
                return false;

            var inEndOfFireTail = Level >= ParadoxLevel
                && Gauge.IsParadoxActive
                && Gauge.AstralSoulStacks == 0
                && Gauge.UmbralHearts == 0
                && Mp <= 3_200;

            return (Level >= FlareStarLevel && Gauge.AstralSoulStacks >= AstralSoulCap)
                || (AoeOrCleave && (Mp >= FlareMinMp || (Level < FlareLevel && Mp >= FireIIMpCost * 2)))
                || (!Frame.AoeDisabled && !AoeOrCleave && BlackMageMicroRollout.ShouldUseFlareToCompleteFlareStar(MiniState))
                || (!AoeOrCleave && !inEndOfFireTail && (
                    (Level >= FireIVLevel && Mp >= NextFireIVCost)
                    || (Level < FireIVLevel && Mp >= FireMpCost * 2)));
        }
    }

    public bool IsHoldingForOgcdTransition
    {
        get
        {
            if (Aoe)
            {
                if (HoldForLowLevelAoeTranspose)
                    return true;

                if (Gauge.InAstralFire
                    && ShouldWaitForManafont
                    && ((Level >= HighBlizzardIILevel && CanCast(HighBlizzardII))
                        || (Level < HighBlizzardIILevel && CanCast(BlizzardII))))
                    return true;

                if (Gauge.InUmbralIce
                    && (IceReadyToLeave || (!PrecombatEngaging && (FightEnding || GcdDowntimeImminent)) || TransposePending)
                    && (ShouldAoETranspose || TransposePending))
                    return true;
            }

            if (!Aoe || Level < FireIILevel)
            {
                if (Gauge.InAstralFire
                    && (TransposePending
                        || (ShouldWaitForManafont
                            && !HasZeroClipManafontFiller
                            && ((Level >= BlizzardIIILevel && CanCast(BlizzardIII))
                                || (Level < BlizzardIIILevel && CanCast(Blizzard))))
                        || (!PrecombatEngaging && BlackMageMicroRollout.ShouldWeaveEndgameTranspose(MiniState))))
                    return true;

                if (Gauge.InUmbralIce
                    && (TransposePending
                        || ShouldTransposeIceExitWithoutFirestarter
                        || (ShouldTransposeIceExitWithFirestarter
                            && (Frame.ExecutionWindow.CanSubmitOgcd || !HasZeroClipFirestarterTransposeFiller))
                        || ((IceReadyToLeave || (!PrecombatEngaging && (FightEnding || GcdDowntimeImminent)))
                            && Cleave2 && ShouldAoETranspose
                            && (Frame.ExecutionWindow.CanSubmitOgcd || !HasZeroClipCleaveTransposeFiller))
                        || (Level >= TransposeLevel
                            && Level < BlizzardIIILevel
                            && EffectiveIceMp >= 9_000
                            && BlackMagePolicy.Ready(Frame, Transpose))))
                    return true;
            }

            return false;
        }
    }

    /// <summary>判断技能在当前帧（或前瞻窗内）与原生目标准入下是否就绪。</summary>
    public bool CanUse(ActionCatalogEntry action) =>
        !DeferGcdRetry(action) && BlackMagePolicy.Ready(
            Frame,
            action,
            NativeTarget,
            Forecast,
            targetObjectId: HasTarget ? _target.ObjectId : null);

    // 同一招可对别的敌人使用；前瞻仍读取真实就绪状态。
    private bool DeferGcdRetry(ActionCatalogEntry action) =>
        !Forecast && HasTarget && action.Kind == ActionKind.Gcd
        && action.TargetCompatibility == ActionTargetCompatibility.Hostile
        && Frame.IsGcdRetryDeferred(action.Key, _target.ObjectId);

    /// <summary>判断不带原生目标过滤的自释放技能是否就绪。</summary>
    public bool CanUseSelf(ActionCatalogEntry action) =>
        BlackMagePolicy.Ready(Frame, action, null, Forecast);

    /// <summary>判断法术是否就绪且满足瞬发、禁读条与世界最大读条时间约束。</summary>
    public bool CanCast(ActionCatalogEntry spell) =>
        (CanUse(spell) || CanUseUniquePolyglotSpender(spell)) && IsCastAllowed(
            Frame,
            Level,
            spell,
            CannotHardcast,
            InstantReady,
            Firestarter,
            Thunderhead,
            CastLimitMs,
            IsForecastLosslessInstant);

    private bool CanUseUniquePolyglotSpender(ActionCatalogEntry spell) =>
        Frame.AoeDisabled
        && spell.Key == Foul.Key
        && Level >= FoulLevel
        && Level < XenoglossyLevel
        && !DeferGcdRetry(spell)
        && BlackMagePolicy.Ready(
            Frame,
            spell,
            NativeTarget,
            Forecast,
            ignoreAoeDisabled: true,
            targetObjectId: HasTarget ? _target.ObjectId : null);

    /// <summary>判断指定技能是否就绪（不考虑前瞻窗，并按玩家控制开关过滤自动触发）。</summary>
    public bool Ready(ActionCatalogEntry action)
    {
        if ((action == Triplecast && !AutoTriplecastEnabled)
            || (action == Swiftcast && !AutoSwiftcastEnabled)
            || (action == Manafont && !AutoManafontEnabled))
        {
            return false;
        }

        return BlackMagePolicy.Ready(Frame, action);
    }

    /// <summary>判断指定对敌技能在原生目标过滤下是否就绪（不考虑前瞻窗）。</summary>
    public bool ReadyOnTarget(ActionCatalogEntry action, bool forecast = false) =>
        BlackMagePolicy.Ready(Frame, action, NativeTarget, forecast);

    /// <summary>判断法术是否满足读条时间与移动/瞬发限制（在无损瞬发前瞻与轻量单测 CastTimeMs 为空时兼容固有瞬发技能）。</summary>
    internal static bool IsCastAllowed(
        ICombatFrame frame,
        byte level,
        ActionCatalogEntry spell,
        bool cannotHardcast,
        bool instantReady,
        bool firestarter,
        bool thunderhead,
        long? castLimitMs,
        bool isForecastLosslessInstant = false)
    {
        if (instantReady || (spell == FireIII && firestarter))
            return true;

        var castTimeMs = FrameQuery.Action(frame, spell.Key)?.CastTimeMs;
        if (isForecastLosslessInstant)
            return IsKnownInstantSpell(spell, level, thunderhead, firestarter) && castTimeMs is not > 0;

        if (castTimeMs is 0 || (castTimeMs is null && IsKnownInstantSpell(spell, level, thunderhead, firestarter)))
            return true;

        if (cannotHardcast)
            return false;

        return castLimitMs is not { } limit || castTimeMs is not > 0 || castTimeMs <= limit;
    }

    /// <summary>计算候选法术在当前 GCD 下零成本可移动时长（秒）：瞬发为整段 GCD，读条为 0.45s 滑步 + 读条后间隙。</summary>
    internal static float ComputeFreeMoveSec(long castTimeMs, int gcdMs)
    {
        var gcdSec = Math.Max(1.5f, gcdMs * 0.001f);
        if (castTimeMs <= 0)
            return gcdSec;

        var castSec = castTimeMs * 0.001f;
        var postCastGapSec = Math.Max(0f, gcdSec - castSec);
        return Math.Min(gcdSec, SlidecastWindowSec + postCastGapSec);
    }

    /// <summary>计算候选法术在当前 GCD 下零成本可移动距离（yalms）。</summary>
    internal static float ComputeFreeMoveYalms(long castTimeMs, int gcdMs, float moveSpeedYps = PlayerMoveSpeedYps) =>
        ComputeFreeMoveSec(castTimeMs, gcdMs) * moveSpeedYps;

    /// <summary>判断候选法术在当前 GCD 下是否存在可容纳单次能力技的半读条间隙（>= 700ms）。</summary>
    internal static bool HasHalfCastWeaveGap(long castTimeMs, int gcdMs) =>
        castTimeMs > 0 && Math.Max(0L, gcdMs - castTimeMs) >= 700L;

    /// <summary>解析候选法术在当前元素与瞬发状态下的有效读条毫秒数（计入 AF3 冰三 / UI3 火三 1750ms 半读条）。</summary>
    internal static long ResolveEffectiveCastTimeMs(
        ICombatFrame frame,
        byte level,
        in BlackMageGauge gauge,
        ActionCatalogEntry spell,
        bool instantReady,
        bool firestarter,
        bool thunderhead)
    {
        if (instantReady || IsKnownInstantSpell(spell, level, thunderhead, firestarter))
            return 0;

        var baseCastMs = FrameQuery.Action(frame, spell.Key)?.CastTimeMs ?? 0;
        if (baseCastMs <= 0)
            return 0;

        var isHalfCast = (spell == BlizzardIII && gauge.InAstralFire && gauge.AstralFireStacks >= ElementStackCap)
            || (spell == FireIII && gauge.InUmbralIce && gauge.UmbralIceStacks >= ElementStackCap);
        return isHalfCast ? Math.Min(baseCastMs, (baseCastMs + 1) / 2) : baseCastMs;
    }

    /// <summary>计算当前上下文下候选法术的零成本可移动时长（秒）。</summary>
    internal float FreeMoveSec(ActionCatalogEntry spell)
    {
        var castMs = ResolveEffectiveCastTimeMs(Frame, Level, in _gauge, spell, InstantReady, Firestarter, Thunderhead);
        return ComputeFreeMoveSec(castMs, GcdMs);
    }

    /// <summary>判断给定非紧急位移需求是否可被候选法术的滑步 + 读条后间隙零成本覆盖。</summary>
    internal bool CanCoverNonUrgentMoveWithSlidecast(ActionCatalogEntry spell)
    {
        var mob = Frame.WorldHints.CasterMobility;
        if (!mob.IsAvailable || mob.Regime == CasterMovementRegime.EmergencyBreak)
            return false;

        if (mob.RequiredMoveDistanceYalms <= 0f && mob.RequiredMoveDurationMs <= 0)
            return true;

        var castMs = ResolveEffectiveCastTimeMs(Frame, Level, in _gauge, spell, InstantReady, Firestarter, Thunderhead);
        var freeSec = ComputeFreeMoveSec(castMs, GcdMs);
        var requiredSec = mob.RequiredMoveDurationMs > 0
            ? mob.RequiredMoveDurationMs * 0.001f
            : 0f;
        if (mob.RequiredMoveDistanceYalms > 0f)
            requiredSec = Math.Max(requiredSec, mob.RequiredMoveDistanceYalms / PlayerMoveSpeedYps);

        return requiredSec <= freeSec;
    }

    /// <summary>判断在当前等级与触发状态下的真实固有无损瞬发技能。</summary>
    internal static bool IsKnownInstantSpell(
        ActionCatalogEntry spell,
        byte level,
        bool thunderhead,
        bool firestarter) =>
        spell == Paradox
        || spell == UmbralSoul
        || spell == Xenoglossy
        || (spell == Foul && level >= XenoglossyLevel)
        || (spell == Despair && level >= FlareStarLevel)
        || (firestarter && spell == FireIII)
        || (thunderhead && IsThunderSpell(spell));

    private static bool IsThunderSpell(ActionCatalogEntry spell) =>
        spell == Thunder
        || spell == ThunderII
        || spell == ThunderIII
        || spell == ThunderIV
        || spell == HighThunder
        || spell == HighThunderII;

    internal static long? ReadWorldMaxCastTimeMs(ICombatFrame frame) =>
        frame.WorldHints is { IsAvailable: true, MaxCastTimeMs: { } maxCastTimeMs }
            ? Math.Max(0L, maxCastTimeMs)
            : null;

    private static bool IsManafontEffectPending(ICombatFrame frame) =>
        FrameQuery.Action(frame, Manafont.Key) is { CooldownDurationMs: > 0, CooldownRemainingMs: > 0 } mf
        && mf.CooldownDurationMs - mf.CooldownRemainingMs <= ManafontEffectGraceMs;

    private static bool ComputeCanUseManafont(
        ICombatFrame frame,
        byte level,
        in BlackMageGauge gauge,
        uint? mp,
        long nextDowntimeInMs,
        long fightRemainingMs,
        bool isDungeonTrash,
        bool saveBurst,
        int hits,
        int aliveCombatEnemies,
        int packAvgHpPercent,
        bool forecast)
    {
        var manafontDowntime = nextDowntimeInMs is >= 0 and <= 5_000;
        var trashHold = isDungeonTrash && saveBurst
            && !(hits >= 3 && packAvgHpPercent >= 40 || aliveCombatEnemies >= 2 && packAvgHpPercent >= 50);
        return level >= ManafontLevel
            && gauge.InAstralFire
            && mp < DespairMinMp
            && (level < FlareStarLevel || gauge.AstralSoulStacks < AstralSoulCap)
            && !manafontDowntime
            && fightRemainingMs > 1_000
            && !trashHold
            && BlackMagePolicy.Ready(frame, Manafont, forecast: forecast);
    }
}
