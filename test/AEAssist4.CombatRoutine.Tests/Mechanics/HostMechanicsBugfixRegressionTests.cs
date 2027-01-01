using System.Numerics;
using System.Text.Json;
using AEAssist4.Actions;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Tests.Framework;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;
using AEAssist4.Scripting;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 宿主机制避险、ActionDecision、TimelineInterpreter 与遥测系统性修复回归测试：
/// 覆盖 CoupledBand 立即生效与 ActionId 归因、不可选中机制实体遥测、30y 无 Omen 团伤过滤、
/// 击退依赖型辅助危险抑制与三花资源防护、失能态禁疾跑、通用分摊自动承伤与直线分摊读条抑制、
/// 忍者结印/天地人宿主 oGCD 防兔头护栏及时间轴确认槽位延迟挂载。
/// </summary>
[Collection(CombatLogCollection.Name)]
public sealed class HostMechanicsBugfixRegressionTests
{
    private const ulong PlayerId = 1001UL;
    private const ulong AllyId = 1002UL;
    private const ulong OtherAllyId = 1003UL;
    private const ulong BossId = 2001UL;

    private sealed class ZeroClock : AEAssist4.Mechanics.IComputeClock
    {
        public long ElapsedMicroseconds => 0L;
    }

    private sealed class FakeClock(long startMs) : IClock
    {
        private long _elapsedMs = startMs;
        public long ElapsedMs => _elapsedMs;
        public long ElapsedMicroseconds => _elapsedMs * 1_000L;
        public void Advance(long deltaMs) => _elapsedMs += deltaMs;
    }

    private sealed class MapGeometryData(params (uint Id, ActionGeometryInfo Info)[] entries) : IMemApiData
    {
        private readonly Dictionary<uint, ActionGeometryInfo> _map = entries.ToDictionary(e => e.Id, e => e.Info);
        public string? GetActionName(uint id) => null;
        public bool TryGetActionText(uint id, out string name, out string description, out string macro)
        {
            name = string.Empty;
            description = string.Empty;
            macro = string.Empty;
            return false;
        }
        public string? GetItemName(uint id) => null;
        public IReadOnlyList<PotionItemInfo> GetPotionItems() => [];
        public bool TryGetActionGeometry(uint id, out ActionGeometryInfo info) => _map.TryGetValue(id, out info);
    }

    private sealed class StubActionApi(
        Func<uint, bool>? isReady = null,
        Func<uint, float>? getCooldownMs = null) : IMemApiAction
    {
        public float AnimationLock => 0f;
        public uint? SkillSpeed => 420;
        public uint? SpellSpeed => 420;
        public uint? CriticalHit => 2000;
        public uint? DirectHit => 1500;
        public uint? Determination => 1500;
        public bool IsUnlocked(uint spellId) => true;
        public bool IsReady(uint spellId) => isReady?.Invoke(spellId) ?? true;
        public bool AreUseConditionsMet(uint spellId, bool targetSelf = false) => true;
        public bool IsLevelEnough(uint spellId) => true;
        public bool IsActionOffCooldown(uint spellId) => IsReady(spellId);
        public bool IsResourceSufficient(uint spellId) => true;
        public float GetGCDDurationMs() => 2500f;
        public float GetRemainingGCDMs() => 0f;
        public float GetCooldownMs(uint spellId) => getCooldownMs?.Invoke(spellId) ?? 0f;
        public float GetNextChargeMs(uint spellId) => 0f;
        public TimeSpan GetRecastTime(uint spellId) => TimeSpan.FromSeconds(120);
        public uint CurrentCharges(uint spellId) => IsReady(spellId) ? 1u : 0u;
        public int MaxCharges(uint spellId) => 1;
        public uint CheckActionChange(uint spellId) => spellId;
        public ActionRangeCheck CheckActionRange(uint spellId, ResolvedActionTarget frozenTarget) => ActionRangeCheck.Ok;
        public float GetActionRange(uint spellId) => 0f;
        public ushort? RecastGroup(uint spellId) => 57;
        public uint CurrentCastingActionId() => 0;
        public long GetCastTimeMs(uint spellId) => 0;
        public ItemStateRead ReadItemState(uint itemId) => new(true, true, 0f, 0f);
        public ActionSequenceRead ReadActionSequence() => new(true, false, 0, 0);
        public ActionUseResult TryUseAction(uint actionId, NativeActionKind actionKind, ResolvedActionTarget target)
            => new(true, ActionUseFailureKind.None, null);
    }

    private sealed class RecordingCombatRoutineService : ICombatRoutineService
    {
        public List<SprintScheduleRequest> SubmittedSprints { get; } = [];
        public SprintScheduleRequest? CurrentPending { get; private set; }
        public bool IsEnabled { get; set; } = true;
        public bool IsPaused { get; set; }
        public bool IsStopped { get; set; }
        public bool IsAutoMitigationEnabled { get; set; }
        public bool IsAutoPotionEnabled { get; set; }
        public bool IsBurstEnabled { get; set; }
        public bool IsAoeEnabled { get; set; }
        public bool IsAutoInterruptEnabled { get; set; }
        public bool IsProactiveAttackEnabled { get; set; }
        public CombatDutyMode DutyMode { get; set; }
        public CombatRoutineSnapshot Snapshot => throw new NotSupportedException();
        public ActionExecutionResult RequestSprint(string source = "ui-sprint") => new(true, ErrorCode.None, null);
        public bool InvokeNamedCommand(string name, string? invokerKey = null) => false;
        public ActionExecutionResult RequestSprintScheduled(in SprintScheduleRequest request)
        {
            SubmittedSprints.Add(request);
            CurrentPending = request;
            return new(true, ErrorCode.None, null);
        }
        public bool CancelScheduledSprint(string? source = null)
        {
            CurrentPending = null;
            return true;
        }
        public SprintScheduleRequest? PendingScheduledSprint => CurrentPending;
        public bool TryExecutePausedSprintDirect(in SprintScheduleRequest request, bool actionsSuppressed, bool imminentSpecialBlocksAction) => false;
    }

    private sealed class ChainTestModule : EncounterModule
    {
        public ChainTestModule() : base(ArenaBoundsSpec.Rect(Vector2.Zero, 20f, 20f))
        {
            ActivatePersistentComponent(new TetherComponent(
                this,
                tetherId: 9u,
                TetherMechanicKind.Chains,
                distanceYalms: 20f,
                durationSec: 15f,
                actionId: 4148u,
                relativeBreakDeltaYalms: 13f));
        }

        protected override EncounterStateMachine BuildStateMachine()
        {
            var b = new EncounterStateMachineBuilder();
            b.Phase("P1", p => p.Timeout(1u, 999f, "idle"));
            return b.Build();
        }
    }

    // ─── Task 2: CoupledBand immediate StartSec + ActionId attribution ───

    [Fact]
    public void SubmitCoupledBand_PairDistanceBandAndContinuous_UsesImmediateStartSecAndAttributesActionId()
    {
        var sink = new EncounterMechanicSink();
        const float nowSec = 100.0f;
        sink.BeginFrame(nowSec);

        // 1. PairDistanceBand（如 T1066 圣锁 4148）立即自 nowSec 生效并保留 ActionId 归因，避免并发短读条紧急投影跳过锁链。
        sink.SubmitCoupledBand(new CoupledBandSpec
        {
            RuleId = 8593u,
            Kind = CoupledBandKind.PairDistanceBand,
            PartnerEntityId = AllyId,
            AnchorXZ = new Vector2(-5f, 10f),
            MinDistanceYalms = 25f,
            StartSec = nowSec,
            EndSec = nowSec + 15.0f,
            Weight = 8f,
            ActionId = 4148u
        });

        // 2. 非持续 AllyCrystalMinkowski 仍保留结算前 0.35s 快照延迟。
        sink.SubmitCoupledBand(new CoupledBandSpec
        {
            RuleId = 8594u,
            Kind = CoupledBandKind.AllyCrystalMinkowski,
            PartnerEntityId = OtherAllyId,
            AnchorXZ = new Vector2(5f, 5f),
            ExclusionRadiusYalms = 4f,
            StartSec = nowSec,
            EndSec = nowSec + 10.0f,
            Weight = 4f
        });

        Assert.Equal(2, sink.Hazards.Length);
        Assert.Equal(nowSec, sink.Hazards[0].StartSec, precision: 3);
        Assert.Equal(nowSec + 15.0f, sink.Hazards[0].EndSec, precision: 3);
        Assert.Equal(4148u, sink.HazardMeta[0].ActionId);

        Assert.Equal(nowSec + 9.65f, sink.Hazards[1].StartSec, precision: 3);
        Assert.Equal(0u, sink.HazardMeta[1].ActionId);
    }

    [Fact]
    public void TetherComponent_Chains_ForwardsActionIdAndContinuousFlagToSink()
    {
        var module = new ChainTestModule();
        var tracker = new EncounterWorldTracker();
        var sink = new EncounterMechanicSink();
        var playerPos = new Vector3(13.78f, 0f, -6.31f);
        var allyPos = new Vector3(-5.20f, 0f, 10.97f);
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(100_000L, 1066u, 1UL),
            Player = MakePlayer(JobId.BlackMage, JobRole.MagicDps, playerPos),
            Entities = new[] { MakeAllyEntity(AllyId, allyPos) },
            Party = new[]
            {
                MakePartyMember(0, PlayerId, playerPos, JobId.BlackMage, JobRole.MagicDps),
                MakePartyMember(1, AllyId, allyPos, JobId.WhiteMage, JobRole.Healer)
            },
            Events = new CombatEventBatch(99_984L, 100_000L, new EventLoss(EventLossKind.Complete, null),
                new[] { new CombatEvent(CombatEventKind.Tether, PlayerId, 9u, 100_000L, 1, 1, TargetObjectId: AllyId) })
        };

        var world = tracker.ProcessFrame(in frame, module);
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);

        Assert.Single(sink.Hazards.ToArray());
        Assert.Equal(world.NowSec, sink.Hazards[0].StartSec, precision: 3);
        Assert.Equal(4148u, sink.HazardMeta[0].ActionId);
    }

    // ─── Task 3: Telemetry frame.actors untargetable mechanic BattleNpc ───

    [Fact]
    public void FrameActorsTelemetry_LogsNearbyUntargetableBattleNpcMechanicEntitiesWithMetadataAndCapsOutOfRange()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "ae4-telemetry-mech-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        CombatLog.ClearCurrent();
        try
        {
            var clock = new FakeClock(5_000L);
            using var session = new CombatLogSession(tempDir, "1.0.0-test", clock);
            CombatLog.SetCurrent(session);

            var world = new SimulatedCombatWorld();
            world.SetPlayer(SimulatedPlayer.Default with
            {
                Job = JobId.BlackMage,
                Role = JobRole.MagicDps,
                Level = 100,
                PositionYalms = new Vector3(0f, 0f, 4f),
                CurrentHp = 90_000,
                MaxHp = 100_000
            });
            Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));

            const ulong marchingKnightId = 9001UL;
            const ulong farKnightId = 9002UL;
            const ulong deadHelperId = 9003UL;

            var marchingKnight = new EntitySnapshot(
                marchingKnightId, 4183u, CombatEntityCategory.Friendly, new Vector3(5f, 0f, 7f), 1.5f, 1.57f,
                null, false, null, null, false, false, false, false, 100, 100, 0, 0, null)
            {
                ObjectKind = EntityObjectKind.BattleNpc,
                BattleNpcNameId = 3851u,
                RenderFlags = 0
            };
            var farKnight = new EntitySnapshot(
                farKnightId, 4184u, CombatEntityCategory.Friendly, new Vector3(120f, 0f, 120f), 1.5f, 0f,
                null, false, null, null, false, false, false, false, 100, 100, 0, 0, null)
            {
                ObjectKind = EntityObjectKind.BattleNpc,
                BattleNpcNameId = 3852u,
                RenderFlags = 0
            };
            var deadHelper = new EntitySnapshot(
                deadHelperId, 4185u, CombatEntityCategory.Friendly, new Vector3(3f, 0f, 3f), 1.5f, 0f,
                null, false, null, null, false, false, true, false, 0, 100, 0, 0, null)
            {
                ObjectKind = EntityObjectKind.BattleNpc,
                BattleNpcNameId = 3853u,
                RenderFlags = 0
            };

            world.SetEntities([new(player, "LocalHero"), new(marchingKnight, "DawnKnight"), new(farKnight, "FarKnight"), new(deadHelper, "DeadKnight")]);
            world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with
            {
                TerritoryId = 1066u,
                InCombat = true,
                CombatElapsedMs = 0,
                IsPvp = false,
                DutyState = DutyState.InProgress
            });

            var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
            var auras = CombatRoutineServiceStubs.Aura();
            using var service = CombatRoutineTestHost.Create(
                world,
                auras,
                CombatRoutineServiceStubs.Client(),
                world,
                config,
                CombatRoutineServiceStubs.PluginInterface(),
                new EncounterTimelineLoader(),
                null,
                new WorldProbe(config, world, auras));

            var dispatcher = DispatchProxyStub.Create<IBindingDispatcher>((_, _) => null);
            var hotkeys = new CombatRoutineHotkeys(
                new RotationUiService(),
                dispatcher,
                DispatchProxyStub.Create<ICombatHotkeyInput>((method, _) => DispatchProxyStub.Default(method.ReturnType)),
                new HotkeyCapture());
            var timeline = new TimelineInterpreter();

            world.Advance(100);
            clock.Advance(100);
            service.ProcessFrame(hotkeys, timeline, dispatcher);
            var activePath = session.ActiveFilePath!;

            world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null });
            world.Advance(100);
            clock.Advance(100);
            service.ProcessFrame(hotkeys, timeline, dispatcher);

            var actorRecords = File.ReadAllLines(activePath)
                .Select(l => JsonDocument.Parse(l).RootElement)
                .Where(r => r.GetProperty("ev").GetString() == "frame.actors")
                .ToArray();

            Assert.NotEmpty(actorRecords);
            var actors = actorRecords[0].GetProperty("d").GetProperty("actors").EnumerateArray().ToArray();

            var knightJson = Assert.Single(actors, a => a.GetProperty("id").GetUInt64() == marchingKnightId);
            Assert.Equal("mechanic", knightJson.GetProperty("kind").GetString());
            Assert.Equal(4183u, knightJson.GetProperty("dataId").GetUInt32());
            Assert.Equal(3851u, knightJson.GetProperty("bnpcNameId").GetUInt32());
            Assert.Equal(0L, knightJson.GetProperty("rf").GetInt64());

            Assert.DoesNotContain(actors, a => a.GetProperty("id").GetUInt64() == farKnightId);
            Assert.DoesNotContain(actors, a => a.GetProperty("id").GetUInt64() == deadHelperId);
        }
        finally
        {
            CombatLog.ClearCurrent();
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    // ─── Task 4: Unmarked CastType=5 EffectRange=30 raidwide (T1066 trash 4162) ───

    [Fact]
    public void AutoHazardSensor_SuppressesUnmarkedCastType5Radius30Raidwide4162()
    {
        const uint aidDarkNebula4162 = 4162u;
        const uint aidSmallUnmarked = 61001u;
        var data = new MapGeometryData(
            (aidDarkNebula4162, new ActionGeometryInfo(CastType: 5, EffectRange: 30, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 0)),
            (aidSmallUnmarked, new ActionGeometryInfo(CastType: 5, EffectRange: 20, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 0)));

        var sensor = new AutoHazardSensor(data);
        var hazards = new HazardPrimitive[8];
        var meta = new HazardMetadata[8];
        var playerPos = new Vector3(100f, 0f, 110f);

        var f4162 = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, 1066u, 1UL),
            Player = MakePlayer(JobId.BlackMage, JobRole.MagicDps, playerPos),
            Entities = new[] { MakeCastingBoss(new Vector3(100f, 0f, 100f), aidDarkNebula4162, hitboxRadius: 2f) }
        };
        Assert.Equal(0, sensor.SenseHazards(in f4162, hazards, meta, nowSec: 10.0f));

        sensor.ResetTransientEvents();
        var fSmall = f4162 with
        {
            Header = new CombatFrameHeader(11_000L, 1066u, 1UL),
            Entities = new[] { MakeCastingBoss(new Vector3(100f, 0f, 100f), aidSmallUnmarked, hitboxRadius: 2f) }
        };
        Assert.Equal(1, sensor.SenseHazards(in fSmall, hazards, meta, nowSec: 11.0f));
        Assert.Equal(22f, hazards[0].Param1, precision: 3);
    }

    // ─── Task 5: KnockbackDependent suppression, Sprint/Mobility dedup, Terror Sprint gate, Anti-KB skip ───

    [Fact]
    public void KnockbackDependentHelperHazardAndGoal_SuppressedUnderPlanAOnFrame0AndRestoredOnFallback()
    {
        const uint territoryId = 9949u;
        const uint kbCastId = 57001u;
        var tempDir = Path.Combine(Path.GetTempPath(), "ae4-kbdep-" + Guid.NewGuid().ToString("N"));
        var scriptDir = Path.Combine(tempDir, "duties", "kbdep_test", "scripts");
        Directory.CreateDirectory(scriptDir);
        try
        {
            WriteKbDependentScript(tempDir, scriptDir, territoryId, kbCastId);

            var antiKbReady = true;
            var actions = new StubActionApi(_ => antiKbReady, _ => antiKbReady ? 0f : 60_000f);
            var config = new Configuration();
            config.CombatRoutine.AutoAntiKnockback = true;
            config.Mechanics.Enabled = true;
            config.Mechanics.ControlMovement = true;
            config.Mechanics.AutoApproachTargetInCombat = false;
            config.Mechanics.AsyncSolverEnabled = false;
            config.Mechanics.CustomDutiesDirectory = tempDir;

            var clock = new ZeroClock();
            using var host = new EncounterHost(config, computeClock: clock);
            Assert.True(host.PrewarmTerritoryForReplay(territoryId, TimeSpan.FromSeconds(30)));
            var channel = new MechanicsWorldHintsChannel();
            using var dispatcher = new MechanicsSolveDispatcher(config, clock);
            using var coord = new MechanicsCoordinator(
                config,
                host,
                new AutoHazardSensor(new MapGeometryData()),
                dispatcher,
                channel,
                new MechanicsUnplannedHitTracker(),
                actions: actions);

            var sprintService = new RecordingCombatRoutineService();
            coord.SetCombatRoutineServiceForTest(sprintService);

            // Frame 0 (t=10.0s, KB at t=17.0s, rem=7.0s > 1.2s): Plan A wins immediately on frame 0!
            // Both KnockbackDependent helper rect AND KnockbackDependent goal MUST be suppressed, and Sprint must NOT fire.
            var f0 = MakeKbCastFrame(10_000L, territoryId, kbCastId, castRemMs: 7_000L, playerPos: new Vector3(0f, 0f, 12f), emitCastStarted: true);
            coord.OnCombatFrame(in f0, isCombatPaused: false, isCombatStopped: false);

            Assert.Equal(AntiKnockbackPlanMode.PlanAUseAntiKnockback, coord.LastAntiKnockbackPlan);
            Assert.Equal(0, coord.ObjectiveBuilder.ResolvedHazards.Length);
            Assert.False(coord.LastTakeoverActive);
            Assert.Null(coord.LastSprintRequest);

            // Frame 1 (t=16.0s, rem=1.0s <= 1.2s, no immunity buff): Plan A falls back -> KnockbackDependent rect & goal restored!
            var fFallback = MakeKbCastFrame(16_000L, territoryId, kbCastId, castRemMs: 1_000L, playerPos: new Vector3(0f, 0f, 12f), emitCastStarted: false);
            coord.OnCombatFrame(in fFallback, isCombatPaused: false, isCombatStopped: false);

            Assert.Equal(AntiKnockbackPlanMode.PlanBFallbackPrePosition, coord.LastAntiKnockbackPlan);
            Assert.True(coord.ObjectiveBuilder.ResolvedHazards.Length >= 2);
            Assert.True(coord.LastTakeoverActive);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void SprintReservationSystem_SuppressesSprintWhenMobilityPlannedOrPlayerIncapacitated_AllowsDuringHolyChain769()
    {
        var baseFrame = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, 374u, 1UL),
            Player = MakePlayer(JobId.Pictomancer, JobRole.MagicDps, new Vector3(0f, 0f, 0f))
        };
        var survivalResult = new SolverResult
        {
            NeedsMove = true,
            PlanNeedsMove = true,
            WantSprint = true,
            UrgencyTier = GuideUrgencyTier.SprintRequired,
            SlackToDeadlineSec = 0.15f,
            EarliestThreatSec = 12.0f,
            TimeUntilMandatoryMoveSec = 0.15f,
            RequiredMoveDistanceYalms = 14.0f
        };
        var goal = GoalSpec.None();
        var routine = new RecordingCombatRoutineService();
        SprintSessionState state = default;

        // 1. 玩家被恐怖（Status 66，T374 拉姆）控场时，即使生存急迫也绝不提交 mechanics.sprint。
        var terrifiedFrame = baseFrame with
        {
            Statuses = new[] { new StatusSnapshot(PlayerId, 66u, BossId, RemainingMs: 4_000L, Stacks: null) }
        };
        SprintReservationSystem.Update(
            ref state, in terrifiedFrame, in survivalResult, in goal, false, false, false,
            ReadOnlySpan<TrajectorySegment>.Empty, 10.0f, 10_000L, true, true, false,
            autoSprintEnabled: true, sprintAllowed: true, takeoverActive: true,
            isDelayingMobility: false, isMobilityReEngageOnly: false, isCombatRangeApproach: false,
            isSoftChoreographyDrift: false, hasTimelineOrStrategySprintReserve: false,
            Vector2.Zero, routine);
        Assert.Null(state.LastRequest);
        Assert.Empty(routine.SubmittedSprints);

        // 2. 玩家携带圣锁（Status 769，T1066 火焰链）并非失能控场，仍允许提交疾跑扯断锁链。
        var chainedFrame = baseFrame with
        {
            Statuses = new[] { new StatusSnapshot(PlayerId, 769u, BossId, RemainingMs: 14_000L, Stacks: null) }
        };
        SprintReservationSystem.Update(
            ref state, in chainedFrame, in survivalResult, in goal, false, false, false,
            ReadOnlySpan<TrajectorySegment>.Empty, 10.1f, 10_100L, true, true, false,
            autoSprintEnabled: true, sprintAllowed: true, takeoverActive: true,
            isDelayingMobility: false, isMobilityReEngageOnly: false, isCombatRangeApproach: false,
            isSoftChoreographyDrift: false, hasTimelineOrStrategySprintReserve: false,
            Vector2.Zero, routine);
        Assert.NotNull(state.LastRequest);
        Assert.Equal(SprintSchedulePriority.MandatoryHard, state.LastRequest!.Value.Priority);

        // 3. 同一段移动已由离散位移计划（PlannedMobility.HasAction）接管时，抑制 MandatoryHard 疾跑防双花。
        var withMobilityResult = survivalResult with
        {
            PlannedMobility = new PlannedMobilityAction
            {
                HasAction = true,
                ActionId = 34684u,
                EdgeKind = PlannedMobilityEdgeKind.Evade,
                LandingPosXZ = new Vector2(14f, 0f),
                ExecuteAtSec = 10.2f,
                IsSurvivalMandatory = true
            }
        };
        SprintReservationSystem.Update(
            ref state, in baseFrame, in withMobilityResult, in goal, false, false, false,
            ReadOnlySpan<TrajectorySegment>.Empty, 10.2f, 10_200L, true, true, false,
            autoSprintEnabled: true, sprintAllowed: true, takeoverActive: true,
            isDelayingMobility: false, isMobilityReEngageOnly: false, isCombatRangeApproach: false,
            isSoftChoreographyDrift: false, hasTimelineOrStrategySprintReserve: false,
            Vector2.Zero, routine);
        Assert.Null(state.LastRequest);

        // 4. 延迟位移等待期（isDelayingMobility）同样抑制 MandatoryHard 疾跑。
        SprintReservationSystem.Update(
            ref state, in baseFrame, in survivalResult, in goal, false, false, false,
            ReadOnlySpan<TrajectorySegment>.Empty, 10.3f, 10_300L, true, true, false,
            autoSprintEnabled: true, sprintAllowed: true, takeoverActive: true,
            isDelayingMobility: true, isMobilityReEngageOnly: false, isCombatRangeApproach: false,
            isSoftChoreographyDrift: false, hasTimelineOrStrategySprintReserve: false,
            Vector2.Zero, routine);
        Assert.Null(state.LastRequest);
    }

    [Fact]
    public void SelectAntiKnockback_SkipsWhenPlanBFallbackAlreadySafelyPositioned()
    {
        var settings = new CombatRoutineSettings { AutoAntiKnockback = true };
        var decision = new FrameworkActionDecision(settings, new StubActionApi());
        var baseFrame = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, 1172u, 1UL),
            Encounter = new EncounterSnapshot { TerritoryId = 1172u, DutyState = DutyState.InProgress, InCombat = true, IsPvp = false },
            Player = MakePlayer(JobId.Pictomancer, JobRole.MagicDps, Vector3.Zero)
        };

        // PlanBFallbackPrePosition 且 IsPositionSafe == true（已通过疾跑/位移站入击退安全区）-> 跳过防击退，不浪费 120s 冷却。
        var alreadySafeFrame = baseFrame with
        {
            WorldHints = new WorldHints
            {
                IsAvailable = true,
                AntiKnockbackPlan = AntiKnockbackPlanMode.PlanBFallbackPrePosition,
                IsPositionSafe = true
            }
        };
        Assert.Null(decision.Select(in alreadySafeFrame, canUseOgcd: true, out _, knockbackAtMs: 11_000L));

        // 若仍处于危险区（IsPositionSafe == false），仍允许紧急交出防击退兜底。
        var stillUnsafeFrame = baseFrame with
        {
            WorldHints = new WorldHints
            {
                IsAvailable = true,
                AntiKnockbackPlan = AntiKnockbackPlanMode.PlanBFallbackPrePosition,
                IsPositionSafe = false
            }
        };
        var choice = decision.Select(in stillUnsafeFrame, canUseOgcd: true, out _, knockbackAtMs: 11_000L);
        Assert.NotNull(choice);
        Assert.Equal(FrameworkActionDecision.SurecastId, choice!.Value.ActionId);
    }

    [Fact]
    public void SelectAntiKnockback_TriggersAt3600msLead_AndPrioritizesOverHardSprint()
    {
        var settings = new CombatRoutineSettings { IsEnabled = true, AutoAntiKnockback = true };
        var actionsStub = new StubActionApi();
        var decision = new FrameworkActionDecision(settings, actionsStub);
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, 1304u, 1UL),
            Encounter = new EncounterSnapshot { TerritoryId = 1304u, DutyState = DutyState.InProgress, InCombat = true, IsPvp = false },
            Player = MakePlayer(JobId.Summoner, JobRole.MagicDps, new Vector3(-192.9f, 0f, 163.4f)),
            Entities = new[] { MakeAllyEntity(PlayerId, new Vector3(-192.9f, 0f, 163.4f)) }
        };

        // 1. 距击退 3600ms 时已进入 4200ms 触发窗（覆盖 1.5s 短 GCD 职业）；4500ms 尚不触发。
        var early = decision.Select(in frame, canUseOgcd: true, out _, knockbackAtMs: 13_600L);
        Assert.NotNull(early);
        Assert.Equal(FrameworkActionDecision.SurecastId, early!.Value.ActionId);
        Assert.Null(decision.Select(in frame, canUseOgcd: true, out _, knockbackAtMs: 14_500L));

        // 2. 同时存在 HardSprint 与可防击退窗口时，防击退（7559 沉稳咏唱）必须抢在 HardSprint 之前提交。
        var host = new SimpleRecordingActionHost();
        var scheduler = new CombatScheduler(settings, aoeActions: null, diagnosticsEnabled: true, frameworkActionDecision: decision, actions: actionsStub);
        Assert.True(scheduler.RequestSprintScheduled(new SprintScheduleRequest(
            EarliestMs: 10_000L,
            PonrMs: 10_100L,
            DeadlineMs: 12_000L,
            Priority: SprintSchedulePriority.MandatoryHard,
            Source: "mechanics.sprint")).Succeeded);
        var hostState = new ExecutionHostState(
            NowMs: 10_000L,
            ActorId: PlayerId,
            GcdRemainingMs: 1_500f,
            GcdDurationMs: 2_500f,
            AnimationLockMs: 0f,
            IsCasting: false,
            GcdCycle: 1)
        {
            KnockbackAtMs = 11_200L
        };
        scheduler.ExecuteFrame(in frame, hostState, host, rotation: null, enabled: true, paused: false);
        Assert.Single(host.SubmittedActionIds);
        Assert.Equal(FrameworkActionDecision.SurecastId, host.SubmittedActionIds[0]);
    }

    private sealed class SimpleRecordingActionHost : IActionExecutionHost
    {
        public List<uint> SubmittedActionIds { get; } = [];

        public FrozenSubmission Freeze(ActionIntent intent, CombatFrame frame)
        {
            var id = intent.ActionKey.Value switch
            {
                "host.action.surecast" => FrameworkActionDecision.SurecastId,
                "host.action.arms-length" => FrameworkActionDecision.ArmsLengthId,
                _ => CombatRoutineService.TryParseHostUtilityActionId(intent.ActionKey, out var utilId) ? utilId : 1u
            };
            return new FrozenSubmission(ErrorCode.None, id, ResolvedActionTarget.ForObjectId(frame.Player.ObjectId));
        }

        public ErrorCode ValidateLive(ActionIntent intent, uint actualId, ResolvedActionTarget target)
            => ErrorCode.None;

        public bool Request(ActionIntent intent, uint actualId, ResolvedActionTarget target)
        {
            SubmittedActionIds.Add(actualId);
            return true;
        }
    }

    [Fact]
    public void EncounterWorldView_HasKnockbackImmunityOrPlanned_RespectsPlanAAndEntityOwnership()
    {
        var tracker = new EncounterWorldTracker();
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, 1172u, 1UL),
            Player = MakePlayer(JobId.Pictomancer, JobRole.MagicDps, Vector3.Zero),
            Entities = new[] { MakeAllyEntity(AllyId, new Vector3(5f, 0f, 0f)) }
        };

        var worldPlanned = tracker.ProcessFrame(in frame, activeModule: null, isAntiKnockbackPlanned: true);
        Assert.True(worldPlanned.IsAntiKnockbackPlanned);
        Assert.True(worldPlanned.HasKnockbackImmunityOrPlanned(PlayerId));
        Assert.False(worldPlanned.HasKnockbackImmunityOrPlanned(AllyId));

        var worldUnplanned = tracker.ProcessFrame(in frame, activeModule: null, isAntiKnockbackPlanned: false);
        Assert.False(worldUnplanned.IsAntiKnockbackPlanned);
        Assert.False(worldUnplanned.HasKnockbackImmunityOrPlanned(PlayerId));
    }

    // ─── Task 6: Systemic stack marker avoidance & line stack CastType 8 suppression ───

    [Theory]
    [InlineData(100u)]
    [InlineData(316u)]
    [InlineData(317u)]
    [InlineData(525u)]
    [InlineData(542u)]
    [InlineData(543u)]
    [InlineData(545u)]
    [InlineData(568u)]
    [InlineData(590u)]
    [InlineData(608u)]
    [InlineData(659u)]
    public void AutoHazardSensor_ExpandedKnownPartyStackMarkers_SuppressDodgeAndEmitStackOnAllyGoal(uint stackIconId)
    {
        var sensor = new AutoHazardSensor(new MapGeometryData());
        var playerPos = new Vector3(100f, 0f, 110f);
        var allyPos = new Vector3(108f, 0f, 104f);
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, 799u, 1UL),
            Player = MakePlayer(JobId.Pictomancer, JobRole.MagicDps, playerPos),
            Entities = new[] { MakeAllyEntity(AllyId, allyPos) },
            Party = new[]
            {
                MakePartyMember(0, PlayerId, playerPos, JobId.Pictomancer, JobRole.MagicDps),
                MakePartyMember(1, AllyId, allyPos, JobId.WhiteMage, JobRole.Healer)
            },
            Events = new CombatEventBatch(9_984L, 10_000L, new EventLoss(EventLossKind.Complete, null),
                new[] { new CombatEvent(CombatEventKind.Headmarker, BossId, stackIconId, 10_000L, 1, 1, TargetObjectId: AllyId) })
        };

        var hazards = new HazardPrimitive[8];
        var meta = new HazardMetadata[8];
        Assert.Equal(0, sensor.SenseHazards(in frame, hazards, meta, nowSec: 10.0f));

        Assert.True(sensor.TryBuildAutoStackGoal(in frame, nowSec: 10.0f, out var goal));
        Assert.Equal(GoalHintKind.StackOnAlly, goal.Kind);
        Assert.Equal(AllyId, goal.TargetEntityId);
        Assert.Equal(new Vector2(allyPos.X, allyPos.Z), goal.TargetXZ);
        Assert.False(goal.IsMandatory);
    }

    [Fact]
    public void AutoHazardSensor_SuppressesLineStackCastType8OnLineStackCarrier_AndCircleStackWithOmenOnCircleCarrier()
    {
        const uint aidLineStack = 63001u;
        const uint aidCircleStackWithOmen = 63002u;
        var data = new MapGeometryData(
            (aidLineStack, new ActionGeometryInfo(CastType: 8, EffectRange: 0, XAxisModifier: 6, Range: 40, TargetArea: false, OmenId: 2, HasOmenPath: true)),
            (aidCircleStackWithOmen, new ActionGeometryInfo(CastType: 2, EffectRange: 6, XAxisModifier: 0, Range: 40, TargetArea: false, OmenId: 1, HasOmenPath: true)));

        var sensor = new AutoHazardSensor(data);
        var playerPos = new Vector3(100f, 0f, 110f);
        var allyPos = new Vector3(106f, 0f, 104f);
        var otherPos = new Vector3(94f, 0f, 104f);
        var party = new[]
        {
            MakePartyMember(0, PlayerId, playerPos, JobId.Pictomancer, JobRole.MagicDps),
            MakePartyMember(1, AllyId, allyPos, JobId.Warrior, JobRole.Tank),
            MakePartyMember(2, OtherAllyId, otherPos, JobId.WhiteMage, JobRole.Healer)
        };
        var hazards = new HazardPrimitive[8];
        var meta = new HazardMetadata[8];

        // 1. 直线分摊头标 527 挂在 AllyId 上 -> Boss 对 AllyId 读条 CastType=8 直线分摊必须被抑制。
        var fLineHm = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, 1200u, 1UL),
            Player = MakePlayer(JobId.Pictomancer, JobRole.MagicDps, playerPos),
            Party = party,
            Entities = new[] { MakeAllyEntity(AllyId, allyPos), MakeAllyEntity(OtherAllyId, otherPos) },
            Events = new CombatEventBatch(9_984L, 10_000L, new EventLoss(EventLossKind.Complete, null),
                new[] { new CombatEvent(CombatEventKind.Headmarker, BossId, 527u, 10_000L, 1, 1, TargetObjectId: AllyId) })
        };
        Assert.Equal(0, sensor.SenseHazards(in fLineHm, hazards, meta, nowSec: 10.0f));

        var fLineCastOnCarrier = fLineHm with
        {
            Header = new CombatFrameHeader(10_500L, 1200u, 1UL),
            Entities = new[]
            {
                MakeCastingBoss(new Vector3(100f, 0f, 100f), aidLineStack, castTargetId: AllyId),
                MakeAllyEntity(AllyId, allyPos),
                MakeAllyEntity(OtherAllyId, otherPos)
            },
            Events = new CombatEventBatch(10_484L, 10_500L, new EventLoss(EventLossKind.Complete, null), Array.Empty<CombatEvent>())
        };
        Assert.Equal(0, sensor.SenseHazards(in fLineCastOnCarrier, hazards, meta, nowSec: 10.5f));

        // 2. 同一 CastType=8 直线冲锋瞄准未携带直线分摊头标的 OtherAllyId 时仍正常发射。
        var fLineCastOnUnmarked = fLineCastOnCarrier with
        {
            Header = new CombatFrameHeader(10_800L, 1200u, 1UL),
            Entities = new[]
            {
                MakeCastingBoss(new Vector3(100f, 0f, 100f), aidLineStack, castTargetId: OtherAllyId),
                MakeAllyEntity(AllyId, allyPos),
                MakeAllyEntity(OtherAllyId, otherPos)
            }
        };
        Assert.Equal(1, sensor.SenseHazards(in fLineCastOnUnmarked, hazards, meta, nowSec: 10.8f));
        Assert.Equal(HazardKind.Rect, hazards[0].Kind);

        // 3. 圆形分摊头标 100 挂在 OtherAllyId 上 -> 即使分摊读条带 OmenId!=0，CastType=2 也被抑制。
        var fCircleHm = fLineHm with
        {
            Header = new CombatFrameHeader(11_000L, 1200u, 1UL),
            Events = new CombatEventBatch(10_984L, 11_000L, new EventLoss(EventLossKind.Complete, null),
                new[] { new CombatEvent(CombatEventKind.Headmarker, BossId, 100u, 11_000L, 1, 2, TargetObjectId: OtherAllyId) })
        };
        Assert.Equal(0, sensor.SenseHazards(in fCircleHm, hazards, meta, nowSec: 11.0f));

        var fCircleCastOnCarrier = fLineCastOnUnmarked with
        {
            Header = new CombatFrameHeader(11_500L, 1200u, 1UL),
            Entities = new[]
            {
                MakeCastingBoss(new Vector3(100f, 0f, 100f), aidCircleStackWithOmen, castTargetId: OtherAllyId),
                MakeAllyEntity(AllyId, allyPos),
                MakeAllyEntity(OtherAllyId, otherPos)
            }
        };
        Assert.Equal(0, sensor.SenseHazards(in fCircleCastOnCarrier, hazards, meta, nowSec: 11.5f));
    }

    // ─── Task 7: NIN Mudra (496) / TCJ (1186) host oGCD hijack guard ───

    [Theory]
    [InlineData(496u)]
    [InlineData(1186u)]
    public void FrameworkActionDecision_SuppressesHostOgcdsDuringNinjaMudraAndTenChiJin(uint ninStatusId)
    {
        var settings = new CombatRoutineSettings
        {
            BloodbathHpThresholdPercent = 80,
            SecondWindHpThresholdPercent = 80,
            AutoAntiKnockback = true,
            AutoTrueNorth = true
        };
        var decision = new FrameworkActionDecision(settings, new StubActionApi());
        var boss = new EntitySnapshot(
            BossId, 1u, CombatEntityCategory.Hostile, new Vector3(0f, 0f, 0f), 1.5f, 0f,
            null, false, null, null, true, true, false, true, 100_000u, 100_000u, 0u, 0u, PlayerId)
        {
            IsBoss = true,
            ObjectKind = EntityObjectKind.BattleNpc
        };
        var baseFrame = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, 1063u, 1UL),
            Encounter = new EncounterSnapshot { TerritoryId = 1063u, DutyState = DutyState.InProgress, InCombat = true, IsPvp = false },
            Player = new PlayerSnapshot(
                PlayerId, JobId.Ninja, 100, new Vector3(0f, 0f, 2.5f), 0f,
                30_000u, 100_000u, 10_000u, 10_000u,
                InCombat: true, IsDead: false)
            {
                Role = JobRole.MeleeDps
            },
            CurrentTarget = new CurrentTargetSnapshot(BossId),
            Entities = new[] { boss },
            ExecutionWindow = default(ExecutionWindow) with
            {
                GcdCycle = 1,
                GcdDurationMs = 2_500L,
                GcdRemainingMs = 1_000L,
                GcdQueueOpenMs = 500L,
                AnimationLockRemainingMs = 0L,
                EstimatedLatencyMs = 50L,
                SafetyMarginMs = 50L,
                WeaveLockBudgetMs = 600L,
                WeavesThatFit = 2,
                AllowedWeaves = 2,
                RemainingWeaveCapacity = 2,
                CanSubmitGcd = false,
                CanSubmitOgcd = true
            }
        };

        var duringMudra = baseFrame with
        {
            Statuses = new[] { new StatusSnapshot(PlayerId, ninStatusId, PlayerId, RemainingMs: 4_000L, Stacks: null) }
        };

        Assert.Null(decision.Select(in duringMudra, canUseOgcd: true, out _, knockbackAtMs: 12_000L));
        Assert.Null(decision.SelectDeferredUtility(in duringMudra, canUseOgcd: true));
        Assert.Null(decision.SelectTrueNorth(in duringMudra, JobActionPositional.Rear, allowEarlyWeave: true));

        // 结印/天地人结束后立即恢复宿主 oGCD（内丹/浴血/亲疏/真北）正常穿插。
        Assert.NotNull(decision.Select(in baseFrame, canUseOgcd: true, out _, knockbackAtMs: 12_000L));
        Assert.NotNull(decision.SelectDeferredUtility(in baseFrame, canUseOgcd: true));
        Assert.NotNull(decision.SelectTrueNorth(in baseFrame, JobActionPositional.Rear, allowEarlyWeave: true));
    }

    // ─── Task 8: TimelineInterpreter defers confirm arming until accepted=true ───

    [Fact]
    public void TimelineInterpreter_DefersConfirmArmingUntilAccepted_PreventingDispatchRejectedSpam()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "ae4-tl-nospam-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        CombatLog.ClearCurrent();
        try
        {
            var clock = new FakeClock(1_000L);
            using var session = new CombatLogSession(tempDir, "1.0.0-test", clock);
            CombatLog.SetCurrent(session);
            var startInfo = new CombatLogStartInfo(
                TerritoryId: 1362u,
                ContentId: null,
                DutyName: "EX75",
                JobId: "Summoner",
                JobCode: "SMN",
                RotationKey: "smn-ai",
                RotationName: "SummonerAI",
                RuntimeSessionId: 1L,
                Trigger: CombatStartTrigger.InCombat,
                EncounterTimeline: null,
                JobTimeline: null,
                VerboseLog: true,
                CoreVersion: "1.0.0-test",
                StartedAtMonoMs: 1_000L,
                CombatElapsedMs: 0L,
                CountdownRemainingMs: null,
                FrameSeq: 1L,
                PhaseId: "p1",
                PhaseElapsedMs: 0L);
            session.BeginFight(in startInfo);

            const string source = """
                using AEAssist4.CombatRoutine.Contracts;
                namespace HostMechanicsBugfixTimelineScripts;
                public sealed class NoSpamScript : ITimelineJobScript
                {
                    public void Configure(ITimelineJobPlan plan)
                    {
                        plan.Phases("p1");
                        plan.AtPhaseTime("p1", 1000, windowMs: 1500).UseCommand("util.anti_kb").Confirm("surecast", timeoutMs: 4000);
                    }
                }
                """;

            var schedule = new TimelineSchedule(
                60_000L,
                [],
                [],
                [],
                [],
                [],
                new TimelinePhaseGraph("p1", [new TimelinePhase("p1", "P1", null, [], [], [], [])]));
            var scriptPath = Path.Combine(tempDir, "NoSpamScript.cs");
            File.WriteAllText(scriptPath, source);
            var compiledResult = TimelineScriptCompiler.CompileOrLoadFromCache(
                [new TimelineScriptSource("NoSpamScript.cs", scriptPath, source)],
                Path.Combine(tempDir, ".cache"),
                cancellationToken: TestContext.Current.CancellationToken);
            Assert.True(compiledResult.Success, string.Join(Environment.NewLine, compiledResult.Diagnostics.Select(d => d.Message)));
            using var compiled = compiledResult.Compiled!;
            var extracted = TimelineScriptPlanExtractor.Extract(compiled, schedule);
            Assert.True(extracted.Success, string.Join(Environment.NewLine, extracted.Diagnostics.Select(d => d.Message)));
            var plan = extracted.Plan!;

            var interpreter = new TimelineInterpreter();
            var sessionKey = PackageSessionKey.Create("nospam-test");
            Assert.Equal(
                TimelineRejectionReason.None,
                interpreter.Publish(new TimelinePublication(sessionKey, schedule, null, plan, compiled), sessionKey));

            interpreter.Tick(MakeTimelineFrame(1_000L, inCombat: true));
            Assert.Empty(interpreter.DrainDispatched().ToArray());

            // 模拟玩家已手动交出沉稳咏唱：窗口内 10 帧连续 dispatch 被拒（accepted=false），
            // 期间 PendingConfirmations 始终为 0，且绝不产出任何 job.confirm created/cancelled 垃圾日志！
            for (var i = 0; i < 10; i++)
            {
                var t = 2_000L + (i * 50L);
                clock.Advance(50L);
                interpreter.Tick(MakeTimelineFrame(t, inCombat: true));
                Assert.Single(interpreter.DrainDispatched().ToArray());
                Assert.Equal(0, interpreter.PendingConfirmations);
                interpreter.ReportDispatchedCommandResult(interpreter.GetDispatchedWatchIndex(0), accepted: false);
                Assert.Equal(0, interpreter.PendingConfirmations);
            }

            // 第 11 帧被受理后才正式挂载确认槽位，且后续不再重复派发。
            clock.Advance(50L);
            interpreter.Tick(MakeTimelineFrame(2_600L, inCombat: true));
            Assert.Single(interpreter.DrainDispatched().ToArray());
            interpreter.ReportDispatchedCommandResult(interpreter.GetDispatchedWatchIndex(0), accepted: true);
            Assert.Equal(1, interpreter.PendingConfirmations);

            var activePath = session.ActiveFilePath!;
            session.EndFight(CombatEndReason.CombatEnded);

            var confirmEvents = File.ReadAllLines(activePath)
                .Select(l => JsonDocument.Parse(l).RootElement)
                .Where(r => r.GetProperty("ev").GetString() == "job.confirm")
                .ToArray();

            // 整个重试期间 0 次 cancelled，仅在最终 accepted=true 后创建 1 次确认槽位。
            Assert.Single(confirmEvents);
            Assert.Equal("created", confirmEvents[0].GetProperty("d").GetProperty("status").GetString());
        }
        finally
        {
            CombatLog.ClearCurrent();
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    // ─── Helpers ───

    private static PlayerSnapshot MakePlayer(JobId job, JobRole role, Vector3 pos) =>
        new(PlayerId, job, 100, pos, 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false) { Role = role };

    private static EntitySnapshot MakeAllyEntity(ulong id, Vector3 pos) =>
        new(id, 0u, CombatEntityCategory.Friendly, pos, 0.5f, 0f,
            null, false, null, null, true, false, false, false, 100_000u, 100_000u, 10_000u, 10_000u, null)
        {
            ObjectKind = EntityObjectKind.Player
        };

    private static PartyMemberSnapshot MakePartyMember(byte slot, ulong id, Vector3 pos, JobId job, JobRole role) =>
        new(slot, id, job, 100, 100_000u, 100_000u, 10_000u, 10_000u, false)
        {
            PositionYalms = pos,
            IsTargetable = true,
            Role = role
        };

    private static EntitySnapshot MakeCastingBoss(Vector3 pos, uint castActionId, float hitboxRadius = 2.0f, ulong? castTargetId = null) =>
        new(BossId, 4201u, CombatEntityCategory.Hostile, pos, hitboxRadius, 0f,
            null, true, castActionId, 3_700L, true, true, false, true, 500_000u, 500_000u, 0u, 0u, castTargetId ?? PlayerId)
        {
            IsBoss = true,
            ObjectKind = EntityObjectKind.BattleNpc,
            CastTargetObjectId = castTargetId,
            CastTotalMs = 3_700L
        };

    private static CombatFrame MakeTimelineFrame(long nowMs, bool inCombat) =>
        new()
        {
            Header = new CombatFrameHeader(nowMs, 1362u, 1UL),
            Encounter = new EncounterSnapshot { TerritoryId = 1362u, DutyState = DutyState.InProgress, InCombat = inCombat, IsPvp = false },
            Player = MakePlayer(JobId.Summoner, JobRole.MagicDps, Vector3.Zero) with { InCombat = inCombat }
        };

    private static CombatFrame MakeKbCastFrame(long nowMs, uint territoryId, uint castId, long castRemMs, Vector3 playerPos, bool emitCastStarted)
    {
        var boss = new EntitySnapshot(
            BossId, 1u, CombatEntityCategory.Hostile, Vector3.Zero, 2.0f, 0f,
            false, true, castId, castRemMs, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, PlayerId)
        {
            IsBoss = true,
            ObjectKind = EntityObjectKind.BattleNpc,
            CastTotalMs = 7_000L,
            CastLocation = Vector3.Zero,
            CastRotation = 0f
        };
        CombatEvent[] events = emitCastStarted
            ? [new CombatEvent(CombatEventKind.CastStarted, BossId, castId, nowMs, 1, 1)]
            : [];
        return new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, territoryId, 1UL),
            Encounter = new EncounterSnapshot { TerritoryId = territoryId, DutyState = DutyState.InProgress, InCombat = true, IsPvp = false },
            Player = MakePlayer(JobId.Pictomancer, JobRole.MagicDps, playerPos),
            CurrentTarget = new CurrentTargetSnapshot(BossId),
            Entities = new[] { boss },
            Events = new CombatEventBatch(nowMs - 16L, nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };
    }

    private static void WriteKbDependentScript(string tempDir, string scriptDir, uint territoryId, uint kbCastId)
    {
        var manifest = new DutyManifest
        {
            Entries =
            [
                new DutyManifestEntry
                {
                    DutyKey = "kbdep_test",
                    TerritoryId = territoryId,
                    HasCustomScript = true,
                    ScriptDirectory = "duties/kbdep_test/scripts"
                }
            ]
        };
        var manifestDir = Path.Combine(tempDir, "global", "duties");
        Directory.CreateDirectory(manifestDir);
        File.WriteAllText(Path.Combine(manifestDir, "manifest.json"), JsonSerializer.Serialize(manifest));

        File.WriteAllText(
            Path.Combine(scriptDir, "KbDependentTestScript.cs"),
            $$"""
            using System.Numerics;
            using AEAssist4.Mechanics;

            namespace AEAssist4.Mechanics.Scripts.KbDepTest;

            public sealed class KbDependentTestScript : EncounterModule, IEncounterScript
            {
                public string DutyKey => "kbdep_test";
                public uint TerritoryId => {{territoryId}}u;

                public KbDependentTestScript() : base(ArenaBoundsSpec.Circle(Vector2.Zero, 18f)) => RegisterComponents();
                protected override void OnInitializeComponents() => RegisterComponents();
                private void RegisterComponents()
                {
                    ActivatePersistentComponent(new KbHelperComponent(this));
                }

                protected override EncounterStateMachine BuildStateMachine()
                {
                    var b = new EncounterStateMachineBuilder();
                    b.Phase("P1", p => p.Timeout(1u, 999f, "idle"));
                    return b.Build();
                }

                public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

                private sealed class KbHelperComponent(EncounterModule module) : EncounterComponent(module)
                {
                    private bool _active;
                    private float _startSec;
                    private float _endSec;

                    public override void Reset() => _active = false;
                    public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId({{kbCastId}}u);

                    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
                    {
                        if (cast.ActionId != {{kbCastId}}u)
                            return;
                        _active = true;
                        _startSec = nowSec;
                        _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f;
                    }

                    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
                    {
                        if (!_active)
                            return;
                        sink.SubmitKinematicsOverride(new KinematicsSpec
                        {
                            Kind = KinematicsKind.Knockback,
                            OriginXZ = Vector2.Zero,
                            DirectionRad = 0f,
                            DistanceYalms = 20f,
                            StartSec = _startSec,
                            EndSec = _endSec,
                            IsRadial = false,
                            ImmuneCanNegate = true,
                            TargetPartyMask = PartyBitMask.All8
                        });
                        sink.SubmitHazard(HazardSpec.Rect(new Vector2(0f, 10f), 0f, 30f, 30f, _startSec, _endSec, id: 901u, dangerWeight: 2f, actionId: {{kbCastId}}u) with
                        {
                            KnockbackDependent = true
                        });
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = new Vector2(0f, -8f),
                            RadiusYalms = 1f,
                            Weight = 8f,
                            StartSec = _startSec,
                            EndSec = _endSec,
                            IsMandatory = true,
                            KnockbackDependent = true
                        });
                    }
                }
            }
            """);
    }
}
