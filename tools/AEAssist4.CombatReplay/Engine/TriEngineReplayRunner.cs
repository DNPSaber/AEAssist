using System.Diagnostics;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AEAssist4.ContentPacks;
using AEAssist4.CombatReplay.Adjudication;
using AEAssist4.CombatReplay.Data;
using AEAssist4.CombatReplay.Evaluation;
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
using Microsoft.Extensions.DependencyInjection.Extensions;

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
    private const long BaseSimTimeMs = 0L;
    // Keep replay events separate from player actions (1) and simulated world events (2).
    private const ushort ReplayCaptureSourceOrdinal = 4;
    private const float SprintDurationSec = 10.0f;
    private const float SprintCooldownSec = 60.0f;
    private static readonly PropertyInfo? PerceptionSinkProperty =
        typeof(EncounterPerceptionPipeline).GetProperty("Sink", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
    private const float DefaultBossMeleeBonus = 3.0f;
    private const uint ActionLeyLines = 3573u;
    private const uint ActionRetrace = 36988u;
    private const uint ActionBetweenTheLines = 7419u;
    private const uint ActionAetherialManipulation = 155u;
    private const uint ActionHellsIngress = 24401u;
    private const uint ActionHellsEgress = 24402u;
    private const uint ActionRegress = 24403u;
    private const long HellsGateDurationMs = 10_000L;
    private const ulong HellsGateVirtualObjectId = 0x5000_0002UL;
    private const uint StatusLeyLines = 737u;
    private const uint StatusCircleOfPower = 738u;
    private const uint StatusPotion = 49u;
    private const uint LeyLinesDataId = 0x179u;
    private const ulong LeyLinesVirtualObjectId = 0x5000_0001UL;
    private const float LeyLinesRadiusYalms = 3.0f;
    private const long LeyLinesDurationMs = 20_000L;
    private const float LeyLinesHasteMultiplier = 0.85f;
    private const float PotionDamageMultiplier = 1.08f;
    private const int MaxReplaySimEntities = 250; // 低于 SimulatedCombatWorld.EntityCapacity (256)
    private const int MaxReplayHostileInCombat = 60; // 低于 CombatFramePublisher 默认 enemyListCapacity (64)
    internal const float ServerArenaTeleportThresholdYalms = 25.0f;
    private const float ArenaCenterRelocationEpsilonYalms = 1.0f;
    private const float ArenaTeleportBoundsToleranceYalms = 1.0f;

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

    /// <summary>判定当前避险请求是否属于允许强断读条的紧急中断（排除普通 HazardAvoidance 掩蔽）。</summary>
    public static bool IsEmergencyCastInterrupt(bool forceCancelCast, CasterMovementRegime regime) =>
        forceCancelCast || regime == CasterMovementRegime.EmergencyBreak;

    /// <summary>推进一帧停步冲刷状态机，返回写入模拟世界的 <c>IsMoving</c> 标志。</summary>
    public static bool StepStopFlushIsMoving(bool movedThisFrame, int stopFlushFrames, ref int remainingStopFlushFrames)
    {
        if (movedThisFrame)
        {
            remainingStopFlushFrames = Math.Max(0, stopFlushFrames);
            return true;
        }

        if (remainingStopFlushFrames > 0)
        {
            remainingStopFlushFrames--;
            return true;
        }

        return false;
    }

    /// <summary>判定真实轨迹单帧跳变是否属于服务端强制切场传送（屏蔽常规走位、突进与击退）。</summary>
    public static bool ShouldSyncGhostArenaTeleport(Vector2 prevGhostXZ, Vector2 ghostXZ) =>
        float.IsFinite(prevGhostXZ.X) && float.IsFinite(prevGhostXZ.Y)
        && float.IsFinite(ghostXZ.X) && float.IsFinite(ghostXZ.Y)
        && Vector2.Distance(prevGhostXZ, ghostXZ) > ServerArenaTeleportThresholdYalms;

    /// <summary>判定场地边界切场后是否应将玩家同步传送至已处于新场地内的真实玩家坐标。</summary>
    public static bool ShouldSyncArenaBoundsTeleport(Vector2 currentPlayerXZ, Vector2 ghostXZ, in ArenaBounds arenaBounds) =>
        !arenaBounds.IsUnbounded
        && float.IsFinite(currentPlayerXZ.X) && float.IsFinite(currentPlayerXZ.Y)
        && float.IsFinite(ghostXZ.X) && float.IsFinite(ghostXZ.Y)
        && float.IsFinite(arenaBounds.Center.X) && float.IsFinite(arenaBounds.Center.Y)
        && Vector2.Distance(currentPlayerXZ, arenaBounds.Center) > ServerArenaTeleportThresholdYalms
        && arenaBounds.SignedDistanceInside(ghostXZ, applyPlayerInset: false) >= -ArenaTeleportBoundsToleranceYalms;

    /// <summary>
    /// 判定场地边界中心是否发生了跨独立场地的服务端强制切场（中心跳变 &gt;25y 且玩家仍滞留在旧场地 &gt;25y 外），
    /// 返回应落地的安全坐标（优先使用已在新场地内的真实玩家坐标，否则将过渡中的稀疏插值坐标钳位至新场地可行走边缘）。
    /// </summary>
    public static bool TryResolveDisjointArenaTeleportDestination(
        Vector2 prevArenaCenterXZ,
        Vector2 currentPlayerXZ,
        Vector2 ghostXZ,
        in ArenaBounds arenaBounds,
        float nowSec,
        out Vector2 destinationXZ)
    {
        destinationXZ = default;
        if (arenaBounds.IsUnbounded
            || !float.IsFinite(prevArenaCenterXZ.X) || !float.IsFinite(prevArenaCenterXZ.Y)
            || !float.IsFinite(currentPlayerXZ.X) || !float.IsFinite(currentPlayerXZ.Y)
            || !float.IsFinite(arenaBounds.Center.X) || !float.IsFinite(arenaBounds.Center.Y))
        {
            return false;
        }

        if (Vector2.Distance(prevArenaCenterXZ, arenaBounds.Center) <= ServerArenaTeleportThresholdYalms
            || Vector2.Distance(currentPlayerXZ, arenaBounds.Center) <= ServerArenaTeleportThresholdYalms)
        {
            return false;
        }

        if (float.IsFinite(ghostXZ.X) && float.IsFinite(ghostXZ.Y))
        {
            if (arenaBounds.SignedDistanceInside(ghostXZ, applyPlayerInset: false) >= -ArenaTeleportBoundsToleranceYalms)
            {
                destinationXZ = ghostXZ;
                return true;
            }

            var clamped = arenaBounds.ClampWalkable(ghostXZ, nowSec, extraMargin: 1.0f);
            if (float.IsFinite(clamped.X) && float.IsFinite(clamped.Y)
                && arenaBounds.SignedDistanceInside(clamped, applyPlayerInset: true) >= 0f)
            {
                destinationXZ = clamped;
                return true;
            }
        }

        destinationXZ = arenaBounds.Center;
        return true;
    }

    private static TriEngineReplayReport RunCore(EncounterTape tape, TriEngineReplayOptions options)
    {
        var wallSw = Stopwatch.StartNew();
        var timeline = tape.Timeline;
        var stepMs = options.ResolveEffectiveStepMs();
        var effectiveStopFlushFrames = options.ResolveEffectiveStopFlushFrames();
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
            : (!string.IsNullOrWhiteSpace(tape.EncounterKey)
               && !string.Equals(tape.EncounterKey, "unknown", StringComparison.OrdinalIgnoreCase)
                ? tape.EncounterKey
                : (!string.IsNullOrWhiteSpace(timeline.ModuleKeyHint) ? timeline.ModuleKeyHint.Trim() : "auto"));

        // 2. 加载 Pack v2 官方内容包根（data/packs/_official）并填充真实动作几何（绝不使用 EmptyActionGeometryData）。
        var dutiesDir = ReplayActionGeometryFactory.ResolveDutiesDirectory(options.DutiesDirectory);
        var tempConfigDir = Path.Combine(Path.GetTempPath(), "ae-combat-replay-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempConfigDir);
        var tempScriptCacheDir = Path.Combine(tempConfigDir, "script-cache");
        var effectiveDutiesDir = dutiesDir;
        if (!string.IsNullOrWhiteSpace(options.CustomScriptPath)
            && ReplayOverrideStaging.TryStageCustomScriptOverlay(
                dutiesDir,
                resolvedModuleKey,
                timeline.TerritoryId,
                options.CustomScriptPath,
                Path.Combine(tempConfigDir, "duties-overlay"),
                out var stagedOverlayDir)
            && stagedOverlayDir is not null)
        {
            effectiveDutiesDir = stagedOverlayDir;
        }

        var dutyCatalog = new DutyDataCatalog();
        if (!string.IsNullOrWhiteSpace(effectiveDutiesDir) && Directory.Exists(effectiveDutiesDir))
            dutyCatalog.LoadFromDirectory(effectiveDutiesDir);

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
            world.DeclareParty(SimulatedPartySpec.Default with { SupportWindows = supportWindows, SupportFactor = 1.0f });

        world.SetHeader(timeline.TerritoryId, 1UL);
        world.SetEncounter(world.Encounter with
        {
            InCombat = true,
            InBossBattle = true,
            DutyState = DutyState.InProgress,
            IsHighEndDuty = true,
            TerritoryId = timeline.TerritoryId,
            WeatherId = timeline.InitialWeatherId,
        });

        var clock = new ReplayComputeClock();
        var simNowMs = BaseSimTimeMs;
        var hasActiveWaymarks = !options.DisableWaymarks && tape.Waymarks is { HasAnyActive: true };
        var waymarkSource = options.DisableWaymarks ? "disabled" : (hasActiveWaymarks ? tape.WaymarkSource : "none");

        // 直接复用 AEAssist4.Mechanics 共享仿真原语（零复制）。
        var quantizer = new ClientPositionPacketQuantizer(options.NetworkProfile);
        quantizer.RecordClientSample(
            -Math.Max(500L, options.NetworkProfile.UplinkLatencyMs + 100L),
            startXZ,
            startFacing,
            isMoving: false);
        var eventCapture = new ReplayCombatEventCapture();
        eventCapture.Start();
        world.AttachCombatEventCapture(eventCapture);
        world.SetFieldWaymarks(hasActiveWaymarks ? BuildFieldWaymarkSnapshot(tape.Waymarks) : default);

        using var host = new MockDalamudHost(world, tempConfigDir);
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
                // 隔离 Roslyn 副本脚本编译缓存至临时目录，避免污染只读 data/packs/_official/duties/，并透传主线程派发器与内容包运行时。
                overrides.Replace(ServiceDescriptor.Singleton<EncounterHost>(sp => new EncounterHost(
                    sp.GetRequiredService<Configuration>(),
                    sp.GetRequiredService<PartyPositionResolver>(),
                    sp.GetService<AEAssist4.Framework.RuntimePathLayout>(),
                    sp.GetService<AEAssist4.Mechanics.IComputeClock>(),
                    scriptCacheDirectoryOverride: tempScriptCacheDir,
                    frameworkDispatcher: sp.GetService<FrameworkDispatcher>(),
                    contentPackRuntime: sp.GetService<IContentPackRuntime>())));
            });

            // 填充真实/离线动作几何表到 DI 的 MockMemApiData。
            var actionData = App.Resolve<IMemApiData>();
            if (actionData is MockMemApiData mockData)
            {
                if (dutyCatalog.Count > 0)
                    ReplayActionGeometryFactory.PopulateFromCatalog(mockData, dutyCatalog, timeline.TerritoryId);
                ReplayActionGeometryFactory.PopulateFromLuminaSqpack(mockData, options.LuminaSqpackPath);
            }

            // 同步停步冲刷延迟到单一运动所有者 MockMemApiMovement。
            var mockMovement = App.Resolve<IMemApiMovement>() as MockMemApiMovement;
            if (mockMovement is not null)
                mockMovement.StopLagMs = effectiveStopFlushFrames > 0 ? effectiveStopFlushFrames * stepMs : 0L;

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
            config.Mechanics.ControlMovement = options.EnableTrust;
            config.Mechanics.AutoApproachTargetInCombat = options.AutoApproachTargetInCombat;
            config.Mechanics.EnableTimelineChoreography = options.EnableTimelineChoreography;
            config.Mechanics.AsyncSolverEnabled = options.AsyncSolverEnabled;
            config.Mechanics.Radar.Enabled = options.EnableTrust; // 供回放帧读取合并后危险快照。
            config.Mechanics.Coop.ForceHumanPartyMode = true;
            if (options.MobilityPolicy is { } mobPolicy)
                config.Mechanics.MobilityPolicy = mobPolicy;
            if (options.EnableDutyFlowApproach)
            {
                // 启动并立即暂停 DutyFlow 周期：既保持 DutyFlow.Enabled=true 供 CombatObjectiveBuilder 贴近攻击环，
                // 又让 DutyFlowService 每帧在 IsPaused 处 O(1) 早退，避免反复调用 StartCycle/LoadCatalog。
                var dutyFlow = App.Resolve<AEAssist4.DutyFlow.DutyFlowService>();
                dutyFlow.StartCycle();
                dutyFlow.PauseCycle();
                config.DutyFlow.Enabled = true;
                config.DutyFlow.EnableNonBossCombatMovement = true;
            }
            config.Mechanics.CustomDutiesDirectory = effectiveDutiesDir ?? string.Empty;
            config.Mechanics.ActiveStrategyProfileId = NormalizeGlobalStrategyId(effectivePresetId);
            var canonicalDutyKey = timeline.TerritoryId != 0u
                && dutyCatalog.TryGetByTerritoryId(timeline.TerritoryId, out var matchedBundle)
                && !string.IsNullOrWhiteSpace(matchedBundle.DutyKey)
                ? matchedBundle.DutyKey
                : resolvedModuleKey;
            if (effectiveSelection is not null && !string.IsNullOrWhiteSpace(canonicalDutyKey))
            {
                config.Mechanics.EncounterStrategies[canonicalDutyKey] = CloneSelection(effectiveSelection);
                if (!string.IsNullOrWhiteSpace(resolvedModuleKey)
                    && !string.Equals(resolvedModuleKey, canonicalDutyKey, StringComparison.OrdinalIgnoreCase))
                {
                    config.Mechanics.EncounterStrategies[resolvedModuleKey] = CloneSelection(effectiveSelection);
                }
            }

            var coordinator = App.Resolve<MechanicsCoordinator>();
            var encounterHost = App.Resolve<EncounterHost>();
            var combatService = App.Resolve<CombatRoutineService>();
            var hintsChannel = App.Resolve<MechanicsWorldHintsChannel>();
            var perceptionSink = ResolvePerceptionSink(coordinator.Perception);

            // 无条件锁定本机及 7 名队友的 8 人显式站位映射（即使 --no-acr 或未加载 ACR 也不发生槽位串位）。
            combatService.PartyPositionOverride = subPos;
            var partyOverrides = coordinator.Perception.PartyPositionOverrides;
            partyOverrides.Clear();
            if (subPos != PartyPosition.None)
                partyOverrides.ExplicitRosterByEntityId[selfObjectId] = subPos;
            foreach (var ally in allyTracks)
            {
                if (ally.PartyPosition != PartyPosition.None)
                    partyOverrides.ExplicitRosterByEntityId[ally.ObjectId] = ally.PartyPosition;
            }
            encounterHost.SetPartyPositionOverrides(partyOverrides);

            // 可选加载真实 ACR 包（支持用户外部 ACR 目录叠加内置只读 ACR 目录，用户同名包优先）。
            var acrLoaded = false;
            string? loadedRotationId = null;
            var hasUserAcr = !string.IsNullOrWhiteSpace(options.AcrDirectory) && Directory.Exists(options.AcrDirectory);
            var hasBundledAcr = !string.IsNullOrWhiteSpace(options.BundledAcrDirectory) && Directory.Exists(options.BundledAcrDirectory);
            if (options.EnableAcr && (hasUserAcr || hasBundledAcr))
            {
                var manager = App.Resolve<RotationManager>();
                if (hasUserAcr)
                    manager.SetAcrRootDirectories(options.AcrDirectory!, hasBundledAcr ? options.BundledAcrDirectory : null);
                else
                    manager.SetAcrRootDirectory(options.BundledAcrDirectory!);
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
                }
            }

            // 先按 EncounterTimelineLoader 真实目录规范落盘并激活会话级回放时间轴覆写，
            // 再执行 PrewarmTerritoryForReplay，避免 SnapshotChanged 在预热后触发内容包刷新而清空已编译副本脚本。
            var combatTimelineService = App.Resolve<CombatTimelineService>();
            var timelineLoaded = false;
            var timelineScriptLoaded = false;
            var timelineScriptTripped = false;
            var timelineStaged = false;
            var isEncounterOnly = string.IsNullOrWhiteSpace(options.JobTimelineJson);
            var effectiveEncounterTimeline = options.EncounterTimelineJson;
            if (string.IsNullOrWhiteSpace(effectiveEncounterTimeline)
                && (options.EnableTimeline || options.EnableTrust)
                && timeline.TerritoryId != 0u)
            {
                effectiveEncounterTimeline = ResolveAutoEncounterTimelinePath(timeline.TerritoryId);
            }

            var shouldStageTimeline = (options.EnableTimeline && (!isEncounterOnly || !string.IsNullOrWhiteSpace(effectiveEncounterTimeline)))
                || (options.EnableTrust && isEncounterOnly && !string.IsNullOrWhiteSpace(effectiveEncounterTimeline));
            if (shouldStageTimeline)
            {
                timelineStaged = TryStageAndActivateTimeline(
                    tempConfigDir,
                    timeline.TerritoryId,
                    loadedRotationId ?? "replay",
                    effectiveEncounterTimeline,
                    options.JobTimelineJson,
                    App.Resolve<EncounterTimelineLoader>(),
                    App.Resolve<IContentPackRuntime>(),
                    combatService);
                if (!timelineStaged)
                    Console.Error.WriteLine($"[CombatReplay] Warning: TryStageAndActivateTimeline returned false for territory={timeline.TerritoryId}, acrId='{loadedRotationId ?? "replay"}'.");
            }

            // 可选预热副本机制脚本（离线回放同步等待编译完成，确保首帧即激活 FruEncounterScript 等自定义脚本）。
            if (options.EnableTrust)
            {
                var prewarmed = timeline.TerritoryId != 0
                    && encounterHost.PrewarmTerritoryForReplay(timeline.TerritoryId, TimeSpan.FromSeconds(15));
                if (!prewarmed)
                {
                    var actorDataIds = timeline.Actors
                        .Where(a => a.Kind != ReplayEntityKind.Player && a.DataId != 0u)
                        .Select(a => a.DataId)
                        .Distinct()
                        .ToArray();
                    if (encounterHost.TryFindOverworldEntryForReplay(actorDataIds, out var owEntryKey))
                        _ = encounterHost.PrewarmOverworldForReplay(owEntryKey, TimeSpan.FromSeconds(15));
                }
            }

            var adjudicator = new MechanicAdjudicator();
            var fourAxis = new FourAxisMetricsTracker();
            var physicsSim = new MechanicPhysicsSimulator();
            var coopAdjudicator = new CoopGroupingAdjudicator();
            var trackLiveParity = options.DiffLive || timeline.RecordedLiveDecisions.Count > 0;
            var liveParityComparator = trackLiveParity ? new LiveParityComparator() : null;
            var activePriorityAdds = new HashSet<ulong>();
            var currentTickPriorityAdds = new HashSet<ulong>();
            var endedPriorityAddsBuf = new List<ulong>(8);
            var previousHazards = new List<(HazardPrimitive Primitive, uint ActionId, uint RuleId)>(32);
            var evalHazardsScratch = new List<(HazardPrimitive Primitive, uint ActionId, uint RuleId)>(32);
            var hazardHistory = new List<(long AtMs, HazardPrimitive Primitive, uint ActionId, uint RuleId)>(128);
            const long BurstDeduplicationWindowMs = 250L;
            const long HazardHistoryRetentionMs = 900L;
            var activeStatuses = new Dictionary<(ulong Target, uint StatusId), (ulong Source, uint StatusId, long ExpireAtMs, byte Stacks, ushort ExtraParam)>();
            var activeRaidBuffKeys = new HashSet<(ulong Target, uint StatusId)>();
            var activeSelfMitExpireMs = new Dictionary<uint, long>();
            var lastMitUseLogCursor = 0;
            var worldStatusCopyBuf = new StatusSnapshot[SimulatedCombatWorld.StatusCapacity];
            var activeCasts = new Dictionary<ulong, List<ActiveCastEntry>>();
            var dynamicSpawnedAt = new Dictionary<long, long>();
            var dynamicDespawnedAt = new Dictionary<long, long>();
            var completedCastSnapshots = new Dictionary<(ulong SourceObjId, uint ActionId), List<CompletedCastSnapshot>>();
            var lastKnownActorPosXZ = new Dictionary<ulong, Vector2>(64);
            var lastKnownActorFacing = new Dictionary<ulong, float>(64);
            var arenaCenterXZ = new Vector2(tape.Calibration.TargetCenterX, tape.Calibration.TargetCenterZ);
            var estimatedArenaRadius = EstimateArenaRadiusYalms(worldTracks, allyTracks, arenaCenterXZ);
            uint nextCastSeq = 0u;
            var downlinkQueue = new List<(long DeliverAtMs, ulong Sequence, CombatEvent Event)>(32);
            var extendedDownlinkQueue = new List<(long DeliverAtMs, ulong Sequence, ExtendedCombatEvent Event)>(16);
            var bossTrack = worldTracks.FirstOrDefault(static t => t.Kind == ReplayEntityKind.Boss);

            var traceFrames = options.CaptureFrameTrace
                ? new List<TriReplayFrameSnapshot>((int)(totalDurationMs / stepMs / Math.Max(1, options.TraceSampleEveryTicks)) + 4)
                : null;
            var bossTrackBars = new List<GanttBarItem>(64);
            var timelineBars = new List<GanttBarItem>(32);
            var substituteCastBars = new List<GanttBarItem>(256);

            var eventCursor = 0;
            var lastUseDetailLogCursor = 0;
            var lastMoveInterruptCount = 0;
            var displacementActionsApplied = 0;
            var wastedDisplacements = 0;
            var sprintActivations = 0;
            var sprintBuffRemSec = 0f;
            var sprintCooldownRemSec = 0f;
            var totalMoveDistance = 0.0;
            var bossTargetableSec = 0.0;
            var outOfRangeLossMs = 0L;
            var actionsInRaidBuff = 0;
            var realGcdCount = 0;
            var prevWorldWeightedPotency = 0.0;
            var customWeightedPotency = 0.0;
            var stationaryFrames = 0L;
            var totalFrames = 0L;
            var hazardActiveFrames = 0L;
            var harnessSuppressedMoveFrames = 0L;
            var lastCancelledCastCount = world.CancelledCastCount;
            var lastInterruptCountForUptime = 0;
            var lastUseTargetLogForUptime = 0;
            var unsettledCastTargetableMs = 0.0;
            var committedGcdActiveMs = 0.0;
            var slidecastSteps = 0L;
            var leyLines = default(LeyLinesFieldState);
            var hellsGate = default(HellsGateFieldState);
            long tickIndex = 0L;
            bool wipedEarly = false;
            long? wipedAtMs = null;

            var frameActionEffects = new List<ReplayTimelineEvent>(8);
            var lastEvaluatedActionMs = new Dictionary<uint, long>(128);
            var helperActivityByActor = BuildHelperActivityIndex(worldTracks, timeline.Events);
            var frameEventsBuf = new List<CombatEvent>(16);
            var frameExtendedBuf = new List<ExtendedCombatEvent>(16);
            var simEntities = new List<SimEntity>(16);
            var enemyListIds = new List<ulong>(MaxReplayHostileInCombat);
            var simParty = new List<PartyMemberSnapshot>(8);
            var allyLiveXZ = new Dictionary<ulong, Vector2>(8);
            var allyPosBuf = new Vector2[8];
            var allyIdBuf = new ulong[8];
            var allySlotBuf = new int[8];
            var allyPartyPosBuf = new PartyPosition[8];
            var slotDebugBuf = new SlotDebugEntry[8];
            var prevGhostXZ = startXZ;
            var hasPrevArenaBounds = false;
            var prevArenaCenterXZ = Vector2.Zero;
            var hasPendingArenaTeleport = false;
            var sampledWorldTracks = new List<(
                ReplayActorTrack Track,
                Vector2 PositionXZ,
                float Facing,
                bool Moving,
                bool AliveAndTargetable,
                bool Dead,
                bool IsCasting,
                uint CastActionId,
                long CastEndAtMs,
                long CastTotalMs,
                Vector2? CastLocationXZ,
                float? CastRotationRad,
                ulong? CastTargetObjectId,
                bool IsHostile,
                bool InCombat,
                int Tier)>(Math.Min(worldTracks.Count, 64));

            for (long elapsedMs = 0L; elapsedMs <= totalDurationMs; elapsedMs += stepMs)
            {
                tickIndex++;
                simNowMs = BaseSimTimeMs + elapsedMs;
                clock.SetNowMs(simNowMs);
                var prevTickPosXZ = new Vector2(playerPos.X, playerPos.Z);
                var moved = false;
                if (elapsedMs > 0L)
                {
                    world.Advance(stepMs);
                    playerPos = world.Player.PositionYalms;
                    playerFacing = world.Player.FacingRadians;
                    var walkedDist = Vector2.Distance(prevTickPosXZ, new Vector2(playerPos.X, playerPos.Z));
                    if (walkedDist > 0.001f)
                        totalMoveDistance += walkedDist;
                    moved = walkedDist > 0.005f || world.Player.IsMoving;
                }
                quantizer.RecordClientSample(simNowMs, new Vector2(playerPos.X, playerPos.Z), playerFacing, moved);

                PruneExpired(activeCasts, activeStatuses, elapsedMs, world, completedCastSnapshots, lastKnownActorPosXZ, lastKnownActorFacing);
                if (sprintCooldownRemSec > 0f)
                    sprintCooldownRemSec = MathF.Max(0f, sprintCooldownRemSec - stepSec);
                if (sprintBuffRemSec > 0f)
                    sprintBuffRemSec = MathF.Max(0f, sprintBuffRemSec - stepSec);

                // (a) 收集外生事件并应用下行延迟 + 确定性抖动（落实 DownlinkLatencyMs 与 ServerTickJitterMaxMs）。
                frameActionEffects.Clear();

                while (eventCursor < timeline.Events.Count && timeline.Events[eventCursor].AtMs <= elapsedMs)
                {
                    var te = timeline.Events[eventCursor++];
                    var srcObjId = ResolveObjectId(te.SourceActorId, actorById, selfObjectId);
                    var tgtObjId = te.TargetActorId.HasValue
                        ? ResolveObjectId(te.TargetActorId.Value, actorById, selfObjectId)
                        : (ulong?)null;
                    var deliverAtMs = quantizer.ComputeDownlinkArrivalMs(simNowMs, te.ActionId, (int)te.Sequence);
                    var seq = (ulong)te.Sequence;

                    switch (te.Kind)
                    {
                        case ReplayTimelineEventKind.CastStarted:
                            if (!IsExcludedNonHostileSource(te.SourceActorId, te.SourceDataId, actorById))
                            {
                                var dur = te.CastDurationMs ?? 3_000L;
                                Vector2? castLocXZ = te.X.HasValue && te.Z.HasValue ? new Vector2(te.X.Value, te.Z.Value) : null;
                                var entry = new ActiveCastEntry(te.ActionId, te.AtMs, te.AtMs + dur, dur, castLocXZ, te.FacingRad, tgtObjId, ++nextCastSeq);
                                if (!activeCasts.TryGetValue(srcObjId, out var castList))
                                {
                                    castList = new List<ActiveCastEntry>(2);
                                    activeCasts[srcObjId] = castList;
                                }
                                var insertAt = castList.Count;
                                while (insertAt > 0 && castList[insertAt - 1].EndAtMs > entry.EndAtMs)
                                    insertAt--;
                                castList.Insert(insertAt, entry);
                                bossTrackBars.Add(new GanttBarItem(te.AtMs, te.AtMs + dur, te.Label ?? $"Cast {te.ActionId}", te.ActionId, "boss-cast"));
                                downlinkQueue.Add((deliverAtMs, seq, new CombatEvent(CombatEventKind.CastStarted, srcObjId, te.ActionId, simNowMs, ReplayCaptureSourceOrdinal, seq, tgtObjId)
                                {
                                    EffectPositionYalms = castLocXZ is { } cl ? new Vector3(cl.X, 0f, cl.Y) : null,
                                    TargetsLocalPlayer = tgtObjId == selfObjectId,
                                }));
                            }
                            break;

                        case ReplayTimelineEventKind.ActionEffect:
                            if (!IsExcludedNonHostileSource(te.SourceActorId, te.SourceDataId, actorById))
                            {
                                var isDup = false;
                                for (var di = 0; di < frameActionEffects.Count; di++)
                                {
                                    var prev = frameActionEffects[di];
                                    if (prev.AtMs == te.AtMs && prev.SourceActorId == te.SourceActorId && prev.ActionId == te.ActionId)
                                    {
                                        isDup = true;
                                        break;
                                    }
                                }
                                if (!isDup)
                                {
                                    if (activeCasts.TryGetValue(srcObjId, out var castList))
                                    {
                                        // 仅移除接近完成且已走完大部分读条时间的同名读条，防止延迟到达的上一波 ActionEffect 误杀下一波重叠读条。
                                        var removeIdx = -1;
                                        var bestEndDiff = long.MaxValue;
                                        for (var ci = 0; ci < castList.Count; ci++)
                                        {
                                            var entry = castList[ci];
                                            if (entry.ActionId != te.ActionId)
                                                continue;
                                            var minCompleteAt = entry.StartAtMs + Math.Max(200L, (long)(entry.TotalMs * 0.55));
                                            if (elapsedMs < entry.EndAtMs - 600L || elapsedMs < minCompleteAt)
                                                continue;
                                            var endDiff = Math.Abs(elapsedMs - entry.EndAtMs);
                                            if (endDiff < bestEndDiff)
                                            {
                                                bestEndDiff = endDiff;
                                                removeIdx = ci;
                                            }
                                        }
                                        if (removeIdx >= 0)
                                        {
                                            var removed = castList[removeIdx];
                                            RecordCompletedCastSnapshot(
                                                completedCastSnapshots,
                                                srcObjId,
                                                CaptureCompletedCastSnapshot(
                                                    srcObjId,
                                                    in removed,
                                                    te,
                                                    actorById,
                                                    lastKnownActorPosXZ,
                                                    lastKnownActorFacing,
                                                    elapsedMs),
                                                elapsedMs);
                                            castList.RemoveAt(removeIdx);
                                            if (castList.Count == 0)
                                                activeCasts.Remove(srcObjId);
                                        }
                                    }
                                    frameActionEffects.Add(te);
                                }
                                Vector3? effectPos = te.X.HasValue && te.Z.HasValue ? new Vector3(te.X.Value, 0f, te.Z.Value) : null;
                                downlinkQueue.Add((deliverAtMs, seq, new CombatEvent(CombatEventKind.ActionEffect, srcObjId, te.ActionId, simNowMs, ReplayCaptureSourceOrdinal, seq, tgtObjId, AuxiliaryValue: te.AuxValue)
                                {
                                    EffectPositionYalms = effectPos,
                                    TargetsLocalPlayer = tgtObjId == selfObjectId,
                                }));
                            }
                            break;

                        case ReplayTimelineEventKind.CastFinished:
                            if (!IsExcludedNonHostileSource(te.SourceActorId, te.SourceDataId, actorById))
                            {
                                if (activeCasts.TryGetValue(srcObjId, out var castList))
                                {
                                    for (var ci = 0; ci < castList.Count; ci++)
                                    {
                                        if (te.ActionId == 0u || castList[ci].ActionId == te.ActionId)
                                        {
                                            var removed = castList[ci];
                                            RecordCompletedCastSnapshot(
                                                completedCastSnapshots,
                                                srcObjId,
                                                CaptureCompletedCastSnapshot(
                                                    srcObjId,
                                                    in removed,
                                                    te,
                                                    actorById,
                                                    lastKnownActorPosXZ,
                                                    lastKnownActorFacing,
                                                    elapsedMs),
                                                elapsedMs);
                                            castList.RemoveAt(ci);
                                            break;
                                        }
                                    }
                                    if (castList.Count == 0)
                                        activeCasts.Remove(srcObjId);
                                }
                                Vector3? finishPos = te.X.HasValue && te.Z.HasValue ? new Vector3(te.X.Value, 0f, te.Z.Value) : null;
                                downlinkQueue.Add((deliverAtMs, seq, new CombatEvent(CombatEventKind.CastFinished, srcObjId, te.ActionId, simNowMs, ReplayCaptureSourceOrdinal, seq, tgtObjId, AuxiliaryValue: te.AuxValue)
                                {
                                    EffectPositionYalms = finishPos,
                                    TargetsLocalPlayer = tgtObjId == selfObjectId,
                                }));
                            }
                            break;

                        case ReplayTimelineEventKind.CastCancelled:
                            if (!IsExcludedNonHostileSource(te.SourceActorId, te.SourceDataId, actorById))
                            {
                                if (activeCasts.TryGetValue(srcObjId, out var castList))
                                {
                                    for (var ci = castList.Count - 1; ci >= 0; ci--)
                                    {
                                        if (te.ActionId == 0u || castList[ci].ActionId == te.ActionId)
                                        {
                                            castList.RemoveAt(ci);
                                            break;
                                        }
                                    }
                                    if (castList.Count == 0)
                                        activeCasts.Remove(srcObjId);
                                }
                                downlinkQueue.Add((deliverAtMs, seq, new CombatEvent(CombatEventKind.CastCancelled, srcObjId, te.ActionId, simNowMs, ReplayCaptureSourceOrdinal, seq, tgtObjId, AuxiliaryValue: te.AuxValue)));
                            }
                            break;

                        case ReplayTimelineEventKind.StatusApplied:
                            var stTarget = tgtObjId ?? srcObjId;
                            var stDur = te.DurationMs ?? 15_000L;
                            var stStacks = (byte)Math.Clamp(te.AuxValue, 1u, 255u);
                            activeStatuses[(stTarget, te.ActionId)] = (srcObjId, te.ActionId, te.AtMs + stDur, stStacks, te.ExtraParam);
                            world.ApplyNpcStatus(stTarget, te.ActionId, srcObjId, stDur, stStacks, extraParam: te.ExtraParam);
                            downlinkQueue.Add((deliverAtMs, seq, new CombatEvent(CombatEventKind.StatusApplied, srcObjId, te.ActionId, simNowMs, ReplayCaptureSourceOrdinal, seq, stTarget, AuxiliaryValue: te.AuxValue)));
                            break;

                        case ReplayTimelineEventKind.StatusRemoved:
                            var rmTarget = tgtObjId ?? srcObjId;
                            activeStatuses.Remove((rmTarget, te.ActionId));
                            world.RemoveNpcStatus(rmTarget, te.ActionId);
                            downlinkQueue.Add((deliverAtMs, seq, new CombatEvent(CombatEventKind.StatusRemoved, srcObjId, te.ActionId, simNowMs, ReplayCaptureSourceOrdinal, seq, rmTarget)));
                            break;

                        case ReplayTimelineEventKind.Headmarker:
                            // An unresolved explicit target must never become the substituted player.
                            var markerTargetId = te.TargetActorId is null or 0 ? te.SourceActorId : te.TargetActorId.Value;
                            if (te.ActionId == 0 || !actorById.TryGetValue(markerTargetId, out var markerTarget)
                                || markerTarget.ObjectId == 0 || !markerTarget.IsPresentAt(te.AtMs))
                                break;
                            var markerSourceId = actorById.TryGetValue(te.SourceActorId, out var markerSource)
                                && markerSource.ObjectId != 0 && markerSource.IsPresentAt(te.AtMs)
                                ? markerSource.ObjectId : markerTarget.ObjectId;
                            downlinkQueue.Add((deliverAtMs, seq, new CombatEvent(
                                CombatEventKind.Headmarker, markerSourceId, te.ActionId, simNowMs, ReplayCaptureSourceOrdinal, seq, markerTarget.ObjectId, AuxiliaryValue: te.AuxValue)));
                            break;

                        case ReplayTimelineEventKind.Tether:
                            downlinkQueue.Add((deliverAtMs, seq, new CombatEvent(CombatEventKind.Tether, srcObjId, te.ActionId, simNowMs, ReplayCaptureSourceOrdinal, seq, tgtObjId, AuxiliaryValue: te.AuxValue)));
                            break;

                        case ReplayTimelineEventKind.TetherBroken:
                            downlinkQueue.Add((deliverAtMs, seq, new CombatEvent(CombatEventKind.TetherBroken, srcObjId, te.ActionId, simNowMs, ReplayCaptureSourceOrdinal, seq, tgtObjId, AuxiliaryValue: te.AuxValue)));
                            break;

                        case ReplayTimelineEventKind.NpcYell:
                            downlinkQueue.Add((deliverAtMs, seq, new CombatEvent(CombatEventKind.NpcYell, srcObjId, te.ActionId, simNowMs, ReplayCaptureSourceOrdinal, seq, tgtObjId, AuxiliaryValue: te.AuxValue)));
                            break;

                        case ReplayTimelineEventKind.PlayActionTimeline:
                            downlinkQueue.Add((deliverAtMs, seq, new CombatEvent(CombatEventKind.PlayActionTimeline, srcObjId, te.ActionId, simNowMs, ReplayCaptureSourceOrdinal, seq, tgtObjId, AuxiliaryValue: te.AuxValue)));
                            break;

                        case ReplayTimelineEventKind.EventObjectState:
                            downlinkQueue.Add((deliverAtMs, seq, new CombatEvent(CombatEventKind.EventObjectState, srcObjId, te.ActionId, simNowMs, ReplayCaptureSourceOrdinal, seq, tgtObjId, AuxiliaryValue: te.AuxValue)));
                            break;

                        case ReplayTimelineEventKind.EventObjectAnimation:
                            downlinkQueue.Add((deliverAtMs, seq, new CombatEvent(CombatEventKind.EventObjectAnimation, srcObjId, te.ActionId, simNowMs, ReplayCaptureSourceOrdinal, seq, tgtObjId, AuxiliaryValue: te.AuxValue)));
                            break;

                        case ReplayTimelineEventKind.EventVfx:
                            var vfxTarget = tgtObjId ?? srcObjId;
                            downlinkQueue.Add((deliverAtMs, seq, new CombatEvent(CombatEventKind.EventVfx, srcObjId, te.ActionId, simNowMs, ReplayCaptureSourceOrdinal, seq, vfxTarget, AuxiliaryValue: te.AuxValue)));
                            extendedDownlinkQueue.Add((deliverAtMs, seq, new ExtendedCombatEvent(
                                ExtendedCombatEventKind.TargetVfx,
                                srcObjId,
                                te.ActionId,
                                simNowMs,
                                TargetObjectId: vfxTarget,
                                Param1: te.AuxValue)));
                            break;

                        case ReplayTimelineEventKind.DirectorUpdate:
                            downlinkQueue.Add((deliverAtMs, seq, new CombatEvent(CombatEventKind.DirectorUpdate, srcObjId, te.ActionId, simNowMs, ReplayCaptureSourceOrdinal, seq, AuxiliaryValue: te.AuxValue)));
                            extendedDownlinkQueue.Add((deliverAtMs, seq, new ExtendedCombatEvent(
                                ExtendedCombatEventKind.DirectorUpdate,
                                srcObjId,
                                te.ActionId,
                                simNowMs,
                                Param1: te.AuxValue)));
                            break;

                        case ReplayTimelineEventKind.MapEffect:
                            downlinkQueue.Add((deliverAtMs, seq, new CombatEvent(
                                CombatEventKind.MapEffect,
                                srcObjId,
                                te.MapEffectState != 0u ? te.MapEffectState : te.ActionId,
                                simNowMs,
                                ReplayCaptureSourceOrdinal,
                                seq,
                                AuxiliaryValue: te.MapEffectIndex)));
                            break;

                        case ReplayTimelineEventKind.LegacyMapEffect:
                            downlinkQueue.Add((deliverAtMs, seq, new CombatEvent(
                                CombatEventKind.LegacyMapEffect,
                                srcObjId,
                                te.MapEffectState != 0u ? te.MapEffectState : te.ActionId,
                                simNowMs,
                                ReplayCaptureSourceOrdinal,
                                seq,
                                AuxiliaryValue: te.MapEffectIndex != 0 ? te.MapEffectIndex : te.AuxValue)));
                            break;

                        case ReplayTimelineEventKind.EventObjSpawn:
                            dynamicSpawnedAt[te.SourceActorId] = te.AtMs;
                            break;

                        case ReplayTimelineEventKind.EventObjDespawn:
                            dynamicDespawnedAt[te.SourceActorId] = te.AtMs;
                            break;

                        case ReplayTimelineEventKind.WeatherChanged:
                            world.SetEncounter(world.Encounter with { WeatherId = (byte)Math.Clamp(te.AuxValue, 1u, 255u) });
                            break;
                    }
                }

                // Deliver only events that have reached the client, in source order within the frame.
                frameEventsBuf.Clear();
                var writeIdx = 0;
                for (var q = 0; q < downlinkQueue.Count; q++)
                {
                    var item = downlinkQueue[q];
                    if (item.DeliverAtMs <= simNowMs)
                        frameEventsBuf.Add(item.Event);
                    else
                        downlinkQueue[writeIdx++] = item;
                }
                if (writeIdx < downlinkQueue.Count)
                    downlinkQueue.RemoveRange(writeIdx, downlinkQueue.Count - writeIdx);
                if (frameEventsBuf.Count > 1)
                    frameEventsBuf.Sort(static (a, b) => a.SourceSequence.CompareTo(b.SourceSequence));

                if (frameEventsBuf.Count > 0)
                    eventCapture.EnqueueFrameEvents(frameEventsBuf);

                frameExtendedBuf.Clear();
                var extWriteIdx = 0;
                for (var q = 0; q < extendedDownlinkQueue.Count; q++)
                {
                    var item = extendedDownlinkQueue[q];
                    if (item.DeliverAtMs <= simNowMs)
                        frameExtendedBuf.Add(item.Event);
                    else
                        extendedDownlinkQueue[extWriteIdx++] = item;
                }
                if (extWriteIdx < extendedDownlinkQueue.Count)
                    extendedDownlinkQueue.RemoveRange(extWriteIdx, extendedDownlinkQueue.Count - extWriteIdx);
                if (frameExtendedBuf.Count > 0)
                    eventCapture.EnqueueExtendedEvents(CollectionsMarshal.AsSpan(frameExtendedBuf));

                // (b) 采样 8 人站位与 Boss 位姿并同步至 SimulatedCombatWorld。
                var ghostXZ = startXZ;
                var ghostFacing = startFacing;
                if (selfTrack is not null)
                    SparseTrajectoryReconstructor.SamplePoseClamped(selfTrack, elapsedMs, out ghostXZ, out ghostFacing, out _, out _, out _);

                if (elapsedMs > 0L && ShouldSyncGhostArenaTeleport(prevGhostXZ, ghostXZ))
                {
                    ApplyServerForcedArenaTeleport(
                        ghostXZ,
                        ghostFacing,
                        simNowMs,
                        elapsedMs * 0.001f,
                        world,
                        mockMovement,
                        quantizer,
                        coopAdjudicator,
                        ref playerPos,
                        ref playerFacing);
                    hasPendingArenaTeleport = false;
                }
                prevGhostXZ = ghostXZ;

                var serverNowXZ = quantizer.GetServerStateAt(simNowMs).PositionXZ;
                UpdateSelfMitigationWindow(world, activeSelfMitExpireMs, ref lastMitUseLogCursor, elapsedMs);
                var playerHasMitigation = HasActiveMitigation(world, worldStatusCopyBuf, selfObjectId, activeSelfMitExpireMs, elapsedMs);
                var playerKbImmune = HasActiveKnockbackImmunity(world, worldStatusCopyBuf, selfObjectId);

                var traceActors = traceFrames is not null && (tickIndex % Math.Max(1, options.TraceSampleEveryTicks) == 0)
                    ? new List<ReplayActorFramePose>(16)
                    : null;

                simEntities.Clear();
                simParty.Clear();
                allyLiveXZ.Clear();

                // 将自身与队友同步至 simEntities（Category=PartyMember），否则 Self（魔泉/星灵移位/黑魔纹/三连/疾跑）与以太步会因 TargetMissing 被拦截。
                simEntities.Add(new SimEntity(
                    new EntitySnapshot(
                        ObjectId: selfObjectId,
                        DataId: 0u,
                        Category: CombatEntityCategory.PartyMember,
                        PositionYalms: playerPos,
                        HitboxRadiusYalms: world.Player.HitboxRadiusYalms,
                        FacingRadians: playerFacing,
                        IsMoving: world.Player.IsMoving,
                        IsCasting: world.CurrentCastingActionId() != 0,
                        CastActionId: world.CurrentCastingActionId() is var sc && sc != 0 ? sc : null,
                        CastRemainingMs: world.CastRemainingMs,
                        IsTargetable: !world.Player.IsDead,
                        IsHostile: false,
                        IsDead: world.Player.IsDead,
                        InCombat: true,
                        CurrentHp: world.Player.CurrentHp,
                        MaxHp: world.Player.MaxHp,
                        CurrentMp: world.Player.CurrentMp,
                        MaxMp: world.Player.MaxMp,
                        CurrentTargetObjectId: world.CurrentTargetObjectId)
                    {
                        ObjectKind = EntityObjectKind.Player,
                    },
                    selfTrack?.Name ?? "Player"));

                simParty.Add(new PartyMemberSnapshot(
                    Slot: 1,
                    ObjectId: selfObjectId,
                    JobId: subJob,
                    Level: 100,
                    CurrentHp: world.Player.CurrentHp,
                    MaxHp: world.Player.MaxHp,
                    CurrentMp: world.Player.CurrentMp,
                    MaxMp: world.Player.MaxMp,
                    IsDead: world.Player.IsDead)
                {
                    Role = subRole,
                    PositionYalms = playerPos,
                    FacingRadians = playerFacing,
                    HitboxRadiusYalms = world.Player.HitboxRadiusYalms,
                    IsTargetable = true,
                    ResolvedPartyPosition = subPos,
                });

                byte partySlot = 2;
                foreach (var ally in allyTracks)
                {
                    var sampleMs = elapsedMs;
                    if (options.Perturbation is { DelayAllySec: > 0f } p
                        && (!p.DelayAllyPosition.HasValue || p.DelayAllyPosition == ally.PartyPosition))
                    {
                        sampleMs = Math.Max(0L, elapsedMs - (long)MathF.Round(p.DelayAllySec * 1000f));
                    }

                    SparseTrajectoryReconstructor.SamplePoseClamped(ally, sampleMs, out var axz, out var afacing, out var aMoving, out _, out _);
                    if (options.Perturbation is { WrongSlotAllyPos: { } wrongPos } wp
                        && ally.PartyPosition == wrongPos
                        && elapsedMs >= wp.WrongSlotStartMs
                        && (wp.WrongSlotEndMs <= 0L || elapsedMs <= wp.WrongSlotEndMs))
                    {
                        axz = wp.WrongSlotOverrideXZ ?? ghostXZ;
                        aMoving = false;
                    }

                    var dead = ally.DeathAtMs.HasValue && elapsedMs >= ally.DeathAtMs.Value;
                    if (options.Perturbation is { KillAllyAtMs: { } kMs } kp && kp.KillAllyPosition == ally.PartyPosition && elapsedMs >= kMs)
                        dead = true;

                    allyLiveXZ[ally.ObjectId] = axz;
                    lastKnownActorPosXZ[ally.ObjectId] = axz;
                    lastKnownActorFacing[ally.ObjectId] = afacing;
                    simEntities.Add(new SimEntity(
                        new EntitySnapshot(
                            ObjectId: ally.ObjectId,
                            DataId: 0u,
                            Category: CombatEntityCategory.PartyMember,
                            PositionYalms: new Vector3(axz.X, 0f, axz.Y),
                            HitboxRadiusYalms: ally.HitboxRadiusYalms,
                            FacingRadians: afacing,
                            IsMoving: !dead && aMoving,
                            IsCasting: false,
                            CastActionId: null,
                            CastRemainingMs: null,
                            IsTargetable: !dead,
                            IsHostile: false,
                            IsDead: dead,
                            InCombat: true,
                            CurrentHp: dead ? 0u : ally.MaxHp,
                            MaxHp: ally.MaxHp,
                            CurrentMp: 10_000u,
                            MaxMp: 10_000u,
                            CurrentTargetObjectId: null)
                        {
                            ObjectKind = EntityObjectKind.Player,
                        },
                        ally.Name));
                    if (partySlot <= 8)
                    {
                        simParty.Add(new PartyMemberSnapshot(
                            Slot: partySlot++,
                            ObjectId: ally.ObjectId,
                            JobId: ally.JobId,
                            Level: 100,
                            CurrentHp: dead ? 0u : ally.MaxHp,
                            MaxHp: ally.MaxHp,
                            CurrentMp: 10_000u,
                            MaxMp: 10_000u,
                            IsDead: dead)
                        {
                            Role = ally.Role,
                            PositionYalms = new Vector3(axz.X, 0f, axz.Y),
                            FacingRadians = afacing,
                            HitboxRadiusYalms = ally.HitboxRadiusYalms,
                            IsTargetable = !dead,
                            ResolvedPartyPosition = ally.PartyPosition,
                        });
                    }

                    traceActors?.Add(new ReplayActorFramePose(ally.ActorId, "Player", ally.PartyPosition.ToString(), axz.X, axz.Y, afacing, !dead));
                }

                // 与 EncounterWorldTracker.BuildPartySlice 严格对齐的 0-based 小队槽位与职能位快照。
                var allyAliveCount = 0;
                var selfWorldSlot = 0;
                var worldPartySlot = 0;
                for (var pi = 0; pi < simParty.Count && worldPartySlot < 8; pi++)
                {
                    var member = simParty[pi];
                    if (member.ObjectId == 0UL)
                        continue;

                    var slotIdx = worldPartySlot++;
                    if (member.ObjectId == selfObjectId)
                    {
                        selfWorldSlot = slotIdx;
                        continue;
                    }

                    if (member.IsDead != true && member.PositionYalms is { } mPos && allyAliveCount < allyPosBuf.Length)
                    {
                        allyPosBuf[allyAliveCount] = new Vector2(mPos.X, mPos.Z);
                        allyIdBuf[allyAliveCount] = member.ObjectId;
                        allySlotBuf[allyAliveCount] = slotIdx;
                        allyPartyPosBuf[allyAliveCount] = member.ResolvedPartyPosition;
                        allyAliveCount++;
                    }
                }

                if (hellsGate.Active && elapsedMs >= hellsGate.ExpiresAtMs)
                    hellsGate.Active = false;

                if (hellsGate.Active && simEntities.Count < MaxReplaySimEntities)
                {
                    simEntities.Add(new SimEntity(
                        new EntitySnapshot(
                            ObjectId: HellsGateVirtualObjectId,
                            DataId: JobMobilityProfile.HellsGateAnchorDataId,
                            Category: CombatEntityCategory.Friendly,
                            PositionYalms: new Vector3(hellsGate.CenterXZ.X, 0f, hellsGate.CenterXZ.Y),
                            HitboxRadiusYalms: 0.5f,
                            FacingRadians: 0f,
                            IsMoving: false,
                            IsCasting: false,
                            CastActionId: null,
                            CastRemainingMs: null,
                            IsTargetable: false,
                            IsHostile: false,
                            IsDead: false,
                            InCombat: false,
                            CurrentHp: null,
                            MaxHp: null,
                            CurrentMp: null,
                            MaxMp: null,
                            CurrentTargetObjectId: null)
                        {
                            ObjectKind = EntityObjectKind.EventObj,
                            OwnerObjectId = selfObjectId,
                        },
                        "Hell's Gate"));
                }

                if (leyLines.Active && simEntities.Count < MaxReplaySimEntities)
                {
                    simEntities.Add(new SimEntity(
                        new EntitySnapshot(
                            ObjectId: LeyLinesVirtualObjectId,
                            DataId: LeyLinesDataId,
                            Category: CombatEntityCategory.Friendly,
                            PositionYalms: new Vector3(leyLines.CenterXZ.X, 0f, leyLines.CenterXZ.Y),
                            HitboxRadiusYalms: LeyLinesRadiusYalms,
                            FacingRadians: 0f,
                            IsMoving: false,
                            IsCasting: false,
                            CastActionId: null,
                            CastRemainingMs: null,
                            IsTargetable: false,
                            IsHostile: false,
                            IsDead: false,
                            InCombat: false,
                            CurrentHp: null,
                            MaxHp: null,
                            CurrentMp: null,
                            MaxMp: null,
                            CurrentTargetObjectId: null)
                        {
                            ObjectKind = EntityObjectKind.EventObj,
                            OwnerObjectId = selfObjectId,
                        },
                        "Ley Lines"));
                }

                ReplayActorTrack? primaryBoss = null;
                var primaryBossTargetable = false;
                ReplayActorTrack? primaryHostile = null;
                Vector2? bossPosXZ = null;
                float bossHitbox = 4.0f;

                sampledWorldTracks.Clear();
                foreach (var wt in worldTracks)
                {
                    var effectiveSpawn = dynamicSpawnedAt.TryGetValue(wt.ActorId, out var ds) ? Math.Min(wt.SpawnAtMs, ds) : wt.SpawnAtMs;
                    var effectiveDespawn = dynamicDespawnedAt.TryGetValue(wt.ActorId, out var dd) ? (long?)dd : wt.DespawnAtMs;
                    if (effectiveSpawn > elapsedMs || (effectiveDespawn.HasValue && elapsedMs > effectiveDespawn.Value))
                        continue;

                    SparseTrajectoryReconstructor.SamplePoseClamped(wt, elapsedMs, out var wxz, out var wfacing, out var wMoving, out var wTargetable, out _);
                    lastKnownActorPosXZ[wt.ObjectId] = wxz;
                    lastKnownActorFacing[wt.ObjectId] = wfacing;
                    var dead = wt.DeathAtMs.HasValue && elapsedMs >= wt.DeathAtMs.Value;
                    var aliveAndTargetable = wTargetable && !dead;
                    if (wt.Kind == ReplayEntityKind.Boss)
                    {
                        if (primaryBoss is null || (aliveAndTargetable && !primaryBossTargetable))
                        {
                            primaryBoss = wt;
                            primaryBossTargetable = aliveAndTargetable;
                            bossPosXZ = wxz;
                            bossHitbox = wt.HitboxRadiusYalms;
                        }
                    }
                    else if (wt.Kind != ReplayEntityKind.EventObj && aliveAndTargetable && primaryHostile is null)
                    {
                        primaryHostile = wt;
                    }

                    var isCasting = false;
                    ActiveCastEntry castInfo = default;
                    if (activeCasts.TryGetValue(wt.ObjectId, out var activeCastList))
                    {
                        for (var ci = 0; ci < activeCastList.Count; ci++)
                        {
                            if (activeCastList[ci].EndAtMs > elapsedMs)
                            {
                                castInfo = activeCastList[ci];
                                isCasting = true;
                                break;
                            }
                        }
                    }
                    var isHostile = wt.Kind != ReplayEntityKind.EventObj && !wt.IsFriendlyNpc;
                    var inCombat = wt.Kind == ReplayEntityKind.Boss
                        ? (aliveAndTargetable || isCasting)
                        : (isHostile && (aliveAndTargetable || isCasting));
                    var tier = wt.Kind == ReplayEntityKind.Boss && inCombat
                        ? 0
                        : (isHostile && inCombat ? 1 : 2);

                    sampledWorldTracks.Add((
                        wt,
                        wxz,
                        wfacing,
                        wMoving,
                        aliveAndTargetable,
                        dead,
                        isCasting,
                        isCasting ? castInfo.ActionId : 0u,
                        isCasting ? castInfo.EndAtMs : 0L,
                        isCasting ? castInfo.TotalMs : 0L,
                        isCasting ? castInfo.LocationXZ : null,
                        isCasting ? castInfo.RotationRad : null,
                        isCasting ? castInfo.TargetObjectId : null,
                        isHostile,
                        inCombat,
                        tier));

                    traceActors?.Add(new ReplayActorFramePose(wt.ActorId, wt.Kind.ToString(), wt.Name, wxz.X, wxz.Y, wfacing, aliveAndTargetable));
                }

                // 安全上限裁剪：优先级 self + allies + leyLines > 目标可选/施法 Boss > 目标可选/施法 Hostile > 其他 worldTracks。
                currentTickPriorityAdds.Clear();
                for (var i = 0; i < sampledWorldTracks.Count; i++)
                {
                    var item = sampledWorldTracks[i];
                    if (item.IsHostile && item.Track.Kind != ReplayEntityKind.Boss && item.AliveAndTargetable)
                    {
                        currentTickPriorityAdds.Add(item.Track.ObjectId);
                        if (activePriorityAdds.Add(item.Track.ObjectId))
                            fourAxis.RecordPriorityTargetBecameAttackable(item.Track.ObjectId, elapsedMs, item.Track.Name);
                    }
                }

                if (activePriorityAdds.Count > 0)
                {
                    endedPriorityAddsBuf.Clear();
                    foreach (var prevId in activePriorityAdds)
                    {
                        if (!currentTickPriorityAdds.Contains(prevId))
                            endedPriorityAddsBuf.Add(prevId);
                    }

                    for (var i = 0; i < endedPriorityAddsBuf.Count; i++)
                    {
                        var endedId = endedPriorityAddsBuf[i];
                        activePriorityAdds.Remove(endedId);
                        fourAxis.RecordPriorityTargetEnded(endedId, elapsedMs);
                    }
                }

                var hostileInCombatCount = 0;
                for (var tier = 0; tier <= 2 && simEntities.Count < MaxReplaySimEntities; tier++)
                {
                    for (var i = 0; i < sampledWorldTracks.Count && simEntities.Count < MaxReplaySimEntities; i++)
                    {
                        var item = sampledWorldTracks[i];
                        if (item.Tier != tier)
                            continue;
                        if (item.IsHostile && item.InCombat && hostileInCombatCount >= MaxReplayHostileInCombat)
                            continue;

                        if (item.IsHostile && item.InCombat)
                            hostileInCombatCount++;

                        var wt = item.Track;
                        int? helperRenderFlags = wt.Kind == ReplayEntityKind.Helper
                            && helperActivityByActor.TryGetValue(wt.ActorId, out var activityTimes)
                            ? ResolveHelperRenderFlags(wt.Kind, item.AliveAndTargetable, item.IsCasting, activityTimes, elapsedMs)
                            : ResolveHelperRenderFlags(wt.Kind, item.AliveAndTargetable, item.IsCasting, [], elapsedMs);
                        SampleActorMeta(wt, elapsedMs, out var sampledRenderFlags, out var sampledBnpcNameId);
                        int? effectiveRenderFlags = sampledRenderFlags != 0u
                            ? unchecked((int)sampledRenderFlags)
                            : helperRenderFlags;
                        uint? effectiveBnpcNameId = sampledBnpcNameId != 0u
                            ? sampledBnpcNameId
                            : (wt.BattleNpcNameId != 0u ? wt.BattleNpcNameId : null);

                        simEntities.Add(new SimEntity(
                            new EntitySnapshot(
                                ObjectId: wt.ObjectId,
                                DataId: wt.DataId,
                                Category: (wt.Kind == ReplayEntityKind.EventObj || wt.IsFriendlyNpc) ? CombatEntityCategory.Friendly : CombatEntityCategory.Hostile,
                                PositionYalms: new Vector3(item.PositionXZ.X, 0f, item.PositionXZ.Y),
                                HitboxRadiusYalms: wt.HitboxRadiusYalms,
                                FacingRadians: item.Facing,
                                IsMoving: item.Moving,
                                IsCasting: item.IsCasting,
                                CastActionId: item.IsCasting ? item.CastActionId : null,
                                CastRemainingMs: item.IsCasting ? Math.Max(0L, item.CastEndAtMs - elapsedMs) : null,
                                IsTargetable: item.AliveAndTargetable,
                                IsHostile: item.IsHostile,
                                IsDead: item.Dead,
                                InCombat: item.InCombat,
                                CurrentHp: item.Dead ? 0u : wt.MaxHp,
                                MaxHp: wt.MaxHp,
                                CurrentMp: null,
                                MaxMp: null,
                                CurrentTargetObjectId: null)
                            {
                                IsBoss = wt.Kind == ReplayEntityKind.Boss,
                                ObjectKind = wt.Kind == ReplayEntityKind.EventObj ? EntityObjectKind.EventObj : EntityObjectKind.BattleNpc,
                                RenderFlags = effectiveRenderFlags,
                                BattleNpcNameId = effectiveBnpcNameId,
                                CastLocation = item.IsCasting && item.CastLocationXZ is { } cl
                                    ? new Vector3(cl.X, 0f, cl.Y)
                                    : null,
                                CastRotation = item.IsCasting ? item.CastRotationRad : null,
                                CastTotalMs = item.IsCasting ? item.CastTotalMs : null,
                                CastTargetObjectId = item.IsCasting ? item.CastTargetObjectId : null,
                            },
                            wt.Name));

                        if (activeCasts.TryGetValue(wt.ObjectId, out var wtCasts) && wtCasts.Count > 1)
                        {
                            for (var ci = 1; ci < wtCasts.Count && simEntities.Count < MaxReplaySimEntities && hostileInCombatCount < MaxReplayHostileInCombat; ci++)
                            {
                                var extra = wtCasts[ci];
                                if (extra.EndAtMs <= elapsedMs)
                                    continue;
                                var extraPosXZ = extra.LocationXZ ?? item.PositionXZ;
                                var extraObjId = 0x6000_0000UL | ((wt.ObjectId & 0xFFFFUL) << 16) | (extra.CastSeq & 0xFFFFUL);
                                hostileInCombatCount++;
                                simEntities.Add(new SimEntity(
                                    new EntitySnapshot(
                                        ObjectId: extraObjId,
                                        DataId: wt.DataId,
                                        Category: CombatEntityCategory.Hostile,
                                        PositionYalms: new Vector3(extraPosXZ.X, 0f, extraPosXZ.Y),
                                        HitboxRadiusYalms: wt.HitboxRadiusYalms,
                                        FacingRadians: extra.RotationRad ?? item.Facing,
                                        IsMoving: false,
                                        IsCasting: true,
                                        CastActionId: extra.ActionId,
                                        CastRemainingMs: Math.Max(0L, extra.EndAtMs - elapsedMs),
                                        IsTargetable: false,
                                        IsHostile: true,
                                        IsDead: false,
                                        InCombat: true,
                                        CurrentHp: wt.MaxHp,
                                        MaxHp: wt.MaxHp,
                                        CurrentMp: null,
                                        MaxMp: null,
                                        CurrentTargetObjectId: null)
                                    {
                                        IsBoss = false,
                                        ObjectKind = EntityObjectKind.BattleNpc,
                                        CastLocation = extra.LocationXZ is { } ecl
                                            ? new Vector3(ecl.X, 0f, ecl.Y)
                                            : null,
                                        CastRotation = extra.RotationRad,
                                        CastTotalMs = extra.TotalMs,
                                        CastTargetObjectId = extra.TargetObjectId,
                                    },
                                    wt.Name));
                            }
                        }
                    }
                }

                world.SetEntities(CollectionsMarshal.AsSpan(simEntities));
                enemyListIds.Clear();
                for (var i = 0; i < simEntities.Count && enemyListIds.Count < MaxReplayHostileInCombat; i++)
                {
                    var snap = simEntities[i].Snapshot;
                    if (snap.IsHostile == true && snap.IsDead != true && snap.InCombat == true)
                        enemyListIds.Add(snap.ObjectId);
                }
                // 显式写入敌对列表（仅包含战斗中且存活的敌方实体），防止 >64 个非战斗辅助克隆体溢出 CombatFramePublisher 默认容量导致整场跳帧。
                world.SetEnemyList(CollectionsMarshal.AsSpan(enemyListIds));
                world.SetParty(CollectionsMarshal.AsSpan(simParty));

                // 仅在当前目标为空或已失活/不可选中时才回填目标，尊重 TargetSelectorService / 时间轴 RequestTarget / LazyTurret。
                var currentTargetValid = false;
                if (world.CurrentTargetObjectId is { } curTargetId && curTargetId != 0UL)
                {
                    for (var i = 0; i < simEntities.Count; i++)
                    {
                        var snap = simEntities[i].Snapshot;
                        if (snap.ObjectId == curTargetId)
                        {
                            currentTargetValid = snap.IsTargetable == true && snap.IsDead != true && snap.IsHostile == true;
                            break;
                        }
                    }
                }

                if (!currentTargetValid)
                {
                    var fallbackTarget = (primaryBoss is not null && primaryBossTargetable)
                        ? primaryBoss.ObjectId
                        : primaryHostile?.ObjectId;
                    world.SetCurrentTarget(fallbackTarget);
                }

                // 同步队友团辅状态到 SimulatedCombatWorld（目标易伤施于 Boss，友方团辅施于玩家）。
                var primaryTargetObjId = (primaryBoss is not null && primaryBossTargetable
                    ? primaryBoss.ObjectId
                    : primaryHostile?.ObjectId) ?? primaryBoss?.ObjectId ?? 0UL;
                foreach (var wb in filteredRaidBuffs)
                {
                    var shouldBeActive = elapsedMs >= wb.StartMs && elapsedMs <= wb.EndMs;
                    if (wb.IsTargetDebuff)
                    {
                        if (primaryTargetObjId == 0UL)
                            continue;
                        var key = (primaryTargetObjId, wb.StatusId);
                        if (shouldBeActive && activeRaidBuffKeys.Add(key))
                            world.ApplyNpcStatus(primaryTargetObjId, wb.StatusId, (ulong)Math.Max(1L, wb.SourceActorId), Math.Max(500L, wb.EndMs - elapsedMs), 1);
                        else if (!shouldBeActive && activeRaidBuffKeys.Remove(key))
                            world.RemoveNpcStatus(primaryTargetObjId, wb.StatusId);
                    }
                    else
                    {
                        var key = (selfObjectId, wb.StatusId);
                        if (shouldBeActive && activeRaidBuffKeys.Add(key))
                            world.ApplyPlayerStatus(wb.StatusId, Math.Max(500L, wb.EndMs - elapsedMs), 1);
                        else if (!shouldBeActive && activeRaidBuffKeys.Remove(key))
                            world.RemovePlayerStatus(wb.StatusId);
                    }
                }

                // 结算本帧敌方 ActionEffect（完整支持显式形状/踩圈/击退/不可规避与移动/旋转危险）。
                // radarSnap.Hazards / previousHazards 以 frame.Header.SampledAtMs（即 elapsedMs）为基准；simNowMs 含 BaseSimTimeMs=1000ms 仅用于 quantizer。
                var nowSec = elapsedMs * 0.001f;
                for (var i = 0; i < frameActionEffects.Count; i++)
                {
                    var ae = frameActionEffects[i];
                    if (IsExcludedNonHostileSource(ae.SourceActorId, ae.SourceDataId, actorById))
                        continue;

                    // 滑动 250ms 窗口内同一技能的多目标/多实例 helper FFLogs burst 仅评估一次，避免跨 200ms 整除边界双计。
                    var shouldEvaluateSpatial = ae.ActionId == 0u
                        || !lastEvaluatedActionMs.TryGetValue(ae.ActionId, out var prevEvalMs)
                        || (elapsedMs - prevEvalMs) >= BurstDeduplicationWindowMs;
                    if (ae.ActionId != 0u && shouldEvaluateSpatial)
                        lastEvaluatedActionMs[ae.ActionId] = elapsedMs;

                    // 对带读条完成快照的 ActionEffect，统一回溯至 FFXIV 服务端读条快照时刻（castSnap.EndAtMs）评估位置与历史危险区，
                    // 避免把读条结束后 +250~300ms 才到达的 ActionEffect 误判为“提前走回危险区”或漏判“快照时站在危险内”。
                    var aeSrcObjId = ResolveObjectId(ae.SourceActorId, actorById, selfObjectId);
                    var hasCastSnap = TryFindCompletedCastSnapshot(completedCastSnapshots, aeSrcObjId, ae.ActionId, elapsedMs, out var castSnap);
                    var useCastSnapshot = ShouldEvaluateGroundTruthAtCastSnapshot(hasCastSnap, elapsedMs, castSnap.EndAtMs);
                    var evalSimNowMs = useCastSnapshot ? BaseSimTimeMs + castSnap.EndAtMs : simNowMs;
                    var evalSec = useCastSnapshot ? castSnap.EndAtMs * 0.001f : nowSec;
                    var evalServerPosXZ = useCastSnapshot
                        ? ResolveCastSnapshotServerPosXZ(quantizer, evalSimNowMs, serverNowXZ)
                        : serverNowXZ;
                    var evalHazards = previousHazards;
                    if (shouldEvaluateSpatial && useCastSnapshot)
                    {
                        ResolveHazardsAtCastSnapshot(hazardHistory, castSnap.EndAtMs, ae.ActionId, previousHazards, evalHazardsScratch);
                        evalHazards = evalHazardsScratch;
                    }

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
                        else if (rule.Kind == ReplayHitRuleKind.SoakMandatoryGoal)
                        {
                            var goalCenter = rule.CenterX.HasValue && rule.CenterZ.HasValue
                                ? new Vector2(rule.CenterX.Value, rule.CenterZ.Value)
                                : ResolveEventPosition(ae, actorById, elapsedMs);
                            var goalRadius = rule.OuterRadius > 0f ? rule.OuterRadius : 2.0f;
                            var dist = Vector2.Distance(serverNowXZ, goalCenter);
                            var marginYalms = goalRadius - dist;
                            var wasHit = marginYalms < 0f;
                            var marginMs = wasHit
                                ? 0.0
                                : quantizer.ComputeSafetyLeadTimeMs(simNowMs, BaseSimTimeMs, p => Vector2.Distance(p, goalCenter) <= goalRadius);
                            adjudicator.RecordHazardCheck(elapsedMs, encounterHost.ActiveDutyKey, ae.ActionId, rule.ActionName ?? ae.Label, ae.SourceDataId,
                                isUnavoidable: false, wasHit: wasHit, isFatal: wasHit, serverNowXZ, ghostXZ, marginYalms, marginMs, "ExplicitSoakGoal");
                            fourAxis.RecordMandatoryGoalOutcome(!wasHit);
                            if (wasHit)
                                fourAxis.RecordUnplannedHit(isFatal: true);
                        }
                        else if (rule.Kind != ReplayHitRuleKind.FromActiveHazards)
                        {
                            var center = rule.CenterX.HasValue && rule.CenterZ.HasValue
                                ? new Vector2(rule.CenterX.Value, rule.CenterZ.Value)
                                : ResolveEventPosition(ae, actorById, elapsedMs);
                            var facing = ResolveEventFacing(ae, actorById, elapsedMs);
                            var prim = ReplayOverrideStaging.BuildHazardFromRule(rule, center, facing, nowSec);
                            var sdf = prim.SignedDistance(serverNowXZ);
                            var wasHit = sdf < 0f;
                            var isFatalHit = wasHit && prim.DangerWeight >= 3.0f;
                            var marginMs = wasHit
                                ? 0.0
                                : quantizer.ComputeSafetyLeadTimeMs(simNowMs, BaseSimTimeMs, p => prim.SignedDistance(p) >= 0f);
                            adjudicator.RecordHazardCheck(elapsedMs, encounterHost.ActiveDutyKey, ae.ActionId, rule.ActionName ?? ae.Label, ae.SourceDataId,
                                isUnavoidable: false, wasHit: wasHit, isFatal: isFatalHit, serverNowXZ, ghostXZ, sdf, marginMs, $"ExplicitRule:{rule.Kind}");
                            if (wasHit)
                                fourAxis.RecordUnplannedHit(isFatal: isFatalHit);
                        }
                        else if (shouldEvaluateSpatial && evalHazards.Count > 0)
                        {
                            EvaluateHazardHit(adjudicator, fourAxis, evalHazards, actionData, quantizer, evalSimNowMs, elapsedMs, evalSec, estimatedArenaRadius, encounterHost.ActiveDutyKey, ae, evalServerPosXZ, ghostXZ);
                        }
                    }
                    else if (shouldEvaluateSpatial && evalHazards.Count > 0)
                    {
                        EvaluateHazardHit(adjudicator, fourAxis, evalHazards, actionData, quantizer, evalSimNowMs, elapsedMs, evalSec, estimatedArenaRadius, encounterHost.ActiveDutyKey, ae, evalServerPosXZ, ghostXZ);
                    }

                    if (!mitChecked && ae.IsUnavoidable)
                        adjudicator.RecordMitigationCheck(elapsedMs, ae.ActionId, ae.Label, playerHasMitigation, serverNowXZ, ghostXZ);

                    // 独立 Lumina 读条几何基准探针（在读条快照时刻评估服务端位置，并对照近 900ms 危险历史缓冲）。
                    var isExplicitlyUnavoidable = timeline.HitRules.TryGetValue(ae.ActionId, out var gtRule)
                        && gtRule.Kind == ReplayHitRuleKind.Unavoidable;
                    if (shouldEvaluateSpatial && !isExplicitlyUnavoidable && !ae.IsUnavoidable)
                    {
                        EvaluateIndependentGroundTruthHit(
                            adjudicator,
                            hazardHistory,
                            actionData,
                            actorById,
                            lastKnownActorPosXZ,
                            lastKnownActorFacing,
                            allyLiveXZ,
                            perceptionSink,
                            selfObjectId,
                            estimatedArenaRadius,
                            elapsedMs,
                            evalSec,
                            ae,
                            hasCastSnap ? castSnap : null,
                            evalServerPosXZ,
                            ghostXZ);
                    }
                }

                // (c) 单一宿主帧驱动：Timeline + ACR + DI MechanicsCoordinator 同帧运行！
                host.MockFramework.TriggerFrame();
                if (timelineStaged)
                {
                    var tlStatus = combatService.TimelineStatus;
                    if (elapsedMs <= stepMs)
                    {
                        if (!timelineLoaded
                            && (tlStatus.LoadOutcome == EncounterTimelineLoadOutcome.Loaded
                                || combatTimelineService.Current is not null))
                        {
                            timelineLoaded = true;
                        }

                        if (!isEncounterOnly && timelineLoaded && !timelineScriptLoaded
                            && tlStatus.ScriptState is TimelineScriptRuntimeState.Active or TimelineScriptRuntimeState.Tripped)
                        {
                            timelineScriptLoaded = true;
                        }
                    }

                    if (elapsedMs == stepMs && (!timelineLoaded || (!isEncounterOnly && !timelineScriptLoaded)))
                    {
                        Console.Error.WriteLine(
                            $"[CombatReplay] Timeline status at {elapsedMs}ms: active='{combatService.ActiveTimelineName}' "
                            + $"outcome={tlStatus.LoadOutcome} scriptState={tlStatus.ScriptState} "
                            + $"dir='{tlStatus.TimelinesRootDirectory}' diag='{tlStatus.LastDiagnostic}' "
                            + $"trip='{tlStatus.ScriptTripReason}' candidates={combatService.TimelineCandidates.Count} "
                            + $"headerTerr={world.TerritoryId}");
                    }

                    if (timelineScriptLoaded && !timelineScriptTripped
                        && tlStatus.ScriptState == TimelineScriptRuntimeState.Tripped)
                    {
                        timelineScriptTripped = true;
                    }
                }

                var frameRaidBuffMult = RaidBuffCatalog.ComputeCombinedMultiplier(filteredRaidBuffs, elapsedMs, out _);
                var framePotionMult = world.HasPlayerStatus(StatusPotion) ? PotionDamageMultiplier : 1.0f;
                var deltaSelfWeighted = world.TotalWeightedPotency - prevWorldWeightedPotency;
                if (deltaSelfWeighted > 0.0)
                    customWeightedPotency += deltaSelfWeighted * frameRaidBuffMult * framePotionMult;
                prevWorldWeightedPotency = world.TotalWeightedPotency;

                // (d) 统计 ACR 动作（基于 JobCatalog 真实 GCD 判定）、黑魔纹/地狱之门空间账本与位移回写。
                var usedActionThisTick = false;
                while (lastUseDetailLogCursor < world.UseActionDetailLog.Count)
                {
                    var useRec = world.UseActionDetailLog[lastUseDetailLogCursor++];
                    var usedActionId = useRec.ActionId;
                    var targetObjectId = useRec.TargetObjectId;
                    usedActionThisTick = true;
                    if (targetObjectId != 0UL)
                        fourAxis.RecordPlayerActionHitOnTarget(targetObjectId, elapsedMs);
                    var inBuff = frameRaidBuffMult > 1.001f;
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
                            fourAxis.RecordSprintTriggered();
                            sprintBuffRemSec = SprintDurationSec;
                            sprintCooldownRemSec = SprintCooldownSec;
                            if (!world.HasPlayerStatus(SharedCombatFacts.SprintStatusId))
                                world.ApplyPlayerStatus(SharedCombatFacts.SprintStatusId, (long)(SprintDurationSec * 1000f));
                        }
                    }

                    var curXZ = new Vector2(playerPos.X, playerPos.Z);
                    if (usedActionId == ActionLeyLines)
                    {
                        leyLines.Active = true;
                        leyLines.CenterXZ = curXZ;
                        leyLines.PlacedAtMs = elapsedMs;
                        leyLines.ExpiresAtMs = elapsedMs + LeyLinesDurationMs;
                        leyLines.HasSeenStatus = world.HasPlayerStatus(StatusLeyLines);
                    }
                    else if (usedActionId == ActionRetrace && leyLines.Active)
                    {
                        leyLines.CenterXZ = curXZ;
                    }
                    else if (usedActionId is ActionHellsIngress or ActionHellsEgress)
                    {
                        hellsGate.Active = true;
                        hellsGate.CenterXZ = curXZ;
                        hellsGate.ExpiresAtMs = elapsedMs + HellsGateDurationMs;
                    }

                    if (ActionDisplacementCatalog.TryGet(usedActionId, out var dispSpec))
                    {
                        Vector2 nextXZ;
                        if (dispSpec.Kind == DisplacementKind.GroundTarget)
                        {
                            Vector2? groundXZ = useRec.HasTargetLocation
                                ? new Vector2(useRec.TargetLocation.X, useRec.TargetLocation.Z)
                                : null;
                            nextXZ = ActionDisplacementCatalog.ApplyGroundTargetDisplacement(dispSpec, curXZ, groundXZ, playerFacing);
                        }
                        else if (dispSpec.Kind == DisplacementKind.GapCloseToAlly)
                        {
                            Vector2? allyXZ = allyLiveXZ.TryGetValue(targetObjectId, out var foundAlly) ? foundAlly : null;
                            nextXZ = ActionDisplacementCatalog.ApplyAllyOrLeyLinesDisplacement(dispSpec, curXZ, allyXZ, leyLinesCenterXZ: null);
                        }
                        else if (dispSpec.Kind == DisplacementKind.GapCloseToEnemyOrAlly)
                        {
                            if (allyLiveXZ.TryGetValue(targetObjectId, out var foundAlly))
                            {
                                var allySpec = dispSpec with { Kind = DisplacementKind.GapCloseToAlly };
                                nextXZ = ActionDisplacementCatalog.ApplyAllyOrLeyLinesDisplacement(in allySpec, curXZ, foundAlly, leyLinesCenterXZ: null);
                            }
                            else if (TryResolveSimEntityTarget(simEntities, targetObjectId, out var targetXZ, out var targetHitbox))
                            {
                                nextXZ = ActionDisplacementCatalog.ApplyDisplacement(dispSpec, curXZ, playerFacing, targetXZ, targetHitbox);
                            }
                            else
                            {
                                nextXZ = ActionDisplacementCatalog.ApplyDisplacement(dispSpec, curXZ, playerFacing, bossPosXZ, bossHitbox);
                            }
                        }
                        else if (dispSpec.Kind == DisplacementKind.GapCloseToTarget)
                        {
                            if (TryResolveSimEntityTarget(simEntities, targetObjectId, out var targetXZ, out var targetHitbox))
                                nextXZ = ActionDisplacementCatalog.ApplyDisplacement(dispSpec, curXZ, playerFacing, targetXZ, targetHitbox);
                            else
                                nextXZ = ActionDisplacementCatalog.ApplyDisplacement(dispSpec, curXZ, playerFacing, bossPosXZ, bossHitbox);
                        }
                        else if (dispSpec.Kind == DisplacementKind.TeleportToLeyLines)
                        {
                            nextXZ = leyLines.Active
                                ? ActionDisplacementCatalog.ApplyAllyOrLeyLinesDisplacement(dispSpec, curXZ, allyXZ: null, leyLines.CenterXZ)
                                : curXZ;
                        }
                        else if (dispSpec.Kind == DisplacementKind.TeleportToAnchor)
                        {
                            if (usedActionId == ActionRegress && hellsGate.Active)
                            {
                                nextXZ = ActionDisplacementCatalog.ApplyAllyOrLeyLinesDisplacement(dispSpec, curXZ, allyXZ: null, hellsGate.CenterXZ);
                                hellsGate.Active = false;
                            }
                            else
                            {
                                nextXZ = curXZ;
                            }
                        }
                        else if (dispSpec.Kind == DisplacementKind.RelocateLeyLines)
                        {
                            nextXZ = curXZ;
                        }
                        else
                        {
                            nextXZ = ActionDisplacementCatalog.ApplyDisplacement(dispSpec, curXZ, playerFacing, bossPosXZ, bossHitbox);
                        }

                        var d = Vector2.Distance(curXZ, nextXZ);
                        if (d > 0.05f)
                        {
                            playerPos = new Vector3(nextXZ.X, 0f, nextXZ.Y);
                            totalMoveDistance += d;
                            displacementActionsApplied++;
                            var landedInHazard = IsInsideActiveHazard(previousHazards, nowSec, nextXZ)
                                || (perceptionSink is not null && physicsSim.CheckDashSweepCollision(curXZ, nextXZ, perceptionSink, nowSec));
                            if (landedInHazard)
                                wastedDisplacements++;
                            var mobilityTier = JobMobilityProfile.TryGetAbility(usedActionId, out var mobSpec)
                                ? mobSpec.Tier
                                : MobilityTier.Tier1Conditional;
                            fourAxis.RecordMobilityAction(mobilityTier, d, landedInHazard, nextXZ.X, nextXZ.Y);
                            mockMovement?.Stop();
                            world.SetPlayer(world.Player with { PositionYalms = playerPos, FacingRadians = playerFacing });
                            quantizer.RecordClientSample(simNowMs, nextXZ, playerFacing, isMoving: false, forceExplicitTeleport: true);
                        }
                    }
                }

                // 维护黑魔纹 3.0y 空间加速状态（仅在进出切换时施加/移除，避免每帧刷爆事件队列）。
                if (leyLines.Active)
                {
                    if (world.HasPlayerStatus(StatusLeyLines))
                        leyLines.HasSeenStatus = true;

                    var expired = elapsedMs >= leyLines.ExpiresAtMs
                        || (leyLines.HasSeenStatus && !world.HasPlayerStatus(StatusLeyLines))
                        || (elapsedMs > leyLines.PlacedAtMs + SimulatedCombatWorld.StatusLandDelayMs + 200L && !world.HasPlayerStatus(StatusLeyLines));
                    if (expired)
                    {
                        leyLines.Active = false;
                        if (world.HasPlayerStatus(StatusCircleOfPower))
                            world.RemovePlayerStatus(StatusCircleOfPower);
                    }
                    else
                    {
                        if (elapsedMs > 0L)
                            leyLines.TotalActiveMs += stepMs;
                        var inCircle = Vector2.Distance(new Vector2(playerPos.X, playerPos.Z), leyLines.CenterXZ) <= LeyLinesRadiusYalms;
                        if (inCircle)
                        {
                            if (!world.HasPlayerStatus(StatusCircleOfPower))
                                world.ApplyPlayerStatus(StatusCircleOfPower, Math.Max(50L, leyLines.ExpiresAtMs - elapsedMs));
                            if (elapsedMs > 0L)
                                leyLines.TotalHasteInCircleMs += stepMs;
                        }
                        else if (world.HasPlayerStatus(StatusCircleOfPower))
                        {
                            world.RemovePlayerStatus(StatusCircleOfPower);
                        }
                    }
                }

                if (world.MoveInterruptedCastCount > lastMoveInterruptCount)
                {
                    lastMoveInterruptCount = world.MoveInterruptedCastCount;
                    adjudicator.RecordCastInterrupt(elapsedMs, new Vector2(playerPos.X, playerPos.Z), ghostXZ, "Movement interrupted cast outside slidecast window");
                }

                // (e) 由单一宿主 DI 的 MovementService + MovementArbiter + MockMemApiMovement 独占步进；
                // 此处仅施加机制物理（击退/滑冰/强移）、执行多人协作裁决、记录危险快照与真机一致度对照。
                float? moveTargetX = null;
                float? moveTargetZ = null;
                var isEmergencyInterrupt = false;
                if (options.EnableTrust)
                {
                    if (perceptionSink is not null)
                    {
                        if (perceptionSink.HasArenaBounds && !perceptionSink.ArenaBounds.IsUnbounded)
                        {
                            var arenaBounds = perceptionSink.ArenaBounds;
                            var arenaCenter = arenaBounds.Center;
                            var currentPlayerXZ = new Vector2(playerPos.X, playerPos.Z);
                            if (hasPrevArenaBounds
                                && TryResolveDisjointArenaTeleportDestination(
                                    prevArenaCenterXZ,
                                    currentPlayerXZ,
                                    ghostXZ,
                                    in arenaBounds,
                                    nowSec,
                                    out var disjointTeleportXZ))
                            {
                                ApplyServerForcedArenaTeleport(
                                    disjointTeleportXZ,
                                    ghostFacing,
                                    simNowMs,
                                    nowSec,
                                    world,
                                    mockMovement,
                                    quantizer,
                                    coopAdjudicator,
                                    ref playerPos,
                                    ref playerFacing);
                                hasPendingArenaTeleport = false;
                            }
                            else
                            {
                                if (hasPrevArenaBounds && Vector2.Distance(prevArenaCenterXZ, arenaCenter) > ArenaCenterRelocationEpsilonYalms)
                                    hasPendingArenaTeleport = true;

                                if (hasPendingArenaTeleport)
                                {
                                    if (ShouldSyncArenaBoundsTeleport(currentPlayerXZ, ghostXZ, in arenaBounds))
                                    {
                                        ApplyServerForcedArenaTeleport(
                                            ghostXZ,
                                            ghostFacing,
                                            simNowMs,
                                            nowSec,
                                            world,
                                            mockMovement,
                                            quantizer,
                                            coopAdjudicator,
                                            ref playerPos,
                                            ref playerFacing);
                                        hasPendingArenaTeleport = false;
                                    }
                                    else if (Vector2.Distance(currentPlayerXZ, arenaCenter) <= ServerArenaTeleportThresholdYalms)
                                    {
                                        hasPendingArenaTeleport = false;
                                    }
                                }
                            }

                            hasPrevArenaBounds = true;
                            prevArenaCenterXZ = arenaCenter;
                        }
                        else
                        {
                            hasPrevArenaBounds = false;
                            hasPendingArenaTeleport = false;
                        }

                        var physXZ = new Vector2(playerPos.X, playerPos.Z);
                        if (physicsSim.TryApplyKnockbackAndSlide(nowSec, stepSec, playerKbImmune, perceptionSink, ref physXZ, out _))
                        {
                            var kbDist = Vector2.Distance(new Vector2(playerPos.X, playerPos.Z), physXZ);
                            playerPos = new Vector3(physXZ.X, playerPos.Y, physXZ.Y);
                            totalMoveDistance += kbDist;
                            mockMovement?.Stop();
                            world.SetPlayer(world.Player with { PositionYalms = playerPos });
                            quantizer.RecordClientSample(simNowMs, physXZ, playerFacing, isMoving: false, forceExplicitTeleport: true);
                        }

                        var coopServerPosXZ = quantizer.GetServerStateAt(simNowMs).PositionXZ;
                        coopAdjudicator.EvaluateTick(
                            nowSec,
                            stepSec,
                            coopServerPosXZ,
                            ghostXZ,
                            allyPosBuf.AsSpan(0, allyAliveCount),
                            allyIdBuf.AsSpan(0, allyAliveCount),
                            allySlotBuf.AsSpan(0, allyAliveCount),
                            allyPartyPosBuf.AsSpan(0, allyAliveCount),
                            selfObjectId,
                            selfWorldSlot,
                            subPos,
                            perceptionSink,
                            adjudicator);
                    }

                    var micro = coordinator.LatestMicroRequest;
                    var hintsOut = hintsChannel.LatestOutput;
                    isEmergencyInterrupt = IsEmergencyCastInterrupt(
                        hintsOut.ForceCancelCast,
                        hintsOut.WorldHints.CasterMobility.Regime);
                    if (micro.IsActive)
                    {
                        var curXZ = new Vector2(playerPos.X, playerPos.Z);
                        var dstXZ = new Vector2(micro.TargetPoint3D.X, micro.TargetPoint3D.Z);
                        moveTargetX = dstXZ.X;
                        moveTargetZ = dstXZ.Y;
                        if (Vector2.Distance(curXZ, dstXZ) > 0.35f && mockMovement is { IsOverrideActive: false })
                            harnessSuppressedMoveFrames++;
                    }

                    var minKeepMs = elapsedMs - HazardHistoryRetentionMs;
                    var keepIdx = 0;
                    for (var hi = 0; hi < hazardHistory.Count; hi++)
                    {
                        if (hazardHistory[hi].AtMs >= minKeepMs)
                            hazardHistory[keepIdx++] = hazardHistory[hi];
                    }
                    if (keepIdx < hazardHistory.Count)
                        hazardHistory.RemoveRange(keepIdx, hazardHistory.Count - keepIdx);

                    previousHazards.Clear();
                    if (coordinator.TryGetSnapshot(out var radarSnap))
                    {
                        for (var h = 0; h < radarSnap.HazardCount; h++)
                        {
                            var hzItem = (radarSnap.Hazards[h].Primitive, radarSnap.Hazards[h].ActionId, radarSnap.Hazards[h].RuleId);
                            previousHazards.Add(hzItem);
                            hazardHistory.Add((elapsedMs, hzItem.Primitive, hzItem.ActionId, hzItem.RuleId));
                        }
                    }
                }

                for (var h = 0; h < previousHazards.Count; h++)
                {
                    var hz = previousHazards[h].Primitive;
                    if (nowSec >= hz.StartSec - 0.15f && nowSec <= hz.EndSec + 0.15f)
                    {
                        hazardActiveFrames++;
                        break;
                    }
                }

                totalFrames++;
                if (!moved)
                {
                    stationaryFrames++;
                }
                else if (world.CurrentCastingActionId() != 0
                    && world.CastRemainingMs is { } remCastMs
                    && remCastMs <= world.EffectiveSlidecastWindowMs)
                {
                    slidecastSteps++;
                }

                world.NextMoveInterruptIsEmergency = isEmergencyInterrupt;

                if (liveParityComparator is not null)
                {
                    liveParityComparator.RecordLivePlayerPosition(elapsedMs, ghostXZ);
                    Vector2? simGoalXZ = moveTargetX.HasValue && moveTargetZ.HasValue
                        ? new Vector2(moveTargetX.Value, moveTargetZ.Value)
                        : (perceptionSink is { HasGoal: true } ? perceptionSink.Goal.TargetPosition : null);
                    var slotDebugCount = options.EnableTrust ? coordinator.CopySlotDebugEntries(slotDebugBuf) : 0;
                    int? simAssignedSlot = slotDebugCount > 0 && slotDebugBuf[0].SelfSlotIndex >= 0
                        ? slotDebugBuf[0].SelfSlotIndex
                        : null;
                    var simPhaseName = !string.IsNullOrEmpty(encounterHost.ActiveStageId)
                        ? encounterHost.ActiveStageId
                        : encounterHost.ActiveDutyKey;
                    liveParityComparator.RecordSimulatedFrame(
                        elapsedMs,
                        new Vector2(playerPos.X, playerPos.Z),
                        simGoalXZ,
                        simAssignedSlot,
                        simPhaseName,
                        adjudicator.UnplannedHits);
                }

                var gcdCompletedThisTick = false;
                while (lastUseTargetLogForUptime < world.UseTargetLog.Count)
                {
                    var (_, usedId, _) = world.UseTargetLog[lastUseTargetLogForUptime++];
                    if (gcdActionIds.Contains(usedId))
                        gcdCompletedThisTick = true;
                }

                if (gcdCompletedThisTick)
                {
                    committedGcdActiveMs += unsettledCastTargetableMs;
                    unsettledCastTargetableMs = 0.0;
                }

                if (world.MoveInterruptedCastCount > lastInterruptCountForUptime
                    || world.CancelledCastCount > lastCancelledCastCount)
                {
                    lastInterruptCountForUptime = world.MoveInterruptedCastCount;
                    lastCancelledCastCount = world.CancelledCastCount;
                    unsettledCastTargetableMs = 0.0;
                }

                var bossTargetableNow = primaryBoss is not null && primaryBossTargetable && bossPosXZ.HasValue;
                var isMeleeRole = subRole is JobRole.MeleeDps or JobRole.Tank;
                var outOfMeleeNow = false;
                var gcdActiveNow = false;
                if (bossTargetableNow)
                {
                    bossTargetableSec += stepSec;
                    var distToBoss = Vector2.Distance(new Vector2(playerPos.X, playerPos.Z), bossPosXZ!.Value);
                    var beyondMeleeReach = distToBoss > bossHitbox + DefaultBossMeleeBonus;
                    if (subRole == JobRole.MeleeDps && beyondMeleeReach)
                        outOfRangeLossMs += stepMs;
                    if (isMeleeRole && beyondMeleeReach)
                        outOfMeleeNow = true;

                    var curCastActionId = world.CurrentCastingActionId();
                    if (curCastActionId != 0 && gcdActionIds.Contains(curCastActionId))
                    {
                        unsettledCastTargetableMs += stepMs;
                        gcdActiveNow = true;
                    }
                    else if (world.GetRemainingGCDMs() > 0f)
                    {
                        committedGcdActiveMs += stepMs;
                        gcdActiveNow = true;
                    }
                }

                var frameWorldHints = options.EnableTrust ? hintsChannel.LatestOutput.WorldHints : default;
                var requireStayStill = frameWorldHints.ImminentSpecialMode is WorldSpecialMode.NoMovement or WorldSpecialMode.Pyretic;
                var actedWhilePyretic = frameWorldHints.ImminentSpecialMode == WorldSpecialMode.Pyretic && usedActionThisTick;
                var requireLookAway = frameWorldHints.ForbiddenDirectionsActive && bossPosXZ.HasValue && frameActionEffects.Count > 0;
                fourAxis.RecordFrame(new FourAxisFrameSample(
                    AtMs: elapsedMs,
                    StepMs: stepMs,
                    PlayerX: playerPos.X,
                    PlayerZ: playerPos.Z,
                    PlayerFacingRad: playerFacing,
                    BossTargetable: bossTargetableNow,
                    GcdActiveThisFrame: gcdActiveNow,
                    IsMeleeRole: isMeleeRole,
                    OutOfMeleeRange: outOfMeleeNow,
                    SprintActive: sprintBuffRemSec > 0f,
                    RequireStayStill: requireStayStill,
                    StayStillWindowId: 0L,
                    ActedWhileStayStill: actedWhilePyretic,
                    RequireLookAway: requireLookAway,
                    GazeOriginX: bossPosXZ?.X ?? 0f,
                    GazeOriginZ: bossPosXZ?.Y ?? 0f,
                    GazeHalfConeRad: FourAxisMetricsTracker.DefaultGazeHalfConeRad,
                    LookAwayWindowId: 0L,
                    ExplicitLookAwayViolated: false,
                    CurrentTargetObjectId: world.CurrentTargetObjectId));

                if (traceFrames is not null && traceActors is not null)
                {
                    var traceHazards = new List<ReplayHazardTraceItem>(previousHazards.Count);
                    for (var h = 0; h < previousHazards.Count; h++)
                    {
                        var hz = previousHazards[h].Primitive;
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
            var totalActions = world.UseTargetLog.Count;
            var inBuffRatio = totalActions > 0 ? (double)actionsInRaidBuff / totalActions : 0.0;
            var activeGcdMs = committedGcdActiveMs + unsettledCastTargetableMs;
            var actualGcdUptime = bossTargetableSec > 0.0
                ? Math.Clamp(activeGcdMs / (bossTargetableSec * 1000.0), 0.0, 1.0)
                : 0.0;
            var hazardActiveFrameRatio = totalFrames > 0
                ? Math.Clamp((double)hazardActiveFrames / totalFrames, 0.0, 1.0)
                : 0.0;
            var stationaryTimeRatio = totalFrames > 0 ? (double)stationaryFrames / totalFrames : 1.0;
            var leyLinesHasteEff = leyLines.TotalActiveMs > 0
                ? Math.Clamp((double)leyLines.TotalHasteInCircleMs / leyLines.TotalActiveMs, 0.0, 1.0)
                : 1.0;
            var totalCastMoveEvents = slidecastSteps + world.MoveInterruptedCastCount;
            var slidecastCoverageRatio = totalCastMoveEvents > 0
                ? (double)slidecastSteps / totalCastMoveEvents
                : 1.0;

            var (scorecard, ghostDiff) = adjudicator.Finalize(
                substitution,
                activeDurationSec: activeSec,
                bossTargetableSec: bossTargetableSec,
                totalActionsUsed: totalActions,
                totalGcdCount: realGcdCount,
                totalBasePotency: world.TotalPotency,
                totalWeightedPotency: customWeightedPotency,
                castInterrupts: world.MoveInterruptedCastCount,
                positionalHitRate: world.PositionalHitRate,
                outOfRangeFailures: world.OutOfRangeFailureCount,
                outOfRangeLossMs: outOfRangeLossMs,
                displacementActionsApplied: displacementActionsApplied,
                totalMoveDistanceYalms: totalMoveDistance,
                sprintActivations: sprintActivations,
                actionsInRaidBuffRatio: inBuffRatio,
                actualGcdUptime: actualGcdUptime,
                unforcedCastInterrupts: world.UnforcedMoveInterruptedCastCount,
                wastedDisplacements: wastedDisplacements,
                stationaryTimeRatio: stationaryTimeRatio,
                leyLinesSpatialHasteEfficiency: leyLinesHasteEff,
                slidecastCoverageRatio: slidecastCoverageRatio);

            scorecard = scorecard with
            {
                HazardActiveFrameRatio = hazardActiveFrameRatio,
                HarnessSuppressedMoveFrames = harnessSuppressedMoveFrames,
            };

            var effectiveModuleKey = !string.IsNullOrWhiteSpace(encounterHost.ActiveDutyKey)
                ? encounterHost.ActiveDutyKey
                : (!string.IsNullOrWhiteSpace(canonicalDutyKey)
                   && !string.Equals(canonicalDutyKey, "auto", StringComparison.OrdinalIgnoreCase)
                    ? canonicalDutyKey
                    : resolvedModuleKey);
            var effectiveEncounterKey = !string.IsNullOrWhiteSpace(tape.EncounterKey)
                && !string.Equals(tape.EncounterKey, "unknown", StringComparison.OrdinalIgnoreCase)
                ? tape.EncounterKey
                : (!string.IsNullOrWhiteSpace(effectiveModuleKey)
                   && !string.Equals(effectiveModuleKey, "auto", StringComparison.OrdinalIgnoreCase)
                   && !string.Equals(effectiveModuleKey, "unknown", StringComparison.OrdinalIgnoreCase)
                    ? effectiveModuleKey
                    : (!string.IsNullOrWhiteSpace(timeline.ModuleKeyHint)
                        ? timeline.ModuleKeyHint.Trim()
                        : tape.EncounterKey));

            var naturalPositionalHits = Math.Max(0, world.PositionalHits - world.PositionalTrueNorthSaves);
            var fourAxisReport = fourAxis.FinalizeReport(
                fightKey: timeline.FightKey,
                encounterKey: effectiveEncounterKey,
                perspectiveJob: subJob.ToString(),
                strategyPresetId: effectivePresetId,
                durationMsOverride: wipedAtMs ?? totalDurationMs,
                bossTargetableMsOverride: (long)Math.Round(bossTargetableSec * 1000.0),
                activeGcdMsOverride: (long)Math.Round(activeGcdMs),
                totalGcdCountOverride: realGcdCount,
                totalCastInterruptsOverride: world.MoveInterruptedCastCount,
                involuntaryCastInterruptsOverride: world.MoveInterruptedCastCount,
                unforcedCastInterruptsOverride: world.UnforcedMoveInterruptedCastCount,
                positionalAttemptsOverride: world.PositionalAttempts,
                positionalNaturalHitsOverride: naturalPositionalHits,
                positionalTrueNorthSavesOverride: world.PositionalTrueNorthSaves);

            wallSw.Stop();

            var publishDiag = combatService.Snapshot.PublishDiagnostics;
            if (publishDiag.SkippedEnemyListFault > 0 || publishDiag.PublishedFrames == 0)
            {
                Console.Error.WriteLine(
                    $"[CombatReplay] Warning: frame publishing fault on '{timeline.FightKey}' " +
                    $"(published={publishDiag.PublishedFrames}, skipped={publishDiag.SkippedFrames}, " +
                    $"skippedEnemyListFault={publishDiag.SkippedEnemyListFault}).");
            }

            return new TriEngineReplayReport
            {
                FightKey = timeline.FightKey,
                EncounterKey = effectiveEncounterKey,
                ModuleKey = effectiveModuleKey,
                StrategyPresetId = effectivePresetId,
                WaymarkSource = waymarkSource,
                HasWaymarks = hasActiveWaymarks,
                Calibration = tape.Calibration,
                Fidelity = tape.Fidelity,
                Substitution = substitution,
                AcrLoaded = acrLoaded,
                LoadedRotationId = loadedRotationId,
                TimelineLoaded = timelineLoaded,
                TimelineScriptLoaded = timelineScriptLoaded,
                TimelineScriptTripped = timelineScriptTripped,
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
                FourAxisReport = fourAxisReport,
                LiveParity = liveParityComparator?.ComputeSummary(timeline.RecordedLiveDecisions),
                CoopBreakdown = new CoopViolationBreakdown(
                    coopAdjudicator.TowerViolations,
                    coopAdjudicator.StackViolations,
                    coopAdjudicator.SpreadViolations,
                    coopAdjudicator.TetherViolations,
                    coopAdjudicator.DeathwallViolations),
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

    private static void ApplyServerForcedArenaTeleport(
        Vector2 targetXZ,
        float targetFacing,
        long simNowMs,
        float nowSec,
        SimulatedCombatWorld world,
        MockMemApiMovement? mockMovement,
        ClientPositionPacketQuantizer quantizer,
        CoopGroupingAdjudicator coopAdjudicator,
        ref Vector3 playerPos,
        ref float playerFacing)
    {
        playerPos = new Vector3(targetXZ.X, 0f, targetXZ.Y);
        playerFacing = targetFacing;

        if (mockMovement is not null)
        {
            var prevLock = mockMovement.SimulatedMovementLock;
            if (prevLock)
                mockMovement.SimulatedMovementLock = false;
            var movedViaMock = mockMovement.TrySetPosition(playerPos);
            if (!movedViaMock)
                mockMovement.Stop();
            if (prevLock)
                mockMovement.SimulatedMovementLock = true;
        }

        world.SetPlayer(world.Player with
        {
            PositionYalms = playerPos,
            FacingRadians = playerFacing,
            IsMoving = false,
        });
        quantizer.RecordClientSample(simNowMs, targetXZ, playerFacing, isMoving: false, forceExplicitTeleport: true);
        coopAdjudicator.NotifyArenaTransition(nowSec);
    }

    private static void EvaluateHazardHit(
        MechanicAdjudicator adjudicator,
        FourAxisMetricsTracker fourAxis,
        List<(HazardPrimitive Primitive, uint ActionId, uint RuleId)> hazards,
        IMemApiData actionData,
        ClientPositionPacketQuantizer quantizer,
        long simNowMs,
        long elapsedMs,
        float nowSec,
        float estimatedArenaRadius,
        string? phaseId,
        ReplayTimelineEvent ae,
        Vector2 serverPosXZ,
        Vector2 ghostXZ)
    {
        // 单体平砍/普攻（CastType=1 且 EffectRange<=0.5）绝不当作场地 AoE 机制受击判定。
        ActionGeometryInfo aeGeom = default;
        var hasAeGeom = ae.ActionId != 0u && actionData.TryGetActionGeometry(ae.ActionId, out aeGeom);
        if (hasAeGeom && aeGeom.CastType == 1 && aeGeom.EffectRange <= 0.5f)
            return;

        // 判断是否为全屏/非空间 AoE，避免未绑定 ActionId 的临时危险原语误匹配到全屏伤害或普攻。
        var fullArenaThreshold = MathF.Max(30f, estimatedArenaRadius * 1.45f);
        var isNonSpatialOrRaidwide = hasAeGeom
            && (aeGeom.CastType is not (2 or 3 or 4 or 5 or 8 or 10 or 11 or 12 or 13)
                || aeGeom.EffectRange <= 0.5f
                || (aeGeom.CastType is 2 or 5 && aeGeom.EffectRange >= fullArenaThreshold));

        if (!TryComputeWorstActiveHazardHit(hazards, ae.ActionId, ae.FacingRad, isNonSpatialOrRaidwide, nowSec, serverPosXZ, out var worst, out var worstSdf))
            return;

        var wasHit = worstSdf < 0f;
        var isFatalHit = wasHit && worst.DangerWeight >= 3.0f;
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
            isFatal: isFatalHit,
            serverPlayerXZ: serverPosXZ,
            ghostXZ: ghostXZ,
            safetyMarginYalms: worstSdf,
            safetyMarginMs: marginMs,
            reason: $"ActiveHazard:{worst.Kind}");
        if (wasHit)
            fourAxis.RecordUnplannedHit(isFatal: isFatalHit);
    }

    /// <summary>
    /// 自动探测匹配指定 <paramref name="territoryId"/> 的官方基线副本时间轴文件（Pack v2 <c>duties/&lt;dutyKey&gt;/timeline/encounter.json</c>）。
    /// </summary>
    public static string? ResolveAutoEncounterTimelinePath(uint territoryId)
    {
        if (territoryId == 0u)
            return null;

        string[] startDirs = [Directory.GetCurrentDirectory(), AppContext.BaseDirectory];
        var visitedRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var start in startDirs)
        {
            var cursor = new DirectoryInfo(start);
            for (var depth = 0; depth < 8 && cursor is not null; depth++, cursor = cursor.Parent)
            {
                var packDuties = Path.Combine(cursor.FullName, "Packs", "_official", "duties");
                if (visitedRoots.Add(packDuties) && TryFindEncounterFileByTerritory(packDuties, territoryId, out var matched))
                    return matched;

                var repoDuties = Path.Combine(cursor.FullName, "data", "packs", "_official", "duties");
                if (visitedRoots.Add(repoDuties) && TryFindEncounterFileByTerritory(repoDuties, territoryId, out var repoMatched))
                    return repoMatched;

                var outputDir = Path.Combine(cursor.FullName, "Output");
                if (Directory.Exists(outputDir))
                {
                    try
                    {
                        foreach (var cfgDir in Directory.EnumerateDirectories(outputDir))
                        {
                            var stagedBaseline = Path.Combine(cfgDir, "Packs", "_official", "duties");
                            if (visitedRoots.Add(stagedBaseline) && TryFindEncounterFileByTerritory(stagedBaseline, territoryId, out var stagedMatched))
                                return stagedMatched;
                        }
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                    }
                }
            }
        }

        return null;
    }

    private static bool TryFindEncounterFileByTerritory(string dutiesRoot, uint territoryId, out string? matchedPath)
    {
        matchedPath = null;
        if (!Directory.Exists(dutiesRoot))
            return false;

        try
        {
            foreach (var dutyDir in Directory.EnumerateDirectories(dutiesRoot))
            {
                var file = Path.Combine(dutyDir, "timeline", "encounter.json");
                if (File.Exists(file) && TryReadEncounterTerritoryId(file, out var docTerritoryId) && docTerritoryId == territoryId)
                {
                    matchedPath = file;
                    return true;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        return false;
    }

    private static bool TryReadEncounterTerritoryId(string filePath, out uint territoryId)
    {
        territoryId = 0u;
        try
        {
            using var stream = File.OpenRead(filePath);
            using var doc = JsonDocument.Parse(stream);
            if (doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("territoryId", out var prop)
                && prop.ValueKind == JsonValueKind.Number
                && prop.TryGetUInt32(out var parsed))
            {
                territoryId = parsed;
                return true;
            }
        }
        catch
        {
        }

        return false;
    }

    private static bool TryStageAndActivateTimeline(
        string configDir,
        uint territoryId,
        string acrId,
        string? encounterJsonOrPath,
        string? jobJsonOrPath,
        EncounterTimelineLoader timelineLoader,
        IContentPackRuntime contentPackRuntime,
        CombatRoutineService combatService)
    {
        try
        {
            var hasEncounterTimeline = !string.IsNullOrWhiteSpace(encounterJsonOrPath);
            var hasJobTimeline = !string.IsNullOrWhiteSpace(jobJsonOrPath);
            var safeAcrId = SanitizePathSegment(acrId);
            var officialDuties = ReplayActionGeometryFactory.ResolveDutiesDirectory();
            var officialPack = string.IsNullOrWhiteSpace(officialDuties)
                ? null
                : (File.Exists(Path.Combine(officialDuties, "pack.json"))
                    ? officialDuties
                    : Path.GetDirectoryName(officialDuties));

            string? stagedDutyKey = null;
            string? packRootForCandidates = officialPack;

            if (hasEncounterTimeline || hasJobTimeline)
            {
                // B6 信任锚合规：通过会话临时回放覆写（replay-override）注入，绝不伪造 Packs/_official/pack.json。
                var stagingRoot = Path.Combine(configDir, "replay-staging");
                string? encText = null;
                var encIsFile = false;
                (string EncounterId, uint TerritoryId, uint CfcId, List<string> PhaseIds, string? ScheduleHash) encMeta =
                    ("replay", territoryId != 0u ? territoryId : 1u, territoryId != 0u ? territoryId : 1u, [], null);

                if (hasEncounterTimeline)
                {
                    encIsFile = File.Exists(encounterJsonOrPath);
                    encText = NormalizeToLf(encIsFile ? File.ReadAllText(encounterJsonOrPath!) : encounterJsonOrPath!);
                    encMeta = ReadEncounterPackMetadata(encText, encIsFile ? encounterJsonOrPath! : "replay.encounter.json", territoryId);
                }

                string? jobText = null;
                var jobIsFile = false;
                (string EncounterId, uint TerritoryId, string EncounterHash, string? AxisId) jobMeta =
                    ("replay", territoryId != 0u ? territoryId : 1u, "0000000000000000", null);
                if (hasJobTimeline)
                {
                    jobIsFile = File.Exists(jobJsonOrPath!);
                    jobText = NormalizeToLf(jobIsFile ? File.ReadAllText(jobJsonOrPath!) : jobJsonOrPath!);
                    jobMeta = ReadJobPackMetadata(
                        jobText,
                        hasEncounterTimeline ? encMeta.EncounterId : "replay",
                        hasEncounterTimeline && encMeta.TerritoryId != 0u ? encMeta.TerritoryId : territoryId,
                        hasEncounterTimeline && !string.IsNullOrWhiteSpace(encMeta.ScheduleHash) ? encMeta.ScheduleHash! : "0000000000000000");
                }

                var resolvedEncounterId = hasEncounterTimeline
                    ? encMeta.EncounterId
                    : (hasJobTimeline ? jobMeta.EncounterId : "replay");
                var dutyKey = SanitizePathSegment(resolvedEncounterId).ToLowerInvariant();
                stagedDutyKey = dutyKey;

                if (hasEncounterTimeline && encText is not null)
                {
                    var encDir = Path.Combine(stagingRoot, "encounters", dutyKey);
                    Directory.CreateDirectory(encDir);
                    if (!TryCopyReferencedScripts(encIsFile ? encounterJsonOrPath : null, encText, encDir, out var copiedEncScripts))
                        return false;

                    var encRelPath = $"duties/{dutyKey}/timeline/encounter.json";
                    foreach (var rel in copiedEncScripts)
                    {
                        var normRel = rel.Replace('\\', '/');
                        var scriptFull = Path.Combine(encDir, normRel.Replace('/', Path.DirectorySeparatorChar));
                        var bundleRel = $"duties/{dutyKey}/timeline/{normRel}";
                        var scriptStem = Path.GetFileNameWithoutExtension(scriptFull);
                        if (!contentPackRuntime.Lifecycle.SetTemporaryReplayOverride(
                                dutyKey,
                                ContentPackRoles.EncounterScript,
                                scriptStem,
                                "bundle",
                                bundleRel,
                                NormalizeToLf(File.ReadAllText(scriptFull))))
                            return false;
                    }

                    if (!contentPackRuntime.Lifecycle.SetTemporaryReplayOverride(
                            dutyKey,
                            ContentPackRoles.EncounterAxis,
                            resolvedEncounterId,
                            "bundle",
                            encRelPath,
                            encText))
                        return false;
                }

                if (hasJobTimeline && jobText is not null)
                {
                    var jobDir = Path.Combine(stagingRoot, "jobs", dutyKey, safeAcrId);
                    Directory.CreateDirectory(jobDir);
                    if (!TryCopyReferencedScripts(jobIsFile ? jobJsonOrPath : null, jobText, jobDir, out var copiedScriptRels))
                        return false;

                    var jobFileName = $"{dutyKey}.job.json";
                    var jobRelPath = $"duties/{dutyKey}/timeline/jobs/{safeAcrId}/{jobFileName}";
                    if (!contentPackRuntime.Lifecycle.SetTemporaryReplayOverride(
                            dutyKey,
                            ContentPackRoles.JobAxis,
                            safeAcrId,
                            "bundle",
                            jobRelPath,
                            jobText))
                        return false;

                    if (copiedScriptRels.Count > 0
                        && contentPackRuntime.Lifecycle.TryResolveTemporaryOverride(dutyKey, ContentPackRoles.JobAxis, safeAcrId, out var jobOv)
                        && !string.IsNullOrWhiteSpace(jobOv.AbsolutePath))
                    {
                        var ovDir = Path.GetDirectoryName(jobOv.AbsolutePath)!;
                        foreach (var rel in copiedScriptRels)
                        {
                            var normRel = rel.Replace('\\', '/');
                            var srcFull = Path.Combine(jobDir, normRel.Replace('/', Path.DirectorySeparatorChar));
                            var dstFull = Path.Combine(ovDir, normRel.Replace('/', Path.DirectorySeparatorChar));
                            Directory.CreateDirectory(Path.GetDirectoryName(dstFull)!);
                            WriteUtf8Lf(dstFull, NormalizeToLf(File.ReadAllText(srcFull)));
                        }
                    }
                }

                contentPackRuntime.Refresh(ContentPackChangeReason.ReplayOverrideChanged);
                packRootForCandidates = string.Empty;
            }

            if (packRootForCandidates is null)
                return false;

            var candidates = timelineLoader.FindCandidatesInTimelinesRoots(
                packRootForCandidates,
                bundledTimelinesRoot: null,
                territoryId,
                safeAcrId);
            var candidate = candidates.FirstOrDefault(static c => c.Name.Contains("replay", StringComparison.OrdinalIgnoreCase))?.Name
                ?? (stagedDutyKey is not null
                    ? candidates.FirstOrDefault(c => c.Name.Contains(stagedDutyKey, StringComparison.OrdinalIgnoreCase))?.Name
                    : null)
                ?? candidates.FirstOrDefault()?.Name;

            if (!string.IsNullOrWhiteSpace(candidate))
                combatService.SelectTimeline(candidate);

            combatService.ReloadTimeline();
            return !string.IsNullOrWhiteSpace(candidate);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[CombatReplay] Warning: Failed to stage/activate timeline (territory={territoryId}, acrId='{acrId}'): {ex.Message}");
            return false;
        }
    }

    private static string NormalizeToLf(string text) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    private static void WriteUtf8Lf(string path, string text) =>
        File.WriteAllText(path, NormalizeToLf(text), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

    private static (string EncounterId, uint TerritoryId, uint CfcId, List<string> PhaseIds, string? ScheduleHash) ReadEncounterPackMetadata(
        string encText,
        string sourcePathOrFileName,
        uint fallbackTerritoryId)
    {
        var fileName = Path.GetFileName(sourcePathOrFileName);
        var fallbackStem = string.Equals(fileName, "encounter.json", StringComparison.OrdinalIgnoreCase)
            ? TryInferDutyKeyFromEncounterPath(sourcePathOrFileName) ?? "replay"
            : (fileName.EndsWith(".encounter.json", StringComparison.OrdinalIgnoreCase)
                ? fileName[..^".encounter.json".Length]
                : Path.GetFileNameWithoutExtension(fileName));
        var encId = string.IsNullOrWhiteSpace(fallbackStem) ? "replay" : fallbackStem;
        var territoryId = fallbackTerritoryId != 0u ? fallbackTerritoryId : 1u;
        var cfcId = territoryId;
        var phaseIds = new List<string>();
        string? scheduleHash = null;

        using var doc = JsonDocument.Parse(encText);
        if (doc.RootElement.ValueKind == JsonValueKind.Object)
        {
            var root = doc.RootElement;
            if (root.TryGetProperty("encounterId", out var eidEl) && eidEl.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(eidEl.GetString()))
                encId = eidEl.GetString()!;
            else if (root.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(idEl.GetString()))
                encId = idEl.GetString()!;

            if (root.TryGetProperty("territoryId", out var tidEl) && tidEl.TryGetUInt32(out var tid) && tid != 0u)
                territoryId = tid;
            if (root.TryGetProperty("cfcId", out var cfcEl) && cfcEl.TryGetUInt32(out var cid) && cid != 0u)
                cfcId = cid;
            else if (root.TryGetProperty("contentId", out var contentEl) && contentEl.TryGetUInt32(out var contentId) && contentId != 0u)
                cfcId = contentId;
            else
                cfcId = territoryId;

            if (root.TryGetProperty("schedule", out var scheduleEl) && scheduleEl.ValueKind == JsonValueKind.Object)
            {
                try
                {
                    var schedule = TimelineScheduleReader.Read(scheduleEl, sourcePathOrFileName);
                    scheduleHash = TimelineScheduleHash.Of(schedule);
                    if (schedule.PhaseGraph is { } graph)
                    {
                        foreach (var phase in graph.Phases)
                        {
                            if (!string.IsNullOrWhiteSpace(phase.Id))
                                phaseIds.Add(phase.Id);
                        }
                    }
                }
                catch
                {
                }
            }

            if (phaseIds.Count == 0 && root.TryGetProperty("phases", out var phasesEl) && phasesEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var p in phasesEl.EnumerateArray())
                {
                    if (p.ValueKind == JsonValueKind.Object
                        && p.TryGetProperty("id", out var pidEl)
                        && pidEl.ValueKind == JsonValueKind.String
                        && !string.IsNullOrWhiteSpace(pidEl.GetString()))
                    {
                        phaseIds.Add(pidEl.GetString()!);
                    }
                }
            }
        }

        return (encId, territoryId, cfcId, phaseIds, scheduleHash);
    }

    private static string? TryInferDutyKeyFromEncounterPath(string path)
    {
        var timelineDir = Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(timelineDir) || !string.Equals(Path.GetFileName(timelineDir), "timeline", StringComparison.OrdinalIgnoreCase))
            return null;
        var dutyDir = Path.GetDirectoryName(timelineDir);
        var key = Path.GetFileName(dutyDir);
        return string.IsNullOrWhiteSpace(key) ? null : key;
    }

    private static (string EncounterId, uint TerritoryId, string EncounterHash, string? AxisId) ReadJobPackMetadata(
        string jobText,
        string fallbackEncounterId,
        uint fallbackTerritoryId,
        string fallbackEncounterHash)
    {
        var encId = string.IsNullOrWhiteSpace(fallbackEncounterId) ? "replay" : fallbackEncounterId;
        var territoryId = fallbackTerritoryId;
        var encHash = fallbackEncounterHash;
        string? axisId = null;

        using var doc = JsonDocument.Parse(jobText);
        if (doc.RootElement.ValueKind == JsonValueKind.Object)
        {
            var root = doc.RootElement;
            if (root.TryGetProperty("encounterId", out var eidEl) && eidEl.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(eidEl.GetString()))
                encId = eidEl.GetString()!;
            if (root.TryGetProperty("territoryId", out var tidEl) && tidEl.TryGetUInt32(out var tid) && tid != 0u)
                territoryId = tid;
            if (root.TryGetProperty("encounterHash", out var hashEl) && hashEl.ValueKind == JsonValueKind.String)
            {
                var rawHash = hashEl.GetString();
                if (rawHash is { Length: 16 } && rawHash.All(static c => c is >= '0' and <= '9' or >= 'a' and <= 'f'))
                    encHash = rawHash;
            }
            if (root.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(idEl.GetString()))
                axisId = idEl.GetString();
        }

        return (encId, territoryId, encHash, axisId);
    }

    private static readonly HashSet<string> ReservedDeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    private static string SanitizePathSegment(string segment)
    {
        if (string.IsNullOrWhiteSpace(segment))
            return "default";

        var invalid = Path.GetInvalidFileNameChars();
        var chars = segment.Trim().ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (chars[i] is '/' or '\\' or ':' || Array.IndexOf(invalid, chars[i]) >= 0)
                chars[i] = '_';
        }

        var cleaned = new string(chars).TrimEnd('.', ' ');
        if (string.IsNullOrWhiteSpace(cleaned) || cleaned is "." or ".." || cleaned.Contains("..", StringComparison.Ordinal))
            return "default";

        var stem = cleaned;
        var dotIdx = stem.IndexOf('.');
        if (dotIdx >= 0)
            stem = stem[..dotIdx];
        if (ReservedDeviceNames.Contains(stem))
            cleaned = "_" + cleaned;

        return cleaned;
    }

    private static bool TryCopyReferencedScripts(
        string? sourceJsonPath,
        string jsonText,
        string destDir,
        out List<string> copiedRelativePaths)
    {
        copiedRelativePaths = [];
        using var doc = JsonDocument.Parse(jsonText);
        if (doc.RootElement.ValueKind != JsonValueKind.Object
            || !doc.RootElement.TryGetProperty("scripts", out var scriptsEl)
            || scriptsEl.ValueKind != JsonValueKind.Array
            || scriptsEl.GetArrayLength() == 0)
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(sourceJsonPath))
            return false;

        var sourceDir = Path.GetDirectoryName(Path.GetFullPath(sourceJsonPath));
        if (string.IsNullOrEmpty(sourceDir))
            return false;

        var sourceDirWithSep = sourceDir.EndsWith(Path.DirectorySeparatorChar)
            ? sourceDir
            : sourceDir + Path.DirectorySeparatorChar;
        var destDirFull = Path.GetFullPath(destDir);
        var destDirWithSep = destDirFull.EndsWith(Path.DirectorySeparatorChar)
            ? destDirFull
            : destDirFull + Path.DirectorySeparatorChar;

        foreach (var entry in scriptsEl.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.String || entry.GetString() is not { } rawPath)
                return false;

            if (Path.IsPathRooted(rawPath)
                || !TimelineDocumentValidator.TryValidateRelativeScriptPath(rawPath, out var normalizedRel, out _))
            {
                return false;
            }

            var sourceScript = Path.GetFullPath(Path.Combine(sourceDir, normalizedRel));
            var destScript = Path.GetFullPath(Path.Combine(destDirFull, normalizedRel));
            if (!sourceScript.StartsWith(sourceDirWithSep, StringComparison.OrdinalIgnoreCase)
                || !destScript.StartsWith(destDirWithSep, StringComparison.OrdinalIgnoreCase)
                || !File.Exists(sourceScript))
            {
                return false;
            }

            var destSubDir = Path.GetDirectoryName(destScript);
            if (!string.IsNullOrEmpty(destSubDir))
                Directory.CreateDirectory(destSubDir);
            WriteUtf8Lf(destScript, File.ReadAllText(sourceScript));
            copiedRelativePaths.Add(normalizedRel.Replace('\\', '/'));
        }

        return true;
    }

    private static void UpdateSelfMitigationWindow(
        SimulatedCombatWorld world,
        Dictionary<uint, long> activeSelfMitExpireMs,
        ref int lastUseLogCursor,
        long elapsedMs)
    {
        while (lastUseLogCursor < world.UseLog.Count)
        {
            var (atMs, actionId) = world.UseLog[lastUseLogCursor++];
            if (!DefensiveActionMap.TryGet(actionId, out var spec))
                continue;
            if (spec.Category is DefensiveActionCategory.PersonalMitigation
                or DefensiveActionCategory.PartyMitigation
                or DefensiveActionCategory.TargetDebuffMitigation)
            {
                var exp = atMs + spec.DurationMs;
                if (!activeSelfMitExpireMs.TryGetValue(actionId, out var prev) || exp > prev)
                    activeSelfMitExpireMs[actionId] = exp;
            }
        }

        if (activeSelfMitExpireMs.Count > 0)
        {
            List<uint>? expired = null;
            foreach (var kv in activeSelfMitExpireMs)
            {
                if (kv.Value < elapsedMs)
                    (expired ??= []).Add(kv.Key);
            }
            if (expired is not null)
            {
                for (var i = 0; i < expired.Count; i++)
                    activeSelfMitExpireMs.Remove(expired[i]);
            }
        }
    }

    private static bool HasActiveMitigation(
        SimulatedCombatWorld world,
        StatusSnapshot[] statusBuf,
        ulong selfObjectId,
        Dictionary<uint, long> activeSelfMitExpireMs,
        long elapsedMs)
    {
        if (activeSelfMitExpireMs.Count > 0)
        {
            foreach (var kv in activeSelfMitExpireMs)
            {
                if (elapsedMs <= kv.Value)
                    return true;
            }
        }

        if (world.TryCopyStatuses(statusBuf, out var count))
        {
            var targetId = world.CurrentTargetObjectId ?? 0UL;
            for (var i = 0; i < count; i++)
            {
                var st = statusBuf[i];
                if (st.TargetObjectId == selfObjectId && DefensiveActionMap.IsPlayerMitigationStatus(st.StatusId))
                    return true;
                if (targetId != 0UL && st.TargetObjectId == targetId && DefensiveActionMap.IsTargetDebuffMitigationStatus(st.StatusId))
                    return true;
            }
        }

        return false;
    }

    private static bool HasActiveKnockbackImmunity(
        SimulatedCombatWorld world,
        StatusSnapshot[] statusBuf,
        ulong selfObjectId)
    {
        if (world.TryCopyStatuses(statusBuf, out var count))
        {
            for (var i = 0; i < count; i++)
            {
                var st = statusBuf[i];
                if (st.TargetObjectId == selfObjectId && DefensiveActionMap.IsKnockbackImmunityStatus(st.StatusId))
                    return true;
            }
        }

        return false;
    }

    private static Vector2 ResolveEventPosition(ReplayTimelineEvent ev, Dictionary<long, ReplayActorTrack> actorById, long elapsedMs)
    {
        if (ev.X.HasValue && ev.Z.HasValue)
            return new Vector2(ev.X.Value, ev.Z.Value);
        if (actorById.TryGetValue(ev.SourceActorId, out var src))
        {
            SparseTrajectoryReconstructor.SamplePoseClamped(src, elapsedMs, out var pos, out _, out _, out _, out _);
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
            SparseTrajectoryReconstructor.SamplePoseClamped(src, elapsedMs, out _, out var facing, out _, out _, out _);
            return facing;
        }
        return 0f;
    }

    private static void PruneExpired(
        Dictionary<ulong, List<ActiveCastEntry>> casts,
        Dictionary<(ulong Target, uint StatusId), (ulong Source, uint StatusId, long ExpireAtMs, byte Stacks, ushort ExtraParam)> statuses,
        long elapsedMs,
        SimulatedCombatWorld world,
        Dictionary<(ulong SourceObjId, uint ActionId), List<CompletedCastSnapshot>> completedCasts,
        Dictionary<ulong, Vector2> lastKnownActorPosXZ,
        Dictionary<ulong, float> lastKnownActorFacing)
    {
        List<ulong>? expiredCasts = null;
        foreach (var kv in casts)
        {
            var list = kv.Value;
            for (var i = list.Count - 1; i >= 0; i--)
            {
                if (list[i].EndAtMs <= elapsedMs)
                {
                    var expired = list[i];
                    var srcPos = lastKnownActorPosXZ.TryGetValue(kv.Key, out var lp) ? lp : (expired.LocationXZ ?? Vector2.Zero);
                    var srcFacing = expired.RotationRad ?? (lastKnownActorFacing.TryGetValue(kv.Key, out var lf) ? lf : 0f);
                    RecordCompletedCastSnapshot(
                        completedCasts,
                        kv.Key,
                        new CompletedCastSnapshot(
                            expired.ActionId,
                            srcPos,
                            expired.LocationXZ,
                            srcFacing,
                            expired.TargetObjectId,
                            expired.EndAtMs),
                        elapsedMs);
                    list.RemoveAt(i);
                }
            }
            if (list.Count == 0)
                (expiredCasts ??= []).Add(kv.Key);
        }

        if (expiredCasts is not null)
        {
            foreach (var k in expiredCasts)
                casts.Remove(k);
        }

        const long CompletedCastRetentionMs = 2_000L;
        var minKeepSnapMs = elapsedMs - CompletedCastRetentionMs;
        List<(ulong SourceObjId, uint ActionId)>? expiredSnapKeys = null;
        foreach (var kv in completedCasts)
        {
            var snaps = kv.Value;
            for (var i = snaps.Count - 1; i >= 0; i--)
            {
                if (snaps[i].EndAtMs < minKeepSnapMs)
                    snaps.RemoveAt(i);
            }
            if (snaps.Count == 0)
                (expiredSnapKeys ??= []).Add(kv.Key);
        }

        if (expiredSnapKeys is not null)
        {
            foreach (var k in expiredSnapKeys)
                completedCasts.Remove(k);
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

    private static bool IsExcludedNonHostileSource(long sourceActorId, uint sourceDataId, Dictionary<long, ReplayActorTrack> actorById) =>
        actorById.TryGetValue(sourceActorId, out var src)
            ? src.Kind == ReplayEntityKind.Player
            : sourceDataId == 0u;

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

    /// <summary>判断危险原语在受击裁决时是否应被忽略（击退前像或玩家自身动态分散圈）。</summary>
    public static bool IsHazardSkippedInEvaluation(in HazardPrimitive primitive, uint ruleId) =>
        IsKnockbackPreImageHazard(in primitive, ruleId)
        || primitive.Certainty == HazardCertainty.SelfOwnedDynamic;

    /// <summary>读条结束后允许回溯到读条快照时刻评估独立真值受击的最大窗口（毫秒）。</summary>
    public const long CastSnapshotEvaluationWindowMs = 650L;

    /// <summary>判断独立真值命中的技能是否已被当前危险原语建模（支持 ActionId=0 时回退匹配 RuleId）。</summary>
    public static bool IsGroundTruthModeledByHazard(uint hazardActionId, uint hazardRuleId, uint actionId) =>
        hazardActionId == actionId || (hazardActionId == 0u && hazardRuleId == actionId);

    /// <summary>判断读条结算后的 ActionEffect 是否应回溯到服务端读条完成快照时刻评估。</summary>
    public static bool ShouldEvaluateGroundTruthAtCastSnapshot(bool hasCastSnap, long elapsedMs, long castEndAtMs) =>
        hasCastSnap && elapsedMs > castEndAtMs && (elapsedMs - castEndAtMs) <= CastSnapshotEvaluationWindowMs;

    /// <summary>判断独立真值命中的技能在指定评估时刻是否已被滑动危险历史缓冲中的有效原语建模。</summary>
    public static bool IsGroundTruthModeledInHistory(
        IReadOnlyList<(long AtMs, HazardPrimitive Primitive, uint ActionId, uint RuleId)> hazardHistory,
        uint actionId,
        float evalSec)
    {
        for (var h = 0; h < hazardHistory.Count; h++)
        {
            var item = hazardHistory[h];
            if (IsKnockbackPreImageHazard(item.Primitive, item.RuleId))
                continue;
            if (IsGroundTruthModeledByHazard(item.ActionId, item.RuleId, actionId)
                && evalSec >= item.Primitive.StartSec - 0.50f
                && evalSec <= item.Primitive.EndSec + 0.50f)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>在读条快照时刻从滑动危险历史中选择最匹配的帧快照；优先选取含目标技能且不晚于 <paramref name="castEndAtMs"/> 的最近帧。</summary>
    public static void ResolveHazardsAtCastSnapshot(
        IReadOnlyList<(long AtMs, HazardPrimitive Primitive, uint ActionId, uint RuleId)> hazardHistory,
        long castEndAtMs,
        uint actionId,
        IReadOnlyList<(HazardPrimitive Primitive, uint ActionId, uint RuleId)> fallbackHazards,
        List<(HazardPrimitive Primitive, uint ActionId, uint RuleId)> output)
    {
        output.Clear();
        const long BeforeWindowMs = 100L;
        const long AfterWindowMs = 50L;

        var chosenAtMs = long.MinValue;
        var foundActionMatchBefore = false;
        var bestAbsDiff = long.MaxValue;
        var bestBefore = false;

        for (var i = 0; i < hazardHistory.Count; i++)
        {
            var item = hazardHistory[i];
            var diff = item.AtMs - castEndAtMs;
            if (diff < -BeforeWindowMs || diff > AfterWindowMs)
                continue;

            var isBefore = diff <= 0L;
            var absDiff = Math.Abs(diff);
            var matchesAction = actionId != 0u && !IsHazardSkippedInEvaluation(in item.Primitive, item.RuleId) && item.ActionId == actionId;

            if (matchesAction && isBefore)
            {
                if (!foundActionMatchBefore || item.AtMs > chosenAtMs)
                {
                    foundActionMatchBefore = true;
                    chosenAtMs = item.AtMs;
                }
                continue;
            }

            if (foundActionMatchBefore)
                continue;

            if (absDiff < bestAbsDiff || (absDiff == bestAbsDiff && isBefore && !bestBefore))
            {
                bestAbsDiff = absDiff;
                bestBefore = isBefore;
                chosenAtMs = item.AtMs;
            }
        }

        if (chosenAtMs != long.MinValue)
        {
            for (var i = 0; i < hazardHistory.Count; i++)
            {
                var item = hazardHistory[i];
                if (item.AtMs == chosenAtMs)
                    output.Add((item.Primitive, item.ActionId, item.RuleId));
            }
        }

        if (output.Count == 0)
        {
            for (var i = 0; i < fallbackHazards.Count; i++)
                output.Add(fallbackHazards[i]);
        }
    }

    /// <summary>在给定危险列表与评估时刻下计算最差匹配危险原语及 SDF，供回放裁决与单测共用。</summary>
    public static bool TryComputeWorstActiveHazardHit(
        IReadOnlyList<(HazardPrimitive Primitive, uint ActionId, uint RuleId)> hazards,
        uint actionId,
        float? facingRad,
        bool isNonSpatialOrRaidwide,
        float evalSec,
        Vector2 serverPosXZ,
        out HazardPrimitive worst,
        out float worstSdf)
    {
        var hasExplicitActionMatch = false;
        if (actionId != 0u)
        {
            for (var h = 0; h < hazards.Count; h++)
            {
                var item = hazards[h];
                if (IsHazardSkippedInEvaluation(in item.Primitive, item.RuleId))
                    continue;
                if (item.ActionId == actionId)
                {
                    hasExplicitActionMatch = true;
                    break;
                }
            }
        }

        // 仅评估与当前结算时间窗重叠且 ActionId 匹配（或未绑定 ActionId 且临近结算）的有效危险原语，并按评估时刻采样移动/旋转几何。
        var hasAlignedDirectional = false;
        if (facingRad.HasValue)
        {
            var aeFacing = facingRad.Value;
            for (var h = 0; h < hazards.Count; h++)
            {
                var item = hazards[h];
                var hz = item.Primitive;
                if (IsHazardSkippedInEvaluation(in hz, item.RuleId))
                    continue;
                var match = item.ActionId != 0u
                    ? actionId == item.ActionId && evalSec >= hz.StartSec - 0.15f && evalSec <= hz.EndSec + 0.40f && (hz.EndSec - evalSec) <= 0.55f
                    : !hasExplicitActionMatch && !isNonSpatialOrRaidwide && evalSec >= hz.StartSec - 0.15f && evalSec <= hz.EndSec + 0.20f && (hz.EndSec - evalSec) <= 0.55f;
                if (!match)
                    continue;
                var evalHz = hz.IsMovingOrRotating ? hz.AtTime(evalSec) : hz;
                if (evalHz.Kind is HazardKind.Cone or HazardKind.Rect
                    && MathF.Abs(MathF.IEEERemainder(evalHz.FacingRadians - aeFacing, MathF.Tau)) <= 0.40f)
                {
                    hasAlignedDirectional = true;
                    break;
                }
            }
        }

        worstSdf = float.MaxValue;
        worst = default;
        for (var h = 0; h < hazards.Count; h++)
        {
            var item = hazards[h];
            var hz = item.Primitive;
            if (IsHazardSkippedInEvaluation(in hz, item.RuleId))
                continue;
            bool match;
            if (item.ActionId != 0u)
            {
                match = actionId == item.ActionId
                    && evalSec >= hz.StartSec - 0.15f
                    && evalSec <= hz.EndSec + 0.40f
                    && (hz.EndSec - evalSec) <= 0.55f;
            }
            else
            {
                match = !hasExplicitActionMatch
                    && !isNonSpatialOrRaidwide
                    && evalSec >= hz.StartSec - 0.15f
                    && evalSec <= hz.EndSec + 0.20f
                    && (hz.EndSec - evalSec) <= 0.55f;
            }

            if (!match)
                continue;

            var evalHz = hz.IsMovingOrRotating ? hz.AtTime(evalSec) : hz;
            if (hasAlignedDirectional
                && evalHz.Kind is HazardKind.Cone or HazardKind.Rect
                && MathF.Abs(MathF.IEEERemainder(evalHz.FacingRadians - facingRad!.Value, MathF.Tau)) > 0.40f)
            {
                continue;
            }

            var sdf = evalHz.SignedDistance(serverPosXZ);
            if (sdf < worstSdf)
            {
                worstSdf = sdf;
                worst = evalHz;
            }
        }

        return worstSdf != float.MaxValue;
    }

    private static void RecordCompletedCastSnapshot(
        Dictionary<(ulong SourceObjId, uint ActionId), List<CompletedCastSnapshot>> store,
        ulong srcObjId,
        CompletedCastSnapshot snapshot,
        long elapsedMs)
    {
        var key = (srcObjId, snapshot.ActionId);
        if (!store.TryGetValue(key, out var list))
        {
            list = new List<CompletedCastSnapshot>(4);
            store[key] = list;
        }

        var minKeepMs = elapsedMs - 2_000L;
        for (var i = list.Count - 1; i >= 0; i--)
        {
            if (list[i].EndAtMs < minKeepMs)
                list.RemoveAt(i);
        }

        list.Add(snapshot);
    }

    private static bool TryFindCompletedCastSnapshot(
        Dictionary<(ulong SourceObjId, uint ActionId), List<CompletedCastSnapshot>> store,
        ulong srcObjId,
        uint actionId,
        long elapsedMs,
        out CompletedCastSnapshot snapshot)
    {
        snapshot = default;
        if (!store.TryGetValue((srcObjId, actionId), out var list) || list.Count == 0)
            return false;

        var foundInWindow = false;
        var bestWindowEnd = long.MinValue;
        var bestFallbackEnd = long.MinValue;
        var fallbackFound = false;

        for (var i = 0; i < list.Count; i++)
        {
            var s = list[i];
            if (s.EndAtMs <= 0L || s.EndAtMs > elapsedMs)
                continue;

            if (s.EndAtMs < elapsedMs && (elapsedMs - s.EndAtMs) <= CastSnapshotEvaluationWindowMs)
            {
                if (!foundInWindow || s.EndAtMs > bestWindowEnd)
                {
                    foundInWindow = true;
                    bestWindowEnd = s.EndAtMs;
                    snapshot = s;
                }
                continue;
            }

            if (!foundInWindow && (!fallbackFound || s.EndAtMs > bestFallbackEnd))
            {
                fallbackFound = true;
                bestFallbackEnd = s.EndAtMs;
                snapshot = s;
            }
        }

        return foundInWindow || fallbackFound;
    }

    /// <summary>在多条重叠/高频同源读条完成快照中，选取最接近且落入回溯窗口的快照结束时刻（毫秒）。</summary>
    public static long? SelectBestCompletedCastEndAtMs(IReadOnlyList<long> candidateEndAtMs, long elapsedMs)
    {
        long? bestInWindow = null;
        long? bestFallback = null;
        for (var i = 0; i < candidateEndAtMs.Count; i++)
        {
            var end = candidateEndAtMs[i];
            if (end <= 0L || end > elapsedMs)
                continue;

            if (end < elapsedMs && (elapsedMs - end) <= CastSnapshotEvaluationWindowMs)
            {
                if (!bestInWindow.HasValue || end > bestInWindow.Value)
                    bestInWindow = end;
            }
            else if (!bestFallback.HasValue || end > bestFallback.Value)
            {
                bestFallback = end;
            }
        }

        return bestInWindow ?? bestFallback;
    }

    private static Vector2 ResolveCastSnapshotServerPosXZ(
        ClientPositionPacketQuantizer quantizer,
        long snapSimTimeMs,
        Vector2 fallbackServerPosXZ)
    {
        var state = quantizer.GetServerStateAt(snapSimTimeMs);
        return state.HasArrived ? state.PositionXZ : fallbackServerPosXZ;
    }

    /// <summary>计算 Helper 实体的回放渲染标志：不可选中且未施法且活动窗外返回隐藏标志 <c>0x800</c>。</summary>
    public static int? ResolveHelperRenderFlags(
        ReplayEntityKind kind,
        bool aliveAndTargetable,
        bool isCasting,
        long[] sortedActivityTimestamps,
        long elapsedMs)
    {
        if (kind != ReplayEntityKind.Helper || aliveAndTargetable || isCasting)
            return null;

        return HasTimestampInWindow(sortedActivityTimestamps, elapsedMs - 12_000L, elapsedMs + 2_000L)
            ? null
            : 0x800;
    }

    private static bool IsKnockbackPreImageHazard(in HazardPrimitive primitive, uint ruleId) =>
        primitive.Kind == HazardKind.KnockbackPreImage || (ruleId & 0xFFFF_0000u) == 0x4B42_0000u;

    /// <summary>构建每个 Helper 实体的有序活动时间戳索引（轨迹点 + 读条/结算事件），用于休眠可见性判定。</summary>
    private static Dictionary<long, long[]> BuildHelperActivityIndex(
        IReadOnlyList<ReplayActorTrack> worldTracks,
        IReadOnlyList<ReplayTimelineEvent> events)
    {
        var temp = new Dictionary<long, List<long>>();
        for (var i = 0; i < worldTracks.Count; i++)
        {
            var track = worldTracks[i];
            if (track.Kind != ReplayEntityKind.Helper)
                continue;

            var list = new List<long>(track.Waypoints.Count);
            for (var w = 0; w < track.Waypoints.Count; w++)
                list.Add(track.Waypoints[w].AtMs);
            temp[track.ActorId] = list;
        }

        if (temp.Count == 0)
            return new Dictionary<long, long[]>();

        for (var i = 0; i < events.Count; i++)
        {
            var ev = events[i];
            if (ev.Kind is ReplayTimelineEventKind.CastStarted or ReplayTimelineEventKind.ActionEffect
                && temp.TryGetValue(ev.SourceActorId, out var list))
            {
                list.Add(ev.AtMs);
            }
        }

        var result = new Dictionary<long, long[]>(temp.Count);
        foreach (var kv in temp)
        {
            var list = kv.Value;
            if (list.Count == 0)
            {
                result[kv.Key] = [];
                continue;
            }

            list.Sort();
            var arr = list.ToArray();
            result[kv.Key] = arr;
        }

        return result;
    }

    private static bool HasTimestampInWindow(long[] sortedTimestamps, long minMs, long maxMs)
    {
        if (sortedTimestamps.Length == 0 || minMs > maxMs)
            return false;

        var idx = Array.BinarySearch(sortedTimestamps, minMs);
        if (idx >= 0)
            return true;

        var insert = ~idx;
        return insert < sortedTimestamps.Length && sortedTimestamps[insert] <= maxMs;
    }

    private static bool IsInsideActiveHazard(List<(HazardPrimitive Primitive, uint ActionId, uint RuleId)> hazards, float nowSec, Vector2 posXZ)
    {
        for (var h = 0; h < hazards.Count; h++)
        {
            var item = hazards[h];
            var hz = item.Primitive;
            if (IsKnockbackPreImageHazard(hz, item.RuleId))
                continue;
            if (nowSec >= hz.StartSec - 0.15f && nowSec <= hz.EndSec + 0.15f)
            {
                var evalHz = hz.IsMovingOrRotating ? hz.AtTime(nowSec) : hz;
                if (evalHz.SignedDistance(posXZ) < 0f)
                    return true;
            }
        }

        return false;
    }

    private static bool TryResolveSimEntityTarget(
        List<SimEntity> simEntities,
        ulong targetObjectId,
        out Vector2 posXZ,
        out float hitboxRadius)
    {
        posXZ = default;
        hitboxRadius = 0f;
        if (targetObjectId == 0UL)
            return false;

        for (var i = 0; i < simEntities.Count; i++)
        {
            var snap = simEntities[i].Snapshot;
            if (snap.ObjectId == targetObjectId && snap.PositionYalms is { } pos3D)
            {
                posXZ = new Vector2(pos3D.X, pos3D.Z);
                hitboxRadius = snap.HitboxRadiusYalms ?? 0f;
                return true;
            }
        }

        return false;
    }

    private static CompletedCastSnapshot CaptureCompletedCastSnapshot(
        ulong srcObjId,
        in ActiveCastEntry entry,
        ReplayTimelineEvent ae,
        Dictionary<long, ReplayActorTrack> actorById,
        Dictionary<ulong, Vector2> lastKnownActorPosXZ,
        Dictionary<ulong, float> lastKnownActorFacing,
        long elapsedMs)
    {
        var srcPos = lastKnownActorPosXZ.TryGetValue(srcObjId, out var lp)
            ? lp
            : ResolveEventPosition(ae, actorById, elapsedMs);
        var facing = entry.RotationRad
            ?? ae.FacingRad
            ?? (lastKnownActorFacing.TryGetValue(srcObjId, out var lf) ? lf : ResolveEventFacing(ae, actorById, elapsedMs));
        return new CompletedCastSnapshot(
            entry.ActionId,
            srcPos,
            entry.LocationXZ,
            facing,
            entry.TargetObjectId,
            entry.EndAtMs);
    }

    private static float EstimateArenaRadiusYalms(
        IReadOnlyList<ReplayActorTrack> worldTracks,
        IReadOnlyList<ReplayActorTrack> allyTracks,
        Vector2 arenaCenterXZ)
    {
        var maxDist = 0f;
        for (var i = 0; i < allyTracks.Count; i++)
        {
            var tr = allyTracks[i];
            var samples = tr.Waypoints;
            for (var s = 0; s < samples.Count; s++)
            {
                var d = Vector2.Distance(new Vector2(samples[s].X, samples[s].Z), arenaCenterXZ);
                if (float.IsFinite(d) && d > maxDist)
                    maxDist = d;
            }
        }

        if (maxDist <= 1f)
        {
            for (var i = 0; i < worldTracks.Count; i++)
            {
                var samples = worldTracks[i].Waypoints;
                for (var s = 0; s < samples.Count; s++)
                {
                    var d = Vector2.Distance(new Vector2(samples[s].X, samples[s].Z), arenaCenterXZ);
                    if (float.IsFinite(d) && d > maxDist)
                        maxDist = d;
                }
            }
        }

        return Math.Clamp(maxDist, 15f, 35f);
    }

    private static void EvaluateIndependentGroundTruthHit(
        MechanicAdjudicator adjudicator,
        List<(long AtMs, HazardPrimitive Primitive, uint ActionId, uint RuleId)> hazardHistory,
        IMemApiData actionData,
        Dictionary<long, ReplayActorTrack> actorById,
        Dictionary<ulong, Vector2> lastKnownActorPosXZ,
        Dictionary<ulong, float> lastKnownActorFacing,
        Dictionary<ulong, Vector2> allyLiveXZ,
        EncounterMechanicSink? perceptionSink,
        ulong selfObjectId,
        float estimatedArenaRadius,
        long elapsedMs,
        float evalSec,
        ReplayTimelineEvent ae,
        CompletedCastSnapshot? castSnap,
        Vector2 serverPosXZ,
        Vector2 ghostXZ)
    {
        if (ae.ActionId == 0u || !actionData.TryGetActionGeometry(ae.ActionId, out var geo))
            return;

        // 仅校验空间 AoE CastType，跳过单体（1）与未定义/全场型。
        if (geo.CastType is not (2 or 3 or 4 or 5 or 8 or 10 or 11 or 12 or 13))
            return;

        var range = (float)geo.EffectRange;
        if (range <= 0.5f)
            return;

        // 跳过覆盖整个场地的不可规避全屏圆 AoE（例如 Raidwide）。
        var fullArenaRadiusThreshold = MathF.Max(30f, estimatedArenaRadius * 1.45f);
        if (geo.CastType is 2 or 5 && range >= fullArenaRadiusThreshold)
            return;

        var hasCastLoc = castSnap?.CastLocationXZ is not null && (geo.TargetArea || castSnap.Value.CastLocationXZ!.Value.LengthSquared() > 1e-4f);
        var targetObjId = castSnap?.TargetObjId
            ?? (ae.TargetActorId.HasValue ? ResolveObjectId(ae.TargetActorId.Value, actorById, selfObjectId) : (ulong?)null);
        var isTargetCenteredCircle = geo.CastType == 2 && geo.Range > 0 && !geo.TargetArea && !hasCastLoc;

        // 目标为队友/自身且当前处于分摊/直线分摊承伤窗口时，不把合法分摊误判为可规避单人 AoE 受击。
        if (perceptionSink is not null && targetObjId.HasValue && targetObjId.Value != 0UL)
        {
            var isTargetPartyMember = targetObjId.Value == selfObjectId || allyLiveXZ.ContainsKey(targetObjId.Value);
            if (isTargetPartyMember && (isTargetCenteredCircle || geo.CastType is 2 or 4 or 8))
            {
                var isDeclaredAvoidable = false;
                var recentAvoid = perceptionSink.RecentAvoidableHazardActionIds;
                for (var ri = 0; ri < recentAvoid.Length; ri++)
                {
                    if (recentAvoid[ri] == ae.ActionId)
                    {
                        isDeclaredAvoidable = true;
                        break;
                    }
                }

                var isPartyStackActive = perceptionSink.IsExpectedSoakActive(evalSec)
                    || (perceptionSink.HasGoal
                        && perceptionSink.LastGoalHintKind is GoalHintKind.StackOnAlly or GoalHintKind.LineStack)
                    || perceptionSink.ActiveStackGoalTargetId == targetObjId.Value;

                if (!isDeclaredAvoidable && isPartyStackActive)
                    return;
            }
        }

        Vector2 origin;
        if (hasCastLoc)
            origin = castSnap!.Value.CastLocationXZ!.Value;
        else if (isTargetCenteredCircle && targetObjId.HasValue && targetObjId.Value != 0UL && lastKnownActorPosXZ.TryGetValue(targetObjId.Value, out var targetPos))
            origin = targetPos;
        else if (castSnap.HasValue)
            origin = castSnap.Value.SourcePosXZ;
        else
            origin = ResolveEventPosition(ae, actorById, elapsedMs);

        var facing = castSnap?.FacingRad
            ?? ae.FacingRad
            ?? ResolveEventFacing(ae, actorById, elapsedMs);
        var halfWidth = MathF.Max(1.0f, geo.XAxisModifier * 0.5f);

        HazardPrimitive prim;
        string shapeLabel;
        if (geo.CastType == 8
            && targetObjId.HasValue
            && targetObjId.Value != 0UL
            && lastKnownActorPosXZ.TryGetValue(targetObjId.Value, out var chargeEnd)
            && Vector2.DistanceSquared(origin, chargeEnd) > 1e-4f)
        {
            prim = HazardPrimitive.CreateCapsule(origin, chargeEnd, halfWidth, evalSec, evalSec + 0.1f, id: ae.ActionId);
            shapeLabel = "ChargeCapsule";
        }
        else
        {
            switch (geo.CastType)
            {
                case 3:
                case 13:
                {
                    var halfAngleRad = ReplayActionGeometryFactory.TryGetOmenConeHalfAngleRad(geo.OmenId, out var omenHalfAngle)
                        ? omenHalfAngle
                        : MathF.PI / 4f;
                    prim = HazardPrimitive.CreateCone(origin, facing, range, halfAngleRad, evalSec, evalSec + 0.1f, id: ae.ActionId);
                    shapeLabel = "Cone";
                    break;
                }
                case 4:
                case 8:
                    prim = HazardPrimitive.CreateRect(origin, facing, range, halfWidth, 0f, evalSec, evalSec + 0.1f, id: ae.ActionId);
                    shapeLabel = "Rect";
                    break;
                case 12:
                    prim = HazardPrimitive.CreateRect(origin, facing, range, halfWidth, range, evalSec, evalSec + 0.1f, id: ae.ActionId);
                    shapeLabel = "CenteredRect";
                    break;
                case 10:
                    prim = HazardPrimitive.CreateDonut(origin, MathF.Min(range * 0.45f, MathF.Max(2f, geo.XAxisModifier)), range, evalSec, evalSec + 0.1f, id: ae.ActionId);
                    shapeLabel = "Donut";
                    break;
                case 11:
                    prim = HazardPrimitive.CreateCross(origin, facing, range, halfWidth, evalSec, evalSec + 0.1f, id: ae.ActionId);
                    shapeLabel = "Cross";
                    break;
                default:
                    prim = HazardPrimitive.CreateCircle(origin, range, evalSec, evalSec + 0.1f, id: ae.ActionId);
                    shapeLabel = "Circle";
                    break;
            }
        }

        var sdf = prim.SignedDistance(serverPosXZ);
        if (sdf >= 0f)
            return;

        var modeledInHazards = IsGroundTruthModeledInHistory(hazardHistory, ae.ActionId, evalSec);

        adjudicator.RecordIndependentGroundTruthHit(
            elapsedMs,
            ae.ActionId,
            ae.Label,
            modeledInHazards,
            serverPosXZ,
            ghostXZ,
            sdf,
            shapeLabel);
    }

    private readonly record struct ActiveCastEntry(
        uint ActionId,
        long StartAtMs,
        long EndAtMs,
        long TotalMs,
        Vector2? LocationXZ,
        float? RotationRad,
        ulong? TargetObjectId,
        uint CastSeq);

    private readonly record struct CompletedCastSnapshot(
        uint ActionId,
        Vector2 SourcePosXZ,
        Vector2? CastLocationXZ,
        float FacingRad,
        ulong? TargetObjId,
        long EndAtMs);

    private struct LeyLinesFieldState
    {
        public bool Active;
        public Vector2 CenterXZ;
        public long PlacedAtMs;
        public long ExpiresAtMs;
        public bool HasSeenStatus;
        public long TotalActiveMs;
        public long TotalHasteInCircleMs;
    }

    private struct HellsGateFieldState
    {
        public bool Active;
        public Vector2 CenterXZ;
        public long ExpiresAtMs;
    }

    private static EncounterMechanicSink? ResolvePerceptionSink(EncounterPerceptionPipeline perception) =>
        PerceptionSinkProperty?.GetValue(perception) as EncounterMechanicSink;

    private static FieldWaymarkSnapshot BuildFieldWaymarkSnapshot(WaymarkPresetDocument? waymarks)
    {
        var snapshot = default(FieldWaymarkSnapshot);
        if (waymarks is null || !waymarks.HasAnyActive)
            return snapshot;

        for (var i = 0; i < FieldWaymarkSnapshot.MaxSlots; i++)
        {
            var slot = waymarks.GetSlot(i);
            if (slot is { Active: true } && float.IsFinite(slot.X) && float.IsFinite(slot.Y) && float.IsFinite(slot.Z))
                snapshot = snapshot.With((FieldWaymarkSlot)i, new Vector3(slot.X, slot.Y, slot.Z));
        }

        return snapshot;
    }

    private static void SampleActorMeta(ReplayActorTrack track, long atMs, out uint renderFlags, out uint battleNpcNameId)
    {
        renderFlags = track.RenderFlags;
        battleNpcNameId = track.BattleNpcNameId;
        var wps = track.Waypoints;
        if (wps.Count == 0)
            return;

        ReplayActorWaypoint wp;
        if (atMs <= wps[0].AtMs || wps.Count == 1)
        {
            wp = wps[0];
        }
        else if (atMs >= wps[^1].AtMs)
        {
            wp = wps[^1];
        }
        else
        {
            var lo = 0;
            var hi = wps.Count - 1;
            while (lo + 1 < hi)
            {
                var mid = lo + ((hi - lo) >> 1);
                if (wps[mid].AtMs <= atMs)
                    lo = mid;
                else
                    hi = mid;
            }
            wp = wps[lo];
        }

        if (wp.RenderFlags != 0u)
            renderFlags = wp.RenderFlags;
        if (wp.BattleNpcNameId != 0u)
            battleNpcNameId = wp.BattleNpcNameId;
    }

    private sealed class ReplayComputeClock : AEAssist4.Mechanics.IComputeClock
    {
        private long _nowMs;

        public void SetNowMs(long nowMs) => _nowMs = nowMs;

        public long ElapsedMicroseconds => _nowMs * 1_000L;
    }
}
