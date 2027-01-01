using System.Numerics;
using System.Text;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Tests.Framework;
using AEAssist4.CombatRoutine.Tests.Scheduling;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Dalamud.Game.DutyState;
using Xunit;
using MechanicsIComputeClock = AEAssist4.Mechanics.IComputeClock;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 面向机制受击复盘的战斗日志采集测试：
/// 覆盖 <c>enc.event</c> 空间/几何/EventVfx 字段、<c>enc.target_seen</c> 空间信息、
/// <c>trust.context</c> 边沿、<c>trust.move.plan</c> 决策上下文与 <c>trust.hit.unplanned</c> 全量归类。
/// </summary>
[Collection(CombatLogCollection.Name)]
public sealed class MechanicsCombatLogForensicsTests : IDisposable
{
    private const ulong LocalPlayerId = 268637223UL;
    private const ulong BossId = 1073778247UL;
    private const ulong HelperId = 1073778610UL;

    private readonly string _tempDir;

    public MechanicsCombatLogForensicsTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "ae4-mech-forensics-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        CombatLog.ClearCurrent();
    }

    public void Dispose()
    {
        CombatLog.ClearCurrent();
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private sealed class ForensicsClock : IClock, MechanicsIComputeClock
    {
        public long ElapsedMs { get; set; } = 1_000L;
        public long ElapsedMicroseconds
        {
            get => ElapsedMs * 1_000L;
            set => ElapsedMs = value / 1_000L;
        }
        public DateTimeOffset UtcNow => new(2026, 12, 25, 2, 0, 0, TimeSpan.Zero);
    }

    private sealed class StubForensicsData : IMemApiData
    {
        private readonly Dictionary<uint, string> _actions = new();
        private readonly Dictionary<uint, string> _statuses = new();
        private readonly Dictionary<uint, string> _bnpcs = new();
        private readonly Dictionary<uint, ActionGeometryInfo> _geometries = new();

        public void AddAction(uint id, string name, ActionGeometryInfo? geom = null)
        {
            _actions[id] = name;
            if (geom.HasValue)
                _geometries[id] = geom.Value;
        }

        public void AddStatus(uint id, string name) => _statuses[id] = name;
        public void AddBnpc(uint id, string name) => _bnpcs[id] = name;

        public string? GetActionName(uint actionId) => _actions.GetValueOrDefault(actionId);
        public string? GetStatusName(uint statusId) => _statuses.GetValueOrDefault(statusId);
        public string? GetBnpcName(uint bnpcNameId) => _bnpcs.GetValueOrDefault(bnpcNameId);
        public bool TryGetActionGeometry(uint actionId, out ActionGeometryInfo info) => _geometries.TryGetValue(actionId, out info);
        public bool TryGetActionText(uint actionId, out string name, out string description, out string macro)
        {
            name = _actions.GetValueOrDefault(actionId) ?? string.Empty;
            description = string.Empty;
            macro = string.Empty;
            return name.Length > 0;
        }
        public string? GetItemName(uint itemId) => null;
        public IReadOnlyList<PotionItemInfo> GetPotionItems() => [];
    }

    private static List<JsonElement> ReadRecords(string path)
    {
        var list = new List<JsonElement>();
        foreach (var line in File.ReadLines(path, Encoding.UTF8))
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;
            using var doc = JsonDocument.Parse(line);
            list.Add(doc.RootElement.Clone());
        }
        return list;
    }

    private string BeginTestFight(ForensicsClock clock, uint territoryId = 1314u)
    {
        var session = new CombatLogSession(_tempDir, "1.0.0-test", clock);
        CombatLog.SetCurrent(session);
        var startInfo = new CombatLogStartInfo(
            TerritoryId: territoryId,
            ContentId: 1064u,
            DutyName: "Mistwake",
            JobId: "BlackMage",
            JobCode: "BLM",
            RotationKey: "ai.blm",
            RotationName: "BlackMageAI",
            RuntimeSessionId: 1L,
            Trigger: CombatStartTrigger.InCombat,
            EncounterTimeline: null,
            JobTimeline: null,
            VerboseLog: false,
            CoreVersion: "1.0.0-test",
            StartedAtMonoMs: clock.ElapsedMs);
        session.BeginFight(in startInfo);
        return session.ActiveFilePath!;
    }

    [Fact]
    public void UnplannedHitForensicsClassifiesAllCoverageModesAndRetainsDespawnedHelperCast()
    {
        var clock = new ForensicsClock();
        var data = new StubForensicsData();
        data.AddAction(45297u, "Thunderbolt", new ActionGeometryInfo(CastType: 4, EffectRange: 92, XAxisModifier: 6, Range: 0, TargetArea: false, OmenId: 101));
        data.AddAction(45302u, "Rush", new ActionGeometryInfo(CastType: 4, EffectRange: 40, XAxisModifier: 10, Range: 0, TargetArea: false, OmenId: 102));
        data.AddAction(45304u, "ElectrogeneticForce", new ActionGeometryInfo(CastType: 4, EffectRange: 40, XAxisModifier: 18, Range: 0, TargetArea: false, OmenId: 103));
        data.AddAction(45337u, "ThunderclapConcerto", new ActionGeometryInfo(CastType: 3, EffectRange: 40, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 104));
        data.AddStatus(1789u, "VulnerabilityUp");
        data.AddBnpc(19045u, "ThundergustGriffin");

        var tracker = new MechanicsUnplannedHitTracker(data);
        var path = BeginTestFight(clock);
        var session = CombatLog.Current!;

        var player = new PlayerSnapshot(
            LocalPlayerId,
            JobId.BlackMage,
            100,
            new Vector3(281f, 0f, -620f),
            1.57f,
            50_000u,
            100_000u,
            10_000u,
            10_000u,
            IsMoving: true,
            IsCasting: false,
            IsDead: false,
            InCombat: true);

        var arena = ArenaBounds.CreateCircle(new Vector2(281f, -620f), 20f);
        StatusSnapshot[] statuses = [new(LocalPlayerId, 1789u, BossId, 45_000L, 1) { ExtraParam = 1 }];

        // 1. script_active_hit_outside: 45337 is active in script, but player stands at sdf > 0 (geometry/facing mismatch).
        var outsideHazard = HazardPrimitive.CreateCone(new Vector2(281f, -640f), 10f, 0f, 0.5f, 0f, 5f, id: 1u);
        var outsideMeta = new HazardMetadata(45337u, 10u, HazardSourceKind.Script);
        var f1 = new CombatFrame
        {
            Header = new CombatFrameHeader(1_000L, 1314u, 1UL),
            Player = player,
            Entities = new[]
            {
                new EntitySnapshot(BossId, 19045u, CombatEntityCategory.Hostile, new Vector3(281f, 0f, -620f), 4.0f, 0f, null, true, 45337u, 500L, true, true, false, true, 100u, 100u, 0u, 0u, null)
                {
                    BattleNpcNameId = 19045u,
                    CastLocation = new Vector3(281f, 0f, -620f),
                    CastRotation = 3.14f,
                    CastTotalMs = 5_000L
                }
            },
            Statuses = statuses,
            Events = new CombatEventBatch(980L, 1_000L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
            {
                new(CombatEventKind.ActionEffect, BossId, 45337u, 1_000L, 1, 10, TargetObjectId: LocalPlayerId, AuxiliaryValue: 99_054u)
            })
        };
        var ctx1 = new UnplannedHitContext
        {
            NowSec = 1.0f,
            PlayerThoughtSafe = true,
            IsUnavoidable = false,
            NeedsMove = false,
            ControlMovement = true,
            MechanicHint = "tier=L0Stay,mode=takeover",
            DutyKey = "d12mistwake",
            ActiveModule = "D122AmdusiasModule",
            ScriptState = "Loaded",
            StageId = "P1",
            SolverTier = SolveTier.L0Stay,
            TargetPointXZ = new Vector2(281f, -620f),
            SafetyMarginYalms = 0.25f,
            TakeoverActive = false,
            TakeoverReason = "None",
            MovementOwner = "None",
            Arena = arena,
            ActiveHazards = [outsideHazard],
            ActiveHazardMeta = [outsideMeta],
            EngineOwnedActionIds = [45337u]
        };
        tracker.ObserveFrame(in f1, in ctx1);

        // 2. script_owned_not_active: 45304 is owned by script but no active matching hazard on hit.
        var f2 = f1 with
        {
            Header = new CombatFrameHeader(2_000L, 1314u, 1UL),
            Entities = ReadOnlyMemory<EntitySnapshot>.Empty,
            Events = new CombatEventBatch(1_980L, 2_000L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
            {
                new(CombatEventKind.ActionEffect, BossId, 45304u, 2_000L, 1, 11, TargetObjectId: LocalPlayerId, AuxiliaryValue: 162_825u)
            })
        };
        var ctx2 = ctx1 with
        {
            NowSec = 2.0f,
            ActiveHazards = ReadOnlySpan<HazardPrimitive>.Empty,
            ActiveHazardMeta = ReadOnlySpan<HazardMetadata>.Empty,
            EngineOwnedActionIds = [45304u]
        };
        tracker.ObserveFrame(in f2, in ctx2);

        // 3. script_active_hit_inside with moving_not_arrived (previously swallowed when NeedsMove=true and !isUnavoidable).
        var insideHazard = HazardPrimitive.CreateCircle(new Vector2(281f, -620f), 10f, 0f, 5f, id: 2u);
        var insideMeta = new HazardMetadata(45302u, 20u, HazardSourceKind.Script);
        var f3 = f1 with
        {
            Header = new CombatFrameHeader(3_000L, 1314u, 1UL),
            Entities = ReadOnlyMemory<EntitySnapshot>.Empty,
            Events = new CombatEventBatch(2_980L, 3_000L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
            {
                new(CombatEventKind.ActionEffect, BossId, 45302u, 3_000L, 1, 12, TargetObjectId: LocalPlayerId, AuxiliaryValue: 109_632u)
            })
        };
        var ctx3 = ctx1 with
        {
            NowSec = 3.0f,
            PlayerThoughtSafe = false,
            IsUnavoidable = false,
            NeedsMove = true,
            SolverTier = SolveTier.L0Analytic,
            TargetPointXZ = new Vector2(295f, -620f),
            TakeoverActive = true,
            TakeoverReason = "HazardAvoidance",
            MovementOwner = "MicroSolver",
            ActiveHazards = [insideHazard],
            ActiveHazardMeta = [insideMeta],
            EngineOwnedActionIds = [45302u]
        };
        tracker.ObserveFrame(in f3, in ctx3);

        // 4. untracked_has_cast: helper casts on frame 4, despawns on frame 5 when hit arrives -> cached metadata must survive.
        var f4Cast = f1 with
        {
            Header = new CombatFrameHeader(4_000L, 1314u, 1UL),
            Entities = new[]
            {
                new EntitySnapshot(HelperId, 19046u, CombatEntityCategory.Hostile, new Vector3(281f, 0f, -640f), 1.0f, 0f, null, true, 45297u, 5_000L, false, true, false, false, 100u, 100u, 0u, 0u, null)
                {
                    BattleNpcNameId = 19045u,
                    CastLocation = new Vector3(281f, 0f, -640f),
                    CastRotation = 0.0f,
                    CastTotalMs = 5_500L
                }
            },
            Events = new CombatEventBatch(3_980L, 4_000L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, HelperId, 45297u, 4_000L, 1, 13)
            })
        };
        var ctxEmpty = ctx1 with
        {
            NowSec = 4.0f,
            ActiveHazards = ReadOnlySpan<HazardPrimitive>.Empty,
            ActiveHazardMeta = ReadOnlySpan<HazardMetadata>.Empty,
            EngineOwnedActionIds = ReadOnlySpan<uint>.Empty
        };
        tracker.ObserveFrame(in f4Cast, in ctxEmpty);

        var f5HitAfterDespawn = f1 with
        {
            Header = new CombatFrameHeader(5_000L, 1314u, 1UL),
            Entities = ReadOnlyMemory<EntitySnapshot>.Empty,
            Events = new CombatEventBatch(4_980L, 5_000L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
            {
                new(CombatEventKind.ActionEffect, HelperId, 45297u, 5_000L, 1, 14, TargetObjectId: LocalPlayerId, AuxiliaryValue: 98_638u)
            })
        };
        var ctx5 = ctxEmpty with { NowSec = 5.0f };
        tracker.ObserveFrame(in f5HitAfterDespawn, in ctx5);

        // 5. untracked_no_cast: hostile StatusApplied with no prior cast.
        var f6NoCast = f1 with
        {
            Header = new CombatFrameHeader(6_000L, 1314u, 1UL),
            Entities = ReadOnlyMemory<EntitySnapshot>.Empty,
            Events = new CombatEventBatch(5_980L, 6_000L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
            {
                new(CombatEventKind.StatusApplied, BossId, 1789u, 6_000L, 1, 15, TargetObjectId: LocalPlayerId, AuxiliaryValue: 1u)
            })
        };
        var ctx6 = ctxEmpty with { NowSec = 6.0f };
        tracker.ObserveFrame(in f6NoCast, in ctx6);

        session.EndFight(CombatEndReason.CombatEnded);
        session.Dispose();

        var hits = ReadRecords(path).Where(r => r.GetProperty("ev").GetString() == "trust.hit.unplanned").ToArray();
        Assert.Equal(5, hits.Length);

        var d1 = hits[0].GetProperty("d");
        Assert.Equal("script_active_hit_outside", d1.GetProperty("coverage").GetString());
        Assert.Equal("ThunderclapConcerto", d1.GetProperty("actionName").GetString());
        Assert.Equal(19045u, d1.GetProperty("sourceDataId").GetUInt32());
        Assert.Equal("ThundergustGriffin", d1.GetProperty("sourceName").GetString());
        Assert.Equal("damage", d1.GetProperty("hitKind").GetString());
        Assert.Equal("thought_safe", d1.GetProperty("solverState").GetString());
        Assert.True(d1.GetProperty("hazards")[0].GetProperty("sdf").GetDouble() > 0);
        Assert.Equal(1789u, d1.GetProperty("playerStatuses")[0].GetProperty("id").GetUInt32());
        Assert.Equal("VulnerabilityUp", d1.GetProperty("playerStatuses")[0].GetProperty("name").GetString());

        var d2 = hits[1].GetProperty("d");
        Assert.Equal("script_owned_not_active", d2.GetProperty("coverage").GetString());

        var d3 = hits[2].GetProperty("d");
        Assert.Equal("script_active_hit_inside", d3.GetProperty("coverage").GetString());
        Assert.Equal("moving_not_arrived", d3.GetProperty("solverState").GetString());
        Assert.Equal("MicroSolver", d3.GetProperty("solver").GetProperty("movementOwner").GetString());
        Assert.True(d3.GetProperty("hazards")[0].GetProperty("sdf").GetDouble() <= 0);

        var d4 = hits[3].GetProperty("d");
        Assert.Equal("untracked_has_cast", d4.GetProperty("coverage").GetString());
        Assert.Equal(19046u, d4.GetProperty("sourceDataId").GetUInt32());
        Assert.Equal(45297u, d4.GetProperty("actionId").GetUInt32());
        Assert.Equal("Thunderbolt", d4.GetProperty("actionName").GetString());
        Assert.Equal(-640.0, d4.GetProperty("cast").GetProperty("castZ").GetDouble(), precision: 2);
        Assert.Equal(5_500L, d4.GetProperty("cast").GetProperty("castTotalMs").GetInt64());
        Assert.Equal(4, d4.GetProperty("cast").GetProperty("castType").GetInt32());
        Assert.Equal(92, d4.GetProperty("cast").GetProperty("effectRange").GetInt32());
        Assert.Equal(6, d4.GetProperty("cast").GetProperty("xAxis").GetInt32());
        Assert.Equal(101, d4.GetProperty("cast").GetProperty("omenId").GetInt32());

        var d5 = hits[4].GetProperty("d");
        Assert.Equal("untracked_no_cast", d5.GetProperty("coverage").GetString());
        Assert.Equal("status_applied", d5.GetProperty("hitKind").GetString());
        Assert.Equal("VulnerabilityUp", d5.GetProperty("actionName").GetString());
    }

    [Fact]
    public void CoordinatorEmitsTrustContextOnFirstFrameAndArenaChangeAndEnrichesMovePlan()
    {
        var clock = new ForensicsClock();
        var data = new StubForensicsData();
        data.AddAction(45302u, "Rush", new ActionGeometryInfo(CastType: 7, EffectRange: 5, XAxisModifier: 0, Range: 30, TargetArea: true));

        var config = new Configuration
        {
            Mechanics = new MechanicsSettings
            {
                Enabled = true,
                ControlMovement = true,
                AsyncSolverEnabled = false,
                Coop = new MechanicsCoopSettings { SafetyMarginYalms = 0.25f }
            }
        };
        using var host = new EncounterHost(config, computeClock: clock);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        var hints = new MechanicsWorldHintsChannel();
        using var coordinator = new MechanicsCoordinator(
            config,
            host,
            new AutoHazardSensor(data),
            dispatcher,
            hints,
            new MechanicsUnplannedHitTracker(data));

        var path = BeginTestFight(clock);
        var session = CombatLog.Current!;

        var player = new PlayerSnapshot(
            LocalPlayerId, JobId.BlackMage, 100, new Vector3(0f, 0f, 0f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true);
        var caster = new EntitySnapshot(
            HelperId, 19046u, CombatEntityCategory.Hostile, new Vector3(0f, 0f, 0f), 1f, 0f, null, true, 45302u, 2_500L, false, true, false, true, 100u, 100u, 0u, 0u, null);

        var frame1 = new CombatFrame
        {
            Header = new CombatFrameHeader(1_000L, 1314u, 1UL),
            Encounter = SimulatedCombatWorld.DefaultEncounter with
            {
                TerritoryId = 1314u,
                CombatElapsedMs = 1_000L,
                InCombat = true,
                IsPvp = false,
                DutyState = DutyState.InProgress
            },
            Player = player,
            Entities = new[] { caster }
        };
        coordinator.OnCombatFrame(in frame1, isCombatPaused: false, isCombatStopped: false);

        // Toggle ControlMovement -> must emit a second trust.context edge.
        config.Mechanics.ControlMovement = false;
        var frame2 = frame1 with { Header = new CombatFrameHeader(1_100L, 1314u, 1UL) };
        coordinator.OnCombatFrame(in frame2, isCombatPaused: false, isCombatStopped: false);

        session.EndFight(CombatEndReason.CombatEnded);
        session.Dispose();

        var records = ReadRecords(path);
        var contexts = records.Where(r => r.GetProperty("ev").GetString() == "trust.context").ToArray();
        Assert.Equal(2, contexts.Length);
        Assert.True(contexts[0].GetProperty("d").GetProperty("controlMovement").GetBoolean());
        Assert.False(contexts[1].GetProperty("d").GetProperty("controlMovement").GetBoolean());
        Assert.True(contexts[0].GetProperty("d").TryGetProperty("arena", out var arenaObj));
        Assert.False(string.IsNullOrEmpty(arenaObj.GetProperty("kind").GetString()));

        var movePlans = records.Where(r => r.GetProperty("ev").GetString() == "trust.move.plan").ToArray();
        Assert.NotEmpty(movePlans);
        var mp = movePlans[0].GetProperty("d");
        Assert.Equal(0.0, mp.GetProperty("px").GetDouble(), precision: 2);
        Assert.Equal(0.0, mp.GetProperty("pz").GetDouble(), precision: 2);
        Assert.True(mp.GetProperty("hazards").GetInt32() >= 1);
        Assert.Equal(45302u, mp.GetProperty("topHazardActionId").GetUInt32());
        Assert.False(string.IsNullOrEmpty(mp.GetProperty("takeover").GetString()));
    }

    [Fact]
    public void EncounterEventAndTargetSeenEmitSpatialGeometryAndEventVfx()
    {
        var clock = new ForensicsClock();
        using var session = new CombatLogSession(_tempDir, "1.0.0-test", clock);
        CombatLog.SetCurrent(session);

        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Bard, Role = JobRole.RangedDps, Level = 100 });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        var bossEntity = player with
        {
            ObjectId = BossId,
            DataId = 19045u,
            Category = CombatEntityCategory.Hostile,
            PositionYalms = new Vector3(281f, 1.5f, -620f),
            HitboxRadiusYalms = 4.5f,
            FacingRadians = 1.25f,
            IsBoss = true,
            IsTargetable = true,
            IsHostile = true,
            IsDead = false,
            InCombat = true,
            IsCasting = true,
            CastActionId = 45297u,
            CastRemainingMs = 4_000L,
            CastTotalMs = 5_500L,
            CastLocation = new Vector3(281f, 1.5f, -640f),
            CastRotation = 0.0f,
            BattleNpcNameId = 19045u,
            MaxHp = 5_000_000u,
            CurrentHp = 4_800_000u
        };
        world.SetEntities([new(player, "Player"), new(bossEntity, "Thundergust Griffin")]);
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with
        {
            TerritoryId = 1314u,
            InCombat = true,
            CombatElapsedMs = 500L,
            IsPvp = false,
            DutyState = DutyState.InProgress
        });

        var stubData = new StubForensicsData();
        stubData.AddAction(45297u, "Thunderbolt", new ActionGeometryInfo(CastType: 4, EffectRange: 92, XAxisModifier: 6, Range: 0, TargetArea: false, OmenId: 101));
        stubData.AddBnpc(19045u, "Thundergust Griffin");

        var eventSource = new EventOverrideSource(world);
        eventSource.PendingEvents.Add(new CombatEvent(CombatEventKind.CastStarted, BossId, 45297u, world.MonotonicTimeMs, 1, 1));
        eventSource.PendingEvents.Add(new CombatEvent(CombatEventKind.EventVfx, BossId, 123u, world.MonotonicTimeMs, 2, 2, TargetObjectId: world.Player.ObjectId));
        eventSource.PendingEvents.Add(new CombatEvent(CombatEventKind.LegacyMapEffect, 0UL, 0u, world.MonotonicTimeMs, 3, 3, AuxiliaryValue: 7u));

        var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = CombatRoutineTestHost.Create(
            world,
            auras,
            CombatRoutineServiceStubs.Client(),
            eventSource,
            config,
            CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(),
            null,
            new WorldProbe(config, world, auras),
            data: stubData,
            clock: clock);

        var dispatcher = DispatchProxyStub.Create<IBindingDispatcher>((_, _) => null);
        var hotkeys = new CombatRoutineHotkeys(
            new RotationUiService(),
            dispatcher,
            DispatchProxyStub.Create<ICombatHotkeyInput>((method, _) => DispatchProxyStub.Default(method.ReturnType)),
            new HotkeyCapture());
        var timeline = new TimelineInterpreter();
        clock.ElapsedMs += 100L;
        world.Advance(100L);
        service.ProcessFrame(hotkeys, timeline, dispatcher);

        var activePath = session.ActiveFilePath!;
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with
        {
            TerritoryId = 1314u,
            InCombat = false,
            CombatElapsedMs = null,
            IsPvp = false,
            DutyState = DutyState.InProgress
        });
        clock.ElapsedMs += 100L;
        world.Advance(100L);
        service.ProcessFrame(hotkeys, timeline, dispatcher);

        var records = ReadRecords(activePath);
        var encEvents = records.Where(r => r.GetProperty("ev").GetString() == "enc.event").ToArray();
        var castEv = encEvents.First(e => e.GetProperty("d").GetProperty("kind").GetString() == "CastStarted").GetProperty("d");
        Assert.Equal("Thunderbolt", castEv.GetProperty("actionName").GetString());
        Assert.Equal(19045u, castEv.GetProperty("actorDataId").GetUInt32());
        Assert.Equal(281.0, castEv.GetProperty("actorX").GetDouble(), precision: 2);
        Assert.Equal(-640.0, castEv.GetProperty("castZ").GetDouble(), precision: 2);
        Assert.Equal(5_500L, castEv.GetProperty("castTotalMs").GetInt64());
        Assert.Equal(4, castEv.GetProperty("castType").GetInt32());
        Assert.Equal(92, castEv.GetProperty("effectRange").GetInt32());
        Assert.Equal(6, castEv.GetProperty("xAxis").GetInt32());
        Assert.Equal(101, castEv.GetProperty("omenId").GetInt32());

        Assert.Contains(encEvents, e => e.GetProperty("d").GetProperty("kind").GetString() == "EventVfx");
        Assert.Contains(encEvents, e => e.GetProperty("d").GetProperty("kind").GetString() == "LegacyMapEffect");

        var targetSeen = records.First(r => r.GetProperty("ev").GetString() == "enc.target_seen").GetProperty("d");
        Assert.Equal(BossId, targetSeen.GetProperty("objectId").GetUInt64());
        Assert.Equal(281.0, targetSeen.GetProperty("x").GetDouble(), precision: 2);
        Assert.Equal(4.5, targetSeen.GetProperty("hitbox").GetDouble(), precision: 2);
        Assert.True(targetSeen.GetProperty("isBoss").GetBoolean());
        Assert.Equal(5_000_000L, targetSeen.GetProperty("maxHp").GetInt64());
    }

    [Fact]
    public void ZeroDamageFullShieldHitWithoutNegativeStatusIsNotFlaggedAsStatusOnly()
    {
        var clock = new ForensicsClock();
        var data = new StubForensicsData();
        data.AddAction(15785u, "ParadiseDive", new ActionGeometryInfo(CastType: 2, EffectRange: 60, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 27));
        data.AddStatus(1789u, "VulnerabilityUp");

        var tracker = new MechanicsUnplannedHitTracker(data);
        var path = BeginTestFight(clock, territoryId: 849u);
        var session = CombatLog.Current!;

        var player = new PlayerSnapshot(
            LocalPlayerId, JobId.Gunbreaker, 100, new Vector3(100f, 0f, 100f), 0f,
            100_000u, 100_000u, 10_000u, 10_000u, InCombat: true);
        var ctx = new UnplannedHitContext
        {
            NowSec = 10.0f,
            PlayerThoughtSafe = true,
            ControlMovement = true,
            SolverTier = SolveTier.L0Stay,
            TargetPointXZ = new Vector2(100f, 100f),
            Arena = ArenaBounds.CreateRect(new Vector2(100f, 100f), 19.5f, 19.5f)
        };

        // 1. 读条后盾全吸收（damage == 0）且无任何敌方负面 StatusApplied：复盘与旧版重载均不得误报 status_only。
        var fCast = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, 849u, 1UL),
            Player = player,
            Events = new CombatEventBatch(9_980L, 10_000L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, HelperId, 15785u, 6_000L, 1, 1),
                new(CombatEventKind.ActionEffect, HelperId, 15785u, 10_000L, 1, 2, TargetObjectId: LocalPlayerId, AuxiliaryValue: 0u)
            })
        };
        tracker.ObserveFrame(in fCast, in ctx);
        Assert.Equal(0, tracker.TotalHitCount);

        tracker.ObserveFrame(in fCast, playerThoughtSafe: true, mechanicHint: "tier=L0Stay");
        Assert.Equal(0, tracker.TotalHitCount);

        // 2. 延迟一帧到达的敌方负面 StatusApplied 仍须准确记录为 status_applied。
        var fDelayedDebuff = new CombatFrame
        {
            Header = new CombatFrameHeader(10_200L, 849u, 1UL),
            Player = player,
            Events = new CombatEventBatch(10_180L, 10_200L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
            {
                new(CombatEventKind.StatusApplied, HelperId, 1789u, 10_200L, 1, 3, TargetObjectId: LocalPlayerId, AuxiliaryValue: 1u)
            })
        };
        var ctxDelayed = ctx with { NowSec = 10.2f };
        tracker.ObserveFrame(in fDelayedDebuff, in ctxDelayed);
        Assert.Equal(1, tracker.TotalHitCount);

        session.EndFight(CombatEndReason.CombatEnded);
        session.Dispose();

        var hits = ReadRecords(path).Where(r => r.GetProperty("ev").GetString() == "trust.hit.unplanned").ToArray();
        var hit = Assert.Single(hits);
        Assert.Equal("status_applied", hit.GetProperty("d").GetProperty("hitKind").GetString());
        Assert.Equal(1789u, hit.GetProperty("d").GetProperty("actionId").GetUInt32());
    }

    [Fact]
    public void ActionEffectPositionFilterDropsNonGroundZeroButPreservesGroundTargetedZero()
    {
        // 非地面技能（TargetArea == false）：即便底层包给出 (0,0,0) 或任意值也不得作为地面落点写入 EffectPositionYalms。
        Assert.False(MemApiCombatEventCapture.ShouldKeepActionEffectPosition(Vector3.Zero, isTargetArea: false, hasResolvedTarget: true));
        Assert.False(MemApiCombatEventCapture.ShouldKeepActionEffectPosition(Vector3.Zero, isTargetArea: false, hasResolvedTarget: false));

        // 真实地面技能（TargetArea == true）：即使场地中心在原点 (0,0,0) 也必须完整保留。
        Assert.True(MemApiCombatEventCapture.ShouldKeepActionEffectPosition(Vector3.Zero, isTargetArea: true, hasResolvedTarget: true));
        Assert.True(MemApiCombatEventCapture.ShouldKeepActionEffectPosition(new Vector3(105f, 0f, 92f), isTargetArea: true, hasResolvedTarget: true));

        // 离线缺表回退（isTargetArea == null）：带目标的全零 (0,0,0) 丢弃，非零坐标与无目标零坐标保留，NaN 丢弃。
        Assert.False(MemApiCombatEventCapture.ShouldKeepActionEffectPosition(Vector3.Zero, isTargetArea: null, hasResolvedTarget: true));
        Assert.True(MemApiCombatEventCapture.ShouldKeepActionEffectPosition(new Vector3(105f, 0f, 92f), isTargetArea: null, hasResolvedTarget: true));
        Assert.True(MemApiCombatEventCapture.ShouldKeepActionEffectPosition(Vector3.Zero, isTargetArea: null, hasResolvedTarget: false));
        Assert.False(MemApiCombatEventCapture.ShouldKeepActionEffectPosition(new Vector3(float.NaN, 0f, 0f), isTargetArea: true, hasResolvedTarget: false));
    }

    private sealed class EventOverrideSource(SimulatedCombatWorld inner) : ICombatFrameSnapshotSource
    {
        public List<CombatEvent> PendingEvents { get; } = [];
        public EventLoss Loss { get; set; } = new(EventLossKind.Complete, null);

        public long MonotonicTimeMs => inner.MonotonicTimeMs;
        public CombatFrameHeader ReadHeader(long sampledAtMs) => inner.ReadHeader(sampledAtMs);
        public PlayerSnapshot? ReadPlayer() => inner.ReadPlayer();
        public bool TryReadCurrentTarget(out CurrentTargetSnapshot target) => inner.TryReadCurrentTarget(out target);
        public bool TryCopyEntities(Span<EntitySnapshot> destination, out int count) => inner.TryCopyEntities(destination, out count);
        public bool TryCopyParty(Span<PartyMemberSnapshot> destination, out int count) => inner.TryCopyParty(destination, out count);
        public bool TryCopyStatuses(Span<StatusSnapshot> destination, out int count) => inner.TryCopyStatuses(destination, out count);
        public bool TryReadGauge(out JobGaugePayload gauge) => inner.TryReadGauge(out gauge);
        public bool TryReadEncounter(out EncounterSnapshot encounter) => inner.TryReadEncounter(out encounter);
        public bool TryCopyActionStates(ReadOnlySpan<ActionSamplerEntry> entries, Span<ActionStateSnapshot> destination, out int count)
            => inner.TryCopyActionStates(entries, destination, out count);
        public bool SupportsEnemyList => inner.SupportsEnemyList;
        public bool TryCopyEnemyList(Span<EnemyListEntry> destination, out int count) => inner.TryCopyEnemyList(destination, out count);
        public void OnPublished() => inner.OnPublished();
        public bool TryReadLiveEntity(ulong objectId, out EntitySnapshot entity) => inner.TryReadLiveEntity(objectId, out entity);

        public int CopyEvents(long windowStartMs, long windowEndMs, Span<CombatEvent> destination, out EventLoss loss)
        {
            loss = Loss;
            var count = Math.Min(PendingEvents.Count, destination.Length);
            for (var i = 0; i < count; i++)
                destination[i] = PendingEvents[i];
            PendingEvents.Clear();
            return count;
        }
    }
}
