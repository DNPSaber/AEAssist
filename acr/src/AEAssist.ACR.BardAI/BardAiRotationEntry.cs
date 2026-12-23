using AEAssist.ACR.BardAI.Core;
using AEAssist.ACR.BardAI.Rules;
using AEAssist.ACR.BardAI.Ui;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Bard;

namespace AEAssist.ACR.BardAI;

/// <summary>
/// 诗人循环组合入口：挂载动作目录、纯优先级 GCD/oGCD 解析器、参数化控制命令、
/// 六项实时命名事实、独立调试面板与宿主时间轴引用刷新。
/// </summary>
public sealed class BardAiRotationEntry
{
    /// <summary>稳定循环标识。</summary>
    public const string RotationId = "ai.bard";

    /// <summary>命名事实：当前战歌（<c>none</c> / <c>wm</c> / <c>mb</c> / <c>ap</c>）。</summary>
    public const string FactActiveSong = "bard.active_song";

    /// <summary>命名事实：当前战歌剩余毫秒。</summary>
    public const string FactSongRemainingMs = "bard.song_remaining_ms";

    /// <summary>命名事实：当前灵魂之声（0-100）。</summary>
    public const string FactSoulVoice = "bard.soul_voice";

    /// <summary>命名事实：当前诗心层数。</summary>
    public const string FactRepertoire = "bard.repertoire";

    /// <summary>命名事实：当前是否处于爆发增伤窗内。</summary>
    public const string FactInBurst = "bard.in_burst";

    /// <summary>命名事实：当前战歌尾音数（0-3）。</summary>
    public const string FactCodaCount = "bard.coda_count";

    private const string SongNone = "none";
    private const string SongWm = "wm";
    private const string SongMb = "mb";
    private const string SongAp = "ap";

    private readonly AcrTimelineView _timeline = new();
    private readonly BardRuntimeState _runtime = new();
    private BardControl? _control;
    private ICombatTimeline? _timelineSource;
    private IGameLogHost? _log;
    private bool _timelineStateLogged;

    private long _lastObservedSampledAtMs = long.MinValue;
    private ulong _lastObservedSessionId;
    private ulong _lastObservedTargetId;
    private bool _lastObservedBurstDisabled;
    private ReadOnlyMemory<EntitySnapshot> _lastEntities;
    private BardTargetInfo _cachedTargets;
    private BardSettingsSnapshot _settings = BardSettingsSnapshot.Default;

    /// <summary>以独立控制状态构造循环（测试与离线能力导出用）。</summary>
    public Rotation Create() => Create(new BardControl(), null);

    /// <summary>以共享控制状态与宿主门面构造循环。</summary>
    public Rotation Create(BardControl control, ICombatRoutineHostAbilities? host)
    {
        _control = control;
        _timelineSource = host?.Services.Get<ICombatTimeline>();
        _log = host?.Log;
        _timeline.Refresh(_timelineSource);
        LogInitialTimelineState();

        var commands = new BardAiCommands(control, host, _timeline, _runtime);
        var debugPanel = new BardDebugPanel(_runtime, control);
        var targeting = new BardTargeting(this, control);

        return Rotation.Create()
            .ActionCatalog(BardActions.Catalog)
            .Mitigation(BardAiCommands.SelectMitigation)
            .AoeTargeting(targeting.Select)
            .OnUpdate((frame, context) => PrepareFrame(frame, context, control))
            .Resolver(ResolverLane.Gcd, "priority", (frame, context) => ResolveGcd(frame, context, control))
            .Resolver(ResolverLane.Ogcd, "priority", (frame, context) => ResolveOgcd(frame, context, control))
            .Command(commands.SuppressBurst, BardAiCommands.SpecSuppressBurst)
            .Command(BardAiCommands.CommandSuppressBurst, commands.SuppressBurst, BardAiCommands.SpecSuppressBurst)
            .Command(commands.SuppressDot, BardAiCommands.SpecSuppressDot)
            .Command(BardAiCommands.CommandSuppressDot, commands.SuppressDot, BardAiCommands.SpecSuppressDot)
            .Command(commands.Troubadour, BardAiCommands.SpecTroubadour)
            .Command(commands.NaturesMinne, BardAiCommands.SpecNaturesMinne)
            .Command(commands.WardensPaean, BardAiCommands.SpecWardensPaean)
            .Command(commands.ArmsLength, BardAiCommands.SpecArmsLength)
            .Command(commands.Interrupt, BardAiCommands.SpecInterrupt)
            .Command(BardAiCommands.CommandTroubadour, commands.Troubadour, BardAiCommands.SpecTroubadour)
            .Command(BardAiCommands.CommandNaturesMinne, commands.NaturesMinne, BardAiCommands.SpecNaturesMinne)
            .Command(BardAiCommands.CommandWardensPaean, commands.WardensPaean, BardAiCommands.SpecWardensPaean)
            .Command(BardAiCommands.CommandArmsLength, commands.ArmsLength, BardAiCommands.SpecArmsLength)
            .Command(BardAiCommands.CommandInterrupt, commands.Interrupt, BardAiCommands.SpecInterrupt)
            .Command(BardAiCommands.CommandCutSong, commands.CutSong, BardAiCommands.SpecCutSong)
            .Command(BardAiCommands.CommandSetSongMode, commands.SetSongMode, BardAiCommands.SpecSetSongMode)
            .Command(BardAiCommands.CommandSetSongDurations, commands.SetSongDurations, BardAiCommands.SpecSetSongDurations)
            .Command(BardAiCommands.CommandHoldAction, commands.HoldAction, BardAiCommands.SpecHoldAction)
            .Command(BardAiCommands.CommandUseBuff, commands.UseBuff, BardAiCommands.SpecUseBuff)
            .Command(BardAiCommands.CommandSetBurstMode, commands.SetBurstMode, BardAiCommands.SpecSetBurstMode)
            .Command(BardAiCommands.CommandForceIronJaws, commands.ForceIronJaws, BardAiCommands.SpecForceIronJaws)
            .Command(BardAiCommands.CommandDumpApex, commands.DumpApex, BardAiCommands.SpecDumpApex)
            .Command(BardAiCommands.CommandPoolHeartbreak, commands.PoolHeartbreak, BardAiCommands.SpecPoolHeartbreak)
            .Command(BardAiCommands.CommandSetOpener, commands.SetOpener, BardAiCommands.SpecSetOpener)
            .Command(BardAiCommands.CommandSetDotMode, commands.SetDotMode, BardAiCommands.SpecSetDotMode)
            .Command(BardAiCommands.CommandHoldApex, commands.HoldApex, BardAiCommands.SpecHoldApex)
            .Command(BardAiCommands.CommandEmergencyCeasefire, commands.EmergencyCeasefire, BardAiCommands.SpecEmergencyCeasefire)
            .Command(BardAiCommands.CommandRestoreDefaults, commands.RestoreDefaults, BardAiCommands.SpecRestoreDefaults)
            .Command(BardAiCommands.CommandPotion, commands.Potion, BardAiCommands.SpecPotion)
            .Facts(
                new RotationFactDeclaration(FactActiveSong, RotationFactKind.Text)
                {
                    Summary = "Active song: none, wm, mb, or ap.",
                },
                new RotationFactDeclaration(FactSongRemainingMs, RotationFactKind.Int64)
                {
                    Summary = "Remaining active song duration in milliseconds.",
                },
                new RotationFactDeclaration(FactSoulVoice, RotationFactKind.Int64)
                {
                    Summary = "Current Soul Voice gauge (0-100).",
                },
                new RotationFactDeclaration(FactRepertoire, RotationFactKind.Int64)
                {
                    Summary = "Current Repertoire stacks.",
                },
                new RotationFactDeclaration(FactInBurst, RotationFactKind.Bool)
                {
                    Summary = "Whether Raging Strikes, Battle Voice, or Radiant Finale is active.",
                },
                new RotationFactDeclaration(FactCodaCount, RotationFactKind.Int64)
                {
                    Summary = "Current Coda count (0-3).",
                })
            .Ui(BardAiSettings.Ui)
            .StandalonePanels(debugPanel)
            .OnEnter(_ => ResetSession());
    }

    internal AcrTimelineView Timeline => _timeline;
    internal BardRuntimeState Runtime => _runtime;

    internal void ResetSession()
    {
        _runtime.Reset();
        _control?.ResetPull();
        _timeline.Reset();
        _timeline.Refresh(_timelineSource);
        _lastObservedSampledAtMs = long.MinValue;
        _lastObservedSessionId = 0;
        _lastObservedTargetId = 0;
        _lastObservedBurstDisabled = false;
        _lastEntities = default;
        _cachedTargets = default;
    }

    private readonly ref struct AdviceEvalState(BardAiRotationEntry entry, ICallbackContext? context, BardControl control)
    {
        public readonly BardAiRotationEntry Entry = entry;
        public readonly ICallbackContext? Context = context;
        public readonly BardControl Control = control;
    }

    private static readonly CandidateTargetEvaluator<AdviceEvalState> GcdAdviceEvaluator =
        static (ICombatFrame frame, in EntitySnapshot candidate, in AdviceEvalState state, out string? ruleId) =>
            state.Entry.EvaluateGcdForTarget(frame, state.Context, state.Control, in candidate, forecast: false, out ruleId);

    private static readonly CandidateTargetEvaluator<AdviceEvalState> OgcdAdviceEvaluator =
        static (ICombatFrame frame, in EntitySnapshot candidate, in AdviceEvalState state, out string? ruleId) =>
            state.Entry.EvaluateOgcdForTarget(frame, state.Context, state.Control, in candidate, forecast: false, out ruleId);

    private static readonly Func<ICombatFrame, EntitySnapshot, ActionCatalogKey, bool> AdviceCanAim =
        static (frame, candidate, key) => BardTargeting.CanAim(frame, in candidate, key);

    internal ResolverResult ResolveGcd(ICombatFrame frame, IResolverContext? context, BardControl control)
    {
        if (frame.Player.JobId == JobId.Bard)
            PrepareFrame(frame, context, control);

        if (!RoutineGuard.TryActiveLevel(frame, JobId.Bard, 1, 100, out var level))
            return ResolverResult.NoDecision;

        var adviceState = new AdviceEvalState(this, context, control);
        if (AoeTargetingHelper.TryResolveAdvice(
                frame,
                BardTargetAnalyzer.WeaponRangeYalms,
                in adviceState,
                GcdAdviceEvaluator,
                out var suggested,
                out var adviceRuleId,
                AdviceCanAim))
        {
            _runtime.RecordDecision(frame.Header.SampledAtMs, ResolverLane.Gcd, adviceRuleId, in suggested);
            return suggested;
        }

        var ctx = BuildContext(frame, context, control);
        ResolverResult result;
        string? ruleId;
        if (level < 100)
            result = BardLevelSyncGcdRules.Evaluate(in ctx, out ruleId);
        else
            result = BardGcdRules.Evaluate(in ctx, out ruleId);
        _runtime.RecordDecision(frame.Header.SampledAtMs, ResolverLane.Gcd, ruleId, in result);
        return result.Outcome == ResolverOutcome.Execute ? result : ResolverResult.NoDecision;
    }

    internal ResolverResult ResolveOgcd(ICombatFrame frame, IResolverContext? context, BardControl control)
    {
        if (frame.Player.JobId == JobId.Bard)
            PrepareFrame(frame, context, control);

        if (!RoutineGuard.TryActiveLevel(frame, JobId.Bard, 1, 100, out var level))
            return ResolverResult.NoDecision;

        var adviceState = new AdviceEvalState(this, context, control);
        if (AoeTargetingHelper.TryResolveAdvice(
                frame,
                BardTargetAnalyzer.WeaponRangeYalms,
                in adviceState,
                OgcdAdviceEvaluator,
                out var suggested,
                out var adviceRuleId,
                AdviceCanAim))
        {
            _runtime.RecordDecision(frame.Header.SampledAtMs, ResolverLane.Ogcd, adviceRuleId, in suggested);
            return suggested;
        }

        var ctx = BuildContext(frame, context, control);
        ResolverResult result;
        string? ruleId;
        if (level < 100)
            result = BardLevelSyncOgcdRules.Evaluate(in ctx, out ruleId);
        else
            result = BardOgcdRules.Evaluate(in ctx, out ruleId);
        _runtime.RecordDecision(frame.Header.SampledAtMs, ResolverLane.Ogcd, ruleId, in result);
        return result.Outcome == ResolverOutcome.Execute ? result : ResolverResult.NoDecision;
    }

    internal ResolverResult PreviewGcd(ICombatFrame frame, ICallbackContext? context, BardControl control, in EntitySnapshot candidate) =>
        EvaluateGcdForTarget(frame, context, control, in candidate, forecast: true, out _);

    internal ResolverResult PreviewOgcd(ICombatFrame frame, ICallbackContext? context, BardControl control, in EntitySnapshot candidate) =>
        EvaluateOgcdForTarget(frame, context, control, in candidate, forecast: true, out _);

    private ResolverResult EvaluateGcdForTarget(
        ICombatFrame frame,
        ICallbackContext? context,
        BardControl control,
        in EntitySnapshot candidate,
        bool forecast,
        out string? ruleId)
    {
        var targets = BardTargetAnalyzer.AnalyzeForTarget(frame, in candidate, _timeline, _runtime.GetTimelineNowMs(frame));
        var ctx = new BardContext(frame, context, control, _timeline, _runtime, targets, _settings, forecast);
        if (RoutineGuard.EffectiveLevel(frame) < 100)
            return BardLevelSyncGcdRules.Evaluate(in ctx, out ruleId);
        return BardGcdRules.Evaluate(in ctx, out ruleId);
    }

    private ResolverResult EvaluateOgcdForTarget(
        ICombatFrame frame,
        ICallbackContext? context,
        BardControl control,
        in EntitySnapshot candidate,
        bool forecast,
        out string? ruleId)
    {
        var targets = BardTargetAnalyzer.AnalyzeForTarget(frame, in candidate, _timeline, _runtime.GetTimelineNowMs(frame));
        var ctx = new BardContext(frame, context, control, _timeline, _runtime, targets, _settings, forecast);
        if (RoutineGuard.EffectiveLevel(frame) < 100)
            return BardLevelSyncOgcdRules.Evaluate(in ctx, out ruleId);
        return BardOgcdRules.Evaluate(in ctx, out ruleId);
    }

    private void PrepareFrame(ICombatFrame frame, ICallbackContext? context, BardControl control)
    {
        if (frame.Player.JobId != JobId.Bard)
            return;

        var sampledAtMs = frame.Header.SampledAtMs;
        var sessionId = frame.Header.RuntimeSessionId;
        var targetId = frame.CurrentTarget.ObjectId ?? 0UL;
        var burstDisabled = frame.BurstDisabled;
        if (_lastObservedSampledAtMs == sampledAtMs
            && _lastObservedSessionId == sessionId
            && _lastObservedTargetId == targetId
            && _lastObservedBurstDisabled == burstDisabled
            && _lastEntities.Equals(frame.Entities))
            return;

        _lastObservedSampledAtMs = sampledAtMs;
        _lastObservedSessionId = sessionId;
        _lastObservedTargetId = targetId;
        _lastObservedBurstDisabled = burstDisabled;
        _lastEntities = frame.Entities;
        if (_timelineSource is not null)
            _timeline.Refresh(_timelineSource);
        control.Advance(sampledAtMs);
        SyncSettings(context, control, frame.BurstDisabled);
        if (_runtime.ObserveFrame(frame, context?.ExecutionEpoch ?? 1, _timeline))
            control.ResetPull();
        control.ClearSongCutIfSatisfied(_runtime.ActiveSong);
        control.ClearForceIronJawsIfSubmitted(_runtime.LastIronJawsSubmittedAtMs);
        control.ClearApexDumpIfSubmitted(_runtime.LastApexSubmittedAtMs);
        if (_runtime.IsPotionOnHold(sampledAtMs)
            || (FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, BardJobStatusIds.Potion) ?? 0) > 0)
        {
            control.ClearPotionRequest();
        }
        _cachedTargets = BardTargetAnalyzer.Analyze(frame, _timeline, _runtime.GetTimelineNowMs(frame));
        _runtime.ObserveTargets(in _cachedTargets);

        if (context is ILifecycleContext lifecycle)
            PublishFacts(lifecycle);
    }

    private void PublishFacts(ILifecycleContext context)
    {
        var songText = _runtime.ActiveSong switch
        {
            BardSong.WanderersMinuet => SongWm,
            BardSong.MagesBallad => SongMb,
            BardSong.ArmysPaeon => SongAp,
            _ => SongNone,
        };
        context.SetFact(FactActiveSong, SettingValue.FromText(songText));
        context.SetFact(FactSongRemainingMs, SettingValue.FromInt64(_runtime.SongRemainingMs));
        context.SetFact(FactSoulVoice, SettingValue.FromInt64(_runtime.SoulVoice));
        context.SetFact(FactRepertoire, SettingValue.FromInt64(_runtime.Repertoire));
        context.SetFact(FactInBurst, SettingValue.FromBool(_runtime.InBurst));
        context.SetFact(FactCodaCount, SettingValue.FromInt64(_runtime.CodaCount));
    }

    private BardContext BuildContext(ICombatFrame frame, IResolverContext? context, BardControl control) =>
        new(
            frame,
            context,
            control,
            _timeline,
            _runtime,
            _cachedTargets,
            _settings);

    private void SyncSettings(ICallbackContext? context, BardControl control, bool frameBurstDisabled)
    {
        if (context is null)
            return;

        _settings = BardSettingsSnapshot.Read(context, in _settings, control.BannedActions, out var bannedMask);
        control.ApplySettings(frameBurstDisabled, in _settings, bannedMask);
    }

    private void LogInitialTimelineState()
    {
        if (_timelineStateLogged || _log is not { } log)
            return;

        _timelineStateLogged = true;
        if (_timelineSource is null)
        {
            log.Info("Bard AI: ICombatTimeline is not registered; running reactive pure-priority mode.");
            return;
        }

        var schedule = _timelineSource.Current;
        log.Info(schedule is null
            ? "Bard AI: no active timeline at rotation creation; will re-check each frame."
            : $"Bard AI: timeline active ({schedule.Segments.Count} windows, {schedule.Targets.Count} targets, length={schedule.LengthMs}ms).");
    }
}
