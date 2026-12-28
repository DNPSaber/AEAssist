using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Log;
using Dalamud.Game.DutyState;

namespace AEAssist4.CombatRoutine;

// CombatRoutineService 的可观测性与日志限流分段：承载跳帧、量谱诊断、管线异常折叠、
// 周期心跳以及会话边界门控重置，与调度主链解耦。
public sealed partial class CombatRoutineService
{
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
    private LogPeriodicGate _targetSelectorFaultGate;
    private LogChangeGate _executionGate;
    private LogChangeGate _actionNotUsableGate;
    private LogChangeGate _itemNotUsableGate;
    private LogKeyChangeGate _resolveMissGate;
    // 使用 int 枚举值作键，避免每帧调用 ToString() 产生装箱。
    private LogChangeGate _targetResolveGate;
    // 目录声明把作者意图里的目标改掉时的那条 Warning（键取生效的目标种类：枚举不进 key，见上面那条注释）。
    private LogChangeGate _declaredTargetGate;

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

    private void OnDutyWiped(IDutyStateEventArgs args)
    {
        _partyCooldownTracker.Reset();
        FaceAwayController.Stop();
        ClearActivityState();
        if (CombatLog.IsActive)
            _wipeObserved = true;
    }

    private void ObserveCombatLogStartAndScope(in CombatFrame frame)
    {
        if (CombatLog.Current is not { } session)
            return;

        var scope = (frame.Header.RuntimeSessionId, frame.Header.TerritoryId, frame.Player.JobId);
        if (_combatLogScope is { } prevScope && prevScope != scope && session.IsFightActive)
            EndActiveFight(CombatEndReason.ScopeChanged);
        _combatLogScope = scope;

        var sampledAtMs = frame.Header.SampledAtMs;
        var pullWindowOpen = _execution.IsPullWindowOpen(sampledAtMs);
        if (!pullWindowOpen || frame.Encounter.CountdownRemainingMs is >= 0)
            _suppressPullWindowForCombatLog = false;
        var combatRelevant = IsCombatLogStartRelevant(in frame, pullWindowOpen);
        var frameSeq = _frames.Diagnostics.PublishedFrames + 1;
        var phaseState = _timelineCoordinator?.CurrentPhaseState ?? default;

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
            var rawDuty = _duty?.DutyName();
            var dutyName = string.IsNullOrWhiteSpace(rawDuty) ? null : rawDuty;
            var jobIdEnum = frame.Player.JobId;
            var jobIdText = jobIdEnum?.ToString() ?? "Unknown";
            var jobCode = ResolveJobCode(jobIdEnum);

            _wipeObserved = false;
            _fightEnteredCombat = frame.Encounter.InCombat == true;
            _suppressPullWindowForCombatLog = false;
            _loggedTimelineName = _timelineCoordinator?.ActiveTimelineName;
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
                RotationKey: _rotation?.Key,
                RotationName: _rotation?.DisplayName,
                RuntimeSessionId: unchecked((long)frame.Header.RuntimeSessionId),
                Trigger: trigger,
                EncounterTimeline: encounterTimeline,
                JobTimeline: jobTimeline,
                VerboseLog: _configuration.CombatRoutine.VerboseLog,
                CoreVersion: null,
                StartedAtMonoMs: sampledAtMs,
                CombatElapsedMs: frame.Encounter.CombatElapsedMs,
                CountdownRemainingMs: frame.Encounter.CountdownRemainingMs,
                FrameSeq: frameSeq,
                PhaseId: phaseState.PhaseId,
                PhaseElapsedMs: phaseState.PhaseElapsedMs,
                AoeEnabled: IsAoeEnabled,
                BurstEnabled: IsBurstEnabled,
                AutoMitigationEnabled: IsAutoMitigationEnabled,
                AutoInterruptEnabled: IsAutoInterruptEnabled,
                ProactiveAttackEnabled: IsProactiveAttackEnabled,
                DutyMode: DutyMode.ToString(),
                PartyPosition: PartyPosition != PartyPosition.None ? PartyPosition.ToShortCode() : null,
                WeatherId: frame.Encounter.WeatherId);
            session.BeginFight(in startInfo);
            return;
        }

        if (frame.Encounter.InCombat == true)
            _fightEnteredCombat = true;
    }

    private void UpdateCombatLogTimelineAndPhase(in CombatFrame frame)
    {
        if (CombatLog.Current is not { IsFightActive: true } session)
            return;

        var phaseState = _timelineCoordinator?.CurrentPhaseState ?? default;
        var frameSeq = _frames.Diagnostics.PublishedFrames + 1;
        session.UpdateContext(
            frame.Header.SampledAtMs,
            frame.Encounter.CombatElapsedMs,
            frame.Encounter.CountdownRemainingMs,
            frameSeq,
            phaseState.PhaseId,
            phaseState.PhaseElapsedMs,
            frame.Encounter.InCombat == true);

        var activeName = _timelineCoordinator?.ActiveTimelineName;
        if (!string.Equals(_loggedTimelineName, activeName, StringComparison.Ordinal))
        {
            _loggedTimelineName = activeName;
            var (encounterTimeline, jobTimeline) = ResolveTimelineNames();
            session.UpdateTimelines(encounterTimeline, jobTimeline);
        }
    }

    private void ObserveCombatLogEnd(in CombatFrame frame)
    {
        if (CombatLog.Current is not { IsFightActive: true })
            return;

        if (frame.Encounter.InCombat == true)
            _fightEnteredCombat = true;

        var inCombat = frame.Encounter.InCombat == true;
        var countdownActive = frame.Encounter.CountdownRemainingMs is >= 0;
        var pullWindowOpen = _execution.IsPullWindowOpen(frame.Header.SampledAtMs);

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

    private void EndActiveFight(CombatEndReason reason)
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
        if (_timelineCoordinator is null)
            return (null, null);

        var activeName = _timelineCoordinator.ActiveTimelineName;
        if (string.IsNullOrEmpty(activeName))
            return (null, null);

        var status = _timelineCoordinator.GetStatus();
        var filePath = status.ActiveFilePath;
        var isJobTimeline = !string.IsNullOrEmpty(filePath)
            && filePath.EndsWith(".job.json", StringComparison.OrdinalIgnoreCase);

        if (isJobTimeline)
            return (_timelineCoordinator.CurrentSchedule is not null ? activeName : null, activeName);

        var isEncounterOnly = !string.IsNullOrEmpty(filePath)
            && filePath.EndsWith(".encounter.json", StringComparison.OrdinalIgnoreCase);

        if (isEncounterOnly)
            return (activeName, null);

        return (activeName, status.ScriptState != TimelineScriptRuntimeState.None ? activeName : null);
    }

    private void EmitFrameEventsAndLoss(in CombatFrame frame)
    {
        if (!CombatLog.IsActive)
            return;

        var loss = frame.Events.Loss;
        if (loss.Kind != EventLossKind.Complete)
        {
            var now = frame.Header.SampledAtMs;
            var shouldEmitLoss = loss.Kind == EventLossKind.Partial
                || _lastEventLossKind != loss.Kind
                || now - _lastEventLossLoggedMs >= 5_000;
            _lastEventLossKind = loss.Kind;
            if (shouldEmitLoss)
            {
                _lastEventLossLoggedMs = now;
                CombatLog.Warning(
                    CombatLogCategory.Frame,
                    "frame.event_loss",
                    nameof(CombatRoutineService),
                    loss.Reason,
                    CombatLog.Field("kind", loss.Kind == EventLossKind.Partial ? "partial" : "unavailable"),
                    CombatLog.Field("reason", loss.Reason),
                    CombatLog.Field("windowStartMs", frame.Events.WindowStartMs),
                    CombatLog.Field("windowEndMs", frame.Events.WindowEndMs));
            }
        }
        else
        {
            _lastEventLossKind = EventLossKind.Complete;
        }

        _sameFrameStatusAppliedKeys.Clear();
        var events = frame.Events.Events.Span;
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var evt = ref events[i];
            if (evt.Kind == CombatEventKind.StatusApplied && evt.ActionId != 0u)
                _sameFrameStatusAppliedKeys.Add((evt.TargetObjectId ?? evt.ActorObjectId, evt.ActionId));
            if (!TryClassifyEncounterEvent(in frame, in evt, out var level, out var kindName))
                continue;

            var fields = BuildEncounterEventFields(in frame, in evt, kindName);
            CombatLog.Write(
                level,
                CombatLogCategory.Enc,
                "enc.event",
                nameof(CombatRoutineService),
                null,
                fields);
        }
    }

    private CombatLogField[] BuildEncounterEventFields(
        in CombatFrame frame,
        in CombatEvent evt,
        string kindName)
    {
        var list = new List<CombatLogField>(28)
        {
            CombatLog.Field("kind", kindName),
            CombatLog.Field("actorId", evt.ActorObjectId),
            CombatLog.Field("actionId", (long)evt.ActionId),
            CombatLog.Field("observedAtMs", evt.ObservedAtMs),
            CombatLog.Field("seq", evt.SourceSequence),
            evt.TargetObjectId.HasValue
                ? CombatLog.Field("targetId", evt.TargetObjectId.Value)
                : CombatLog.FieldNull("targetId"),
            CombatLog.Field("aux", (long)evt.AuxiliaryValue),
        };

        if (evt.ActionId != 0u && _data is not null)
        {
            var actionName = evt.Kind is CombatEventKind.StatusApplied or CombatEventKind.StatusRemoved
                ? _data.GetStatusName(evt.ActionId)
                : evt.Kind is CombatEventKind.CastStarted
                    or CombatEventKind.CastFinished
                    or CombatEventKind.CastCancelled
                    or CombatEventKind.ActionEffect
                    ? _data.GetActionName(evt.ActionId)
                    : null;
            if (!string.IsNullOrWhiteSpace(actionName))
                list.Add(CombatLog.Field("actionName", actionName));
        }

        if (evt.ActorObjectId != 0UL
            && TryFindActorSnapshot(in frame, evt.ActorObjectId, out var actorEntity, out var actorIsEntity, out var actorPos, out var actorRot))
        {
            if (actorIsEntity)
            {
                if (actorEntity.DataId > 0u)
                    list.Add(CombatLog.Field("actorDataId", (long)actorEntity.DataId));
                if (actorEntity.BattleNpcNameId is > 0u and var actorBnpcNameId)
                    list.Add(CombatLog.Field("actorBnpcNameId", (long)actorBnpcNameId));
                if (actorEntity.HitboxRadiusYalms is { } actorHitbox && float.IsFinite(actorHitbox))
                    list.Add(CombatLog.Field("actorHitbox", Round3(actorHitbox)));
                if (actorEntity.IsTargetable == false)
                    list.Add(CombatLog.Field("actorTargetable", false));
            }

            if (actorPos is { } ap && IsFiniteVec3(ap))
            {
                list.Add(CombatLog.Field("actorX", Round3(ap.X)));
                list.Add(CombatLog.Field("actorY", Round3(ap.Y)));
                list.Add(CombatLog.Field("actorZ", Round3(ap.Z)));
            }

            if (actorRot is { } ar && float.IsFinite(ar))
                list.Add(CombatLog.Field("actorRot", Round3(ar)));

            if (actorIsEntity
                && evt.Kind is CombatEventKind.CastStarted or CombatEventKind.CastFinished or CombatEventKind.CastCancelled
                && evt.ActionId != 0u
                && actorEntity.CastActionId == evt.ActionId)
            {
                if (actorEntity.CastLocation is { } cp && IsFiniteVec3(cp))
                {
                    list.Add(CombatLog.Field("castX", Round3(cp.X)));
                    list.Add(CombatLog.Field("castY", Round3(cp.Y)));
                    list.Add(CombatLog.Field("castZ", Round3(cp.Z)));
                }

                if (actorEntity.CastRotation is { } cr && float.IsFinite(cr))
                    list.Add(CombatLog.Field("castRot", Round3(cr)));

                if (actorEntity.CastTotalMs is { } castTotalMs && castTotalMs > 0L)
                    list.Add(CombatLog.Field("castTotalMs", castTotalMs));

                if (actorEntity.CastRemainingMs is { } castRemMs)
                    list.Add(CombatLog.Field("castRemMs", castRemMs));
            }
        }

        if (evt.Kind == CombatEventKind.CastStarted
            && evt.ActionId != 0u
            && _data is not null
            && _data.TryGetActionGeometry(evt.ActionId, out var geom))
        {
            list.Add(CombatLog.Field("castType", (long)geom.CastType));
            list.Add(CombatLog.Field("effectRange", (long)geom.EffectRange));
            list.Add(CombatLog.Field("xAxis", (long)geom.XAxisModifier));
            list.Add(CombatLog.Field("omenId", (long)geom.OmenId));
            list.Add(CombatLog.Field("targetArea", geom.TargetArea));
        }

        if (evt.EffectPositionYalms is { } ep && IsFiniteVec3(ep))
        {
            list.Add(CombatLog.Field("effectX", Round3(ep.X)));
            list.Add(CombatLog.Field("effectY", Round3(ep.Y)));
            list.Add(CombatLog.Field("effectZ", Round3(ep.Z)));
        }

        if (evt.Kind == CombatEventKind.StatusApplied && evt.ActionId != 0u)
        {
            var statusTargetId = evt.TargetObjectId ?? evt.ActorObjectId;
            var statuses = frame.Statuses.Span;
            var matchIndex = -1;
            for (var i = 0; i < statuses.Length; i++)
            {
                ref readonly var st = ref statuses[i];
                if (st.TargetObjectId != statusTargetId || st.StatusId != evt.ActionId)
                    continue;
                if (matchIndex < 0)
                    matchIndex = i;
                if (evt.ActorObjectId != 0UL && st.SourceObjectId == evt.ActorObjectId)
                {
                    matchIndex = i;
                    break;
                }
            }

            if (matchIndex >= 0)
            {
                ref readonly var st = ref statuses[matchIndex];
                if (st.ExtraParam is > 0 and var extraParam)
                    list.Add(CombatLog.Field("extraParam", (long)extraParam));
                if (st.Stacks is { } stacks)
                    list.Add(CombatLog.Field("stacks", (long)stacks));
                if (st.RemainingMs is > 0 and var durationMs)
                    list.Add(CombatLog.Field("durationMs", durationMs));
            }
        }

        if (evt.Kind == CombatEventKind.ActionEffect && evt.TargetsLocalPlayer)
            list.Add(CombatLog.Field("hitsPlayer", true));

        if (evt.TargetObjectId is > 0UL and var targetId
            && TryFindActorSnapshot(in frame, targetId, out _, out _, out var targetPos, out var targetRot))
        {
            if (targetPos is { } tp && IsFiniteVec3(tp))
            {
                list.Add(CombatLog.Field("targetX", Round3(tp.X)));
                list.Add(CombatLog.Field("targetY", Round3(tp.Y)));
                list.Add(CombatLog.Field("targetZ", Round3(tp.Z)));
            }

            if (targetRot is { } tr && float.IsFinite(tr))
                list.Add(CombatLog.Field("targetRot", Round3(tr)));
        }

        return list.ToArray();
    }

    private static bool TryFindActorSnapshot(
        in CombatFrame frame,
        ulong objectId,
        out EntitySnapshot entity,
        out bool isEntity,
        out System.Numerics.Vector3? pos,
        out float? rot)
    {
        if (objectId == frame.Player.ObjectId && frame.Player.ObjectId != 0UL)
        {
            entity = default;
            isEntity = false;
            pos = frame.Player.PositionYalms;
            rot = frame.Player.FacingRadians;
            return true;
        }

        var entities = frame.Entities.Span;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var e = ref entities[i];
            if (e.ObjectId == objectId)
            {
                entity = e;
                isEntity = true;
                pos = e.PositionYalms;
                rot = e.FacingRadians;
                return true;
            }
        }

        var party = frame.Party.Span;
        for (var i = 0; i < party.Length; i++)
        {
            ref readonly var p = ref party[i];
            if (p.ObjectId == objectId)
            {
                entity = default;
                isEntity = false;
                pos = p.PositionYalms;
                rot = p.FacingRadians;
                return true;
            }
        }

        entity = default;
        isEntity = false;
        pos = null;
        rot = null;
        return false;
    }

    private static bool IsFiniteVec3(System.Numerics.Vector3 v)
        => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    private static double Round3(float v) => Math.Round(v, 3);

    internal static bool TryClassifyEncounterEvent(
        in CombatFrame frame,
        in CombatEvent evt,
        out CombatLogLevel level,
        out string kindName)
    {
        switch (evt.Kind)
        {
            case CombatEventKind.Headmarker:
                level = CombatLogLevel.Info; kindName = "Headmarker"; return true;
            case CombatEventKind.Tether:
                level = CombatLogLevel.Info; kindName = "Tether"; return true;
            case CombatEventKind.TetherBroken:
                level = CombatLogLevel.Info; kindName = "TetherBroken"; return true;
            case CombatEventKind.MapEffect:
                level = CombatLogLevel.Info; kindName = "MapEffect"; return true;
            case CombatEventKind.DirectorUpdate:
                level = CombatLogLevel.Info; kindName = "DirectorUpdate"; return true;
            case CombatEventKind.EventObjectState:
                level = CombatLogLevel.Info; kindName = "EventObjectState"; return true;
            case CombatEventKind.NpcYell:
                level = CombatLogLevel.Info; kindName = "NpcYell"; return true;
            case CombatEventKind.EventVfx:
                level = CombatLogLevel.Info; kindName = "EventVfx"; return true;
            case CombatEventKind.LegacyMapEffect:
                level = CombatLogLevel.Info; kindName = "LegacyMapEffect"; return true;
            case CombatEventKind.PlayActionTimeline:
                level = CombatLogLevel.Debug; kindName = "PlayActionTimeline"; return true;
            case CombatEventKind.EventObjectAnimation:
                level = CombatLogLevel.Debug; kindName = "EventObjectAnimation"; return true;
            case CombatEventKind.CastStarted:
                if (IsFriendlyActor(in frame, evt.ActorObjectId))
                    break;
                level = CombatLogLevel.Info; kindName = "CastStarted"; return true;
            case CombatEventKind.CastFinished:
                if (IsFriendlyActor(in frame, evt.ActorObjectId))
                    break;
                level = CombatLogLevel.Info; kindName = "CastFinished"; return true;
            case CombatEventKind.CastCancelled:
                if (IsFriendlyActor(in frame, evt.ActorObjectId))
                    break;
                level = CombatLogLevel.Info; kindName = "CastCancelled"; return true;
            case CombatEventKind.ActionEffect:
                if (IsFriendlyActor(in frame, evt.ActorObjectId) || evt.ActionId is 7 or 8)
                    break;
                level = CombatLogLevel.Debug; kindName = "ActionEffect"; return true;
            case CombatEventKind.StatusApplied:
                if (IsFriendlyActor(in frame, evt.ActorObjectId))
                    break;
                level = CombatLogLevel.Debug; kindName = "StatusApplied"; return true;
            case CombatEventKind.StatusRemoved:
                if (IsFriendlyActor(in frame, evt.ActorObjectId))
                    break;
                level = CombatLogLevel.Debug; kindName = "StatusRemoved"; return true;
        }

        level = default;
        kindName = string.Empty;
        return false;
    }

    private static bool IsFriendlyActor(in CombatFrame frame, ulong objectId)
    {
        // 0 与 0xE0000000 表示环境/无施法者状态（如场地毒池 DoT），不得视作友方施法者过滤。
        if (objectId is 0 or 0xE0000000)
            return false;
        if (objectId == frame.Player.ObjectId)
            return true;
        var party = frame.Party.Span;
        for (var i = 0; i < party.Length; i++)
        {
            if (party[i].ObjectId == objectId)
                return true;
        }
        return false;
    }

    private void ObserveEncounterTelemetry(in CombatFrame frame)
    {
        if (!CombatLog.IsActive)
            return;

        var inCombat = frame.Encounter.InCombat == true;

        if (frame.Encounter.WeatherId is > 0 and var currentWeather)
        {
            if (inCombat && _lastObservedWeatherId is { } prevWeather && prevWeather != currentWeather)
            {
                CombatLog.Info(
                    CombatLogCategory.Enc,
                    "enc.weather",
                    nameof(CombatRoutineService),
                    null,
                    CombatLog.Field("prev", (long)prevWeather),
                    CombatLog.Field("next", (long)currentWeather));
            }
            _lastObservedWeatherId = currentWeather;
        }

        if (!inCombat)
            return;

        var entities = frame.Entities.Span;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var entity = ref entities[i];
            if (entity.DataId == 0
                || entity.IsTargetable != true
                || entity.Category != CombatEntityCategory.Hostile
                || entity.IsHostile == false)
            {
                continue;
            }
            if (!_seenTargetDataIds.Add(entity.DataId))
                continue;

            string? name = null;
            if (_source.TryReadEntityName(entity.ObjectId, out var liveName) && !string.IsNullOrWhiteSpace(liveName))
                name = liveName;
            else if (entity.BattleNpcNameId is > 0 and var nameId)
                name = _data?.GetBnpcName(nameId);

            var targetFields = new List<CombatLogField>(10)
            {
                CombatLog.Field("dataId", (long)entity.DataId),
                entity.BattleNpcNameId is { } bnpcNameId
                    ? CombatLog.Field("bnpcNameId", (long)bnpcNameId)
                    : CombatLog.FieldNull("bnpcNameId"),
                CombatLog.Field("name", string.IsNullOrWhiteSpace(name) ? null : name),
            };
            if (entity.ObjectId != 0UL)
                targetFields.Add(CombatLog.Field("objectId", entity.ObjectId));
            if (entity.PositionYalms is { } tPos && IsFiniteVec3(tPos))
            {
                targetFields.Add(CombatLog.Field("x", Round3(tPos.X)));
                targetFields.Add(CombatLog.Field("y", Round3(tPos.Y)));
                targetFields.Add(CombatLog.Field("z", Round3(tPos.Z)));
            }
            if (entity.HitboxRadiusYalms is { } tHitbox && float.IsFinite(tHitbox))
                targetFields.Add(CombatLog.Field("hitbox", Round3(tHitbox)));
            if (entity.IsBoss is { } isBoss)
                targetFields.Add(CombatLog.Field("isBoss", isBoss));
            if (entity.MaxHp is { } maxHp && maxHp > 0u)
                targetFields.Add(CombatLog.Field("maxHp", (long)maxHp));

            CombatLog.Write(
                CombatLogLevel.Info,
                CombatLogCategory.Enc,
                "enc.target_seen",
                nameof(CombatRoutineService),
                null,
                targetFields.ToArray());
        }

        EmitPartyTargetSeen(in frame);
        ObserveStatusExtraParamChanges(in frame);
        EmitActorSnapshotIfDue(in frame);
    }

    private void EmitPartyTargetSeen(in CombatFrame frame)
    {
        if (frame.Player.ObjectId != 0UL && _seenPartyObjectIds.Add(frame.Player.ObjectId))
        {
            var name = _source.TryReadEntityName(frame.Player.ObjectId, out var liveName) && !string.IsNullOrWhiteSpace(liveName)
                ? liveName
                : "Player";
            var partyPos = frame.Player.PartyPosition != PartyPosition.None
                ? frame.Player.PartyPosition
                : PartyPosition;
            EmitPlayerTargetSeenFields(
                frame.Player.ObjectId,
                frame.Player.JobId,
                partyPos,
                name,
                frame.Player.MaxHp,
                frame.Player.PositionYalms,
                frame.Player.FacingRadians,
                isTargetable: true);
        }

        var party = frame.Party.Span;
        for (var i = 0; i < party.Length; i++)
        {
            ref readonly var member = ref party[i];
            if (member.ObjectId == 0UL || !_seenPartyObjectIds.Add(member.ObjectId))
                continue;

            var name = _source.TryReadEntityName(member.ObjectId, out var liveName) && !string.IsNullOrWhiteSpace(liveName)
                ? liveName
                : $"Party{member.Slot}";
            EmitPlayerTargetSeenFields(
                member.ObjectId,
                member.JobId,
                member.ResolvedPartyPosition,
                name,
                member.MaxHp,
                member.PositionYalms,
                member.FacingRadians,
                member.IsTargetable);
        }
    }

    private static void EmitPlayerTargetSeenFields(
        ulong objectId,
        JobId? jobId,
        PartyPosition partyPos,
        string name,
        uint? maxHp,
        System.Numerics.Vector3? pos,
        float? facing,
        bool? isTargetable)
    {
        var fields = new List<CombatLogField>(12)
        {
            CombatLog.Field("entityKind", "player"),
            CombatLog.Field("actorId", objectId),
            CombatLog.Field("objectId", objectId),
            CombatLog.Field("name", name),
        };
        if (jobId is { } j)
            fields.Add(CombatLog.Field("jobId", j.ToString()));
        if (partyPos != PartyPosition.None)
            fields.Add(CombatLog.Field("partyPos", partyPos.ToShortCode()));
        if (maxHp is > 0u and var maxHpValue)
            fields.Add(CombatLog.Field("maxHp", (long)maxHpValue));
        if (pos is { } p && IsFiniteVec3(p))
        {
            fields.Add(CombatLog.Field("x", Round3(p.X)));
            fields.Add(CombatLog.Field("y", Round3(p.Y)));
            fields.Add(CombatLog.Field("z", Round3(p.Z)));
        }
        if (facing is { } f && float.IsFinite(f))
            fields.Add(CombatLog.Field("facing", Round3(f)));
        if (isTargetable is { } tgt)
            fields.Add(CombatLog.Field("isTargetable", tgt));

        CombatLog.Write(
            CombatLogLevel.Info,
            CombatLogCategory.Enc,
            "enc.target_seen",
            nameof(CombatRoutineService),
            null,
            fields.ToArray());
    }

    private void ObserveStatusExtraParamChanges(in CombatFrame frame)
    {
        var statuses = frame.Statuses.Span;
        for (var i = 0; i < statuses.Length; i++)
        {
            ref readonly var st = ref statuses[i];
            if (st.StatusId == 0u || st.ExtraParam is not { } currentParam)
                continue;
            if (!IsTrackedStatusTarget(in frame, st.TargetObjectId))
                continue;

            var key = (st.TargetObjectId, st.StatusId);
            if (_trackedStatusExtraParams.TryGetValue(key, out var prevParam))
            {
                if (prevParam != currentParam)
                {
                    _trackedStatusExtraParams[key] = currentParam;
                    if (!_sameFrameStatusAppliedKeys.Contains(key))
                        EmitInPlaceStatusParamChange(in frame, in st, currentParam);
                }
            }
            else if (_trackedStatusExtraParams.Count < MaxTrackedStatusExtraParams)
            {
                _trackedStatusExtraParams[key] = currentParam;
            }
        }

        if (_trackedStatusExtraParams.Count == 0)
            return;

        if (statuses.Length == 0)
        {
            _trackedStatusExtraParams.Clear();
            return;
        }

        _staleStatusKeysScratch.Clear();
        foreach (var key in _trackedStatusExtraParams.Keys)
        {
            var stillPresent = false;
            for (var i = 0; i < statuses.Length; i++)
            {
                ref readonly var st = ref statuses[i];
                if (st.TargetObjectId == key.TargetId && st.StatusId == key.StatusId && st.ExtraParam.HasValue)
                {
                    stillPresent = true;
                    break;
                }
            }
            if (!stillPresent)
                _staleStatusKeysScratch.Add(key);
        }

        for (var i = 0; i < _staleStatusKeysScratch.Count; i++)
            _trackedStatusExtraParams.Remove(_staleStatusKeysScratch[i]);
        _staleStatusKeysScratch.Clear();
    }

    private static bool IsTrackedStatusTarget(in CombatFrame frame, ulong targetId)
    {
        if (targetId == 0UL)
            return false;
        if (targetId == frame.Player.ObjectId)
            return true;

        var party = frame.Party.Span;
        for (var i = 0; i < party.Length; i++)
        {
            if (party[i].ObjectId == targetId)
                return true;
        }

        var entities = frame.Entities.Span;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var entity = ref entities[i];
            if (entity.ObjectId == targetId)
                return entity.Category == CombatEntityCategory.Hostile || entity.IsBoss == true;
        }

        return false;
    }

    private void EmitInPlaceStatusParamChange(in CombatFrame frame, in StatusSnapshot st, ushort extraParam)
    {
        var fields = new List<CombatLogField>(10)
        {
            CombatLog.Field("kind", "StatusApplied"),
            CombatLog.Field("actorId", st.SourceObjectId ?? 0UL),
            CombatLog.Field("actionId", (long)st.StatusId),
            CombatLog.Field("targetId", st.TargetObjectId),
            CombatLog.Field("observedAtMs", frame.Header.SampledAtMs),
            CombatLog.Field("extraParam", (long)extraParam),
            CombatLog.Field("inPlaceParamChange", true),
        };
        if (_data is not null)
        {
            var statusName = _data.GetStatusName(st.StatusId);
            if (!string.IsNullOrWhiteSpace(statusName))
                fields.Add(CombatLog.Field("actionName", statusName));
        }
        if (st.Stacks is { } stacks)
            fields.Add(CombatLog.Field("stacks", (long)stacks));
        if (st.RemainingMs is > 0 and var durationMs)
            fields.Add(CombatLog.Field("durationMs", durationMs));

        CombatLog.Write(
            CombatLogLevel.Debug,
            CombatLogCategory.Enc,
            "enc.event",
            nameof(CombatRoutineService),
            null,
            fields.ToArray());
    }

    private void EmitActorSnapshotIfDue(in CombatFrame frame)
    {
        if (!_actorSnapshotGate.ShouldLog(frame.Header.SampledAtMs, ActorSnapshotPeriodMs))
            return;

        var items = new List<CombatLogField>(MaxActorSnapshotCount);

        if (frame.Player.ObjectId != 0UL && frame.Player.PositionYalms is { } pp && IsFiniteVec3(pp))
        {
            var pFields = new List<CombatLogField>(7)
            {
                CombatLog.Field("id", frame.Player.ObjectId),
                CombatLog.Field("x", Round3(pp.X)),
                CombatLog.Field("z", Round3(pp.Z)),
                CombatLog.Field("f", Round3(frame.Player.FacingRadians is { } pf && float.IsFinite(pf) ? pf : 0f)),
                CombatLog.Field("tgt", true),
                CombatLog.Field("kind", "player"),
            };
            if (frame.Player.CurrentHp is { } php)
                pFields.Add(CombatLog.Field("hp", (long)php));
            items.Add(CombatLogField.ItemObj(pFields));
        }

        var party = frame.Party.Span;
        for (var i = 0; i < party.Length && items.Count < MaxActorSnapshotCount; i++)
        {
            ref readonly var member = ref party[i];
            if (member.ObjectId == 0UL || member.ObjectId == frame.Player.ObjectId)
                continue;
            if (member.PositionYalms is not { } mp || !IsFiniteVec3(mp))
                continue;

            var mFields = new List<CombatLogField>(7)
            {
                CombatLog.Field("id", member.ObjectId),
                CombatLog.Field("x", Round3(mp.X)),
                CombatLog.Field("z", Round3(mp.Z)),
                CombatLog.Field("f", Round3(member.FacingRadians is { } mf && float.IsFinite(mf) ? mf : 0f)),
                CombatLog.Field("tgt", member.IsTargetable ?? true),
                CombatLog.Field("kind", "player"),
            };
            if (member.CurrentHp is { } mhp)
                mFields.Add(CombatLog.Field("hp", (long)mhp));
            items.Add(CombatLogField.ItemObj(mFields));
        }

        var entities = frame.Entities.Span;
        var hasPlayerPos = frame.Player.PositionYalms is { } playerPos && IsFiniteVec3(playerPos);
        var playerPosVal = hasPlayerPos ? frame.Player.PositionYalms!.Value : default;
        var inCombat = frame.Player.InCombat == true || frame.Encounter.InCombat == true;

        // 第一遍：始终优先记录 Boss、EventObj 与敌对实体，避免不可选中机制实体挤占主实体配额。
        for (var i = 0; i < entities.Length && items.Count < MaxActorSnapshotCount; i++)
        {
            ref readonly var entity = ref entities[i];
            if (entity.ObjectId == 0UL || entity.ObjectId == frame.Player.ObjectId)
                continue;
            if (entity.PositionYalms is not { } ep || !IsFiniteVec3(ep))
                continue;

            string? kind = entity.IsBoss == true
                ? "boss"
                : entity.ObjectKind == EntityObjectKind.EventObj
                    ? "eventobj"
                    : entity.Category == CombatEntityCategory.Hostile
                        ? "helper"
                        : null;
            if (kind is null)
                continue;
            if (entity.IsDead == true && entity.IsBoss != true)
                continue;

            items.Add(BuildActorSnapshotField(in entity, ep, kind));
        }

        // 第二遍：战斗中在场地邻近范围（<= 60y）内补充记录非小队不可选中 BattleNpc 机制实体（如行进骑士/场地机关），
        // 携带 dataId / bnpcNameId / rf 供真机回放识别，并优先可见实体与施法实体且施加上限防止日志膨胀。
        if (inCombat && hasPlayerPos && items.Count < MaxActorSnapshotCount)
        {
            var mechanicLogged = 0;
            for (var pass = 0; pass < 2 && mechanicLogged < MaxUntargetableMechanicActorCount && items.Count < MaxActorSnapshotCount; pass++)
            {
                for (var i = 0; i < entities.Length && mechanicLogged < MaxUntargetableMechanicActorCount && items.Count < MaxActorSnapshotCount; i++)
                {
                    ref readonly var entity = ref entities[i];
                    if (entity.ObjectId == 0UL || entity.ObjectId == frame.Player.ObjectId)
                        continue;
                    if (entity.ObjectKind != EntityObjectKind.BattleNpc
                        || entity.IsTargetable != false
                        || entity.IsBoss == true
                        || entity.Category == CombatEntityCategory.Hostile
                        || entity.IsDead == true)
                    {
                        continue;
                    }
                    if (IsPartyMemberObjectId(entity.ObjectId, party))
                        continue;
                    if (entity.PositionYalms is not { } ep || !IsFiniteVec3(ep))
                        continue;

                    var dx = ep.X - playerPosVal.X;
                    var dz = ep.Z - playerPosVal.Z;
                    if ((dx * dx) + (dz * dz) > UntargetableMechanicActorMaxRangeSq)
                        continue;

                    var isPrimaryVisibleOrCasting = entity.RenderFlags == 0 || entity.IsCasting == true;
                    if (pass == 0 ? !isPrimaryVisibleOrCasting : isPrimaryVisibleOrCasting)
                        continue;

                    items.Add(BuildActorSnapshotField(in entity, ep, "mechanic", includeMechanicMetadata: true));
                    mechanicLogged++;
                }
            }
        }

        if (items.Count == 0)
            return;

        CombatLog.Write(
            CombatLogLevel.Debug,
            CombatLogCategory.Frame,
            "frame.actors",
            nameof(CombatRoutineService),
            null,
            CombatLogField.Arr("actors", items));
    }

    private static CombatLogField BuildActorSnapshotField(
        in EntitySnapshot entity,
        in System.Numerics.Vector3 ep,
        string kind,
        bool includeMechanicMetadata = false)
    {
        var eFields = new List<CombatLogField>(includeMechanicMetadata ? 10 : 8)
        {
            CombatLog.Field("id", entity.ObjectId),
            CombatLog.Field("x", Round3(ep.X)),
            CombatLog.Field("z", Round3(ep.Z)),
            CombatLog.Field("f", Round3(entity.FacingRadians is { } ef && float.IsFinite(ef) ? ef : 0f)),
            CombatLog.Field("tgt", entity.IsTargetable ?? false),
            CombatLog.Field("kind", kind),
        };
        if (entity.CurrentHp is { } ehp)
            eFields.Add(CombatLog.Field("hp", (long)ehp));
        if (entity.DataId > 0u)
            eFields.Add(CombatLog.Field("dataId", (long)entity.DataId));
        if (includeMechanicMetadata)
        {
            if (entity.BattleNpcNameId is > 0u and var bnpcNameId)
                eFields.Add(CombatLog.Field("bnpcNameId", (long)bnpcNameId));
            if (entity.RenderFlags is { } rf)
                eFields.Add(CombatLog.Field("rf", (long)rf));
        }
        return CombatLogField.ItemObj(eFields);
    }

    private static bool IsPartyMemberObjectId(ulong objectId, ReadOnlySpan<PartyMemberSnapshot> party)
    {
        for (var i = 0; i < party.Length; i++)
        {
            if (party[i].ObjectId == objectId)
                return true;
        }
        return false;
    }

    private void ObserveCountdownLog(in CombatFrame frame)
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

    private static void EmitToggleLog(string toggle, bool value, string? source = null, string? rotationKey = null)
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

    private static void EmitDutyModeLog(CombatDutyMode mode, string? source = null, string? rotationKey = null)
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
    private void EmitPipelineFault(Exception exception, long monotonicMs)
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
    private void EmitPublishDiagnostics(long monotonicMs)
    {
        var current = _frames.Diagnostics;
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
    private void EmitHeartbeat(long monotonicMs)
    {
        var emitCombatHeartbeat = CombatLog.IsActive && _combatHeartbeatGate.ShouldLog(monotonicMs, 3_000);
        var combatActive = _auras.IsInCombat() || (IsEnabled && !IsPaused && !IsStopped);
        var emitCoreHeartbeat = _heartbeatGate.ShouldLog(monotonicMs, combatActive ? 3_000 : 30_000);
        if (!emitCoreHeartbeat && !emitCombatHeartbeat)
            return;

        var diagnostics = _frames.Diagnostics;
        var window = _execution.LastWindow;
        var plan = _execution.ActivePlanSnapshot;

        if (emitCombatHeartbeat)
        {
            CombatLog.Info(
                CombatLogCategory.Combat,
                "combat.heartbeat",
                nameof(CombatRoutineService),
                null,
                CombatLog.Field("published", diagnostics.PublishedFrames),
                CombatLog.Field("skipped", diagnostics.SkippedFrames),
                CombatLog.Field("submitted", _execution.SubmittedCount),
                CombatLog.Field("enabled", IsEnabled),
                CombatLog.Field("paused", IsPaused),
                CombatLog.Field("stopped", IsStopped),
                CombatLog.Field("aoeEnabled", IsAoeEnabled),
                CombatLog.Field("burstEnabled", IsBurstEnabled),
                CombatLog.Field("autoMitigation", IsAutoMitigationEnabled),
                CombatLog.Field("dutyMode", DutyMode.ToString()),
                CombatLog.Field("suppressed", _execution.LastHostState.ActionsSuppressed),
                CombatLog.Field("inCombat", _auras.IsInCombat()),
                CombatLog.Field("rotation", _rotation?.Key),
                CombatLog.Field("epoch", _execution.Epoch),
                CombatLog.Field("planState", plan?.State.ToString() ?? "Idle"),
                CombatLog.Field("planKey", plan?.PlanKey),
                CombatLog.Field("stepKey", plan?.StepKey),
                CombatLog.Field("gcdCycle", window.GcdCycle),
                window.GcdRemainingMs.HasValue
                    ? CombatLog.Field("gcdRemainMs", window.GcdRemainingMs.Value)
                    : CombatLog.FieldNull("gcdRemainMs"),
                CombatLog.Field("pullRemainMs", _execution.PullWindowRemainingMs),
                CombatLog.Field("timeline", _timelineCoordinator?.ActiveTimelineName));
        }

        if (!emitCoreHeartbeat)
            return;

        var published = diagnostics.PublishedFrames - _heartbeatDiagnostics.PublishedFrames;
        var skipped = diagnostics.SkippedFrames - _heartbeatDiagnostics.SkippedFrames;
        var (_, skipReason) = DominantSkipReason(_heartbeatDiagnostics, diagnostics);
        _heartbeatDiagnostics = diagnostics;

        // 用单调的累计数，不用 `Attempts.Count`：后者是容量 64 的滚动表，涨到 64 就永远不变了，
        // 一场长一点的仗之后这个字段会一直是 0。
        var attempts = _execution.Attempts;
        var attemptDelta = _execution.SubmittedCount - _observedAttempts;
        _observedAttempts = _execution.SubmittedCount;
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
            + $"enabled={IsEnabled} paused={IsPaused} stopped={IsStopped} aoe={IsAoeEnabled} burst={IsBurstEnabled} autoMit={IsAutoMitigationEnabled} dutyMode={DutyMode} partyPos={PartyPosition} suppressed={_execution.LastHostState.ActionsSuppressed} dead={_client.IsDead} betweenAreas={_auras.IsBetweenAreas()} inCombat={_auras.IsInCombat()} "
            + $"rotation={_rotation?.Key ?? "<none>"} epoch={_execution.Epoch} "
            + $"plan={plan?.State.ToString() ?? "Idle"}/{plan?.PlanKey ?? "-"} step={plan?.StepKey ?? "-"}#{plan?.StepIndex ?? -1} abort={plan?.AbortReason.ToString() ?? "-"} "
            + $"window[{windowText}] last={lastText} lastError={_execution.LastResult.ErrorCode} "
            + $"pull={_execution.PullWindowRemainingMs}ms "
            + $"timeline={_timelineCoordinator?.ActiveTimelineName ?? "<none>"} candidates={_timelineCoordinator?.CandidateCount ?? 0}");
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
    private void EmitGaugeDiagnostics(long monotonicMs)
    {
        var current = _frames.Diagnostics;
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

    // 会话边界重置带键/带状态门控，保留纯时间型 LogPeriodicGate。
    private void ResetGates()
    {
        _skipGate.Reset();
        _gaugeDropGate.Reset();
        _gaugeAnomalyGate.Reset();
        _executionGate.Reset();
        _nativeActionDiagnosticGate.Reset();
        _actionNotUsableGate.Reset();
        _itemNotUsableGate.Reset();
        _resolveMissGate.Reset();
        _targetResolveGate.Reset();
        _declaredTargetGate.Reset();
        _timelineCoordinator?.ResetDispatchGates();
        // 目标准入的两份会话状态：日志门控 + 视线拒绝记忆。不一起清的话，上一个 ACR 挡过的目标
        // 会在新 ACR 的前 400ms 里继续被跳过，而日志里看不出这是跨会话的残留。
        _targetAdmissionLog.Reset();
        _rejections.Reset();
        // 连续跳帧计数是状态而不是门控，但同样不能跨会话留着。
        _consecutiveSkips = 0;
        _burstSuppressedUntilMs = long.MinValue;
        _burstScope = null;
        _burstObservedInCombat = false;
    }
}
