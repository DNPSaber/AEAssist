using System.Diagnostics;
using System.Numerics;
using AEAssist4.CombatReplay.Adjudication;
using AEAssist4.CombatReplay.Data;
using AEAssist4.CombatReplay.Waymarks;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;

namespace AEAssist4.CombatReplay.Engine;

/// <summary>
/// 三引擎无伤害闭环仿真内核：
/// 通过 <see cref="CoreEntry.Initialize(IServiceCollection, Action{IServiceCollection}?)"/> 驱动单一宿主 DI 实例
/// （<see cref="MechanicsCoordinator"/>、<see cref="EncounterHost"/>、<see cref="MechanicsWorldHintsChannel"/>、
/// <see cref="TimelineSessionCoordinator"/> 与 <see cref="CombatRoutineService"/>），
/// 将每帧 Boss 事件通过 <see cref="ReplayCombatEventCapture"/> 同步投递至同一 <see cref="CombatFrame"/>，
/// 直接复用 <see cref="DeterministicDelayedTacticalExecutor"/> 与 <see cref="ClientPositionPacketQuantizer"/>，
/// 彻底消灭双份脑裂与假几何。
/// </summary>
public sealed class TriEngineReplayRunner
{
    private const long BaseSimTimeMs = 1_000L;
    private const float DefaultMoveSpeed = 6.0f;
    private const float SprintMoveSpeed = 7.8f;
    private const float SprintDurationSec = 10.0f;
    private const float SprintCooldownSec = 60.0f;
    private const float DefaultBossMeleeBonus = 3.0f;

    // 进程级单实例门禁：CoreEntry.Initialize 会写入静态 App 服务定位器，不可并发创建两个宿主实例。
    private static readonly SemaphoreSlim HostInitGate = new(1, 1);

    /// <summary>对给定 <see cref="EncounterTape"/> 执行三引擎无伤害闭环回放。</summary>
    public TriEngineReplayReport Run(EncounterTape tape, TriEngineReplayOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(tape);
        options ??= new TriEngineReplayOptions();

        HostInitGate.Wait();
        try
        {
            return RunCore(tape, options);
        }
        finally
        {
            HostInitGate.Release();
        }
    }

    private static TriEngineReplayReport RunCore(EncounterTape tape, TriEngineReplayOptions options)
    {
        var wallSw = Stopwatch.StartNew();
        var timeline = tape.Timeline;
        var stepMs = Math.Max(10L, options.StepMs);
        var stepSec = stepMs * 0.001f;
        var totalDurationMs = options.MaxSimDurationMs > 0
            ? Math.Min(Math.Max(stepMs, timeline.DurationMs), options.MaxSimDurationMs)
            : Math.Max(stepMs, timeline.DurationMs);

        // 1. 选择 0 死亡替换目标（允许跨职业替身）。
        var substitution = SubstitutionTargetSelector.Select(
            tape,
            requestedJobId: options.RequestedJobId,
            explicitActorId: options.ExplicitTargetActorId,
            explicitPosition: options.ExplicitPartyPosition);

        var subJob = substitution.SubstituteJobId;
        var subRole = ReplayInputLoader.ResolveJobRole(subJob);
        var subPos = substitution.Target.PartyPosition != PartyPosition.None
            ? substitution.Target.PartyPosition
            : PartyPosition.D1;

        var effectiveSelection = ResolveStrategySelection(options);
        var effectivePresetId = !string.IsNullOrWhiteSpace(effectiveSelection?.StrategyId)
            ? effectiveSelection.StrategyId
            : MechanicsSettings.StrategyProfileGame8;
        var resolvedModuleKey = !string.IsNullOrWhiteSpace(options.ModuleKey)
            ? options.ModuleKey!.Trim()
            : (!string.IsNullOrWhiteSpace(tape.EncounterKey) ? tape.EncounterKey : "auto");

        // 2. 加载纯 JSON data/duties/ 目录并填充真实动作几何（绝不使用 EmptyActionGeometryData）。
        var dutiesDir = ReplayActionGeometryFactory.ResolveDutiesDirectory(options.DutiesDirectory);
        var dutyCatalog = new DutyDataCatalog();
        if (!string.IsNullOrWhiteSpace(dutiesDir) && Directory.Exists(dutiesDir))
            dutyCatalog.LoadFromDirectory(dutiesDir);

        // 3. 构建无伤害模式世界（SimulationMode.MechanicsOnly）。
        var world = new SimulatedCombatWorld
        {
            Mode = SimulationMode.MechanicsOnly,
            EnforcePositionals = subRole == JobRole.MeleeDps,
            RecordDiagnostics = true,
        };

        var actorById = new Dictionary<long, ReplayActorTrack>(timeline.Actors.Count);
        var allyTracks = new List<ReplayActorTrack>(8);
        var worldTracks = new List<ReplayActorTrack>(timeline.Actors.Count);
        foreach (var track in timeline.Actors)
        {
            actorById[track.ActorId] = track;
            if (track.Kind == ReplayEntityKind.Player)
            {
                if (track.ActorId != substitution.Target.ActorId)
                    allyTracks.Add(track);
            }
            else
            {
                worldTracks.Add(track);
            }
        }

        var selfTrack = substitution.Ghost.OriginalTrack;
        var selfObjectId = selfTrack?.ObjectId ?? 0x1000_0001UL;
        var startXZ = Vector2.Zero;
        var startFacing = 0f;
        if (selfTrack is not null)
            SparseTrajectoryReconstructor.SamplePoseClamped(selfTrack, 0L, out startXZ, out startFacing, out _, out _, out _);

        var playerPos = new Vector3(startXZ.X, 0f, startXZ.Y);
        var playerFacing = startFacing;

        world.SetPlayer(SimulatedPlayer.Default with
        {
            ObjectId = selfObjectId,
            Job = subJob,
            Role = subRole,
            Level = 100,
            PositionYalms = playerPos,
            FacingRadians = playerFacing,
            IsMoving = false,
        });

        // 使用 JobCatalog 真实区分 GCD / oGCD（彻底消灭 >= 1800ms 猜测）。
        var gcdActionIds = new HashSet<uint>();
        var gcdRecastByActionId = new Dictionary<uint, long>();
        var jobDef = JobCatalog.For(subJob);
        if (jobDef is not null)
        {
            var jobActions = jobDef.World.ActionsForLevel(100);
            world.DeclareRange(jobActions);
            foreach (var spec in jobActions)
            {
                if (spec.Kind == SimulatedActionKind.Gcd)
                {
                    gcdActionIds.Add(spec.ActionId);
                    gcdRecastByActionId[spec.ActionId] = Math.Max(500L, (long)MathF.Round(spec.RecastMs));
                }
            }

            if (jobDef.World.Potion is { } potion)
            {
                world.Declare(potion);
                world.SetPotionItemId(potion.ActionId);
            }

            world.SetGauge(jobDef.World.CreateGaugeModel().GetPayload());
        }

        var filteredRaidBuffs = tape.PartyRaidBuffs
            .Where(w => w.SourceActorId != substitution.Target.ActorId)
            .ToList();
        var supportWindows = filteredRaidBuffs
            .Select(static w => new SimulatedSupportWindow(w.StartMs, w.EndMs))
            .ToArray();
        if (supportWindows.Length > 0)
            world.DeclareParty(SimulatedPartySpec.Default with { SupportWindows = supportWindows });

        world.SetEncounter(world.Encounter with
        {
            InCombat = true,
            InBossBattle = true,
            DutyState = DutyState.InProgress,
            IsHighEndDuty = true,
            TerritoryId = timeline.TerritoryId,
            WeatherId = timeline.InitialWeatherId,
        });

        var tempConfigDir = Path.Combine(Path.GetTempPath(), "ae-combat-replay-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempConfigDir);

        var clock = new ReplayComputeClock();
        var simNowMs = BaseSimTimeMs;
        var hasActiveWaymarks = !options.DisableWaymarks && tape.Waymarks is { HasAnyActive: true };
        var waymarkSource = options.DisableWaymarks ? "disabled" : (hasActiveWaymarks ? tape.WaymarkSource : "none");

        // 直接复用 AEAssist4.Mechanics 共享仿真原语（零复制）。
        using var delayedExecutor = new DeterministicDelayedTacticalExecutor(() => simNowMs, kernel: null, defaultLatencyMs: options.SimulatedComputeLatencyMs);
        var quantizer = new ClientPositionPacketQuantizer(options.NetworkProfile);
        var eventCapture = new ReplayCombatEventCapture();
        eventCapture.Start();

        var host = new MockDalamudHost(world, tempConfigDir);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);

        try
        {
            using var core = CoreEntry.Initialize(services, overrides =>
            {
                overrides.AddSingleton(world);
                SimulatorEnvironment.Apply(overrides, world);
                overrides.AddSingleton<AEAssist4.Mechanics.IComputeClock>(clock);
                overrides.AddSingleton<IMemApiCombatEventCapture>(eventCapture);
                overrides.AddSingleton<ICombatHotkeyInput>(new TriReplayHotkeyInput());
            });

            // 填充真实/离线动作几何表到 DI 的 MockMemApiData。
            if (App.Resolve<IMemApiData>() is MockMemApiData mockData && dutyCatalog.Count > 0)
                ReplayActionGeometryFactory.PopulateFromCatalog(mockData, dutyCatalog, timeline.TerritoryId);

            // 注入可选场地标点。
            if (App.Resolve<IMemApiFieldMarkers>() is MockMemApiFieldMarkers mockMarkers)
            {
                if (hasActiveWaymarks)
                    mockMarkers.Load(tape.Waymarks!.ToFieldMarkerStates());
                else
                    mockMarkers.ClearAll();
            }

            // 配置单一宿主 DI 的 Mechanics 模块（绝不再 new 第二份竞争实例）。
            var config = App.Resolve<Configuration>();
            config.Probe.Enabled = false;
            config.Mechanics.Enabled = options.EnableTrust;
            config.Mechanics.AsyncSolverEnabled = options.AsyncSolverEnabled;
            config.Mechanics.Radar.Enabled = options.EnableTrust; // 供回放帧读取合并后危险快照。
            config.Mechanics.Coop.ForceHumanPartyMode = true;
            config.Mechanics.CustomDutiesDirectory = dutiesDir ?? string.Empty;
            config.Mechanics.ActiveStrategyProfileId = NormalizeGlobalStrategyId(effectivePresetId);
            if (effectiveSelection is not null && !string.IsNullOrWhiteSpace(resolvedModuleKey))
                config.Mechanics.EncounterStrategies[resolvedModuleKey] = CloneSelection(effectiveSelection);

            var coordinator = App.Resolve<MechanicsCoordinator>();
            var encounterHost = App.Resolve<EncounterHost>();
            var combatService = App.Resolve<CombatRoutineService>();

            // 可选加载真实 ACR 包。
            var acrLoaded = false;
            string? loadedRotationId = null;
            if (options.EnableAcr && !string.IsNullOrWhiteSpace(options.AcrDirectory) && Directory.Exists(options.AcrDirectory))
            {
                var manager = App.Resolve<RotationManager>();
                manager.SetAcrRootDirectory(options.AcrDirectory);
                manager.ReloadAll();

                var candidates = manager.Snapshot.LoadedRotations;
                var picked = candidates.FirstOrDefault(r =>
                    !string.IsNullOrWhiteSpace(options.RotationId)
                    && string.Equals(r.Identity.RotationId.Value, options.RotationId, StringComparison.OrdinalIgnoreCase))
                    ?? candidates.FirstOrDefault(r => r.SupportedJobs.Contains(subJob));

                if (picked is not null && manager.SelectRotationByKey(picked.Key))
                {
                    acrLoaded = true;
                    loadedRotationId = picked.Identity.RotationId.Value;
                    combatService.IsEnabled = true;
                    combatService.IsBurstEnabled = true;
                    combatService.IsAoeEnabled = true;
                    combatService.PartyPositionOverride = subPos;
                }
            }

            // 按 EncounterTimelineLoader 真实目录规范落盘并显式激活；只有真实加载成功才上报 TimelineLoaded = true。
            var timelineLoaded = false;
            if (options.EnableTimeline && !string.IsNullOrWhiteSpace(options.JobTimelineJson))
            {
                timelineLoaded = TryStageAndActivateTimeline(
                    tempConfigDir,
                    timeline.TerritoryId,
                    loadedRotationId ?? "replay",
                    options.EncounterTimelineJson,
                    options.JobTimelineJson,
                    combatService);
            }

            var adjudicator = new MechanicAdjudicator();
            var previousHazards = new List<HazardPrimitive>(32);
            var activeStatuses = new Dictionary<(ulong Target, uint StatusId), (ulong Source, uint StatusId, long ExpireAtMs, byte Stacks, ushort ExtraParam)>();
            var activeRaidBuffKeys = new HashSet<(ulong Target, uint StatusId)>();
            var worldStatusCopyBuf = new StatusSnapshot[SimulatedCombatWorld.StatusCapacity];
            var activeCasts = new Dictionary<ulong, (uint ActionId, long EndAtMs)>();
            var downlinkQueue = new List<(long DeliverAtMs, CombatEvent Event)>(32);
            var bossTrack = worldTracks.FirstOrDefault(static t => t.Kind == ReplayEntityKind.Boss);

            var traceFrames = options.CaptureFrameTrace
                ? new List<TriReplayFrameSnapshot>((int)(totalDurationMs / stepMs / Math.Max(1, options.TraceSampleEveryTicks)) + 4)
                : null;
            var bossTrackBars = new List<GanttBarItem>(64);
            var timelineBars = new List<GanttBarItem>(32);
            var substituteCastBars = new List<GanttBarItem>(256);

            var eventCursor = 0;
            var lastUseLogCursor = 0;
            var lastMoveInterruptCount = 0;
            var displacementActionsApplied = 0;
            var sprintActivations = 0;
            var sprintBuffRemSec = 0f;
            var sprintCooldownRemSec = 0f;
            var totalMoveDistance = 0.0;
            var bossTargetableSec = 0.0;
            var outOfRangeLossMs = 0L;
            var actionsInRaidBuff = 0;
            var realGcdCount = 0;
            long tickIndex = 0L;
            bool wipedEarly = false;
            long? wipedAtMs = null;

            var frameActionEffects = new List<ReplayTimelineEvent>(8);
            var frameEventsBuf = new List<CombatEvent>(16);

            for (long elapsedMs = 0L; elapsedMs <= totalDurationMs; elapsedMs += stepMs)
            {
                tickIndex++;
                simNowMs = BaseSimTimeMs + elapsedMs;
                clock.SetNowMs(simNowMs);
                if (elapsedMs > 0L)
                    world.Advance(stepMs);

                delayedExecutor.FlushDueDeliveries(simNowMs);
                PruneExpired(activeCasts, activeStatuses, elapsedMs, world);
                if (sprintCooldownRemSec > 0f)
                    sprintCooldownRemSec = MathF.Max(0f, sprintCooldownRemSec - stepSec);
                if (sprintBuffRemSec > 0f)
                    sprintBuffRemSec = MathF.Max(0f, sprintBuffRemSec - stepSec);

                // (a) 收集外生事件并应用下行延迟 + 确定性抖动（落实 DownlinkLatencyMs 与 ServerTickJitterMaxMs）。
                frameActionEffects.Clear();
                ushort ordinal = 0;

                while (eventCursor < timeline.Events.Count && timeline.Events[eventCursor].AtMs <= elapsedMs)
                {
                    var te = timeline.Events[eventCursor++];
                    var srcObjId = ResolveObjectId(te.SourceActorId, actorById, selfObjectId);
                    var tgtObjId = te.TargetActorId.HasValue
                        ? ResolveObjectId(te.TargetActorId.Value, actorById, selfObjectId)
                        : (ulong?)null;
                    var deliverAtMs = quantizer.ComputeDownlinkArrivalMs(simNowMs, te.ActionId, (int)te.Sequence);

                    switch (te.Kind)
                    {
                        case ReplayTimelineEventKind.CastStarted:
                            if (!actorById.TryGetValue(te.SourceActorId, out var cSrc) || cSrc.Kind != ReplayEntityKind.Player)
                            {
                                var dur = te.CastDurationMs ?? 3_000L;
                                activeCasts[srcObjId] = (te.ActionId, te.AtMs + dur);
                                bossTrackBars.Add(new GanttBarItem(te.AtMs, te.AtMs + dur, te.Label ?? $"Cast {te.ActionId}", te.ActionId, "boss-cast"));
                                downlinkQueue.Add((deliverAtMs, new CombatEvent(CombatEventKind.CastStarted, srcObjId, te.ActionId, simNowMs, ++ordinal, (ulong)te.Sequence, tgtObjId)));
                            }
                            break;

                        case ReplayTimelineEventKind.ActionEffect:
                            frameActionEffects.Add(te);
                            if (!actorById.TryGetValue(te.SourceActorId, out var aeSrc) || aeSrc.Kind != ReplayEntityKind.Player)
                                downlinkQueue.Add((deliverAtMs, new CombatEvent(CombatEventKind.ActionEffect, srcObjId, te.ActionId, simNowMs, ++ordinal, (ulong)te.Sequence, tgtObjId, AuxiliaryValue: te.AuxValue)));
                            break;

                        case ReplayTimelineEventKind.StatusApplied:
                            var stTarget = tgtObjId ?? srcObjId;
                            var stDur = te.DurationMs ?? 15_000L;
                            var stStacks = (byte)Math.Clamp(te.AuxValue, 1u, 255u);
                            activeStatuses[(stTarget, te.ActionId)] = (srcObjId, te.ActionId, te.AtMs + stDur, stStacks, 0);
                            world.ApplyNpcStatus(stTarget, te.ActionId, srcObjId, stDur, stStacks);
                            downlinkQueue.Add((deliverAtMs, new CombatEvent(CombatEventKind.StatusApplied, srcObjId, te.ActionId, simNowMs, ++ordinal, (ulong)te.Sequence, stTarget, AuxiliaryValue: te.AuxValue)));
                            break;

                        case ReplayTimelineEventKind.StatusRemoved:
                            var rmTarget = tgtObjId ?? srcObjId;
                            activeStatuses.Remove((rmTarget, te.ActionId));
                            world.RemoveNpcStatus(rmTarget, te.ActionId);
                            downlinkQueue.Add((deliverAtMs, new CombatEvent(CombatEventKind.StatusRemoved, srcObjId, te.ActionId, simNowMs, ++ordinal, (ulong)te.Sequence, rmTarget)));
                            break;

                        case ReplayTimelineEventKind.Headmarker:
                            downlinkQueue.Add((deliverAtMs, new CombatEvent(CombatEventKind.Headmarker, srcObjId, te.ActionId, simNowMs, ++ordinal, (ulong)te.Sequence, tgtObjId, AuxiliaryValue: te.AuxValue)));
                            break;

                        case ReplayTimelineEventKind.Tether:
                            downlinkQueue.Add((deliverAtMs, new CombatEvent(CombatEventKind.Tether, srcObjId, te.ActionId, simNowMs, ++ordinal, (ulong)te.Sequence, tgtObjId, AuxiliaryValue: te.AuxValue)));
                            break;

                        case ReplayTimelineEventKind.NpcYell:
                            downlinkQueue.Add((deliverAtMs, new CombatEvent(CombatEventKind.NpcYell, srcObjId, te.ActionId, simNowMs, ++ordinal, (ulong)te.Sequence, tgtObjId, AuxiliaryValue: te.AuxValue)));
                            break;

                        case ReplayTimelineEventKind.WeatherChanged:
                            world.SetEncounter(world.Encounter with { WeatherId = (byte)Math.Clamp(te.AuxValue, 1u, 255u) });
                            break;
                    }
                }

                // 投递已到达客户端的 Boss 事件到单一 DI 的 ReplayCombatEventCapture（三引擎同帧共享）。
                frameEventsBuf.Clear();
                for (var q = downlinkQueue.Count - 1; q >= 0; q--)
                {
                    if (downlinkQueue[q].DeliverAtMs <= simNowMs)
                    {
                        frameEventsBuf.Add(downlinkQueue[q].Event);
                        downlinkQueue.RemoveAt(q);
                    }
                }

                if (frameEventsBuf.Count > 0)
                    eventCapture.EnqueueFrameEvents(frameEventsBuf);

                // (b) 采样 8 人站位与 Boss 位姿并同步至 SimulatedCombatWorld。
                var ghostXZ = startXZ;
                var ghostFacing = startFacing;
                if (selfTrack is not null)
                    SparseTrajectoryReconstructor.SamplePoseClamped(selfTrack, elapsedMs, out ghostXZ, out ghostFacing, out _, out _, out _);

                var serverNowXZ = quantizer.GetServerStateAt(simNowMs).PositionXZ;
                var playerHasMitigation = HasActiveMitigation(world, elapsedMs);
                var playerKbImmune = HasActiveKnockbackImmunity(world);

                var traceActors = traceFrames is not null && (tickIndex % Math.Max(1, options.TraceSampleEveryTicks) == 0)
                    ? new List<ReplayActorFramePose>(16)
                    : null;

                foreach (var ally in allyTracks)
                {
                    var sampleMs = elapsedMs;
                    if (options.Perturbation is { DelayAllySec: > 0f } p
                        && (!p.DelayAllyPosition.HasValue || p.DelayAllyPosition == ally.PartyPosition))
                    {
                        sampleMs = Math.Max(0L, elapsedMs - (long)MathF.Round(p.DelayAllySec * 1000f));
                    }

                    SparseTrajectoryReconstructor.SamplePoseClamped(ally, sampleMs, out var axz, out var afacing, out _, out _, out _);
                    var dead = ally.DeathAtMs.HasValue && elapsedMs >= ally.DeathAtMs.Value;
                    if (options.Perturbation is { KillAllyAtMs: { } kMs } kp && kp.KillAllyPosition == ally.PartyPosition && elapsedMs >= kMs)
                        dead = true;

                    traceActors?.Add(new ReplayActorFramePose(ally.ActorId, "Player", ally.PartyPosition.ToString(), axz.X, axz.Y, afacing, !dead));
                }

                ReplayActorTrack? primaryBoss = null;
                var primaryBossTargetable = false;
                Vector2? bossPosXZ = null;
                float bossHitbox = 4.0f;

                foreach (var wt in worldTracks)
                {
                    if (wt.SpawnAtMs > elapsedMs || (wt.DespawnAtMs.HasValue && elapsedMs > wt.DespawnAtMs.Value))
                        continue;

                    SparseTrajectoryReconstructor.SamplePoseClamped(wt, elapsedMs, out var wxz, out var wfacing, out var wTargetable, out _, out _);
                    var dead = wt.DeathAtMs.HasValue && elapsedMs >= wt.DeathAtMs.Value;
                    if (wt.Kind == ReplayEntityKind.Boss)
                    {
                        if (primaryBoss is null || (wTargetable && !dead))
                        {
                            primaryBoss = wt;
                            primaryBossTargetable = wTargetable && !dead;
                            bossPosXZ = wxz;
                            bossHitbox = wt.HitboxRadiusYalms;
                        }
                    }

                    traceActors?.Add(new ReplayActorFramePose(wt.ActorId, wt.Kind.ToString(), wt.Name, wxz.X, wxz.Y, wfacing, wTargetable && !dead));
                }

                // 同步队友团辅状态到 SimulatedCombatWorld。
                var primaryTargetObjId = primaryBoss?.ObjectId ?? 0UL;
                if (primaryTargetObjId != 0UL)
                {
                    foreach (var wb in filteredRaidBuffs)
                    {
                        var key = (primaryTargetObjId, wb.StatusId);
                        var shouldBeActive = elapsedMs >= wb.StartMs && elapsedMs <= wb.EndMs;
                        if (shouldBeActive && activeRaidBuffKeys.Add(key))
                            world.ApplyNpcStatus(primaryTargetObjId, wb.StatusId, (ulong)Math.Max(1L, wb.SourceActorId), Math.Max(500L, wb.EndMs - elapsedMs), 1);
                        else if (!shouldBeActive && activeRaidBuffKeys.Remove(key))
                            world.RemoveNpcStatus(primaryTargetObjId, wb.StatusId);
                    }
                }

                // 结算本帧敌方 ActionEffect（核对生效时间窗、去重 Unavoidable、补齐击退检查）。
                var nowSec = simNowMs * 0.001f;
                for (var i = 0; i < frameActionEffects.Count; i++)
                {
                    var ae = frameActionEffects[i];
                    if (actorById.TryGetValue(ae.SourceActorId, out var srcT) && srcT.Kind == ReplayEntityKind.Player)
                        continue;

                    var mitChecked = false;
                    if (timeline.HitRules.TryGetValue(ae.ActionId, out var rule))
                    {
                        if (rule.Kind == ReplayHitRuleKind.Unavoidable)
                        {
                            adjudicator.RecordHazardCheck(elapsedMs, encounterHost.ActiveDutyKey, ae.ActionId, ae.Label, ae.SourceDataId,
                                isUnavoidable: true, wasHit: true, isFatal: false, serverNowXZ, ghostXZ, 0f, 0.0, "Unavoidable");
                            adjudicator.RecordMitigationCheck(elapsedMs, ae.ActionId, ae.Label, playerHasMitigation, serverNowXZ, ghostXZ);
                            mitChecked = true;
                        }
                        else if (rule.Kind == ReplayHitRuleKind.Knockback)
                        {
                            adjudicator.RecordKnockbackCheck(elapsedMs, ae.ActionId, playerKbImmune, serverNowXZ, ghostXZ);
                        }
                        else if (previousHazards.Count > 0)
                        {
                            EvaluateHazardHit(adjudicator, previousHazards, quantizer, simNowMs, elapsedMs, nowSec, encounterHost.ActiveDutyKey, ae, serverNowXZ, ghostXZ);
                        }
                    }
                    else if (previousHazards.Count > 0)
                    {
                        EvaluateHazardHit(adjudicator, previousHazards, quantizer, simNowMs, elapsedMs, nowSec, encounterHost.ActiveDutyKey, ae, serverNowXZ, ghostXZ);
                    }

                    if (!mitChecked && ae.IsUnavoidable)
                        adjudicator.RecordMitigationCheck(elapsedMs, ae.ActionId, ae.Label, playerHasMitigation, serverNowXZ, ghostXZ);
                }

                // (c) 单一宿主帧驱动：Timeline + ACR + DI MechanicsCoordinator 同帧运行！
                host.MockFramework.TriggerFrame();

                // (d) 统计 ACR 动作（基于 JobCatalog 真实 GCD 判定）与位移回写。
                while (lastUseLogCursor < world.UseLog.Count)
                {
                    var (_, usedActionId) = world.UseLog[lastUseLogCursor++];
                    var inBuff = RaidBuffCatalog.ComputeCombinedMultiplier(filteredRaidBuffs, elapsedMs, out _) > 1.001f;
                    if (inBuff)
                        actionsInRaidBuff++;

                    var isGcd = gcdActionIds.Contains(usedActionId);
                    if (isGcd)
                        realGcdCount++;

                    var barDurationMs = isGcd && gcdRecastByActionId.TryGetValue(usedActionId, out var rMs) ? rMs : 600L;
                    substituteCastBars.Add(new GanttBarItem(elapsedMs, elapsedMs + barDurationMs, $"Action {usedActionId}", usedActionId, isGcd ? "gcd" : "ogcd", inBuff));

                    if (DefensiveActionMap.TryGet(usedActionId, out var defSpec))
                    {
                        timelineBars.Add(new GanttBarItem(elapsedMs, elapsedMs + defSpec.DurationMs, defSpec.Name, usedActionId, defSpec.Category.ToString(), true));
                        if (defSpec.Category == DefensiveActionCategory.Sprint && sprintCooldownRemSec <= 0f)
                        {
                            sprintActivations++;
                            sprintBuffRemSec = SprintDurationSec;
                            sprintCooldownRemSec = SprintCooldownSec;
                        }
                    }

                    if (ActionDisplacementCatalog.TryGet(usedActionId, out var dispSpec))
                    {
                        var nextXZ = ActionDisplacementCatalog.ApplyDisplacement(dispSpec, new Vector2(playerPos.X, playerPos.Z), playerFacing, bossPosXZ, bossHitbox);
                        var d = Vector2.Distance(new Vector2(playerPos.X, playerPos.Z), nextXZ);
                        if (d > 0.05f)
                        {
                            playerPos = new Vector3(nextXZ.X, 0f, nextXZ.Y);
                            totalMoveDistance += d;
                            displacementActionsApplied++;
                            world.SetPlayer(world.Player with { PositionYalms = playerPos, FacingRadians = playerFacing });
                            quantizer.RecordClientSample(simNowMs, nextXZ, playerFacing, isMoving: false, forceExplicitTeleport: true);
                        }
                    }
                }

                if (world.MoveInterruptedCastCount > lastMoveInterruptCount)
                {
                    lastMoveInterruptCount = world.MoveInterruptedCastCount;
                    adjudicator.RecordCastInterrupt(elapsedMs, new Vector2(playerPos.X, playerPos.Z), ghostXZ, "Movement interrupted cast outside 500ms slidecast window");
                }

                // (e) 应用单一 DI MechanicsCoordinator 的微操移动与锁向输出。
                float? moveTargetX = null;
                float? moveTargetZ = null;
                var moved = false;
                if (options.EnableTrust)
                {
                    var micro = coordinator.LatestMicroRequest;
                    var speed = sprintBuffRemSec > 0f ? SprintMoveSpeed : DefaultMoveSpeed;
                    if (micro.IsActive)
                    {
                        var curXZ = new Vector2(playerPos.X, playerPos.Z);
                        var dstXZ = new Vector2(micro.TargetPoint3D.X, micro.TargetPoint3D.Z);
                        moveTargetX = dstXZ.X;
                        moveTargetZ = dstXZ.Y;

                        var delta = dstXZ - curXZ;
                        var dist = delta.Length();
                        if (dist > 0.05f)
                        {
                            var stepDist = MathF.Min(dist, speed * stepSec);
                            var nextXZ = curXZ + (delta / dist) * stepDist;
                            playerPos = new Vector3(nextXZ.X, 0f, nextXZ.Y);
                            playerFacing = micro.LockedFacingRad ?? MathF.Atan2(delta.X, delta.Y);
                            totalMoveDistance += stepDist;
                            moved = true;
                        }
                    }
                    else if (micro.LockedFacingRad is { } lockFacing)
                    {
                        playerFacing = lockFacing;
                    }

                    previousHazards.Clear();
                    if (coordinator.TryGetSnapshot(out var radarSnap))
                    {
                        for (var h = 0; h < radarSnap.HazardCount; h++)
                            previousHazards.Add(radarSnap.Hazards[h].Primitive);
                    }
                }

                world.SetPlayer(world.Player with
                {
                    PositionYalms = playerPos,
                    FacingRadians = playerFacing,
                    IsMoving = moved,
                });
                quantizer.RecordClientSample(simNowMs, new Vector2(playerPos.X, playerPos.Z), playerFacing, moved);

                if (primaryBoss is not null && primaryBossTargetable && bossPosXZ.HasValue)
                {
                    bossTargetableSec += stepSec;
                    var distToBoss = Vector2.Distance(new Vector2(playerPos.X, playerPos.Z), bossPosXZ.Value);
                    if (subRole == JobRole.MeleeDps && distToBoss > bossHitbox + DefaultBossMeleeBonus)
                        outOfRangeLossMs += stepMs;
                }

                if (traceFrames is not null && traceActors is not null)
                {
                    var traceHazards = new List<ReplayHazardTraceItem>(previousHazards.Count);
                    for (var h = 0; h < previousHazards.Count; h++)
                    {
                        var hz = previousHazards[h];
                        traceHazards.Add(new ReplayHazardTraceItem(hz.Id, hz.Kind.ToString(), hz.Origin.X, hz.Origin.Y, hz.Param1, hz.Param2, hz.FacingRadians));
                    }

                    traceFrames.Add(new TriReplayFrameSnapshot
                    {
                        AtMs = elapsedMs,
                        PhaseId = encounterHost.ActiveDutyKey,
                        ClientX = playerPos.X,
                        ClientZ = playerPos.Z,
                        ClientFacingRad = playerFacing,
                        ServerX = serverNowXZ.X,
                        ServerZ = serverNowXZ.Y,
                        GhostX = ghostXZ.X,
                        GhostZ = ghostXZ.Y,
                        GhostFacingRad = ghostFacing,
                        MoveTargetX = moveTargetX,
                        MoveTargetZ = moveTargetZ,
                        SprintActive = sprintBuffRemSec > 0f,
                        KnockbackImmune = playerKbImmune,
                        Actors = traceActors,
                        Hazards = traceHazards,
                    });
                }

                if (options.AdjudicationMode == AdjudicationMode.StrictWipeOnFatal && adjudicator.HasFatalViolation)
                {
                    wipedEarly = true;
                    wipedAtMs = elapsedMs;
                    break;
                }
            }

            foreach (var ph in tape.PhaseTransitions)
                bossTrackBars.Add(new GanttBarItem(ph.AtMs, ph.AtMs + 2_000L, ph.Label, (uint)ph.PhaseId, "phase", true));

            var raidBuffBars = filteredRaidBuffs
                .Select(static w => new GanttBarItem(w.StartMs, w.EndMs, $"{w.SourcePartyPosition}:{w.Name}", w.StatusId, "raid-buff", true))
                .ToList();

            var ghostBars = substitution.Ghost.CastEvents
                .Select(static c => new GanttBarItem(c.AtMs, c.AtMs + 1_200L, c.Label ?? $"#{c.ActionId}", c.ActionId, "ghost-cast", c.InRaidBuff))
                .ToList();

            var activeSec = Math.Max(0.1, (wipedAtMs ?? totalDurationMs) * 0.001);
            var totalActions = world.UseLog.Count;
            var inBuffRatio = totalActions > 0 ? (double)actionsInRaidBuff / totalActions : 0.0;

            var (scorecard, ghostDiff) = adjudicator.Finalize(
                substitution,
                activeDurationSec: activeSec,
                bossTargetableSec: bossTargetableSec,
                totalActionsUsed: totalActions,
                totalGcdCount: realGcdCount,
                totalBasePotency: world.TotalPotency,
                totalWeightedPotency: world.TotalWeightedPotency,
                castInterrupts: world.MoveInterruptedCastCount,
                positionalHitRate: world.PositionalHitRate,
                outOfRangeFailures: world.OutOfRangeFailureCount,
                outOfRangeLossMs: outOfRangeLossMs,
                displacementActionsApplied: displacementActionsApplied,
                totalMoveDistanceYalms: totalMoveDistance,
                sprintActivations: sprintActivations,
                actionsInRaidBuffRatio: inBuffRatio);

            wallSw.Stop();

            return new TriEngineReplayReport
            {
                FightKey = timeline.FightKey,
                EncounterKey = tape.EncounterKey,
                ModuleKey = encounterHost.ActiveDutyKey ?? resolvedModuleKey,
                StrategyPresetId = effectivePresetId,
                WaymarkSource = waymarkSource,
                HasWaymarks = hasActiveWaymarks,
                Calibration = tape.Calibration,
                Fidelity = tape.Fidelity,
                Substitution = substitution,
                AcrLoaded = acrLoaded,
                LoadedRotationId = loadedRotationId,
                TimelineLoaded = timelineLoaded,
                WipedEarly = wipedEarly,
                WipedAtMs = wipedAtMs,
                ElapsedWallMs = wallSw.ElapsedMilliseconds,
                Scorecard = scorecard,
                GhostComparison = ghostDiff,
                Anomalies = adjudicator.Anomalies,
                HitEvents = adjudicator.HitEvents,
                Gantt = new GanttTimelineTrackData
                {
                    BossTrack = bossTrackBars,
                    RaidBuffTrack = raidBuffBars,
                    TimelineCommandTrack = timelineBars,
                    SubstituteCastTrack = substituteCastBars,
                    GhostCastTrack = ghostBars,
                },
                Frames = traceFrames ?? [],
            };
        }
        finally
        {
            eventCapture.Stop();
            if (Directory.Exists(tempConfigDir))
            {
                try { Directory.Delete(tempConfigDir, recursive: true); }
                catch { }
            }
        }
    }

    private static void EvaluateHazardHit(
        MechanicAdjudicator adjudicator,
        List<HazardPrimitive> hazards,
        ClientPositionPacketQuantizer quantizer,
        long simNowMs,
        long elapsedMs,
        float nowSec,
        string? phaseId,
        ReplayTimelineEvent ae,
        Vector2 serverPosXZ,
        Vector2 ghostXZ)
    {
        // 仅评估与当前结算时间窗重叠（或 ID 显式匹配）的有效危险原语，不再把未来数秒后的 AOE 提前判死。
        var worstSdf = float.MaxValue;
        HazardPrimitive worst = default;
        for (var h = 0; h < hazards.Count; h++)
        {
            var hz = hazards[h];
            var idMatch = hz.Id != 0u && hz.Id == ae.ActionId;
            var windowMatch = nowSec >= hz.StartSec - 0.15f && nowSec <= hz.EndSec + 0.15f;
            if (!idMatch && !windowMatch)
                continue;

            var sdf = hz.SignedDistance(serverPosXZ);
            if (sdf < worstSdf)
            {
                worstSdf = sdf;
                worst = hz;
            }
        }

        if (worstSdf == float.MaxValue)
            return;

        var wasHit = worstSdf < 0f;
        var marginMs = wasHit
            ? 0.0
            : quantizer.ComputeSafetyLeadTimeMs(simNowMs, BaseSimTimeMs, p => worst.SignedDistance(p) >= 0f);

        adjudicator.RecordHazardCheck(
            elapsedMs,
            phaseId,
            ae.ActionId,
            ae.Label,
            ae.SourceDataId,
            isUnavoidable: false,
            wasHit: wasHit,
            isFatal: wasHit && worst.DangerWeight >= 3.0f,
            serverPlayerXZ: serverPosXZ,
            ghostXZ: ghostXZ,
            safetyMarginYalms: worstSdf,
            safetyMarginMs: marginMs,
            reason: $"ActiveHazard:{worst.Kind}");
    }

    private static bool TryStageAndActivateTimeline(
        string configDir,
        uint territoryId,
        string acrId,
        string? encounterJsonOrPath,
        string jobJsonOrPath,
        CombatRoutineService combatService)
    {
        try
        {
            var territorySeg = territoryId != 0u ? territoryId.ToString() : "default";
            var encDir = Path.Combine(configDir, "Timelines", "encounters", territorySeg);
            var jobDir = Path.Combine(configDir, "Timelines", "jobs", territorySeg, acrId);
            Directory.CreateDirectory(encDir);
            Directory.CreateDirectory(jobDir);

            if (!string.IsNullOrWhiteSpace(encounterJsonOrPath))
            {
                var encText = File.Exists(encounterJsonOrPath) ? File.ReadAllText(encounterJsonOrPath) : encounterJsonOrPath;
                File.WriteAllText(Path.Combine(encDir, "replay.encounter.json"), encText);
            }

            var jobText = File.Exists(jobJsonOrPath) ? File.ReadAllText(jobJsonOrPath) : jobJsonOrPath;
            File.WriteAllText(Path.Combine(jobDir, "replay.job.json"), jobText);

            combatService.ReloadTimeline();
            var candidate = combatService.TimelineCandidates.FirstOrDefault(static n => n.Contains("replay", StringComparison.OrdinalIgnoreCase))
                ?? combatService.TimelineCandidates.FirstOrDefault();
            if (string.IsNullOrWhiteSpace(candidate))
                return false;

            combatService.SelectTimeline(candidate);
            return !string.IsNullOrWhiteSpace(combatService.ActiveTimelineName);
        }
        catch
        {
            return false;
        }
    }

    private static bool HasActiveMitigation(SimulatedCombatWorld world, long elapsedMs)
    {
        foreach (var (atMs, actionId) in world.UseLog)
        {
            if (!DefensiveActionMap.TryGet(actionId, out var spec))
                continue;
            if (spec.Category is DefensiveActionCategory.PersonalMitigation
                or DefensiveActionCategory.PartyMitigation
                or DefensiveActionCategory.TargetDebuffMitigation
                && elapsedMs >= atMs
                && elapsedMs <= atMs + spec.DurationMs)
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasActiveKnockbackImmunity(SimulatedCombatWorld world) =>
        world.HasPlayerStatus(1209u) || world.HasPlayerStatus(160u) || world.HasPlayerStatus(1177u);

    private static void PruneExpired(
        Dictionary<ulong, (uint ActionId, long EndAtMs)> casts,
        Dictionary<(ulong Target, uint StatusId), (ulong Source, uint StatusId, long ExpireAtMs, byte Stacks, ushort ExtraParam)> statuses,
        long elapsedMs,
        SimulatedCombatWorld world)
    {
        List<ulong>? expiredCasts = null;
        foreach (var kv in casts)
        {
            if (kv.Value.EndAtMs <= elapsedMs)
                (expiredCasts ??= []).Add(kv.Key);
        }

        if (expiredCasts is not null)
        {
            foreach (var k in expiredCasts)
                casts.Remove(k);
        }

        List<(ulong Target, uint StatusId)>? expiredStatuses = null;
        foreach (var kv in statuses)
        {
            if (kv.Value.ExpireAtMs <= elapsedMs)
                (expiredStatuses ??= []).Add(kv.Key);
        }

        if (expiredStatuses is not null)
        {
            foreach (var k in expiredStatuses)
            {
                statuses.Remove(k);
                world.RemoveNpcStatus(k.Target, k.StatusId);
            }
        }
    }

    private static ulong ResolveObjectId(long actorId, Dictionary<long, ReplayActorTrack> actorById, ulong fallbackSelfId) =>
        actorById.TryGetValue(actorId, out var track) ? track.ObjectId : fallbackSelfId;

    private static DutyStrategySelection? ResolveStrategySelection(TriEngineReplayOptions options)
    {
        if (options.StrategySelection is not null)
            return CloneSelection(options.StrategySelection);
        if (!string.IsNullOrWhiteSpace(options.StrategyPresetId))
            return new DutyStrategySelection { StrategyId = options.StrategyPresetId.Trim() };
        return null;
    }

    private static DutyStrategySelection CloneSelection(DutyStrategySelection src) => new()
    {
        StrategyId = src.StrategyId,
        OptionOverrides = src.OptionOverrides is not null
            ? new Dictionary<string, string>(src.OptionOverrides, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
    };

    private static string NormalizeGlobalStrategyId(string presetId) => presetId.ToLowerInvariant() switch
    {
        "moogle" or "cn" or "cnpug" or "cn-pug" or "guozhi" or "guozi" => MechanicsSettings.StrategyProfileMoogle,
        "wild" or "wildunified" => MechanicsSettings.StrategyProfileWildUnified,
        "naur" or "na" or "eu" or "napf" => MechanicsSettings.StrategyProfileNaPf,
        _ => MechanicsSettings.StrategyProfileGame8,
    };

    private sealed class TriReplayHotkeyInput : ICombatHotkeyInput
    {
        private static readonly HashSet<int> EmptyKeys = [];

        public HostInputState Capture(bool isPaused, bool inCombat) =>
            new(
                IsFocused: true,
                IsTyping: false,
                IsPaused: isPaused,
                InCombat: inCombat,
                PressedKeys: EmptyKeys,
                Control: false,
                Shift: false,
                Alt: false);
    }

    private sealed class ReplayComputeClock : AEAssist4.Mechanics.IComputeClock
    {
        private long _nowMs;

        public void SetNowMs(long nowMs) => _nowMs = nowMs;

        public long ElapsedMicroseconds => _nowMs * 1_000L;
    }
}
