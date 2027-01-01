using System.Diagnostics;
using System.Numerics;
using System.Reflection;
using AEAssist4.ContentPacks;
using AEAssist4.CombatReplay.Data;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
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
public sealed partial class TriEngineReplayRunner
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

        DirectoryInfo? configDir = null;
        HostInitGate.Wait();
        try
        {
            configDir = Directory.CreateTempSubdirectory("ae-combat-replay-");
            return new ReplaySession(tape, options, configDir.FullName).Execute();
        }
        finally
        {
            HostInitGate.Release();
            try { configDir?.Delete(recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine($"[CombatReplay] Warning: failed to remove the replay directory: {ex.Message}");
            }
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

    private sealed partial class ReplaySession
    {
        private readonly EncounterTape _tape;
        private readonly TriEngineReplayOptions _options;

        private readonly Stopwatch _wallSw;
        private readonly ReplayFightTimeline _timeline;
        private readonly long _stepMs;
        private readonly int _effectiveStopFlushFrames;
        private readonly float _stepSec;
        private readonly long _totalDurationMs;
        private readonly SubstitutionDecision _substitution;
        private readonly JobId _subJob;
        private readonly JobRole _subRole;
        private readonly PartyPosition _subPos;
        private readonly DutyStrategySelection? _effectiveSelection;
        private readonly string _effectivePresetId;
        private readonly string _resolvedModuleKey;
        private readonly string _tempConfigDir;
        private readonly string _tempScriptCacheDir;
        private readonly string? _effectiveDutiesDir;
        private readonly DutyDataCatalog _dutyCatalog;
        private readonly SimulatedCombatWorld _world;
        private readonly Dictionary<long, ReplayActorTrack> _actorById;
        private readonly List<ReplayActorTrack> _allyTracks;
        private readonly List<ReplayActorTrack> _worldTracks;
        private readonly ReplayActorTrack? _selfTrack;
        private readonly ulong _selfObjectId;
        private readonly Vector2 _startXZ;
        private readonly float _startFacing;
        private Vector3 _playerPos;
        private float _playerFacing;
        private readonly HashSet<uint> _gcdActionIds;
        private readonly Dictionary<uint, long> _gcdRecastByActionId;
        private readonly List<RaidBuffWindow> _filteredRaidBuffs;
        private readonly ReplayComputeClock _clock;
        private long _simNowMs;
        private readonly bool _hasActiveWaymarks;
        private readonly string _waymarkSource;
        private readonly ClientPositionPacketQuantizer _quantizer;
        private readonly ReplayCombatEventCapture _eventCapture;

        public ReplaySession(EncounterTape tape, TriEngineReplayOptions options, string tempConfigDir)
        {
            _tape = tape;
            _options = options;
            _wallSw = Stopwatch.StartNew();
            _timeline = _tape.Timeline;
            _stepMs = _options.ResolveEffectiveStepMs();
            _effectiveStopFlushFrames = _options.ResolveEffectiveStopFlushFrames();
            _stepSec = _stepMs * 0.001f;
            _totalDurationMs = _options.MaxSimDurationMs > 0
                ? Math.Min(Math.Max(_stepMs, _timeline.DurationMs), _options.MaxSimDurationMs)
                : Math.Max(_stepMs, _timeline.DurationMs);

            // 1. 选择 0 死亡替换目标（允许跨职业替身）。
            _substitution = SubstitutionTargetSelector.Select(
                _tape,
                requestedJobId: _options.RequestedJobId,
                explicitActorId: _options.ExplicitTargetActorId,
                explicitPosition: _options.ExplicitPartyPosition);

            _subJob = _substitution.SubstituteJobId;
            _subRole = ReplayInputLoader.ResolveJobRole(_subJob);
            _subPos = _substitution.Target.PartyPosition != PartyPosition.None
                ? _substitution.Target.PartyPosition
                : PartyPosition.D1;

            _effectiveSelection = ResolveStrategySelection(_options);
            _effectivePresetId = !string.IsNullOrWhiteSpace(_effectiveSelection?.StrategyId)
                ? _effectiveSelection.StrategyId
                : MechanicsSettings.StrategyProfileGame8;
            _resolvedModuleKey = !string.IsNullOrWhiteSpace(_options.ModuleKey)
                ? _options.ModuleKey!.Trim()
                : (!string.IsNullOrWhiteSpace(_tape.EncounterKey)
                   && !string.Equals(_tape.EncounterKey, "unknown", StringComparison.OrdinalIgnoreCase)
                    ? _tape.EncounterKey
                    : (!string.IsNullOrWhiteSpace(_timeline.ModuleKeyHint) ? _timeline.ModuleKeyHint.Trim() : "auto"));

            // 2. 加载 Pack v2 官方内容包根（data/packs/_official）并填充真实动作几何（绝不使用 EmptyActionGeometryData）。
            var dutiesDir = ReplayActionGeometryFactory.ResolveDutiesDirectory(_options.DutiesDirectory);
            _tempConfigDir = tempConfigDir;
            _tempScriptCacheDir = Path.Combine(_tempConfigDir, "script-cache");
            _effectiveDutiesDir = dutiesDir;
            if (!string.IsNullOrWhiteSpace(_options.CustomScriptPath)
                && ReplayOverrideStaging.TryStageCustomScriptOverlay(
                    dutiesDir,
                    _resolvedModuleKey,
                    _timeline.TerritoryId,
                    _options.CustomScriptPath,
                    Path.Combine(_tempConfigDir, "duties-overlay"),
                    out var stagedOverlayDir)
                && stagedOverlayDir is not null)
            {
                _effectiveDutiesDir = stagedOverlayDir;
            }

            _dutyCatalog = new DutyDataCatalog();
            if (!string.IsNullOrWhiteSpace(_effectiveDutiesDir) && Directory.Exists(_effectiveDutiesDir))
                _dutyCatalog.LoadFromDirectory(_effectiveDutiesDir);

            // 3. 构建无伤害模式世界（SimulationMode.MechanicsOnly）。
            _world = new SimulatedCombatWorld
            {
                Mode = SimulationMode.MechanicsOnly,
                EnforcePositionals = _subRole == JobRole.MeleeDps,
                RecordDiagnostics = true,
            };

            _actorById = new Dictionary<long, ReplayActorTrack>(_timeline.Actors.Count);
            _allyTracks = new List<ReplayActorTrack>(8);
            _worldTracks = new List<ReplayActorTrack>(_timeline.Actors.Count);
            foreach (var track in _timeline.Actors)
            {
                _actorById[track.ActorId] = track;
                if (track.Kind == ReplayEntityKind.Player)
                {
                    if (track.ActorId != _substitution.Target.ActorId)
                        _allyTracks.Add(track);
                }
                else
                {
                    _worldTracks.Add(track);
                }
            }

            _selfTrack = _substitution.Ghost.OriginalTrack;
            _selfObjectId = _selfTrack?.ObjectId ?? 0x1000_0001UL;
            _startXZ = Vector2.Zero;
            _startFacing = 0f;
            if (_selfTrack is not null)
                SparseTrajectoryReconstructor.SamplePoseClamped(_selfTrack, 0L, out _startXZ, out _startFacing, out _, out _, out _);

            _playerPos = new Vector3(_startXZ.X, 0f, _startXZ.Y);
            _playerFacing = _startFacing;

            _world.SetPlayer(SimulatedPlayer.Default with
            {
                ObjectId = _selfObjectId,
                Job = _subJob,
                Role = _subRole,
                Level = 100,
                PositionYalms = _playerPos,
                FacingRadians = _playerFacing,
                IsMoving = false,
            });

            // 使用 JobCatalog 真实区分 GCD / oGCD（彻底消灭 >= 1800ms 猜测）。
            _gcdActionIds = new HashSet<uint>();
            _gcdRecastByActionId = new Dictionary<uint, long>();
            var jobDef = JobCatalog.For(_subJob);
            if (jobDef is not null)
            {
                var jobActions = jobDef.World.ActionsForLevel(100);
                _world.DeclareRange(jobActions);
                foreach (var spec in jobActions)
                {
                    if (spec.Kind == SimulatedActionKind.Gcd)
                    {
                        _gcdActionIds.Add(spec.ActionId);
                        _gcdRecastByActionId[spec.ActionId] = Math.Max(500L, (long)MathF.Round(spec.RecastMs));
                    }
                }

                if (jobDef.World.Potion is { } potion)
                {
                    _world.Declare(potion);
                    _world.SetPotionItemId(potion.ActionId);
                }

                _world.SetGauge(jobDef.World.CreateGaugeModel().GetPayload());
            }

            _filteredRaidBuffs = _tape.PartyRaidBuffs
                .Where(w => w.SourceActorId != _substitution.Target.ActorId)
                .ToList();
            var supportWindows = _filteredRaidBuffs
                .Select(static w => new SimulatedSupportWindow(w.StartMs, w.EndMs))
                .ToArray();
            if (supportWindows.Length > 0)
                _world.DeclareParty(SimulatedPartySpec.Default with { SupportWindows = supportWindows, SupportFactor = 1.0f });

            _world.SetHeader(_timeline.TerritoryId, 1UL);
            _world.SetEncounter(_world.Encounter with
            {
                InCombat = true,
                InBossBattle = true,
                DutyState = DutyState.InProgress,
                IsHighEndDuty = true,
                TerritoryId = _timeline.TerritoryId,
                WeatherId = _timeline.InitialWeatherId,
            });

            _clock = new ReplayComputeClock();
            _simNowMs = BaseSimTimeMs;
            _hasActiveWaymarks = !_options.DisableWaymarks && _tape.Waymarks is { HasAnyActive: true };
            _waymarkSource = _options.DisableWaymarks ? "disabled" : (_hasActiveWaymarks ? _tape.WaymarkSource : "none");

            // 直接复用 AEAssist4.Mechanics 共享仿真原语（零复制）。
            _quantizer = new ClientPositionPacketQuantizer(_options.NetworkProfile);
            _quantizer.RecordClientSample(
                -Math.Max(500L, _options.NetworkProfile.UplinkLatencyMs + 100L),
                _startXZ,
                _startFacing,
                isMoving: false);
            _eventCapture = new ReplayCombatEventCapture();
            _eventCapture.Start();
            _world.AttachCombatEventCapture(_eventCapture);
            _world.SetFieldWaymarks(_hasActiveWaymarks ? BuildFieldWaymarkSnapshot(_tape.Waymarks) : default);
        }

        public TriEngineReplayReport Execute()
        {
            using var host = new MockDalamudHost(_world, _tempConfigDir);
            var services = new ServiceCollection();
            services.AddSingleton<IDalamudHost>(host);

            try
            {
                using var core = CoreEntry.Initialize(services, overrides =>
                {
                    overrides.AddSingleton(_world);
                    SimulatorEnvironment.Apply(overrides, _world);
                    overrides.AddSingleton<AEAssist4.Mechanics.IComputeClock>(_clock);
                    overrides.AddSingleton<IMemApiCombatEventCapture>(_eventCapture);
                    overrides.AddSingleton<ICombatHotkeyInput>(new TriReplayHotkeyInput());
                    // 隔离 Roslyn 副本脚本编译缓存至临时目录，避免污染只读 data/packs/_official/duties/，并透传主线程派发器与内容包运行时。
                    overrides.Replace(ServiceDescriptor.Singleton<EncounterHost>(sp => new EncounterHost(
                        sp.GetRequiredService<Configuration>(),
                        sp.GetRequiredService<PartyPositionResolver>(),
                        sp.GetService<AEAssist4.Framework.RuntimePathLayout>(),
                        sp.GetService<AEAssist4.Mechanics.IComputeClock>(),
                        scriptCacheDirectoryOverride: _tempScriptCacheDir,
                        frameworkDispatcher: sp.GetService<FrameworkDispatcher>(),
                        contentPackRuntime: sp.GetService<IContentPackRuntime>())));
                });
                BindHost();
                LoadRotation();
                LoadTimeline();
                PrepareBuffers();
                RunFrames(host);
                return BuildReport();
            }
            finally
            {
                _eventCapture.Stop();
            }
        }

        private void RunFrames(MockDalamudHost host)
        {
            for (long elapsedMs = 0L; elapsedMs <= _totalDurationMs; elapsedMs += _stepMs)
            {
                var frame = new Frame { ElapsedMs = elapsedMs };
                AdvanceWorld(ref frame);
                ReadEvents(ref frame);
                DeliverEvents();
                SampleSelf(ref frame);
                SampleParty(ref frame);
                SampleEnemies(ref frame);
                EvaluateEffects(ref frame);
                host.MockFramework.TriggerFrame();
                RecordHostFrame(ref frame);
                RecordActions(ref frame);
                ApplyMovement(ref frame);
                TrackUptime(ref frame);
                CaptureTrace(ref frame);
                if (_options.AdjudicationMode == AdjudicationMode.StrictWipeOnFatal && _adjudicator.HasFatalViolation)
                {
                    _wipedEarly = true;
                    _wipedAtMs = elapsedMs;
                    break;
                }
            }
        }

        private struct Frame
        {
            public long ElapsedMs;
            public bool Moved;
            public Vector2 GhostXZ;
            public float GhostFacing;
            public Vector2 ServerNowXZ;
            public bool PlayerHasMitigation;
            public bool PlayerKbImmune;
            public List<ReplayActorFramePose>? TraceActors;
            public int AllyAliveCount;
            public int SelfWorldSlot;
            public ReplayActorTrack? PrimaryBoss;
            public bool PrimaryBossTargetable;
            public Vector2? BossPosXZ;
            public float BossHitbox;
            public float NowSec;
            public float FrameRaidBuffMult;
            public bool UsedActionThisTick;
            public float? MoveTargetX;
            public float? MoveTargetZ;
        }
    }
}
