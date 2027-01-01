using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Log;

namespace AEAssist4.CombatRoutine;

// 维护单个宿主实例的战斗生命周期、计数统计与采样状态。
internal sealed partial class CombatRoutineTelemetry(
    ICombatRoutineService host,
    CombatActionServices api,
    CombatFrameInputs inputs,
    Configuration configuration,
    CombatScheduler execution,
    CombatFramePublisher frames,
    TimelineSessionCoordinator? timeline)
{
    private ICombatFrameSnapshotSource Source => inputs.Source;
    private Framework.MemApi.IMemApiData? Data => api.Data;
    private PartyPosition CurrentPartyPosition => host.PartyPosition;
    private string? _rotationKey;
    private string? _rotationName;

    internal void ObserveProcessFrame() => _processFrameCount++;

    internal void OnWipe()
    {
        if (CombatLog.IsActive)
            _wipeObserved = true;
    }

    // ── 调试日志的限流门控 ──────────────────────────────────────────────
    // 全部为实例字段，避免测试与 Simulator 多实例并发时静态状态串扰（仅框架线程访问）。
    // 跳帧检测每帧都要差分，心跳则按自己的节奏差分，所以两份基线各留一份。
    private FramePublishDiagnostics _lastPublishDiagnostics;
    private FramePublishDiagnostics _heartbeatDiagnostics;
    // 量谱那两路（丢分区 / 离谱读数）各留一份基线：它们不是跳帧，与上面那份分开差分。
    private FramePublishDiagnostics _lastGaugeDiagnostics;
    private long _observedAttempts;
    private long _processFrameCount;
    private long _observedProcessFrames;
    private int _consecutiveSkips;
    private LogPeriodicGate _heartbeatGate;
    private LogPeriodicGate _combatHeartbeatGate;
    private LogChangeGate _skipGate;
    private LogPeriodicGate _skipRateGate;
    // 量谱那两路各一对（最低间隔 + 变化门控）。丢帧那路的键是枚举的底层整数；越界那路的键是
    // **字段名**（`GaugeAnomaly` 已经是字符串，不额外分配）——按名字比较，两个不同字段的哈希碰撞
    // 才不会互相压掉一条警告。
    private LogChangeGate _gaugeDropGate;
    private LogPeriodicGate _gaugeDropRateGate;
    private LogKeyChangeGate _gaugeAnomalyGate;
    private LogPeriodicGate _gaugeAnomalyRateGate;
    private LogChangeGate _pipelineFaultGate;
    private LogPeriodicGate _pipelineFaultRateGate;
    // ── 战斗日志会话状态 ────────────────────────────────────────────────
    private bool _wipeObserved;
    private bool _fightEnteredCombat;
    private bool _suppressPullWindowForCombatLog;
    private (ulong RuntimeSessionId, uint TerritoryId, JobId? JobId)? _combatLogScope;
    private string? _loggedTimelineName;
    private bool _lastCountdownPresent;
    private long? _lastLoggedCountdownBucket;
    private EventLossKind _lastEventLossKind = EventLossKind.Complete;
    private long _lastEventLossLoggedMs = long.MinValue;
    private byte? _lastObservedWeatherId;
    private const int MaxTrackedStatusExtraParams = 256;
    private const int MaxActorSnapshotCount = 48;
    private const int MaxUntargetableMechanicActorCount = 16;
    private const float UntargetableMechanicActorMaxRangeSq = 60f * 60f;
    private const int ActorSnapshotPeriodMs = 500;

    private readonly HashSet<uint> _seenTargetDataIds = new(16);
    private readonly HashSet<ulong> _seenPartyObjectIds = new(8);
    private readonly Dictionary<(ulong TargetId, uint StatusId), ushort> _trackedStatusExtraParams = new(32);
    private readonly List<(ulong TargetId, uint StatusId)> _staleStatusKeysScratch = new(16);
    private readonly HashSet<(ulong TargetId, uint StatusId)> _sameFrameStatusAppliedKeys = new(8);
    private LogPeriodicGate _actorSnapshotGate;

    internal void ObserveCombatLogStartAndScope(in CombatFrame frame)
    {
        if (CombatLog.Current is not { } session)
            return;

        var scope = (frame.Header.RuntimeSessionId, frame.Header.TerritoryId, frame.Player.JobId);
        if (_combatLogScope is { } prevScope && prevScope != scope && session.IsFightActive)
            EndActiveFight(CombatEndReason.ScopeChanged);
        _combatLogScope = scope;

        var sampledAtMs = frame.Header.SampledAtMs;
        var pullWindowOpen = execution.IsPullWindowOpen(sampledAtMs);
        if (!pullWindowOpen || frame.Encounter.CountdownRemainingMs is >= 0)
            _suppressPullWindowForCombatLog = false;
        var combatRelevant = IsCombatLogStartRelevant(in frame, pullWindowOpen);
        var frameSeq = frames.Diagnostics.PublishedFrames + 1;
        var phaseState = timeline?.CurrentPhaseState ?? default;

        if (!session.IsFightActive)
        {
            if (!combatRelevant)
                return;

            var trigger = frame.Encounter.InCombat == true
                ? CombatStartTrigger.InCombat
                : frame.Encounter.CountdownRemainingMs is >= 0
                    ? CombatStartTrigger.Countdown
                    : CombatStartTrigger.PullWindow;

            var (encounterTimeline, jobTimeline) = ResolveTimelineNames();
            var rawDuty = api.Duty?.DutyName();
            var dutyName = string.IsNullOrWhiteSpace(rawDuty) ? null : rawDuty;
            var jobIdEnum = frame.Player.JobId;
            var jobIdText = jobIdEnum?.ToString() ?? "Unknown";
            var jobCode = ResolveJobCode(jobIdEnum);

            _wipeObserved = false;
            _fightEnteredCombat = frame.Encounter.InCombat == true;
            _suppressPullWindowForCombatLog = false;
            _loggedTimelineName = timeline?.ActiveTimelineName;
            _lastCountdownPresent = false;
            _lastLoggedCountdownBucket = null;
            _lastEventLossKind = EventLossKind.Complete;
            _lastEventLossLoggedMs = long.MinValue;
            _lastObservedWeatherId = frame.Encounter.WeatherId is > 0 and var initialWeather ? initialWeather : null;
            _seenTargetDataIds.Clear();
            _seenPartyObjectIds.Clear();
            _trackedStatusExtraParams.Clear();
            _staleStatusKeysScratch.Clear();
            _sameFrameStatusAppliedKeys.Clear();
            _actorSnapshotGate.Reset();
            _combatHeartbeatGate.Reset();

            var startInfo = new CombatLogStartInfo(
                TerritoryId: frame.Header.TerritoryId,
                ContentId: frame.Encounter.ContentId,
                DutyName: dutyName,
                JobId: jobIdText,
                JobCode: jobCode,
                RotationKey: _rotationKey,
                RotationName: _rotationName,
                RuntimeSessionId: unchecked((long)frame.Header.RuntimeSessionId),
                Trigger: trigger,
                EncounterTimeline: encounterTimeline,
                JobTimeline: jobTimeline,
                VerboseLog: configuration.CombatRoutine.VerboseLog,
                CoreVersion: null,
                StartedAtMonoMs: sampledAtMs,
                CombatElapsedMs: frame.Encounter.CombatElapsedMs,
                CountdownRemainingMs: frame.Encounter.CountdownRemainingMs,
                FrameSeq: frameSeq,
                PhaseId: phaseState.PhaseId,
                PhaseElapsedMs: phaseState.PhaseElapsedMs,
                AoeEnabled: host.IsAoeEnabled,
                BurstEnabled: host.IsBurstEnabled,
                AutoMitigationEnabled: host.IsAutoMitigationEnabled,
                AutoInterruptEnabled: host.IsAutoInterruptEnabled,
                ProactiveAttackEnabled: host.IsProactiveAttackEnabled,
                DutyMode: host.DutyMode.ToString(),
                PartyPosition: host.PartyPosition != PartyPosition.None ? host.PartyPosition.ToShortCode() : null,
                WeatherId: frame.Encounter.WeatherId);
            session.BeginFight(in startInfo);
            return;
        }

        if (frame.Encounter.InCombat == true)
            _fightEnteredCombat = true;
    }

    internal void UpdateCombatLogTimelineAndPhase(in CombatFrame frame)
    {
        if (CombatLog.Current is not { IsFightActive: true } session)
            return;

        var phaseState = timeline?.CurrentPhaseState ?? default;
        var frameSeq = frames.Diagnostics.PublishedFrames + 1;
        session.UpdateContext(
            frame.Header.SampledAtMs,
            frame.Encounter.CombatElapsedMs,
            frame.Encounter.CountdownRemainingMs,
            frameSeq,
            phaseState.PhaseId,
            phaseState.PhaseElapsedMs,
            frame.Encounter.InCombat == true);

        var activeName = timeline?.ActiveTimelineName;
        if (!string.Equals(_loggedTimelineName, activeName, StringComparison.Ordinal))
        {
            _loggedTimelineName = activeName;
            var (encounterTimeline, jobTimeline) = ResolveTimelineNames();
            session.UpdateTimelines(encounterTimeline, jobTimeline);
        }
    }

    internal void ObserveCombatLogEnd(in CombatFrame frame)
    {
        if (CombatLog.Current is not { IsFightActive: true })
            return;

        if (frame.Encounter.InCombat == true)
            _fightEnteredCombat = true;

        var inCombat = frame.Encounter.InCombat == true;
        var countdownActive = frame.Encounter.CountdownRemainingMs is >= 0;
        var pullWindowOpen = execution.IsPullWindowOpen(frame.Header.SampledAtMs);

        // 团灭或进战后脱战：不再被倒计时残留的开怪窗口拖住，立即收尾并抑制同一次开怪窗口触发幽灵局。
        if (!inCombat && !countdownActive && (_wipeObserved || _fightEnteredCombat))
        {
            if (pullWindowOpen)
                _suppressPullWindowForCombatLog = true;
            EndActiveFight(_wipeObserved ? CombatEndReason.Wipe : CombatEndReason.CombatEnded);
            return;
        }

        if (inCombat || countdownActive || pullWindowOpen)
            return;

        EndActiveFight(CombatEndReason.CountdownCancelled);
    }

    internal void EndActiveFight(CombatEndReason reason)
    {
        if (CombatLog.Current is { IsFightActive: true } session)
            session.EndFight(reason);
        _wipeObserved = false;
        _fightEnteredCombat = false;
        _loggedTimelineName = null;
        _lastCountdownPresent = false;
        _lastLoggedCountdownBucket = null;
        _lastEventLossKind = EventLossKind.Complete;
        _lastEventLossLoggedMs = long.MinValue;
        _lastObservedWeatherId = null;
        _seenTargetDataIds?.Clear();
        _seenPartyObjectIds?.Clear();
        _trackedStatusExtraParams?.Clear();
        _staleStatusKeysScratch?.Clear();
        _sameFrameStatusAppliedKeys?.Clear();
        _actorSnapshotGate.Reset();
    }

    private bool IsCombatLogStartRelevant(in CombatFrame frame, bool pullWindowOpen) =>
        frame.Encounter.InCombat == true
        || frame.Encounter.CountdownRemainingMs >= 0
        || (!_suppressPullWindowForCombatLog && pullWindowOpen);

    private (string? EncounterTimeline, string? JobTimeline) ResolveTimelineNames()
    {
        if (timeline is null)
            return (null, null);

        var activeName = timeline.ActiveTimelineName;
        if (string.IsNullOrEmpty(activeName))
            return (null, null);

        var status = timeline.GetStatus();
        var filePath = status.ActiveFilePath;
        var isJobTimeline = !string.IsNullOrEmpty(filePath)
            && filePath.EndsWith(".job.json", StringComparison.OrdinalIgnoreCase);

        if (isJobTimeline)
            return (timeline.CurrentSchedule is not null ? activeName : null, activeName);

        var isEncounterOnly = !string.IsNullOrEmpty(filePath)
            && filePath.EndsWith(".encounter.json", StringComparison.OrdinalIgnoreCase);

        if (isEncounterOnly)
            return (activeName, null);

        return (activeName, status.ScriptState != TimelineScriptRuntimeState.None ? activeName : null);
    }

    internal void ObserveCountdownLog(in CombatFrame frame)
    {
        if (!CombatLog.IsActive)
            return;

        var countdown = frame.Encounter.CountdownRemainingMs;
        if (countdown is >= 0 and var remainingMs)
        {
            var bucket = (long)Math.Ceiling(remainingMs / 1_000d);
            if (!_lastCountdownPresent)
            {
                _lastCountdownPresent = true;
                _lastLoggedCountdownBucket = bucket;
                CombatLog.Info(
                    CombatLogCategory.Combat,
                    "combat.countdown",
                    nameof(CombatRoutineService),
                    null,
                    CombatLog.Field("state", "started"),
                    CombatLog.Field("remainingMs", remainingMs));
            }
            else if (_lastLoggedCountdownBucket != bucket)
            {
                _lastLoggedCountdownBucket = bucket;
                CombatLog.Debug(
                    CombatLogCategory.Combat,
                    "combat.countdown",
                    nameof(CombatRoutineService),
                    null,
                    CombatLog.Field("state", "tick"),
                    CombatLog.Field("remainingMs", remainingMs));
            }
        }
        else if (_lastCountdownPresent)
        {
            _lastCountdownPresent = false;
            _lastLoggedCountdownBucket = null;
            CombatLog.Info(
                CombatLogCategory.Combat,
                "combat.countdown",
                nameof(CombatRoutineService),
                null,
                CombatLog.Field("state", "ended"),
                CombatLog.Field("inCombat", frame.Encounter.InCombat == true));
        }
    }

    internal static void EmitToggleLog(string toggle, bool value, string? source = null, string? rotationKey = null)
    {
        if (!CombatLog.IsActive)
            return;

        if (string.IsNullOrEmpty(source))
        {
            CombatLog.Info(
                CombatLogCategory.Combat,
                "combat.toggle",
                nameof(CombatRoutineService),
                null,
                CombatLog.Field("toggle", toggle),
                CombatLog.Field("value", value));
            return;
        }

        if (string.IsNullOrEmpty(rotationKey))
        {
            CombatLog.Info(
                CombatLogCategory.Combat,
                "combat.toggle",
                nameof(CombatRoutineService),
                null,
                CombatLog.Field("toggle", toggle),
                CombatLog.Field("value", value),
                CombatLog.Field("source", source));
            return;
        }

        CombatLog.Info(
            CombatLogCategory.Combat,
            "combat.toggle",
            nameof(CombatRoutineService),
            null,
            CombatLog.Field("toggle", toggle),
            CombatLog.Field("value", value),
            CombatLog.Field("source", source),
            CombatLog.Field("rotation", rotationKey));
    }

    internal static void EmitDutyModeLog(CombatDutyMode mode, string? source = null, string? rotationKey = null)
    {
        if (!CombatLog.IsActive)
            return;

        if (string.IsNullOrEmpty(rotationKey))
        {
            CombatLog.Info(
                CombatLogCategory.Combat,
                "combat.duty_mode",
                nameof(CombatRoutineService),
                null,
                CombatLog.Field("value", mode.ToString()),
                CombatLog.Field("source", source ?? string.Empty));
            return;
        }

        CombatLog.Info(
            CombatLogCategory.Combat,
            "combat.duty_mode",
            nameof(CombatRoutineService),
            null,
            CombatLog.Field("value", mode.ToString()),
            CombatLog.Field("source", source ?? string.Empty),
            CombatLog.Field("rotation", rotationKey));
    }

    private static string ResolveJobCode(JobId? job) => job switch
    {
        JobId.Gladiator => "GLA",
        JobId.Pugilist => "PGL",
        JobId.Marauder => "MRD",
        JobId.Lancer => "LNC",
        JobId.Archer => "ARC",
        JobId.Conjurer => "CNJ",
        JobId.Thaumaturge => "THM",
        JobId.Carpenter => "CRP",
        JobId.Blacksmith => "BSM",
        JobId.Armorer => "ARM",
        JobId.Goldsmith => "GSM",
        JobId.Leatherworker => "LTW",
        JobId.Weaver => "WVR",
        JobId.Alchemist => "ALC",
        JobId.Culinarian => "CUL",
        JobId.Miner => "MIN",
        JobId.Botanist => "BTN",
        JobId.Fisher => "FSH",
        JobId.Paladin => "PLD",
        JobId.Monk => "MNK",
        JobId.Warrior => "WAR",
        JobId.Dragoon => "DRG",
        JobId.Bard => "BRD",
        JobId.WhiteMage => "WHM",
        JobId.BlackMage => "BLM",
        JobId.Arcanist => "ACN",
        JobId.Summoner => "SMN",
        JobId.Scholar => "SCH",
        JobId.Rogue => "ROG",
        JobId.Ninja => "NIN",
        JobId.Machinist => "MCH",
        JobId.DarkKnight => "DRK",
        JobId.Astrologian => "AST",
        JobId.Samurai => "SAM",
        JobId.RedMage => "RDM",
        JobId.BlueMage => "BLU",
        JobId.Gunbreaker => "GNB",
        JobId.Dancer => "DNC",
        JobId.Reaper => "RPR",
        JobId.Sage => "SGE",
        JobId.Viper => "VPR",
        JobId.Pictomancer => "PCT",
        JobId.Beastmaster => "BST",
        _ => "UNK",
    };

    // 帧发布回调抛异常时的故障日志。首条记录完整堆栈，后续重复异常按类型折叠成计数，避免高频异常引发框架线程上的同步落盘与 I/O 阻塞。
    internal void EmitPipelineFault(Exception exception, long monotonicMs)
    {
        var type = exception.GetType().Name;
        if (!_pipelineFaultGate.ShouldLog(type.GetHashCode(), monotonicMs, 3_000, out var suppressed))
            return;
        // 再加一道最低间隔：变化检测的固有弱点是"两种异常逐帧交替"会让它每帧都放行，
        // 而 Error 走的是同步 sink——那正好退化成"每种异常每帧一条"，与上面折叠的意图相反。
        if (!_pipelineFaultRateGate.ShouldLog(monotonicMs, 500))
            return;

        if (suppressed == 0)
            CoreLogger.Error($"CombatRoutine execution failed: {exception}");
        else
            CoreLogger.Error($"CombatRoutine execution failed with {type} {suppressed} more time(s) in the last 3s; the first occurrence's stack is above.");

        if (CombatLog.IsActive)
        {
            CombatLog.Error(
                CombatLogCategory.Sched,
                "sched.fault",
                nameof(CombatRoutineService),
                exception.Message,
                CombatLog.Field("kind", "pipeline"),
                CombatLog.Field("exception", type),
                CombatLog.Field("suppressed", suppressed));
        }
    }

    // 跳帧差分：先过最低间隔再过变化门控，防止被间隔拦截时提前消费变化计数。
    internal void EmitPublishDiagnostics(long monotonicMs)
    {
        var current = frames.Diagnostics;
        var previous = _lastPublishDiagnostics;
        _lastPublishDiagnostics = current;

        if (current.SkippedFrames - previous.SkippedFrames <= 0)
        {
            _consecutiveSkips = 0;
            return;
        }

        _consecutiveSkips++;
        var (ordinal, reason) = DominantSkipReason(previous, current);
        if (!_skipRateGate.ShouldLog(monotonicMs, 500))
            return;
        if (!_skipGate.ShouldLog(ordinal, monotonicMs, 3_000, out var suppressed))
            return;

        CoreLogger.Info($"ACR frame skip: reason={reason} consecutive={_consecutiveSkips} suppressed={suppressed}");
        if (CombatLog.IsActive)
        {
            CombatLog.Info(
                CombatLogCategory.Frame,
                "frame.skip",
                nameof(CombatRoutineService),
                null,
                CombatLog.Field("reason", reason),
                CombatLog.Field("consecutive", _consecutiveSkips),
                CombatLog.Field("suppressed", suppressed));
        }
    }

    // 周期心跳（放在 ProcessFrame 以覆盖跳帧期，允许按低频读取 Snapshot）。
    internal void EmitHeartbeat(long monotonicMs)
    {
        var emitCombatHeartbeat = CombatLog.IsActive && _combatHeartbeatGate.ShouldLog(monotonicMs, 3_000);
        var combatActive = api.Auras.IsInCombat() || (host.IsEnabled && !host.IsPaused && !host.IsStopped);
        var emitCoreHeartbeat = _heartbeatGate.ShouldLog(monotonicMs, combatActive ? 3_000 : 30_000);
        if (!emitCoreHeartbeat && !emitCombatHeartbeat)
            return;

        var diagnostics = frames.Diagnostics;
        var window = execution.LastWindow;
        var plan = execution.ActivePlanSnapshot;

        if (emitCombatHeartbeat)
        {
            CombatLog.Info(
                CombatLogCategory.Combat,
                "combat.heartbeat",
                nameof(CombatRoutineService),
                null,
                CombatLog.Field("published", diagnostics.PublishedFrames),
                CombatLog.Field("skipped", diagnostics.SkippedFrames),
                CombatLog.Field("submitted", execution.SubmittedCount),
                CombatLog.Field("enabled", host.IsEnabled),
                CombatLog.Field("paused", host.IsPaused),
                CombatLog.Field("stopped", host.IsStopped),
                CombatLog.Field("aoeEnabled", host.IsAoeEnabled),
                CombatLog.Field("burstEnabled", host.IsBurstEnabled),
                CombatLog.Field("autoMitigation", host.IsAutoMitigationEnabled),
                CombatLog.Field("dutyMode", host.DutyMode.ToString()),
                CombatLog.Field("suppressed", execution.LastHostState.ActionsSuppressed),
                CombatLog.Field("inCombat", api.Auras.IsInCombat()),
                CombatLog.Field("rotation", _rotationKey),
                CombatLog.Field("epoch", execution.Epoch),
                CombatLog.Field("planState", plan?.State.ToString() ?? "Idle"),
                CombatLog.Field("planKey", plan?.PlanKey),
                CombatLog.Field("stepKey", plan?.StepKey),
                CombatLog.Field("gcdCycle", window.GcdCycle),
                window.GcdRemainingMs.HasValue
                    ? CombatLog.Field("gcdRemainMs", window.GcdRemainingMs.Value)
                    : CombatLog.FieldNull("gcdRemainMs"),
                CombatLog.Field("pullRemainMs", execution.PullWindowRemainingMs),
                CombatLog.Field("timeline", timeline?.ActiveTimelineName));
        }

        if (!emitCoreHeartbeat)
            return;

        var published = diagnostics.PublishedFrames - _heartbeatDiagnostics.PublishedFrames;
        var skipped = diagnostics.SkippedFrames - _heartbeatDiagnostics.SkippedFrames;
        var (_, skipReason) = DominantSkipReason(_heartbeatDiagnostics, diagnostics);
        _heartbeatDiagnostics = diagnostics;

        // 用单调的累计数，不用 `Attempts.Count`：后者是容量 64 的滚动表，涨到 64 就永远不变了，
        // 一场长一点的仗之后这个字段会一直是 0。
        var attempts = execution.Attempts;
        var attemptDelta = execution.SubmittedCount - _observedAttempts;
        _observedAttempts = execution.SubmittedCount;
        // 每一次 ProcessFrame 恰好把 published 或 skipped 推进一格；回调抛异常时两个都不推进
        // （Published() 在回调之后），所以这三者的差就是"回调炸了几次"。
        // 注意别拿 attempt 增量来比——attempt 只在真的提交了动作时才涨，跟帧数不是一回事。
        var processFrames = _processFrameCount - _observedProcessFrames;
        _observedProcessFrames = _processFrameCount;
        var callbackFaults = processFrames - published - skipped;
        var drift = callbackFaults > 0 ? $" callbackFault=+{callbackFaults}" : string.Empty;

        var last = attempts.Count > 0 ? attempts[^1] : default;
        var lastText = attempts.Count == 0
            ? "none"
            : $"{last.ActionKey.Value}/{last.ActualId}/{last.State}/cyc{last.GcdCycle}/src{last.Source}";

        // LastWindow 只在 RunFrame 里刷新：这一区间一帧都没发出去时，它是上一帧的陈旧值。
        var windowText = published == 0
            ? "stale"
            : $"gcd:{window.CanSubmitGcd} ogcd:{window.CanSubmitOgcd} cycle:{window.GcdCycle} remain:{window.GcdRemainingMs} dur:{window.GcdDurationMs} lock:{window.AnimationLockRemainingMs} weave:{window.ConfirmedWeaveCount}+{window.SubmittedWeaveReservations}/{window.AllowedWeaves} closed:{window.ClosedForCycle}";

        CoreLogger.Info(
            $"ACR heartbeat: frames=+{published}pub/+{skipped}skip attempts=+{attemptDelta}{drift} skipReason={skipReason} "
            + $"enabled={host.IsEnabled} paused={host.IsPaused} stopped={host.IsStopped} aoe={host.IsAoeEnabled} burst={host.IsBurstEnabled} autoMit={host.IsAutoMitigationEnabled} dutyMode={host.DutyMode} partyPos={host.PartyPosition} suppressed={execution.LastHostState.ActionsSuppressed} dead={api.Client.IsDead} betweenAreas={api.Auras.IsBetweenAreas()} inCombat={api.Auras.IsInCombat()} "
            + $"rotation={_rotationKey ?? "<none>"} epoch={execution.Epoch} "
            + $"plan={plan?.State.ToString() ?? "Idle"}/{plan?.PlanKey ?? "-"} step={plan?.StepKey ?? "-"}#{plan?.StepIndex ?? -1} abort={plan?.AbortReason.ToString() ?? "-"} "
            + $"window[{windowText}] last={lastText} lastError={execution.LastResult.ErrorCode} "
            + $"pull={execution.PullWindowRemainingMs}ms "
            + $"timeline={timeline?.ActiveTimelineName ?? "<none>"} candidates={timeline?.CandidateCount ?? 0}");
    }

    // 本区间跳帧的主导原因（增量最大的那一个）。返回稳定序号供门控判"变没变"，
    // 名字全是字符串常量，所以这条路径零分配。
    private static (int Ordinal, string Name) DominantSkipReason(in FramePublishDiagnostics before, in FramePublishDiagnostics after)
    {
        var ordinal = 0;
        var best = 0L;
        var name = "None";
        var noPlayer = after.SkippedNoPlayer - before.SkippedNoPlayer;
        if (noPlayer > best) { best = noPlayer; ordinal = 1; name = "NoPlayer"; }
        var sourceFault = after.SkippedSourceFault - before.SkippedSourceFault;
        if (sourceFault > best) { best = sourceFault; ordinal = 2; name = "SourceFault"; }
        var overflow = after.SkippedCapacityOverflow - before.SkippedCapacityOverflow;
        if (overflow > best) { best = overflow; ordinal = 3; name = "CapacityOverflow"; }
        var samplerFault = after.SkippedActionSamplerFault - before.SkippedActionSamplerFault;
        if (samplerFault > best) { best = samplerFault; ordinal = 4; name = "ActionSamplerFault"; }
        var skew = after.SkippedGenerationSkew - before.SkippedGenerationSkew;
        if (skew > best) { best = skew; ordinal = 5; name = "GenerationSkew"; }
        var enemyList = after.SkippedEnemyListFault - before.SkippedEnemyListFault;
        if (enemyList > best) { best = enemyList; ordinal = 6; name = "EnemyListFault"; }
        return (ordinal, name);
    }

        // 量谱诊断（非跳帧）：载荷结构非法仅丢量谱分区，读数越界仅告警不拦截。
    internal void EmitGaugeDiagnostics(long monotonicMs)
    {
        var current = frames.Diagnostics;
        var previous = _lastGaugeDiagnostics;
        _lastGaugeDiagnostics = current;

        var dropped = current.DroppedInvalidGauge - previous.DroppedInvalidGauge;
        if (dropped > 0
            && _gaugeDropRateGate.ShouldLog(monotonicMs, 500)
            && _gaugeDropGate.ShouldLog((int)current.GaugeDrop, monotonicMs, 3_000, out var dropSuppressed))
        {
            // 丢掉的是"这一帧的量谱分区"，不是整帧：帧照发，量谱相关的规则这一帧不成立。
            CoreLogger.Warning($"ACR gauge dropped: reason={current.GaugeDrop} frames=+{dropped} total={current.DroppedInvalidGauge} suppressed={dropSuppressed}");
            if (CombatLog.IsActive)
            {
                CombatLog.Warning(
                    CombatLogCategory.Frame,
                    "frame.gauge.drop",
                    nameof(CombatRoutineService),
                    null,
                    CombatLog.Field("reason", current.GaugeDrop.ToString()),
                    CombatLog.Field("frames", dropped),
                    CombatLog.Field("total", current.DroppedInvalidGauge),
                    CombatLog.Field("suppressed", dropSuppressed));
            }
        }

        var anomalies = current.GaugeAnomalies - previous.GaugeAnomalies;
        if (anomalies > 0
            && _gaugeAnomalyRateGate.ShouldLog(monotonicMs, 500)
            && _gaugeAnomalyGate.ShouldLog(current.GaugeAnomaly ?? string.Empty, monotonicMs, 3_000, out var anomalySuppressed))
        {
            // 只报不拦：这个读数越界了，但帧已经照原样带出去了——它是"来源结构可能变了"的信号，不是判定。
            CoreLogger.Warning($"ACR gauge anomaly: field={current.GaugeAnomaly} value={current.GaugeAnomalyValue} readings=+{anomalies} total={current.GaugeAnomalies} suppressed={anomalySuppressed}");
            if (CombatLog.IsActive)
            {
                CombatLog.Warning(
                    CombatLogCategory.Frame,
                    "frame.gauge.anomaly",
                    nameof(CombatRoutineService),
                    null,
                    CombatLog.Field("field", current.GaugeAnomaly),
                    CombatLog.Field("value", current.GaugeAnomalyValue),
                    CombatLog.Field("readings", anomalies),
                    CombatLog.Field("total", current.GaugeAnomalies),
                    CombatLog.Field("suppressed", anomalySuppressed));
            }
        }
    }

    // Reset session-specific gates and preserve time-only throttles.
    internal void ResetGates(LoadedRotation? rotation)
    {
        _skipGate.Reset();
        _gaugeDropGate.Reset();
        _gaugeAnomalyGate.Reset();
        _rotationKey = rotation?.Key;
        _rotationName = rotation?.DisplayName;
        // 连续跳帧计数是状态而不是门控，但同样不能跨会话留着。
        _consecutiveSkips = 0;
    }
}
