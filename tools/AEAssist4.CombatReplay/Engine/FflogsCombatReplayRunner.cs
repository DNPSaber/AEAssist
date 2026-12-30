using System.Diagnostics;
using System.Numerics;
using AEAssist4.CombatReplay.Engine;
using AEAssist4.CombatReplay.Evaluation;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using AEAssist4.Mechanics;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;

namespace AEAssist4.CombatReplay;

/// <summary>
/// 基于 FFLogs / <c>combat-log-v1</c> 的单视角替身闭环仿真与对抗扰动驱动器：
/// 以 <c>50ms</c> 步进驱动 <see cref="SimulatedCombatWorld"/> + <see cref="EncounterHost"/> +
/// <see cref="MechanicsCoordinator"/> + <see cref="DeterministicDelayedTacticalExecutor"/>（20ms 虚拟求解延迟）+
/// <see cref="ClientPositionPacketQuantizer"/>（10Hz 坐标包 + 双向 150ms 网络延迟），
/// 7 名队友沿真实日志轨迹线性插值并支持确定性对抗扰动注入，逐帧结算受击、Uptime、打断与稳态 0 B 堆分配。
/// </summary>
public sealed class FflogsCombatReplayRunner
{
    private const long BaseSimTimeMs = 1_000L;
    private const float DefaultBossMeleeReachBonusYalms = 3.0f;
    private const long SimulatedCasterCastDurationMs = 2_000L;
    private const long SimulatedCasterGcdPauseMs = 500L;
    private const long SlidecastWindowMs = 500L;
    private const float SprintDurationSec = 10.0f;
    private const float SprintCooldownSec = 60.0f;

    /// <summary>对给定时间线执行单视角闭环仿真并返回完整指标与轨迹报告。</summary>
    public CombatReplayReport Run(ReplayFightTimeline timeline, CombatReplayOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(timeline);
        options ??= new CombatReplayOptions();

        var stepMs = Math.Max(10L, options.StepMs);
        var stepSec = stepMs * 0.001f;
        var perspectivePos = options.PerspectivePosition == PartyPosition.None
            ? PartyPosition.D1
            : options.PerspectivePosition;

        var effectiveSelection = ResolveEffectiveStrategySelection(options);
        var effectivePresetId = !string.IsNullOrWhiteSpace(effectiveSelection?.StrategyId)
            ? effectiveSelection.StrategyId
            : MechanicsSettings.StrategyProfileGame8;

        var territoryId = timeline.TerritoryId;
        var resolvedModuleKey = !string.IsNullOrWhiteSpace(options.ModuleKey)
            ? options.ModuleKey!.Trim()
            : (!string.IsNullOrWhiteSpace(timeline.ModuleKeyHint)
                ? timeline.ModuleKeyHint!.Trim()
                : (options.ModuleInstance?.GetType().Name ?? "auto"));

        var world = new SimulatedCombatWorld();
        var clock = new ReplayComputeClock();
        var simNowMs = BaseSimTimeMs;

        var dutiesDir = ReplayActionGeometryFactory.ResolveDutiesDirectory(options.DutiesDirectory);
        var tempOverlayDir = Path.Combine(Path.GetTempPath(), "ae-fflogs-replay-" + Guid.NewGuid().ToString("N"));
        var tempCacheDir = Path.Combine(tempOverlayDir, "script-cache");
        var effectiveDutiesDir = dutiesDir;
        var hasCustomOverlay = false;
        if (!string.IsNullOrWhiteSpace(options.CustomScriptPath))
        {
            hasCustomOverlay = ReplayOverrideStaging.TryStageCustomScriptOverlay(
                dutiesDir,
                resolvedModuleKey,
                territoryId,
                options.CustomScriptPath,
                Path.Combine(tempOverlayDir, "duties"),
                out var stagedDir);
            if (hasCustomOverlay && stagedDir is not null)
                effectiveDutiesDir = stagedDir;
        }

        var dutyCatalog = new DutyDataCatalog();
        if (!string.IsNullOrWhiteSpace(effectiveDutiesDir) && Directory.Exists(effectiveDutiesDir))
            dutyCatalog.LoadFromDirectory(effectiveDutiesDir);

        var mockData = new MockMemApiData();
        if (dutyCatalog.Count > 0)
            ReplayActionGeometryFactory.PopulateFromCatalog(mockData, dutyCatalog, territoryId);
        ReplayActionGeometryFactory.PopulateFromLuminaSqpack(mockData, options.LuminaSqpackPath);

        var quantizer = new ClientPositionPacketQuantizer(options.NetworkProfile);

        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = options.ControlMovement;
        config.Mechanics.AsyncSolverEnabled = options.AsyncSolverEnabled;
        config.Mechanics.Radar.Enabled = true;
        config.Mechanics.Coop.ForceHumanPartyMode = true;
        config.Mechanics.CustomDutiesDirectory = effectiveDutiesDir ?? string.Empty;
        config.Mechanics.ActiveStrategyProfileId = NormalizeGlobalStrategyId(effectivePresetId);
        if (effectiveSelection is not null && !string.IsNullOrWhiteSpace(resolvedModuleKey))
            config.Mechanics.EncounterStrategies[resolvedModuleKey] = CloneSelection(effectiveSelection);

        var hintsChannel = new MechanicsWorldHintsChannel();
        using var host = new EncounterHost(config, new PartyPositionResolver(), pathLayout: null, computeClock: clock, scriptCacheDirectoryOverride: tempCacheDir);
        using var solveDispatcher = new MechanicsSolveDispatcher(config, clock);
        using var coordinator = new MechanicsCoordinator(
            config,
            host,
            new AutoHazardSensor(mockData),
            solveDispatcher,
            hintsChannel,
            new MechanicsUnplannedHitTracker());

        host.EnsureCatalogLoaded();
        if (hasCustomOverlay || !string.IsNullOrWhiteSpace(effectiveDutiesDir))
        {
            var prewarmed = territoryId != 0u && host.PrewarmTerritoryForReplay(territoryId, TimeSpan.FromSeconds(15));
            if (!prewarmed && (territoryId == 0u || !dutyCatalog.TryGetByTerritoryId(territoryId, out _)))
            {
                var actorDataIds = timeline.Actors
                    .Where(a => a.Kind != ReplayEntityKind.Player && a.DataId != 0u)
                    .Select(a => a.DataId)
                    .Distinct()
                    .ToArray();
                if (host.TryFindOverworldEntryForReplay(actorDataIds, out var owEntryKey))
                    _ = host.PrewarmOverworldForReplay(owEntryKey, TimeSpan.FromSeconds(15));
            }
        }

        // 解析本机视角轨道与 7 名队友轨道。
        var actorById = new Dictionary<long, ReplayActorTrack>(timeline.Actors.Count);
        ReplayActorTrack? selfTrack = null;
        var allyTracks = new List<ReplayActorTrack>(8);
        var worldTracks = new List<ReplayActorTrack>(timeline.Actors.Count);

        for (var i = 0; i < timeline.Actors.Count; i++)
        {
            var track = timeline.Actors[i];
            actorById[track.ActorId] = track;
            if (track.Kind == ReplayEntityKind.Player)
            {
                if (selfTrack is null && track.PartyPosition == perspectivePos)
                    selfTrack = track;
                else
                    allyTracks.Add(track);
            }
            else
            {
                worldTracks.Add(track);
            }
        }

        if (selfTrack is null && allyTracks.Count > 0)
        {
            selfTrack = allyTracks[0];
            allyTracks.RemoveAt(0);
        }

        var selfObjectId = selfTrack?.ObjectId ?? 0x1000_0001UL;
        var selfJobId = options.PerspectiveJobId
            ?? (selfTrack is not null && selfTrack.JobId != default
                ? selfTrack.JobId
                : ReplayInputLoader.DefaultJobForPosition(perspectivePos));
        var selfRole = ReplayInputLoader.ResolveJobRole(selfJobId);
        var isCasterPerspective = selfRole is JobRole.MagicDps or JobRole.Healer;

        var startPosXZ = Vector2.Zero;
        var startFacing = 0f;
        if (selfTrack is not null)
            selfTrack.SamplePoseAt(0L, out startPosXZ, out startFacing, out _, out _);

        var playerPos = new Vector3(startPosXZ.X, 0f, startPosXZ.Y);
        var playerFacing = startFacing;
        world.SetPlayer(world.Player with
        {
            ObjectId = selfObjectId,
            Job = selfJobId,
            Role = selfRole,
            PositionYalms = playerPos,
            FacingRadians = playerFacing,
        });
        quantizer.RecordClientSample(simNowMs, startPosXZ, playerFacing, isMoving: false);

        // 战内运行期状态容器。
        var activeCasts = new Dictionary<long, ActiveCastRecord>();
        var activeStatuses = new Dictionary<(ulong TargetObjId, uint StatusId), ActiveStatusRecord>();
        var targetabilityOverrides = new Dictionary<long, bool>();
        var dynamicSpawnedAt = new Dictionary<long, long>();
        var dynamicDespawnedAt = new Dictionary<long, long>();
        var currentWeatherId = timeline.InitialWeatherId;

        var previousHazards = new List<(HazardPrimitive Primitive, uint ActionId, uint RuleId)>(32);

        var hitEvents = new List<ReplayHitEvent>(32);
        var fourAxis = new FourAxisMetricsTracker();
        var frameTrace = options.CaptureFrameTrace ? new List<ReplayFrameSnapshot>((int)(timeline.DurationMs / stepMs) + 4) : null;
        var auditEntries = new List<ReplayLogAuditEntry>(128);
        var visitedPhases = new List<string>(8);

        var avoidableHits = 0;
        var unavoidableHits = 0;
        var minSafetyMarginMs = double.PositiveInfinity;
        var minSafetyMarginYalms = float.PositiveInfinity;
        var meleeOutOfRangeSec = 0.0;
        var bossTargetableSec = 0.0;
        var casterInterruptedCount = 0;
        var totalMoveDistance = 0.0;
        var sprintActivationCount = 0;
        var sprintCooldownRemSec = 0f;
        var sprintBuffRemSec = 0f;
        var scriptFrameUsSum = 0L;
        var scriptFrameCount = 0L;
        var maxScriptFrameUs = 0L;

        // 法系读条模拟状态。
        var simCasting = false;
        var simCastRemainMs = 0L;
        var simCastCooldownMs = 0L;

        // 阶段迁移与审计追踪。
        string? lastPhaseId = null;
        long phaseStartedAtMs = 0L;
        Vector2? lastLoggedMoveTarget = null;
        var perturbationKillEmitted = false;
        var eventCursor = 0;
        ulong eventSeqCounter = 0UL;
        long frameIndex = 0L;
        CombatFrame lastSteadyFrame = default;
        var hasLastSteadyFrame = false;

        var totalDurationMs = Math.Max(stepMs, timeline.DurationMs);
        var frameEventsBuf = new List<CombatEvent>(16);
        var entitiesBuf = new List<EntitySnapshot>(32);
        var partyBuf = new List<PartyMemberSnapshot>(8);
        var statusBuf = new List<StatusSnapshot>(32);
        var frameActionEffects = new List<ReplayTimelineEvent>(8);

        try
        {
        for (long elapsedMs = 0L; elapsedMs <= totalDurationMs; elapsedMs += stepMs)
        {
            frameIndex++;
            simNowMs = BaseSimTimeMs + elapsedMs;
            if (elapsedMs > 0L)
                world.Advance(stepMs);

            // 1. 清理过期读条/状态。
            PruneExpiredCasts(activeCasts, elapsedMs);
            PruneExpiredStatuses(activeStatuses, elapsedMs);

            if (sprintCooldownRemSec > 0f)
                sprintCooldownRemSec = MathF.Max(0f, sprintCooldownRemSec - stepSec);
            if (sprintBuffRemSec > 0f)
                sprintBuffRemSec = MathF.Max(0f, sprintBuffRemSec - stepSec);

            // 2. 收集本步时间窗内的所有时间线事件。
            frameEventsBuf.Clear();
            frameActionEffects.Clear();
            ushort ordinal = 0;

            while (eventCursor < timeline.Events.Count && timeline.Events[eventCursor].AtMs <= elapsedMs)
            {
                var te = timeline.Events[eventCursor++];
                var srcObjId = ResolveObjectId(te.SourceActorId, actorById, selfObjectId);
                ulong? tgtObjId = te.TargetActorId.HasValue
                    ? ResolveObjectId(te.TargetActorId.Value, actorById, selfObjectId)
                    : null;

                switch (te.Kind)
                {
                    case ReplayTimelineEventKind.WeatherChanged:
                        currentWeatherId = (byte)Math.Clamp(te.AuxValue, 1u, 255u);
                        break;

                    case ReplayTimelineEventKind.TargetabilityChanged:
                        if (te.TargetActorId.HasValue)
                            targetabilityOverrides[te.TargetActorId.Value] = te.AuxValue != 0u;
                        break;

                    case ReplayTimelineEventKind.EventObjSpawn:
                        dynamicSpawnedAt[te.SourceActorId] = te.AtMs;
                        break;

                    case ReplayTimelineEventKind.EventObjDespawn:
                        dynamicDespawnedAt[te.SourceActorId] = te.AtMs;
                        break;

                    case ReplayTimelineEventKind.CastStarted:
                    {
                        var castDur = te.CastDurationMs is > 0L and var d ? d : 3_000L;
                        var castLoc = ResolveEventLocation(te, actorById, elapsedMs);
                        var castRot = ResolveEventFacing(te, actorById, elapsedMs);
                        activeCasts[te.SourceActorId] = new ActiveCastRecord(
                            te.ActionId,
                            te.AtMs,
                            te.AtMs + castDur,
                            castDur,
                            castLoc,
                            castRot,
                            tgtObjId);

                        frameEventsBuf.Add(new CombatEvent(
                            CombatEventKind.CastStarted,
                            srcObjId,
                            te.ActionId,
                            simNowMs,
                            ordinal++,
                            ++eventSeqCounter,
                            tgtObjId)
                        {
                            EffectPositionYalms = new Vector3(castLoc.X, 0f, castLoc.Y),
                        });
                        break;
                    }

                    case ReplayTimelineEventKind.ActionEffect:
                    {
                        if (activeCasts.TryGetValue(te.SourceActorId, out var activeCast) && activeCast.ActionId == te.ActionId)
                            activeCasts.Remove(te.SourceActorId);

                        var effLoc = ResolveEventLocation(te, actorById, elapsedMs);
                        frameEventsBuf.Add(new CombatEvent(
                            CombatEventKind.ActionEffect,
                            srcObjId,
                            te.ActionId,
                            simNowMs,
                            ordinal++,
                            ++eventSeqCounter,
                            tgtObjId,
                            AuxiliaryValue: te.AuxValue)
                        {
                            EffectPositionYalms = new Vector3(effLoc.X, 0f, effLoc.Y),
                            TargetsLocalPlayer = tgtObjId == selfObjectId,
                        });
                        frameActionEffects.Add(te);
                        break;
                    }

                    case ReplayTimelineEventKind.StatusApplied:
                    {
                        var targetKeyObj = tgtObjId ?? srcObjId;
                        var dur = te.DurationMs is > 0L and var sd ? sd : 15_000L;
                        var stacks = (byte)Math.Clamp(te.AuxValue > 0u ? te.AuxValue : 1u, 1u, 255u);
                        var extraParam = te.ExtraParam != 0 ? te.ExtraParam : (ushort)(te.AuxValue & 0xFFFFu);
                        activeStatuses[(targetKeyObj, te.ActionId)] = new ActiveStatusRecord(
                            targetKeyObj,
                            te.ActionId,
                            srcObjId,
                            te.AtMs + dur,
                            stacks,
                            extraParam);

                        frameEventsBuf.Add(new CombatEvent(
                            CombatEventKind.StatusApplied,
                            srcObjId,
                            te.ActionId,
                            simNowMs,
                            ordinal++,
                            ++eventSeqCounter,
                            targetKeyObj,
                            AuxiliaryValue: te.AuxValue > 0u ? te.AuxValue : 1u));
                        break;
                    }

                    case ReplayTimelineEventKind.StatusRemoved:
                    {
                        var targetKeyObj = tgtObjId ?? srcObjId;
                        activeStatuses.Remove((targetKeyObj, te.ActionId));
                        frameEventsBuf.Add(new CombatEvent(
                            CombatEventKind.StatusRemoved,
                            srcObjId,
                            te.ActionId,
                            simNowMs,
                            ordinal++,
                            ++eventSeqCounter,
                            targetKeyObj));
                        break;
                    }

                    case ReplayTimelineEventKind.Headmarker:
                        frameEventsBuf.Add(new CombatEvent(
                            CombatEventKind.Headmarker,
                            srcObjId,
                            te.ActionId,
                            simNowMs,
                            ordinal++,
                            ++eventSeqCounter,
                            tgtObjId ?? srcObjId));
                        break;

                    case ReplayTimelineEventKind.Tether:
                        frameEventsBuf.Add(new CombatEvent(
                            CombatEventKind.Tether,
                            srcObjId,
                            te.ActionId,
                            simNowMs,
                            ordinal++,
                            ++eventSeqCounter,
                            tgtObjId));
                        break;

                    case ReplayTimelineEventKind.NpcYell:
                        frameEventsBuf.Add(new CombatEvent(
                            CombatEventKind.NpcYell,
                            srcObjId,
                            te.ActionId,
                            simNowMs,
                            ordinal++,
                            ++eventSeqCounter));
                        break;

                    case ReplayTimelineEventKind.MapEffect:
                        frameEventsBuf.Add(new CombatEvent(
                            CombatEventKind.MapEffect,
                            srcObjId,
                            te.MapEffectState != 0u ? te.MapEffectState : te.ActionId,
                            simNowMs,
                            ordinal++,
                            ++eventSeqCounter,
                            AuxiliaryValue: te.MapEffectIndex));
                        break;

                    case ReplayTimelineEventKind.PlayActionTimeline:
                        frameEventsBuf.Add(new CombatEvent(
                            CombatEventKind.PlayActionTimeline,
                            srcObjId,
                            te.ActionId,
                            simNowMs,
                            ordinal++,
                            ++eventSeqCounter));
                        break;

                    case ReplayTimelineEventKind.TetherBroken:
                        frameEventsBuf.Add(new CombatEvent(
                            CombatEventKind.TetherBroken,
                            srcObjId,
                            te.ActionId,
                            simNowMs,
                            ordinal++,
                            ++eventSeqCounter,
                            tgtObjId,
                            AuxiliaryValue: te.AuxValue));
                        break;

                    case ReplayTimelineEventKind.CastFinished:
                        if (activeCasts.TryGetValue(te.SourceActorId, out var finCast) && (te.ActionId == 0u || finCast.ActionId == te.ActionId))
                            activeCasts.Remove(te.SourceActorId);
                        frameEventsBuf.Add(new CombatEvent(
                            CombatEventKind.CastFinished,
                            srcObjId,
                            te.ActionId,
                            simNowMs,
                            ordinal++,
                            ++eventSeqCounter,
                            tgtObjId,
                            AuxiliaryValue: te.AuxValue));
                        break;

                    case ReplayTimelineEventKind.CastCancelled:
                        if (activeCasts.TryGetValue(te.SourceActorId, out var canCast) && (te.ActionId == 0u || canCast.ActionId == te.ActionId))
                            activeCasts.Remove(te.SourceActorId);
                        frameEventsBuf.Add(new CombatEvent(
                            CombatEventKind.CastCancelled,
                            srcObjId,
                            te.ActionId,
                            simNowMs,
                            ordinal++,
                            ++eventSeqCounter,
                            tgtObjId,
                            AuxiliaryValue: te.AuxValue));
                        break;

                    case ReplayTimelineEventKind.EventObjectState:
                        frameEventsBuf.Add(new CombatEvent(
                            CombatEventKind.EventObjectState,
                            srcObjId,
                            te.ActionId,
                            simNowMs,
                            ordinal++,
                            ++eventSeqCounter,
                            tgtObjId,
                            AuxiliaryValue: te.AuxValue));
                        break;

                    case ReplayTimelineEventKind.EventObjectAnimation:
                        frameEventsBuf.Add(new CombatEvent(
                            CombatEventKind.EventObjectAnimation,
                            srcObjId,
                            te.ActionId,
                            simNowMs,
                            ordinal++,
                            ++eventSeqCounter,
                            tgtObjId,
                            AuxiliaryValue: te.AuxValue));
                        break;

                    case ReplayTimelineEventKind.EventVfx:
                        frameEventsBuf.Add(new CombatEvent(
                            CombatEventKind.EventVfx,
                            srcObjId,
                            te.ActionId,
                            simNowMs,
                            ordinal++,
                            ++eventSeqCounter,
                            tgtObjId ?? srcObjId,
                            AuxiliaryValue: te.AuxValue));
                        break;

                    case ReplayTimelineEventKind.DirectorUpdate:
                        frameEventsBuf.Add(new CombatEvent(
                            CombatEventKind.DirectorUpdate,
                            srcObjId,
                            te.ActionId,
                            simNowMs,
                            ordinal++,
                            ++eventSeqCounter,
                            AuxiliaryValue: te.AuxValue));
                        break;

                    case ReplayTimelineEventKind.LegacyMapEffect:
                        frameEventsBuf.Add(new CombatEvent(
                            CombatEventKind.LegacyMapEffect,
                            srcObjId,
                            te.MapEffectState != 0u ? te.MapEffectState : te.ActionId,
                            simNowMs,
                            ordinal++,
                            ++eventSeqCounter,
                            AuxiliaryValue: te.MapEffectIndex != 0 ? te.MapEffectIndex : te.AuxValue));
                        break;
                }
            }

            // 3. 在派发本帧事件前，使用上一帧活跃危险原语与 10Hz+150ms 滞后服务端坐标结算本帧触发的 Boss ActionEffect！
            for (var i = 0; i < frameActionEffects.Count; i++)
            {
                var ae = frameActionEffects[i];
                if (actorById.TryGetValue(ae.SourceActorId, out var srcTrack) && srcTrack.Kind == ReplayEntityKind.Player)
                    continue;

                EvaluateActionEffectHit(
                    ae,
                    timeline,
                    actorById,
                    quantizer,
                    simNowMs,
                    elapsedMs,
                    lastPhaseId,
                    previousHazards,
                    hitEvents,
                    auditEntries,
                    frameIndex,
                    phaseStartedAtMs,
                    ref avoidableHits,
                    ref unavoidableHits,
                    ref minSafetyMarginMs,
                    ref minSafetyMarginYalms);
            }

            // 4. 组装 8 人小队快照（本机替身 + 7 名插值/扰动队友）与场内 Boss/Helper/EventObj 实体快照。
            partyBuf.Clear();
            entitiesBuf.Clear();
            var traceActors = options.CaptureFrameTrace ? new List<ReplayActorFramePose>(16) : null;

            partyBuf.Add(new PartyMemberSnapshot(
                Slot: 1,
                ObjectId: selfObjectId,
                JobId: selfJobId,
                Level: 90,
                CurrentHp: 100_000u,
                MaxHp: 100_000u,
                CurrentMp: 10_000u,
                MaxMp: 10_000u,
                IsDead: false)
            {
                Role = selfRole,
                ResolvedPartyPosition = perspectivePos,
                PositionYalms = playerPos,
                FacingRadians = playerFacing,
            });

            var perturbation = options.Perturbation;
            for (var i = 0; i < allyTracks.Count && partyBuf.Count < 8; i++)
            {
                var ally = allyTracks[i];
                var sampleMs = elapsedMs;
                if (perturbation is not null
                    && perturbation.DelayAllySec > 0f
                    && (!perturbation.DelayAllyPosition.HasValue || perturbation.DelayAllyPosition.Value == ally.PartyPosition))
                {
                    sampleMs = Math.Max(0L, elapsedMs - (long)MathF.Round(perturbation.DelayAllySec * 1000f));
                }

                ally.SamplePoseAt(sampleMs, out var allyXZ, out var allyFacing, out var allyMoving, out _);

                var allyDead = ally.DeathAtMs.HasValue && elapsedMs >= ally.DeathAtMs.Value;
                if (perturbation is not null
                    && perturbation.KillAllyAtMs.HasValue
                    && perturbation.KillAllyPosition == ally.PartyPosition
                    && elapsedMs >= perturbation.KillAllyAtMs.Value)
                {
                    allyDead = true;
                    if (!perturbationKillEmitted)
                    {
                        perturbationKillEmitted = true;
                        auditEntries.Add(new ReplayLogAuditEntry(
                            elapsedMs,
                            frameIndex,
                            "inf",
                            "trust",
                            "trust.slot.rebind",
                            lastPhaseId,
                            elapsedMs - phaseStartedAtMs,
                            "CombatReplay",
                            "Perturbation ally death injected",
                            new Dictionary<string, object?>
                            {
                                ["mechanic"] = "perturbation_kill",
                                ["oldSlot"] = (int)ally.PartyPosition,
                                ["newSlot"] = (int)perspectivePos,
                                ["spot"] = ally.PartyPosition.ToString(),
                                ["reason"] = "ally_dead_fill_in",
                            }));
                    }
                }

                if (!allyDead
                    && perturbation is not null
                    && perturbation.WrongSlotAllyPos == ally.PartyPosition
                    && elapsedMs >= perturbation.WrongSlotStartMs
                    && (perturbation.WrongSlotEndMs <= 0L || elapsedMs <= perturbation.WrongSlotEndMs))
                {
                    if (perturbation.WrongSlotOverrideXZ.HasValue)
                    {
                        allyXZ = perturbation.WrongSlotOverrideXZ.Value;
                    }
                    else if (selfTrack is not null)
                    {
                        selfTrack.SamplePoseAt(elapsedMs, out allyXZ, out _, out _, out _);
                    }
                    allyMoving = false;
                }

                var allyPos3D = new Vector3(allyXZ.X, 0f, allyXZ.Y);
                partyBuf.Add(new PartyMemberSnapshot(
                    Slot: (byte)(partyBuf.Count + 1),
                    ObjectId: ally.ObjectId,
                    JobId: ally.JobId != default ? ally.JobId : ReplayInputLoader.DefaultJobForPosition(ally.PartyPosition),
                    Level: 90,
                    CurrentHp: allyDead ? 0u : ally.MaxHp,
                    MaxHp: ally.MaxHp,
                    CurrentMp: 10_000u,
                    MaxMp: 10_000u,
                    IsDead: allyDead)
                {
                    Role = ally.Role != JobRole.None ? ally.Role : ReplayInputLoader.ResolveJobRole(ReplayInputLoader.DefaultJobForPosition(ally.PartyPosition)),
                    ResolvedPartyPosition = ally.PartyPosition,
                    PositionYalms = allyPos3D,
                    FacingRadians = allyFacing,
                });

                traceActors?.Add(new ReplayActorFramePose(
                    ally.ActorId,
                    "Player",
                    ally.PartyPosition.ToString(),
                    allyXZ.X,
                    allyXZ.Y,
                    allyFacing,
                    !allyDead));
            }

            EntitySnapshot? primaryBossSnap = null;
            for (var i = 0; i < worldTracks.Count; i++)
            {
                var wt = worldTracks[i];
                var effectiveSpawn = dynamicSpawnedAt.TryGetValue(wt.ActorId, out var ds) ? Math.Min(wt.SpawnAtMs, ds) : wt.SpawnAtMs;
                var effectiveDespawn = dynamicDespawnedAt.TryGetValue(wt.ActorId, out var dd) ? (long?)dd : wt.DespawnAtMs;
                if (elapsedMs < effectiveSpawn || (effectiveDespawn.HasValue && elapsedMs >= effectiveDespawn.Value))
                    continue;

                wt.SamplePoseAt(elapsedMs, out var wtXZ, out var wtFacing, out var wtMoving, out var wpTargetable);
                var isTargetable = targetabilityOverrides.TryGetValue(wt.ActorId, out var ovTgt) ? ovTgt : wpTargetable;
                var isDead = wt.DeathAtMs.HasValue && elapsedMs >= wt.DeathAtMs.Value;
                var hasCast = activeCasts.TryGetValue(wt.ActorId, out var castRec) && elapsedMs < castRec.EndAtMs;

                var snap = new EntitySnapshot(
                    ObjectId: wt.ObjectId,
                    DataId: wt.DataId,
                    Category: wt.Kind == ReplayEntityKind.EventObj ? CombatEntityCategory.Friendly : CombatEntityCategory.Hostile,
                    PositionYalms: new Vector3(wtXZ.X, 0f, wtXZ.Y),
                    HitboxRadiusYalms: wt.HitboxRadiusYalms,
                    FacingRadians: wtFacing,
                    IsMoving: wtMoving,
                    IsCasting: hasCast,
                    CastActionId: hasCast ? castRec.ActionId : null,
                    CastRemainingMs: hasCast ? Math.Max(0L, castRec.EndAtMs - elapsedMs) : null,
                    IsTargetable: wt.Kind != ReplayEntityKind.EventObj && !isDead && isTargetable,
                    IsHostile: wt.Kind != ReplayEntityKind.EventObj,
                    IsDead: isDead,
                    InCombat: wt.Kind != ReplayEntityKind.EventObj && !isDead,
                    CurrentHp: isDead ? 0u : wt.MaxHp,
                    MaxHp: wt.MaxHp,
                    CurrentMp: wt.Kind == ReplayEntityKind.EventObj ? 0u : 10_000u,
                    MaxMp: wt.Kind == ReplayEntityKind.EventObj ? 0u : 10_000u,
                    CurrentTargetObjectId: wt.Kind == ReplayEntityKind.Boss ? selfObjectId : null)
                {
                    IsBoss = wt.Kind == ReplayEntityKind.Boss,
                    ObjectKind = wt.Kind == ReplayEntityKind.EventObj ? EntityObjectKind.EventObj : EntityObjectKind.BattleNpc,
                    CastLocation = hasCast ? new Vector3(castRec.LocationXZ.X, 0f, castRec.LocationXZ.Y) : null,
                    CastRotation = hasCast ? castRec.RotationRad : null,
                    CastTotalMs = hasCast ? castRec.TotalMs : null,
                    CastTargetObjectId = hasCast ? castRec.TargetObjectId : null,
                };

                entitiesBuf.Add(snap);
                if (wt.Kind == ReplayEntityKind.Boss && snap.IsTargetable == true && snap.IsDead != true && primaryBossSnap is null)
                    primaryBossSnap = snap;

                traceActors?.Add(new ReplayActorFramePose(
                    wt.ActorId,
                    wt.Kind.ToString(),
                    null,
                    wtXZ.X,
                    wtXZ.Y,
                    wtFacing,
                    !isDead));
            }

            // 5. 组装状态列表并驱动法系模拟读条（疾跑激活时注入原生 StatusId=50 以对齐 HasSprintStatus）。
            statusBuf.Clear();
            var hasSprintStatus = false;
            foreach (var st in activeStatuses.Values)
            {
                if (st.TargetObjectId == selfObjectId && st.StatusId == AEAssist4.Jobs.SharedCombatFacts.SprintStatusId)
                    hasSprintStatus = true;
                statusBuf.Add(new StatusSnapshot(
                    st.TargetObjectId,
                    st.StatusId,
                    st.SourceObjectId,
                    Math.Max(0L, st.ExpireAtMs - elapsedMs),
                    st.Stacks)
                {
                    ExtraParam = st.ExtraParam,
                });
            }

            if (sprintBuffRemSec > 0f && !hasSprintStatus)
            {
                statusBuf.Add(new StatusSnapshot(
                    selfObjectId,
                    AEAssist4.Jobs.SharedCombatFacts.SprintStatusId,
                    selfObjectId,
                    Math.Max(50L, (long)MathF.Round(sprintBuffRemSec * 1000f)),
                    1));
            }

            if (isCasterPerspective && options.SimulateCasterCasts && primaryBossSnap is not null)
            {
                if (simCasting)
                {
                    simCastRemainMs -= stepMs;
                    if (simCastRemainMs <= 0L)
                    {
                        simCasting = false;
                        simCastRemainMs = 0L;
                        simCastCooldownMs = SimulatedCasterGcdPauseMs;
                    }
                }
                else
                {
                    if (simCastCooldownMs > 0L)
                    {
                        simCastCooldownMs = Math.Max(0L, simCastCooldownMs - stepMs);
                    }
                    else
                    {
                        simCasting = true;
                        simCastRemainMs = SimulatedCasterCastDurationMs;
                    }
                }
            }
            else
            {
                simCasting = false;
                simCastRemainMs = 0L;
            }

            var frameEntities = entitiesBuf.ToArray();
            var frameParty = partyBuf.ToArray();
            var frameStatuses = statusBuf.ToArray();
            var frameEvents = frameEventsBuf.ToArray();
            var primaryTargetObjId = primaryBossSnap?.ObjectId ?? (frameEntities.Length > 0 ? frameEntities[0].ObjectId : (ulong?)null);

            var frame = new CombatFrame
            {
                Header = new CombatFrameHeader(simNowMs, territoryId, 42UL),
                Encounter = new EncounterSnapshot
                {
                    DutyState = DutyState.InProgress,
                    InCombat = true,
                    InBossBattle = true,
                    IsHighEndDuty = true,
                    IsPvp = false,
                    TerritoryId = territoryId,
                    WeatherId = currentWeatherId,
                },
                Player = new PlayerSnapshot(
                    ObjectId: selfObjectId,
                    JobId: selfJobId,
                    Level: 90,
                    PositionYalms: playerPos,
                    FacingRadians: playerFacing,
                    CurrentHp: 100_000u,
                    MaxHp: 100_000u,
                    CurrentMp: 10_000u,
                    MaxMp: 10_000u,
                    IsMoving: false,
                    IsCasting: simCasting,
                    CastActionId: simCasting ? 162u : null,
                    CastRemainingMs: simCasting ? simCastRemainMs : null,
                    IsDead: false,
                    InCombat: true,
                    CurrentTargetObjectId: primaryTargetObjId)
                {
                    Role = selfRole,
                    HitboxRadiusYalms = 0.5f,
                    PartyPosition = perspectivePos,
                },
                CurrentTarget = new CurrentTargetSnapshot(primaryTargetObjId),
                Party = frameParty,
                Entities = frameEntities,
                Statuses = frameStatuses,
                Events = new CombatEventBatch(
                    simNowMs - stepMs,
                    simNowMs,
                    new EventLoss(EventLossKind.Complete, null),
                    frameEvents),
            };

            // 6. 执行真实 MechanicsCoordinator 帧决策（含 EncounterHost + AutoHazardSensor）并计时。
            var frameStartTicks = Stopwatch.GetTimestamp();
            coordinator.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);
            var frameElapsedUs = (Stopwatch.GetTimestamp() - frameStartTicks) * 1_000_000L / Stopwatch.Frequency;
            scriptFrameUsSum += frameElapsedUs;
            scriptFrameCount++;
            if (frameElapsedUs > maxScriptFrameUs)
                maxScriptFrameUs = frameElapsedUs;

            // 记录阶段切换（优先使用声明式引擎 ActiveStageId，回退 ActiveDutyKey）。
            var curStage = host.ActiveStageId;
            var curPhase = !string.IsNullOrEmpty(curStage) ? curStage : host.ActiveDutyKey;
            if (!string.IsNullOrEmpty(curPhase) && !string.Equals(curPhase, lastPhaseId, StringComparison.Ordinal))
            {
                auditEntries.Add(new ReplayLogAuditEntry(
                    elapsedMs,
                    frameIndex,
                    "inf",
                    "trust",
                    "trust.phase",
                    curPhase,
                    0L,
                    "CombatReplay",
                    null,
                    new Dictionary<string, object?>
                    {
                        ["fromPhase"] = lastPhaseId,
                        ["toPhase"] = curPhase,
                        ["trigger"] = curPhase,
                        ["phaseElapsedMs"] = elapsedMs - phaseStartedAtMs,
                    }));
                lastPhaseId = curPhase;
                phaseStartedAtMs = elapsedMs;
                if (!visitedPhases.Contains(curPhase, StringComparer.Ordinal))
                    visitedPhases.Add(curPhase);
            }

            // 记录稳态无事件基准帧用于结束后 0 B 堆分配探针。
            if (host.HasActiveEncounterEngine && frameEvents.Length == 0)
            {
                lastSteadyFrame = frame;
                hasLastSteadyFrame = true;
            }

            // 7. 疾跑状态步进（对齐 combat-log-v1 字段 sprintReady）。
            if (coordinator.LatestMicroRequest.IsActive
                && Vector2.Distance(new Vector2(playerPos.X, playerPos.Z), new Vector2(coordinator.LatestMicroRequest.TargetPoint3D.X, coordinator.LatestMicroRequest.TargetPoint3D.Z)) > 8f
                && sprintCooldownRemSec <= 0f)
            {
                sprintActivationCount++;
                fourAxis.RecordSprintTriggered();
                sprintBuffRemSec = SprintDurationSec;
                sprintCooldownRemSec = SprintCooldownSec;
                auditEntries.Add(new ReplayLogAuditEntry(
                    elapsedMs,
                    frameIndex,
                    "inf",
                    "trust",
                    "trust.sprint.plan",
                    lastPhaseId,
                    elapsedMs - phaseStartedAtMs,
                    "CombatReplay",
                    null,
                    new Dictionary<string, object?>
                    {
                        ["decision"] = "activate",
                        ["dist"] = Vector2.Distance(new Vector2(playerPos.X, playerPos.Z), new Vector2(coordinator.LatestMicroRequest.TargetPoint3D.X, coordinator.LatestMicroRequest.TargetPoint3D.Z)),
                        ["ttiSec"] = 0.0,
                        ["sprintReady"] = true,
                    }));
            }

            // 8. 步进玩家运动学（零 SetPos，严格按物理跑速积分）+ 10Hz 位置包上报。
            var micro = coordinator.LatestMicroRequest;
            var moved = false;
            var stepDist = 0f;
            float? moveTargetX = null;
            float? moveTargetZ = null;
            var currentSpeed = sprintBuffRemSec > 0f ? options.SprintMoveSpeedYalmsPerSec : options.MoveSpeedYalmsPerSec;

            if (micro.IsActive)
            {
                var curXZ = new Vector2(playerPos.X, playerPos.Z);
                var dstXZ = new Vector2(micro.TargetPoint3D.X, micro.TargetPoint3D.Z);
                moveTargetX = dstXZ.X;
                moveTargetZ = dstXZ.Y;

                if (!lastLoggedMoveTarget.HasValue || Vector2.DistanceSquared(lastLoggedMoveTarget.Value, dstXZ) > 0.25f)
                {
                    lastLoggedMoveTarget = dstXZ;
                    auditEntries.Add(new ReplayLogAuditEntry(
                        elapsedMs,
                        frameIndex,
                        "dbg",
                        "trust",
                        "trust.move.plan",
                        lastPhaseId,
                        elapsedMs - phaseStartedAtMs,
                        "CombatReplay",
                        null,
                        new Dictionary<string, object?>
                        {
                            ["kind"] = "micro",
                            ["x"] = dstXZ.X,
                            ["z"] = dstXZ.Y,
                            ["dist"] = Vector2.Distance(curXZ, dstXZ),
                        }));
                }

                var delta = dstXZ - curXZ;
                var dist = delta.Length();
                if (dist > 0.05f)
                {
                    var maxStep = currentSpeed * stepSec;
                    var nextXZ = dist <= maxStep ? dstXZ : curXZ + ((delta / dist) * maxStep);
                    stepDist = Vector2.Distance(curXZ, nextXZ);
                    playerFacing = MathF.Atan2(delta.X, delta.Y);
                    playerPos = new Vector3(nextXZ.X, 0f, nextXZ.Y);
                    moved = stepDist > 0.01f;
                }
            }

            totalMoveDistance += stepDist;

            // 法系/治疗超滑步移动打断判定。
            if (moved && simCasting && simCastRemainMs > SlidecastWindowMs)
            {
                simCasting = false;
                simCastRemainMs = 0L;
                simCastCooldownMs = SimulatedCasterGcdPauseMs;
                casterInterruptedCount++;
                fourAxis.RecordCastInterrupt(isInvoluntary: true, isUnforced: true);
            }

            // Boss 输出圈 Uptime 统计（Hitbox + 3.0y）。
            var bossTargetableNow = false;
            var outOfMeleeNow = false;
            if (primaryBossSnap is { } activeBoss && activeBoss.PositionYalms is { } bossPos3D)
            {
                bossTargetableNow = true;
                bossTargetableSec += stepSec;
                var bossXZ = new Vector2(bossPos3D.X, bossPos3D.Z);
                var bossHitbox = activeBoss.HitboxRadiusYalms ?? 4.0f;
                var distToBoss = Vector2.Distance(new Vector2(playerPos.X, playerPos.Z), bossXZ);
                if (distToBoss > bossHitbox + DefaultBossMeleeReachBonusYalms)
                {
                    meleeOutOfRangeSec += stepSec;
                    outOfMeleeNow = true;
                }
            }

            var frameHints = hintsChannel.LatestOutput.WorldHints;
            var requireStayStill = frameHints.ImminentSpecialMode is WorldSpecialMode.NoMovement or WorldSpecialMode.Pyretic;
            var isMeleeRole = selfRole is JobRole.MeleeDps or JobRole.Tank;
            fourAxis.RecordFrame(new FourAxisFrameSample(
                AtMs: elapsedMs,
                StepMs: stepMs,
                PlayerX: playerPos.X,
                PlayerZ: playerPos.Z,
                PlayerFacingRad: playerFacing,
                BossTargetable: bossTargetableNow,
                GcdActiveThisFrame: bossTargetableNow && (!outOfMeleeNow || !isMeleeRole),
                IsMeleeRole: isMeleeRole,
                OutOfMeleeRange: outOfMeleeNow,
                SprintActive: sprintBuffRemSec > 0f,
                RequireStayStill: requireStayStill,
                CurrentTargetObjectId: primaryTargetObjId));

            world.SetPlayer(world.Player with
            {
                PositionYalms = playerPos,
                FacingRadians = playerFacing,
                IsMoving = moved,
            });
            quantizer.RecordClientSample(simNowMs, new Vector2(playerPos.X, playerPos.Z), playerFacing, isMoving: moved);

            // 9. 快照当帧活跃危险原语，供下一帧 ActionEffect 精确判定与 2D 轨迹导出。
            previousHazards.Clear();

            List<ReplayHazardTraceItem>? traceHazards = null;
            if (coordinator.TryGetSnapshot(out var radarSnap))
            {
                if (options.CaptureFrameTrace)
                    traceHazards = new List<ReplayHazardTraceItem>(radarSnap.HazardCount);

                for (var h = 0; h < radarSnap.HazardCount; h++)
                {
                    var item = radarSnap.Hazards[h];
                    var hz = item.Primitive;
                    previousHazards.Add((hz, item.ActionId, item.RuleId));
                    traceHazards?.Add(new ReplayHazardTraceItem(
                        hz.Id,
                        hz.Kind.ToString(),
                        hz.Origin.X,
                        hz.Origin.Y,
                        hz.Param1,
                        hz.Param2,
                        hz.FacingRadians));
                }
            }

            if (frameTrace is not null)
            {
                var serverNowXZ = quantizer.GetServerStateAt(simNowMs).PositionXZ;
                frameTrace.Add(new ReplayFrameSnapshot
                {
                    FrameIndex = frameIndex,
                    AtMs = elapsedMs,
                    PhaseId = curPhase,
                    StateName = curPhase,
                    ClientX = playerPos.X,
                    ClientZ = playerPos.Z,
                    ServerX = serverNowXZ.X,
                    ServerZ = serverNowXZ.Y,
                    MoveTargetX = moveTargetX,
                    MoveTargetZ = moveTargetZ,
                    SprintActive = sprintBuffRemSec > 0f,
                    ScriptFrameUs = frameElapsedUs,
                    Actors = traceActors ?? [],
                    Hazards = traceHazards ?? [],
                });
            }
        }

        // 10. 稳态热路径 0 B 堆分配探针（在回放结束后单独测量，不污染运行期统计）。
        long steadyStateAllocBytes = 0L;
        if (options.MeasureSteadyStateAllocations && hasLastSteadyFrame && host.HasActiveEncounterEngine)
        {
            var warmup = Math.Max(2, options.SteadyStateWarmupIterations);
            for (var w = 0; w < warmup; w++)
                coordinator.OnCombatFrame(in lastSteadyFrame, isCombatPaused: false, isCombatStopped: false);

            var before = GC.GetAllocatedBytesForCurrentThread();
            coordinator.OnCombatFrame(in lastSteadyFrame, isCombatPaused: false, isCombatStopped: false);
            var after = GC.GetAllocatedBytesForCurrentThread();
            steadyStateAllocBytes = Math.Max(0L, after - before);
        }

        var debugInfo = host.GetDebugInfo();
        var isTripped = debugInfo.ScriptState is EncounterScriptState.Failed or EncounterScriptState.NegativeCached;
        var tripReason = isTripped && !string.IsNullOrWhiteSpace(debugInfo.ScriptErrorSummary)
            ? debugInfo.ScriptErrorSummary
            : null;
        var avgScriptUs = scriptFrameCount > 0 ? (double)scriptFrameUsSum / scriptFrameCount : 0.0;
        var meleeUptimeRatio = bossTargetableSec > 1e-6
            ? Math.Clamp(1.0 - (meleeOutOfRangeSec / bossTargetableSec), 0.0, 1.0)
            : 1.0;

        for (var i = 0; i < hitEvents.Count; i++)
        {
            var he = hitEvents[i];
            if (string.Equals(he.Reason, "ExplicitSoakGoal", StringComparison.Ordinal))
                fourAxis.RecordMandatoryGoalOutcome(!he.WasHit);
            if (he.WasHit && !he.IsUnavoidable)
                fourAxis.RecordUnplannedHit(isFatal: string.Equals(he.Reason, "ExplicitSoakGoal", StringComparison.Ordinal));
        }

        var fourAxisReport = fourAxis.FinalizeReport(
            fightKey: timeline.FightKey,
            encounterKey: host.ActiveDutyKey ?? resolvedModuleKey,
            perspectiveJob: selfJobId.ToString(),
            strategyPresetId: effectivePresetId,
            durationMsOverride: totalDurationMs,
            bossTargetableMsOverride: (long)Math.Round(bossTargetableSec * 1000.0),
            totalCastInterruptsOverride: casterInterruptedCount,
            involuntaryCastInterruptsOverride: casterInterruptedCount,
            unforcedCastInterruptsOverride: casterInterruptedCount);

        return new CombatReplayReport
        {
            FightKey = timeline.FightKey,
            ModuleKey = host.ActiveDutyKey ?? resolvedModuleKey,
            TerritoryId = territoryId,
            PerspectivePosition = perspectivePos.ToString(),
            PerspectiveJob = selfJobId.ToString(),
            StrategyPresetId = effectivePresetId,
            DurationMs = totalDurationMs,
            TotalFrames = frameIndex,
            IsModuleTripped = isTripped,
            TripReason = tripReason,
            VisitedPhases = visitedPhases,
            Metrics = new CombatReplayMetrics
            {
                AvoidableHits = avoidableHits,
                UnavoidableHits = unavoidableHits,
                MinSafetyMarginMs = double.IsFinite(minSafetyMarginMs) ? minSafetyMarginMs : 0.0,
                MinSafetyMarginYalms = float.IsFinite(minSafetyMarginYalms) ? minSafetyMarginYalms : 0f,
                MeleeOutOfRangeSec = Math.Round(meleeOutOfRangeSec, 4),
                BossTargetableSec = Math.Round(bossTargetableSec, 4),
                MeleeUptimeRatio = Math.Round(meleeUptimeRatio, 4),
                CasterInterruptedCount = casterInterruptedCount,
                TotalMoveDistanceYalms = Math.Round(totalMoveDistance, 4),
                SprintActivationCount = sprintActivationCount,
                SprintReservationViolations = 0,
                AvgScriptFrameUs = Math.Round(avgScriptUs, 2),
                MaxScriptFrameUs = maxScriptFrameUs,
                SteadyStateAllocBytes = steadyStateAllocBytes,
                TotalPositionPackets = quantizer.TotalPacketsSent,
                MaxPositionLagYalms = quantizer.MaxObservedPositionLagYalms,
                AsyncCompletedSolves = 0,
            },
            HitEvents = hitEvents,
            FrameTrace = frameTrace ?? [],
            FourAxisReport = fourAxisReport,
            AuditEntries = auditEntries,
        };
        }
        finally
        {
            if (Directory.Exists(tempOverlayDir))
            {
                try { Directory.Delete(tempOverlayDir, recursive: true); } catch { }
            }
        }
    }

    private static void EvaluateActionEffectHit(
        ReplayTimelineEvent ae,
        ReplayFightTimeline timeline,
        Dictionary<long, ReplayActorTrack> actorById,
        ClientPositionPacketQuantizer quantizer,
        long simNowMs,
        long elapsedMs,
        string? phaseId,
        List<(HazardPrimitive Primitive, uint ActionId, uint RuleId)> activeHazards,
        List<ReplayHitEvent> hitEvents,
        List<ReplayLogAuditEntry> auditEntries,
        long frameIndex,
        long phaseStartedAtMs,
        ref int avoidableHits,
        ref int unavoidableHits,
        ref double minSafetyMarginMs,
        ref float minSafetyMarginYalms)
    {
        var serverPosXZ = quantizer.GetServerStateAt(simNowMs).PositionXZ;
        var hasExplicitRule = timeline.HitRules.TryGetValue(ae.ActionId, out var rule);

        if (ae.IsUnavoidable || (hasExplicitRule && rule!.Kind == ReplayHitRuleKind.Unavoidable))
        {
            unavoidableHits++;
            hitEvents.Add(new ReplayHitEvent
            {
                AtMs = elapsedMs,
                PhaseId = phaseId,
                ActionId = ae.ActionId,
                ActionName = rule?.ActionName ?? ae.Label,
                SourceDataId = ae.SourceDataId,
                IsUnavoidable = true,
                WasHit = true,
                ServerPlayerX = serverPosXZ.X,
                ServerPlayerZ = serverPosXZ.Y,
                SafetyMarginYalms = 0f,
                SafetyMarginMs = 0.0,
                Reason = "Unavoidable",
            });
            return;
        }

        // 1. 显式规则评估（精确圆/月环/扇形/矩形/强制踩圈）。
        if (hasExplicitRule && rule!.Kind != ReplayHitRuleKind.FromActiveHazards)
        {
            var center = rule.CenterX.HasValue && rule.CenterZ.HasValue
                ? new Vector2(rule.CenterX.Value, rule.CenterZ.Value)
                : ResolveEventLocation(ae, actorById, elapsedMs);
            var facing = ResolveEventFacing(ae, actorById, elapsedMs);

            if (rule.Kind == ReplayHitRuleKind.SoakMandatoryGoal)
            {
                var goalCenter = center;
                var goalRadius = rule.OuterRadius > 0f ? rule.OuterRadius : 2.0f;
                var dist = Vector2.Distance(serverPosXZ, goalCenter);
                var marginYalms = goalRadius - dist;
                var wasHit = marginYalms < 0f;
                var marginMs = wasHit
                    ? 0.0
                    : quantizer.ComputeSafetyLeadTimeMs(simNowMs, BaseSimTimeMs, p => Vector2.Distance(p, goalCenter) <= goalRadius);

                RecordAvoidableOutcome(
                    ae, rule.ActionName ?? ae.Label, phaseId, elapsedMs, frameIndex, phaseStartedAtMs,
                    serverPosXZ, wasHit, marginYalms, marginMs, "ExplicitSoakGoal",
                    hitEvents, auditEntries, ref avoidableHits, ref minSafetyMarginMs, ref minSafetyMarginYalms);
                return;
            }

            var prim = ReplayOverrideStaging.BuildHazardFromRule(rule, center, facing, simNowMs * 0.001f);
            var sdf = prim.SignedDistance(serverPosXZ);
            var ruleHit = sdf < 0f;
            var ruleMarginMs = ruleHit
                ? 0.0
                : quantizer.ComputeSafetyLeadTimeMs(simNowMs, BaseSimTimeMs, p => prim.SignedDistance(p) >= 0f);

            RecordAvoidableOutcome(
                ae, rule.ActionName ?? ae.Label, phaseId, elapsedMs, frameIndex, phaseStartedAtMs,
                serverPosXZ, ruleHit, sdf, ruleMarginMs, $"ExplicitRule:{rule.Kind}",
                hitEvents, auditEntries, ref avoidableHits, ref minSafetyMarginMs, ref minSafetyMarginYalms);
            return;
        }

        // 2. 自动复用模块提交的活跃危险原语进行 10Hz + 150ms 滞后真值判定（严格按 ActionId 与时间窗过滤，杜绝跨技能误判）。
        if (activeHazards.Count > 0)
        {
            var nowSec = elapsedMs * 0.001f;
            var hasExplicitActionMatch = false;
            if (ae.ActionId != 0u)
            {
                for (var i = 0; i < activeHazards.Count; i++)
                {
                    var item = activeHazards[i];
                    var hz = item.Primitive;
                    if (TriEngineReplayRunner.IsHazardSkippedInEvaluation(in hz, item.RuleId))
                        continue;
                    if (nowSec < hz.StartSec - 0.5f || nowSec > hz.EndSec + 0.5f)
                        continue;
                    if (item.ActionId == ae.ActionId || (item.ActionId == 0u && item.RuleId == ae.ActionId))
                    {
                        hasExplicitActionMatch = true;
                        break;
                    }
                }
            }

            var worstSdf = float.PositiveInfinity;
            var matched = false;
            HazardPrimitive worstHazard = default;
            for (var i = 0; i < activeHazards.Count; i++)
            {
                var item = activeHazards[i];
                var hz = item.Primitive;
                if (TriEngineReplayRunner.IsHazardSkippedInEvaluation(in hz, item.RuleId))
                    continue;
                if (nowSec < hz.StartSec - 0.5f || nowSec > hz.EndSec + 0.5f)
                    continue;

                if (ae.ActionId != 0u)
                {
                    var matchesAction = item.ActionId == ae.ActionId || (item.ActionId == 0u && item.RuleId == ae.ActionId);
                    if (hasExplicitActionMatch)
                    {
                        if (!matchesAction)
                            continue;
                    }
                    else if (item.ActionId != 0u)
                    {
                        continue;
                    }
                }

                var evalHz = hz.IsMovingOrRotating ? hz.AtTime(nowSec) : hz;
                var sdf = evalHz.SignedDistance(serverPosXZ);
                if (sdf < worstSdf)
                {
                    worstSdf = sdf;
                    worstHazard = evalHz;
                    matched = true;
                }
            }

            if (!matched)
                return;

            var wasHit = worstSdf < 0f;
            var marginMs = wasHit
                ? 0.0
                : quantizer.ComputeSafetyLeadTimeMs(simNowMs, BaseSimTimeMs, p => worstHazard.SignedDistance(p) >= 0f);

            RecordAvoidableOutcome(
                ae, ae.Label, phaseId, elapsedMs, frameIndex, phaseStartedAtMs,
                serverPosXZ, wasHit, worstSdf, marginMs, $"ActiveHazard:{worstHazard.Kind}",
                hitEvents, auditEntries, ref avoidableHits, ref minSafetyMarginMs, ref minSafetyMarginYalms);
            return;
        }
    }

    private static void RecordAvoidableOutcome(
        ReplayTimelineEvent ae,
        string? actionName,
        string? phaseId,
        long elapsedMs,
        long frameIndex,
        long phaseStartedAtMs,
        Vector2 serverPosXZ,
        bool wasHit,
        float marginYalms,
        double marginMs,
        string reason,
        List<ReplayHitEvent> hitEvents,
        List<ReplayLogAuditEntry> auditEntries,
        ref int avoidableHits,
        ref double minSafetyMarginMs,
        ref float minSafetyMarginYalms)
    {
        if (marginYalms < minSafetyMarginYalms)
            minSafetyMarginYalms = marginYalms;
        if (marginMs < minSafetyMarginMs)
            minSafetyMarginMs = marginMs;

        if (wasHit)
        {
            avoidableHits++;
            auditEntries.Add(new ReplayLogAuditEntry(
                elapsedMs,
                frameIndex,
                "wrn",
                "trust",
                "trust.hit.unplanned",
                phaseId,
                elapsedMs - phaseStartedAtMs,
                "CombatReplay",
                reason,
                new Dictionary<string, object?>
                {
                    ["actionId"] = ae.ActionId,
                    ["actionName"] = actionName ?? $"Action#{ae.ActionId}",
                    ["sourceEntityId"] = ae.SourceActorId,
                    ["sourceDataId"] = ae.SourceDataId,
                    ["damage"] = ae.Amount > 0 ? ae.Amount : 50_000L,
                    ["mechanicHint"] = reason,
                    ["playerX"] = serverPosXZ.X,
                    ["playerZ"] = serverPosXZ.Y,
                }));
        }

        hitEvents.Add(new ReplayHitEvent
        {
            AtMs = elapsedMs,
            PhaseId = phaseId,
            ActionId = ae.ActionId,
            ActionName = actionName,
            SourceDataId = ae.SourceDataId,
            IsUnavoidable = false,
            WasHit = wasHit,
            ServerPlayerX = serverPosXZ.X,
            ServerPlayerZ = serverPosXZ.Y,
            SafetyMarginYalms = marginYalms,
            SafetyMarginMs = marginMs,
            Reason = reason,
        });
    }

    private static DutyStrategySelection? ResolveEffectiveStrategySelection(CombatReplayOptions options)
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

    private static string NormalizeGlobalStrategyId(string presetId) => presetId.Trim().ToLowerInvariant() switch
    {
        "moogle" => MechanicsSettings.StrategyProfileMoogle,
        "wild-unified" or "wildunified" or "wild" => MechanicsSettings.StrategyProfileWildUnified,
        "na-pf" or "napf" => MechanicsSettings.StrategyProfileNaPf,
        _ => MechanicsSettings.StrategyProfileGame8,
    };

    private static ulong ResolveObjectId(long actorId, Dictionary<long, ReplayActorTrack> actorById, ulong fallback)
    {
        if (actorId != 0L && actorById.TryGetValue(actorId, out var track))
            return track.ObjectId;
        return actorId > 0L ? (ulong)actorId : fallback;
    }

    private static Vector2 ResolveEventLocation(ReplayTimelineEvent ev, Dictionary<long, ReplayActorTrack> actorById, long elapsedMs)
    {
        if (ev.X.HasValue && ev.Z.HasValue)
            return new Vector2(ev.X.Value, ev.Z.Value);
        if (actorById.TryGetValue(ev.SourceActorId, out var src))
        {
            src.SamplePoseAt(elapsedMs, out var pos, out _, out _, out _);
            return pos;
        }
        return Vector2.Zero;
    }

    private static float ResolveEventFacing(ReplayTimelineEvent ev, Dictionary<long, ReplayActorTrack> actorById, long elapsedMs)
    {
        if (ev.FacingRad.HasValue)
            return ev.FacingRad.Value;
        if (actorById.TryGetValue(ev.SourceActorId, out var src))
        {
            src.SamplePoseAt(elapsedMs, out _, out var facing, out _, out _);
            return facing;
        }
        return 0f;
    }

    private static void PruneExpiredCasts(Dictionary<long, ActiveCastRecord> activeCasts, long elapsedMs)
    {
        if (activeCasts.Count == 0)
            return;

        List<long>? expired = null;
        foreach (var kv in activeCasts)
        {
            if (elapsedMs >= kv.Value.EndAtMs)
            {
                expired ??= [];
                expired.Add(kv.Key);
            }
        }

        if (expired is not null)
        {
            for (var i = 0; i < expired.Count; i++)
                activeCasts.Remove(expired[i]);
        }
    }

    private static void PruneExpiredStatuses(Dictionary<(ulong TargetObjId, uint StatusId), ActiveStatusRecord> activeStatuses, long elapsedMs)
    {
        if (activeStatuses.Count == 0)
            return;

        List<(ulong, uint)>? expired = null;
        foreach (var kv in activeStatuses)
        {
            if (elapsedMs >= kv.Value.ExpireAtMs)
            {
                expired ??= [];
                expired.Add(kv.Key);
            }
        }

        if (expired is not null)
        {
            for (var i = 0; i < expired.Count; i++)
                activeStatuses.Remove(expired[i]);
        }
    }

    private readonly record struct ActiveCastRecord(
        uint ActionId,
        long StartAtMs,
        long EndAtMs,
        long TotalMs,
        Vector2 LocationXZ,
        float RotationRad,
        ulong? TargetObjectId);

    private readonly record struct ActiveStatusRecord(
        ulong TargetObjectId,
        uint StatusId,
        ulong SourceObjectId,
        long ExpireAtMs,
        byte Stacks,
        ushort ExtraParam);

    private sealed class ReplayComputeClock : AEAssist4.Mechanics.IComputeClock
    {
        public long ElapsedMicroseconds => (Stopwatch.GetTimestamp() * 1_000_000L) / Stopwatch.Frequency;
    }
}
