using System.Globalization;
using System.Numerics;
using AEAssist4.CombatReplay;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Jobs.BlackMage;
using AEAssist4.Simulation;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;

namespace AEAssist4.Timeline.Validator.Validation;

/// <summary>
/// 合成回放比较夹具：复用 ReplayInputLoader / ReplayWorldPlayer / SimulatedCombatWorld 推进回放与合成受击，
/// 复用 CombatFramePublisher + CombatScheduler（无头帧驱动）提交动作请求，并按 16ms/33ms/同毫秒双更新/
/// 帧抖动/后台阻塞/高延迟效果（33ms 节奏 + EffectLandDelayMs）六档采集公开可观察事件
/// （输入、请求、动作效果、对本地玩家的可避免受击）。
/// 注意：本夹具不挂载真实职业 ACR 策略，也不消费 WorldHints 机动提示；它仅驱动仅含黑魔 Scathe（156）的
/// 桩 <see cref="CollaborationRotation"/> 与脚本化躲避策略（<see cref="CollaborationReplayPolicy.ShouldDodge"/>），
/// 用于校验比较器指标、帧节奏与负对照逻辑。
/// </summary>
public static class CollaborationReplayHarness
{
    private const uint GcdActionId = 156;
    private static readonly ActionCatalogKey GcdActionKey = new("scathe");
    private static readonly ActionCatalog GcdCatalog = new([BlackMageActions.Scathe]);
    private const float GcdRangeYalms = 25f;
    private const string DefaultPhaseVisit = "p0";

    /// <summary>加载回放并列出冻结输入键（按 Sequence/Kind/ActionId 稳定标识），供场景声明 RequiredInputs 与缺输入对照。</summary>
    public static IReadOnlyList<CollaborationInputDescriptor> DescribeInputs(string replayJson)
    {
        ArgumentNullException.ThrowIfNull(replayJson);
        var timeline = ReplayInputLoader.LoadFromFflogsJson(replayJson);
        var list = new List<CollaborationInputDescriptor>(timeline.Events.Count);
        foreach (var item in timeline.Events)
        {
            list.Add(new CollaborationInputDescriptor(
                InputKeyOf(item),
                item.AtMs,
                item.Kind,
                item.ActionId,
                item.SourceActorId));
        }

        return list;
    }

    /// <summary>运行一次回放观察：构造世界 → 回放推进 → 逐帧发布/调度 → 采集指标与声明机会结论。</summary>
    public static CollaborationRunObservation Run(CollaborationReplayCase scenario, CollaborationReplayRun run)
    {
        ArgumentNullException.ThrowIfNull(scenario);
        ArgumentNullException.ThrowIfNull(run);
        if (scenario.Job != JobId.BlackMage)
            throw new NotSupportedException("Synthetic comparison harness only drives a stub BlackMage Scathe rotation and does not run real job ACR policies.");

        var timeline = ReplayInputLoader.LoadFromFflogsJson(scenario.ReplayJson);
        var appliedInputs = new List<CollaborationInputDescriptor>(timeline.Events.Count);
        var keptEvents = new List<ReplayTimelineEvent>(timeline.Events.Count);
        foreach (var item in timeline.Events)
        {
            var key = InputKeyOf(item);
            if (string.Equals(key, run.DropInputKey, StringComparison.Ordinal))
                continue;
            keptEvents.Add(item);
            appliedInputs.Add(new CollaborationInputDescriptor(key, item.AtMs, item.Kind, item.ActionId, item.SourceActorId));
        }

        var effectiveTimeline = run.DropInputKey is null
            ? timeline
            : new ReplayFightTimeline
            {
                SourceKind = timeline.SourceKind,
                FightKey = timeline.FightKey,
                ReportCode = timeline.ReportCode,
                FightId = timeline.FightId,
                EncounterId = timeline.EncounterId,
                TerritoryId = timeline.TerritoryId,
                ModuleKeyHint = timeline.ModuleKeyHint,
                DutyName = timeline.DutyName,
                DurationMs = timeline.DurationMs,
                InitialWeatherId = timeline.InitialWeatherId,
                Actors = timeline.Actors,
                Events = keptEvents,
                HitRules = timeline.HitRules
            };

        var runId = run.RunId ?? $"{scenario.CaseId}/{scenario.FightKey}";
        var identity = new CollaborationRunIdentity(
            runId,
            run.Variant,
            scenario.CaseId,
            scenario.FightKey,
            scenario.FrameCadence,
            scenario.Job,
            run.JobVersionOverride ?? scenario.JobVersion,
            scenario.HostVersion,
            scenario.ContentVersion,
            scenario.Level,
            scenario.GearSkillSpeed,
            scenario.Seed);

        var playerId = SimulatedPlayer.Default.ObjectId;
        var playerActor = playerId.ToString(CultureInfo.InvariantCulture);
        var world = CreateWorld(scenario);
        var replayPlayer = new ReplayWorldPlayer(
            world,
            effectiveTimeline,
            schedule: null,
            stepMs: 33,
            dropFirstCast: 0,
            drainUnpublishedEvents: false);

        var bossId = FindHostileObjectId(world)
            ?? throw new InvalidOperationException("Replay input has no hostile actor.");
        world.SetCurrentTarget(bossId);
        world.SetUserTargetObservation(TargetObservationOrigin.User, bossId, CombatEntityCategory.Hostile);

        var publisher = new CombatFramePublisher(world, new TargetMemory(), eventCapacity: 256);
        publisher.ConfigureActions(
        [
            new ActionSamplerEntry(GcdActionKey, GcdActionId, (byte)ActionKind.Gcd, (byte)ActionTargetCompatibility.Hostile, false)
        ]);

        var events = new List<CollaborationEvent>();
        foreach (var input in appliedInputs)
        {
            events.Add(new CollaborationEvent(
                new CollaborationEventKey(runId, DefaultPhaseVisit, input.Key, 0, input.SourceActorId.ToString(CultureInfo.InvariantCulture)),
                input.AtMs,
                CollaborationEventKind.Input,
                input.ActionId,
                null,
                true,
                null,
                input.Kind.ToString()));
        }

        var frames = new List<CollaborationFrameSample>();
        var requestOccurrences = new Dictionary<uint, int>();
        var effectOccurrences = new Dictionary<uint, int>();
        var hitOccurrences = new Dictionary<uint, int>();
        var scheduler = new CombatScheduler();
        var gcdCycles = new GcdCycleTracker();
        var host = new CollaborationExecutionHost(
            world,
            bossId,
            (intent, actualId, target, accepted) =>
            {
                var occurrence = requestOccurrences.GetValueOrDefault(actualId);
                requestOccurrences[actualId] = occurrence + 1;
                events.Add(new CollaborationEvent(
                    new CollaborationEventKey(runId, DefaultPhaseVisit, $"request:{actualId}", occurrence, playerActor),
                    world.MonotonicTimeMs,
                    CollaborationEventKind.Request,
                    actualId,
                    target.Kind == ResolvedActionTargetKind.ObjectId ? target.ObjectId : null,
                    accepted));
            });
        var pendingDecision = ResolverResult.NoDecision;
        using var rotation = new CollaborationRotation(() => pendingDecision);

        var hits = new List<CollaborationIncomingHit>(scenario.IncomingHits);
        hits.Sort(static (left, right) => left.AtMs.CompareTo(right.AtMs));
        var hitProcessed = new bool[hits.Count];
        var dodgeHandled = new bool[hits.Count];
        var duplicated = false;
        var frameTimes = BuildFrameTimes(scenario.FrameCadence, scenario.DurationMs);

        foreach (var frameTime in frameTimes)
        {
            replayPlayer.RunTo(frameTime);

            // 闪避策略：只在声明的躲避时刻后移动一次；跳过闪避机会即留在原地让受击落地。
            for (var index = 0; index < hits.Count; index++)
            {
                var hit = hits[index];
                if (dodgeHandled[index] || frameTime < hit.DodgeAtMs)
                    continue;
                dodgeHandled[index] = true;
                if (run.Policy.ShouldDodge(hit))
                    world.SetPlayer(world.Player with { PositionYalms = new Vector3(hit.SafeX, 0f, hit.SafeZ) });
            }

            // 受击落地：命中时刻玩家仍在半径内才向世界发出对本地玩家的 NPC 动作效果（公开可观察受击事件）。
            for (var index = 0; index < hits.Count; index++)
            {
                var hit = hits[index];
                if (hitProcessed[index] || frameTime < hit.AtMs)
                    continue;
                hitProcessed[index] = true;
                if (IsInsideHit(world.Player.PositionYalms, hit))
                {
                    world.EmitNpcActionEffect(
                        bossId,
                        hit.ActionId,
                        targetObjectId: playerId,
                        auxiliaryValue: 0,
                        effectPositionYalms: new Vector3(hit.OriginX, 0f, hit.OriginZ),
                        targetsLocalPlayer: true);
                }
            }

            pendingDecision = frameTime < run.Policy.HoldUntilMs
                ? ResolverResult.NoDecision
                : IntentBuild.Gcd(GcdActionKey);

            var published = publisher.TryPublish(frame =>
            {
                var now = frame.Header.SampledAtMs;
                foreach (var ev in frame.Events.Events.Span)
                {
                    if (ev.Kind != CombatEventKind.ActionEffect)
                        continue;
                    if (ev.ActorObjectId == playerId)
                    {
                        var occurrence = effectOccurrences.GetValueOrDefault(ev.ActionId);
                        effectOccurrences[ev.ActionId] = occurrence + 1;
                        events.Add(new CollaborationEvent(
                            new CollaborationEventKey(runId, DefaultPhaseVisit, $"effect:{ev.ActionId}", occurrence, playerActor),
                            ev.ObservedAtMs,
                            CollaborationEventKind.ActionEffect,
                            ev.ActionId,
                            ev.TargetObjectId,
                            true));
                    }
                    else if (ev.TargetsLocalPlayer || ev.TargetObjectId == playerId)
                    {
                        var occurrence = hitOccurrences.GetValueOrDefault(ev.ActionId);
                        hitOccurrences[ev.ActionId] = occurrence + 1;
                        CollaborationIncomingHit? hit = null;
                        foreach (var candidate in hits)
                            if (candidate.ActionId == ev.ActionId)
                            {
                                hit = candidate;
                                break;
                            }

                        events.Add(new CollaborationEvent(
                            new CollaborationEventKey(runId, DefaultPhaseVisit, $"hit:{ev.ActionId}", occurrence, ev.ActorObjectId.ToString(CultureInfo.InvariantCulture)),
                            ev.ObservedAtMs,
                            CollaborationEventKind.AvoidableHit,
                            ev.ActionId,
                            ev.TargetObjectId ?? playerId,
                            true,
                            hit?.Amount,
                            hit?.OpportunityId));
                    }
                }

                var requestsBefore = host.Requests;
                scheduler.ExecuteFrame(frame, BuildHostState(world, now, gcdCycles), host, rotation, enabled: true, paused: false);
                if (run.Policy.DuplicateFirstRequest && !duplicated && host.Requests > requestsBefore)
                {
                    host.DuplicateLastRequest();
                    duplicated = true;
                }

                var player = world.Player;
                var casting = world.CastTotalMs is not null;
                var gcdActive = world.GetRemainingGCDMs() > 0f || casting;
                var bossTargetable = TryGetBossState(world, bossId, out var bossPosition);
                var legalTarget = bossTargetable
                    && world.Encounter.InCombat == true
                    && !player.IsDead
                    && world.CurrentTargetObjectId == bossId
                    && PlanarDistance(player.PositionYalms.X, player.PositionYalms.Z, bossPosition.X, bossPosition.Z) <= GcdRangeYalms;
                var blocker = !legalTarget
                    ? CollaborationBlocker.NoLegalTarget
                    : world.AnimationLock > 0f
                        ? CollaborationBlocker.AnimationLock
                        : CollaborationBlocker.None;
                var falseStop = legalTarget && !gcdActive && blocker == CollaborationBlocker.None;
                frames.Add(new CollaborationFrameSample(
                    now,
                    player.PositionYalms.X,
                    player.PositionYalms.Z,
                    gcdActive,
                    legalTarget,
                    falseStop,
                    blocker,
                    host.Requests > requestsBefore,
                    legalTarget,
                    casting));
            });

            if (!published)
                throw new InvalidOperationException($"Frame at {frameTime}ms was not published.");
        }

        events.Sort(static (left, right) =>
        {
            var cmp = left.AtMs.CompareTo(right.AtMs);
            return cmp != 0 ? cmp : left.Key.CompareTo(right.Key);
        });

        var latencySamples = PairLatencySamples(events, playerActor, GcdActionId);
        var opportunityResults = EvaluateOpportunities(scenario, events, frames, playerActor, GcdActionId);
        var seconds = scenario.DurationMs / 1000.0;
        var totalDamage = (double)world.TotalDamageDealt;
        var rpps = seconds > 0 ? totalDamage / seconds : 0;

        return new CollaborationRunObservation(
            identity,
            events,
            frames,
            scenario.Opportunities,
            opportunityResults,
            appliedInputs.Select(static input => input.Key).ToArray(),
            scenario.RequiredInputs,
            latencySamples,
            rpps,
            totalDamage,
            scenario.DurationMs);
    }

    /// <summary>构造六档帧时间表（毫秒，非递减；同毫秒双更新含连续相同时间戳）。</summary>
    public static IReadOnlyList<long> BuildFrameTimes(string cadence, long durationMs)
    {
        if (durationMs <= 0)
            throw new ArgumentOutOfRangeException(nameof(durationMs), durationMs, "Duration must be positive.");

        var times = new List<long>();
        switch (cadence)
        {
            case CollaborationFrameCadences.Fixed16Ms:
                for (long t = 0; t < durationMs; t += 16)
                    times.Add(t);
                break;
            case CollaborationFrameCadences.Fixed33Ms:
            case CollaborationFrameCadences.HighLatencyInput:
                for (long t = 0; t < durationMs; t += 33)
                    times.Add(t);
                break;
            case CollaborationFrameCadences.SameMillisecondDoubleUpdate:
                for (long t = 0; t < durationMs; t += 33)
                {
                    times.Add(t);
                    times.Add(t);
                }

                break;
            case CollaborationFrameCadences.Jitter:
                {
                    long[] gaps = [7, 19, 11, 29, 13, 23, 5, 37];
                    long t = 0;
                    var index = 0;
                    while (t < durationMs)
                    {
                        times.Add(t);
                        t += gaps[index % gaps.Length];
                        index++;
                    }

                    break;
                }
            case CollaborationFrameCadences.BackgroundBlocking:
                for (long t = 0; t < durationMs; t += 16)
                    if (!InBlockingWindow(t))
                        times.Add(t);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(cadence), cadence, "Unknown frame cadence.");
        }

        if (times.Count == 0 || times[^1] != durationMs)
            times.Add(durationMs);
        return times;
    }

    private static bool InBlockingWindow(long atMs) => (atMs > 1000 && atMs < 1400) || (atMs > 3000 && atMs < 3700);

    private static string InputKeyOf(ReplayTimelineEvent item) =>
        FormattableString.Invariant($"input:{item.Sequence}:{item.Kind}:{item.ActionId}");

    private static SimulatedCombatWorld CreateWorld(CollaborationReplayCase scenario)
    {
        var jobDefinition = JobCatalog.For(scenario.Job)
            ?? throw new InvalidOperationException($"Missing job definition for {scenario.Job}.");
        var world = new SimulatedCombatWorld { EffectLandDelayMs = scenario.EffectLandDelayMs };
        world.DeclareProcSeed((ulong)scenario.Seed);
        world.SetPlayer(SimulatedPlayer.Default with
        {
            Job = scenario.Job,
            Level = scenario.Level,
            Role = JobRoleFacts.RoleOf(scenario.Job)
        });
        if (scenario.GearSkillSpeed > 0)
            world.SetSpellSpeed(scenario.GearSkillSpeed);
        world.DeclareParty(SimulatedPartySpec.Default);
        world.DeclareRange(jobDefinition.World.ActionsForLevel(scenario.Level));
        world.DeclareGaugeRules([.. jobDefinition.World.GaugeRules]);
        world.DeclareDamageModifiers([.. jobDefinition.World.DamageModifiers]);
        world.DeclareRateModifiers([.. jobDefinition.World.RateModifiers]);
        world.DeclarePotencyScalings([.. jobDefinition.World.PotencyScalings]);
        world.DeclareLinearPotencyScalings([.. jobDefinition.World.LinearPotencyScalings]);
        world.DeclareHitScalings([.. jobDefinition.World.HitScalings]);
        if (jobDefinition.World.Potion is { } potion)
        {
            world.Declare(potion);
            world.SetPotionItemId(potion.ActionId);
        }

        if (scenario.Job != JobId.BlueMage)
            world.SetGauge(jobDefinition.World.CreateGaugeModel().GetPayload());
        world.SetEncounter(world.Encounter with
        {
            InCombat = true,
            CombatElapsedMs = 0,
            DutyState = DutyState.InProgress,
            IsDutyStarted = true,
            IsHighEndDuty = true
        });
        return world;
    }

    private static ulong? FindHostileObjectId(SimulatedCombatWorld world)
    {
        foreach (var entity in world.Entities)
            if (entity.Snapshot.Category == CombatEntityCategory.Hostile)
                return entity.Snapshot.ObjectId;
        return null;
    }

    private static bool TryGetBossState(SimulatedCombatWorld world, ulong bossId, out Vector3 position)
    {
        foreach (var entity in world.Entities)
        {
            if (entity.Snapshot.ObjectId != bossId)
                continue;
            position = entity.Snapshot.PositionYalms ?? Vector3.Zero;
            return entity.Snapshot.IsTargetable == true
                && entity.Snapshot.IsDead != true
                && (entity.Snapshot.CurrentHp is null or > 0);
        }

        position = Vector3.Zero;
        return false;
    }

    private static bool IsInsideHit(Vector3 playerPosition, CollaborationIncomingHit hit) =>
        PlanarDistance(playerPosition.X, playerPosition.Z, hit.OriginX, hit.OriginZ) <= hit.RadiusYalms;

    private static double PlanarDistance(float ax, float az, float bx, float bz)
    {
        var dx = (double)ax - bx;
        var dz = (double)az - bz;
        return Math.Sqrt((dx * dx) + (dz * dz));
    }

    private static ExecutionHostState BuildHostState(SimulatedCombatWorld world, long nowMs, GcdCycleTracker gcdCycles)
    {
        var gcdRemaining = world.GetRemainingGCDMs();
        var gcdDuration = world.GetGCDDurationMs();
        return new ExecutionHostState(
            nowMs,
            world.Player.ObjectId,
            gcdRemaining,
            gcdDuration,
            world.AnimationLock,
            world.CastTotalMs is not null,
            MaxWeaves: 2,
            GcdCycle: gcdCycles.Advance(nowMs, gcdRemaining, gcdDuration));
    }

    private static IReadOnlyList<long> PairLatencySamples(
        IReadOnlyList<CollaborationEvent> events,
        string playerActor,
        uint gcdActionId)
    {
        var effects = new List<CollaborationEvent>();
        var requests = new List<CollaborationEvent>();
        foreach (var item in events)
        {
            if (item.Kind == CollaborationEventKind.ActionEffect
                && item.ActionId == gcdActionId
                && string.Equals(item.Key.Actor, playerActor, StringComparison.Ordinal))
                effects.Add(item);
            else if (item.Kind == CollaborationEventKind.Request && item.Accepted)
                requests.Add(item);
        }

        var used = new bool[effects.Count];
        var samples = new List<long>(Math.Min(effects.Count, requests.Count));
        foreach (var request in requests)
        {
            for (var index = 0; index < effects.Count; index++)
            {
                if (used[index] || effects[index].AtMs < request.AtMs)
                    continue;
                used[index] = true;
                samples.Add(effects[index].AtMs - request.AtMs);
                break;
            }
        }

        return samples;
    }

    private static IReadOnlyList<CollaborationOpportunityResult> EvaluateOpportunities(
        CollaborationReplayCase scenario,
        IReadOnlyList<CollaborationEvent> events,
        IReadOnlyList<CollaborationFrameSample> frames,
        string playerActor,
        uint gcdActionId)
    {
        var results = new List<CollaborationOpportunityResult>(scenario.Opportunities.Count);
        foreach (var opportunity in scenario.Opportunities)
        {
            if (opportunity.Kind == CollaborationOpportunityKind.GcdActionWindow)
            {
                var effects = 0;
                foreach (var item in events)
                    if (item.Kind == CollaborationEventKind.ActionEffect
                        && item.ActionId == gcdActionId
                        && string.Equals(item.Key.Actor, playerActor, StringComparison.Ordinal)
                        && item.AtMs >= opportunity.WindowStartMs
                        && item.AtMs <= opportunity.WindowEndMs)
                        effects++;
                if (effects >= Math.Max(1, opportunity.MinCount))
                {
                    results.Add(new CollaborationOpportunityResult(opportunity.OpportunityId, CollaborationCoverageState.ResultMatched, $"{effects} gcd effect(s)"));
                    continue;
                }

                var anyLegal = false;
                foreach (var frame in frames)
                    if (frame.LegalTarget && frame.AtMs >= opportunity.WindowStartMs && frame.AtMs <= opportunity.WindowEndMs)
                        anyLegal = true;
                var anyRequest = false;
                foreach (var item in events)
                    if (item.Kind == CollaborationEventKind.Request && item.AtMs >= opportunity.WindowStartMs && item.AtMs <= opportunity.WindowEndMs)
                        anyRequest = true;
                var state = !anyLegal
                    ? CollaborationCoverageState.ConditionNotMet
                    : anyRequest
                        ? CollaborationCoverageState.Triggered
                        : CollaborationCoverageState.NotProvided;
                results.Add(new CollaborationOpportunityResult(
                    opportunity.OpportunityId,
                    state,
                    FormattableString.Invariant($"effects={effects} anyLegal={anyLegal} anyRequest={anyRequest}")));
            }
            else
            {
                CollaborationEvent? hit = null;
                foreach (var item in events)
                {
                    if (item.Kind != CollaborationEventKind.AvoidableHit
                        || !string.Equals(item.Label, opportunity.OpportunityId, StringComparison.Ordinal)
                        || item.AtMs < opportunity.WindowStartMs
                        || item.AtMs > opportunity.WindowEndMs)
                        continue;
                    hit = item;
                    break;
                }

                results.Add(hit is null
                    ? new CollaborationOpportunityResult(opportunity.OpportunityId, CollaborationCoverageState.ResultMatched, "no avoidable hit")
                    : new CollaborationOpportunityResult(
                        opportunity.OpportunityId,
                        CollaborationCoverageState.ResultMismatched,
                        FormattableString.Invariant($"hit action={hit.ActionId} at={hit.AtMs}")));
            }
        }

        return results;
    }

    /// <summary>无头 rotation 替身：每帧返回由夹具旋钮决定的一个 GCD 意图或 NoDecision。</summary>
    private sealed class CollaborationRotation : IRotationCallbackHost
    {
        private readonly Func<ResolverResult> _resolve;

        public CollaborationRotation(Func<ResolverResult> resolve) => _resolve = resolve;

        public string Name => "collaboration-headless";

        public string Author => "AEAssist4";

        public IReadOnlyList<ResolverRegistration> ResolverRegistrations { get; } = [new ResolverRegistration("resolver", ResolverLane.Gcd)];

        public ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch) => _resolve();

        public void Dispose()
        {
        }
    }

    /// <summary>执行宿主替身：锁定黑魔 Scathe 目标并把通过调度门的请求真实提交给模拟世界。</summary>
    private sealed class CollaborationExecutionHost : IActionExecutionHost
    {
        private readonly SimulatedCombatWorld _world;
        private readonly ulong _targetId;
        private readonly Action<ActionIntent, uint, ResolvedActionTarget, bool> _onRequest;
        private ActionIntent _lastIntent;
        private ResolvedActionTarget _lastTarget;
        private uint _lastActualId;

        public CollaborationExecutionHost(
            SimulatedCombatWorld world,
            ulong targetId,
            Action<ActionIntent, uint, ResolvedActionTarget, bool> onRequest)
        {
            _world = world;
            _targetId = targetId;
            _onRequest = onRequest;
        }

        public FrozenSubmission Freeze(ActionIntent intent, CombatFrame frame)
        {
            if (!GcdCatalog.TryGetEntry(intent.ActionKey, out var entry))
                return new FrozenSubmission(ContractErrorCode.ActionUnavailable, 0, null);
            return new FrozenSubmission(ContractErrorCode.None, entry.CanonicalId, ResolvedActionTarget.ForObjectId(_targetId));
        }

        public ContractErrorCode ValidateLive(ActionIntent intent, uint actualId, ResolvedActionTarget target)
        {
            if (target.Kind != ResolvedActionTargetKind.ObjectId)
                return ContractErrorCode.TargetUnavailable;
            if (!_world.TryGetEntity(target.ObjectId, out var entity)
                || entity.Snapshot.IsTargetable != true
                || entity.Snapshot.IsDead == true)
                return ContractErrorCode.TargetUnavailable;
            return ContractErrorCode.None;
        }

        public bool Request(ActionIntent intent, uint actualId, ResolvedActionTarget target)
        {
            Requests++;
            _lastIntent = intent;
            _lastActualId = actualId;
            _lastTarget = target;
            var kind = intent.Kind == ActionKind.Potion ? NativeActionKind.Potion : NativeActionKind.Action;
            var succeeded = _world.TryUseAction(actualId, kind, target).Succeeded;
            _onRequest(intent, actualId, target, succeeded);
            return succeeded;
        }

        public int Requests { get; private set; }

        /// <summary>负对照：同一帧内对最后一个请求再发一次相同动作请求（真实经过世界校验，通常被拒绝但已构成重复请求）。</summary>
        public void DuplicateLastRequest()
        {
            if (_lastActualId == 0)
                return;
            var kind = _lastIntent.Kind == ActionKind.Potion ? NativeActionKind.Potion : NativeActionKind.Action;
            var succeeded = _world.TryUseAction(_lastActualId, kind, _lastTarget).Succeeded;
            _onRequest(_lastIntent, _lastActualId, _lastTarget, succeeded);
        }
    }
}
