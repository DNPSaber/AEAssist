using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Issue #332 噩梦乐园迷途鬼区（The Strayborough Deadwalk, Territory 1204）回归测试：
/// 覆盖 2 号 Boss 茶壶倒茶流血圈（36723 -> 36724 / 1909 / PAT 4573 三波错峰与未来波前瞻）
/// 以及 3 号 Boss 灵体化状态判定（3949 地板切换、37148 戮肉、37145/37146 除灵、骚灵隔墙与 57->1 幽灵连线）。
/// </summary>
public sealed class Issue332StrayboroughRegressionTests
{
    private const uint TerritoryStrayborough = 1204u;
    private const uint Boss2DataId = 0x41CAu;
    private const uint Boss3DataId = 0x421Fu;
    private const uint TeapotDataId = 16843u;
    private const uint HelperDataId = 9020u;
    private const uint GhostAddDataId = 16929u;

    private const ulong LocalPlayerId = 268566687UL;
    private const ulong Ally1Id = 268573588UL;
    private const ulong Ally2Id = 268539454UL;
    private const ulong Ally3Id = 268758072UL;
    private const ulong Boss2EntityId = 1073795057UL;
    private const ulong Boss3EntityId = 1073795453UL;

    private static readonly SolverConfig LiveUserLikeConfig = SolverConfig.CasterTurret with
    {
        SafetyMarginYalms = 0.25f,
        ExtraSafetyClearanceYalms = 0.50f,
        SoftMarginYalms = 0.75f,
        ArrivalDeadbandYalms = 0.30f
    };

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Unable to locate repository root (AEAssist4.sln).");
    }

    private static EncounterScriptLoadResult LoadStrayboroughScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_strayborough_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d08strayboroughdeadwalk", "scripts", "D08strayboroughdeadwalkEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"Strayborough script compile failed: {loaded.ErrorSummary}");
        Assert.NotNull(loaded.Script);
        return loaded;
    }

    private static void TryDeleteTempDir(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch
        {
            // Ignore transient cleanup failures in temp directory.
        }
    }

    private static IMemApiData CreateFakeActionGeometryData(IReadOnlyDictionary<uint, ActionGeometryInfo> geometries) =>
        DispatchProxyStub.Create<IMemApiData>((method, args) =>
        {
            if (method.Name == nameof(IMemApiData.TryGetActionGeometry) && args is { Length: 2 } && args[0] is uint aid)
            {
                if (geometries.TryGetValue(aid, out var geom))
                {
                    args[1] = geom;
                    return true;
                }
                args[1] = default(ActionGeometryInfo);
                return false;
            }
            return DispatchProxyStub.Default(method.ReturnType);
        });

    private static PlayerSnapshot MakePlayer(Vector3 pos) => new(
        ObjectId: LocalPlayerId,
        JobId: JobId.BlackMage,
        Level: 100,
        PositionYalms: pos,
        FacingRadians: 0f,
        CurrentHp: 134_382u,
        MaxHp: 134_382u,
        CurrentMp: 10_000u,
        MaxMp: 10_000u,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsDead: false,
        InCombat: true,
        CurrentTargetObjectId: null)
    {
        Role = JobRole.MagicDps
    };

    private static EntitySnapshot MakeNpc(
        ulong objectId,
        uint dataId,
        Vector3 pos,
        bool isTargetable = false,
        bool isHostile = false,
        bool isCasting = false,
        uint castActionId = 0u,
        long castRemainingMs = 0L,
        long castTotalMs = 0L,
        ulong? castTargetId = null,
        Vector3? castLocation = null,
        float? castRotation = null) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: isHostile ? CombatEntityCategory.Hostile : CombatEntityCategory.Friendly,
        PositionYalms: pos,
        HitboxRadiusYalms: isTargetable ? 4.0f : 0.5f,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: isCasting,
        CastActionId: isCasting ? castActionId : null,
        CastRemainingMs: isCasting ? castRemainingMs : null,
        IsTargetable: isTargetable,
        IsHostile: isHostile,
        IsDead: false,
        InCombat: isHostile,
        CurrentHp: 1_000_000u,
        MaxHp: 1_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: null)
    {
        ObjectKind = EntityObjectKind.BattleNpc,
        CastTargetObjectId = castTargetId,
        CastLocation = castLocation,
        CastRotation = castRotation,
        CastTotalMs = isCasting ? castTotalMs : null
    };

    private static EntitySnapshot MakeAlly(ulong objectId, Vector3 pos) => new(
        ObjectId: objectId,
        DataId: 0u,
        Category: CombatEntityCategory.Friendly,
        PositionYalms: pos,
        HitboxRadiusYalms: 0.5f,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: true,
        IsHostile: false,
        IsDead: false,
        InCombat: true,
        CurrentHp: 140_000u,
        MaxHp: 140_000u,
        CurrentMp: 10_000u,
        MaxMp: 10_000u,
        CurrentTargetObjectId: null)
    {
        ObjectKind = EntityObjectKind.Player
    };

    private static PartyMemberSnapshot MakePartyMember(byte slot, ulong objectId, Vector3 pos) => new(
        Slot: slot,
        ObjectId: objectId,
        JobId: objectId == LocalPlayerId ? JobId.BlackMage : JobId.WhiteMage,
        Level: 100,
        CurrentHp: 140_000u,
        MaxHp: 140_000u,
        CurrentMp: 10_000u,
        MaxMp: 10_000u,
        IsDead: false)
    {
        Role = objectId == LocalPlayerId ? JobRole.MagicDps : JobRole.Healer,
        PositionYalms = pos
    };

    private static CombatFrame MakeFrame(
        long nowMs,
        ulong frameIndex,
        Vector3 playerPos,
        EntitySnapshot[] entities,
        CombatEvent[] events,
        PartyMemberSnapshot[]? party = null,
        StatusSnapshot[]? statuses = null) => new()
    {
        Header = new CombatFrameHeader(nowMs, TerritoryStrayborough, frameIndex),
        Player = MakePlayer(playerPos),
        Entities = entities,
        Party = party ?? new[] { MakePartyMember(0, LocalPlayerId, playerPos) },
        Statuses = statuses ?? Array.Empty<StatusSnapshot>(),
        Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
    };

    private static SolverResult SolveFromSink(EncounterMechanicSink sink, Vector2 playerPos, float nowSec)
    {
        var domain = WalkableDomain.FromArena(sink.ArenaBounds);
        var hazards = sink.Hazards;
        var player = new SolverPlayerState
        {
            Position = playerPos,
            MoveSpeedYalmsPerSec = 6.0f,
            EffectiveGcdSec = 2.5f
        };
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var goal = sink.HasGoal ? sink.Goal : GoalSpec.None();
        return solver.Solve(workspace, in domain, hazards, in goal, in player, nowSec, in LiveUserLikeConfig);
    }

    [Fact]
    public void Boss2PipedPourEmitsExpandingBleedingPuddlesAndSolverEscapesWave1()
    {
        using var loaded = LoadStrayboroughScript(out var cacheDir);
        try
        {
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            var bossPos = new Vector3(16.983f, -38f, -178.515f);
            // Exact log player position in 0041 where BLM took 3078 Bleeding + 5x 36724 hits (1.75y from teapot 1073795050).
            var playerPos = new Vector3(28.220f, -38f, -159.537f);

            (ulong Id, Vector3 Pos)[] wave1 =
            [
                (1073795042UL, new Vector3(10.990f, -38f, -163.990f)),
                (1073795044UL, new Vector3(23.010f, -38f, -176.010f)),
                (1073795047UL, new Vector3(0.000f, -38f, -170.006f)),
                (1073795050UL, new Vector3(29.021f, -38f, -157.979f)),
                (1073795052UL, new Vector3(29.021f, -38f, -182.021f)),
            ];

            var entities = new List<EntitySnapshot> { MakeNpc(Boss2EntityId, Boss2DataId, bossPos, isTargetable: true, isHostile: true) };
            var events = new List<CombatEvent>();
            for (var i = 0; i < wave1.Length; i++)
            {
                entities.Add(MakeNpc(wave1[i].Id, TeapotDataId, wave1[i].Pos,
                    isCasting: true, castActionId: 36723u, castRemainingMs: 1700L, castTotalMs: 1700L,
                    castLocation: wave1[i].Pos));
                events.Add(new CombatEvent(CombatEventKind.CastStarted, wave1[i].Id, 36723u, 74_261L, SourceOrdinal: 3, SourceSequence: (ulong)(i + 1)));
            }

            var frame1 = MakeFrame(74_261L, 1UL, playerPos, entities.ToArray(), events.ToArray());
            multi.SyncActiveBoss(in frame1);
            var module = multi.ActiveBossModule;
            Assert.NotNull(module);

            var world1 = tracker.ProcessFrame(in frame1, activeModule: module);
            sink.BeginFrame(world1.NowSec);
            module!.Update(in world1);
            module.Emit(in world1, sink);

            Assert.Equal(5, sink.Hazards.Length);
            Assert.Contains(36723u, sink.EngineOwnedActionIds.ToArray());
            Assert.Contains(36724u, sink.EngineOwnedActionIds.ToArray());

            // Proactive escape BEFORE Wave 1 starts ticking (t=76.5s, StartSec ~= 81.8s -> within L0 horizon):
            var framePre = MakeFrame(76_500L, 2UL, playerPos, entities.ToArray(), Array.Empty<CombatEvent>());
            var worldPre = tracker.ProcessFrame(in framePre, activeModule: module);
            sink.BeginFrame(worldPre.NowSec);
            module.Update(in worldPre);
            module.Emit(in worldPre, sink);

            var resPre = SolveFromSink(sink, new Vector2(playerPos.X, playerPos.Z), worldPre.NowSec);
            Assert.True(resPre.PlanNeedsMove, "Solver must proactively move player out of upcoming Wave 1 bleeding puddle.");
            Assert.NotEqual(SolveTier.Unavoidable, resPre.Tier);
            foreach (var h in sink.Hazards)
            {
                var sdf = h.SignedDistance(resPre.TargetPoint);
                Assert.True(sdf >= LiveUserLikeConfig.SafetyMarginYalms - 0.02f,
                    $"Proactive target {resPre.TargetPoint} must clear Wave 1 puddle at {h.Origin} (sdf={sdf:F2}y).");
            }

            // Advance to t=82.5s when Wave 1 helpers gain 1909 AreaOfInfluenceUp and start ticking 36724 (active puddle emergency escape).
            var helperPos = wave1[3].Pos;
            var helperEntity = MakeNpc(1073795067UL, HelperDataId, helperPos);
            entities.Add(helperEntity);
            var frame2 = MakeFrame(82_500L, 3UL, playerPos, entities.ToArray(),
                [new CombatEvent(CombatEventKind.StatusApplied, 0UL, 1909u, 82_471L, SourceOrdinal: 2, SourceSequence: 10, TargetObjectId: 1073795067UL, AuxiliaryValue: 1u)]);

            var world2 = tracker.ProcessFrame(in frame2, activeModule: module);
            sink.BeginFrame(world2.NowSec);
            module.Update(in world2);
            module.Emit(in world2, sink);

            Assert.Equal(5, sink.Hazards.Length);
            var res = SolveFromSink(sink, new Vector2(playerPos.X, playerPos.Z), world2.NowSec);
            Assert.True(res.PlanNeedsMove, "Solver must move player out of active Wave 1 bleeding puddle.");

            foreach (var h in sink.Hazards)
            {
                var sdf = h.SignedDistance(res.TargetPoint);
                Assert.True(sdf >= LiveUserLikeConfig.SafetyMarginYalms - 0.02f,
                    $"Target {res.TargetPoint} must clear Wave 1 puddle at {h.Origin} (sdf={sdf:F2}y).");
            }

            // PAT 4573 on all 5 Wave 1 teapots immediately clears Wave 1 puddles.
            var clearEvents = new CombatEvent[wave1.Length];
            for (var i = 0; i < wave1.Length; i++)
                clearEvents[i] = new CombatEvent(CombatEventKind.PlayActionTimeline, wave1[i].Id, 4573u, 90_327L, SourceOrdinal: 2, SourceSequence: (ulong)(20 + i));
            var frame3 = MakeFrame(90_327L, 4UL, playerPos, entities.ToArray(), clearEvents);
            var world3 = tracker.ProcessFrame(in frame3, activeModule: module);
            sink.BeginFrame(world3.NowSec);
            module.Update(in world3);
            module.Emit(in world3, sink);

            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Boss2PipedPourDefersWave3ToFutureHazardsWhileWave1IsActiveAndPromotesOnWave1Clear()
    {
        using var loaded = LoadStrayboroughScript(out var cacheDir);
        try
        {
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            var boss = MakeNpc(Boss2EntityId, Boss2DataId, new Vector3(16.983f, -38f, -178.515f), isTargetable: true, isHostile: true);
            var playerPos = new Vector3(28.220f, -38f, -159.537f);

            (ulong Id, Vector3 Pos)[] wave1 =
            [
                (1073795042UL, new Vector3(10.990f, -38f, -163.990f)),
                (1073795044UL, new Vector3(23.010f, -38f, -176.010f)),
                (1073795047UL, new Vector3(0.000f, -38f, -170.006f)),
                (1073795050UL, new Vector3(29.021f, -38f, -157.979f)),
                (1073795052UL, new Vector3(29.021f, -38f, -182.021f)),
            ];
            (ulong Id, Vector3 Pos)[] wave2 =
            [
                (1073795041UL, new Vector3(17.000f, -38f, -170.000f)),
                (1073795043UL, new Vector3(23.010f, -38f, -163.990f)),
                (1073795046UL, new Vector3(4.979f, -38f, -182.021f)),
                (1073795053UL, new Vector3(17.000f, -38f, -187.000f)),
            ];
            (ulong Id, Vector3 Pos)[] wave3 =
            [
                (1073795045UL, new Vector3(10.990f, -38f, -176.010f)),
                (1073795048UL, new Vector3(4.979f, -38f, -157.979f)),
                (1073795049UL, new Vector3(17.000f, -38f, -153.000f)),
                (1073795051UL, new Vector3(34.000f, -38f, -170.006f)),
            ];

            EntitySnapshot[] BuildEntities((ulong Id, Vector3 Pos)[] activeWave, bool casting)
            {
                var list = new List<EntitySnapshot> { boss };
                foreach (var (id, pos) in wave1.Concat(wave2).Concat(wave3))
                {
                    var isCast = casting && activeWave.Any(w => w.Id == id);
                    list.Add(MakeNpc(id, TeapotDataId, pos, isCasting: isCast, castActionId: isCast ? 36723u : 0u,
                        castRemainingMs: isCast ? 1700L : 0L, castTotalMs: isCast ? 1700L : 0L, castLocation: pos));
                }
                return list.ToArray();
            }

            // Wave 1 casts at t=74.261s
            var f1 = MakeFrame(74_261L, 1UL, playerPos, BuildEntities(wave1, true),
                wave1.Select((w, i) => new CombatEvent(CombatEventKind.CastStarted, w.Id, 36723u, 74_261L, SourceOrdinal: 3, SourceSequence: (ulong)(i + 1))).ToArray());
            multi.SyncActiveBoss(in f1);
            var module = multi.ActiveBossModule!;
            var w1 = tracker.ProcessFrame(in f1, activeModule: module);
            module.Update(in w1);

            // Wave 2 casts at t=79.269s
            var f2 = MakeFrame(79_269L, 2UL, playerPos, BuildEntities(wave2, true),
                wave2.Select((w, i) => new CombatEvent(CombatEventKind.CastStarted, w.Id, 36723u, 79_269L, SourceOrdinal: 3, SourceSequence: (ulong)(10 + i))).ToArray());
            var w2 = tracker.ProcessFrame(in f2, activeModule: module);
            module.Update(in w2);

            // Wave 3 casts at t=84.282s (while Wave 1 is active and Wave 2 is about to activate)
            var f3 = MakeFrame(84_282L, 3UL, playerPos, BuildEntities(wave3, true),
                wave3.Select((w, i) => new CombatEvent(CombatEventKind.CastStarted, w.Id, 36723u, 84_282L, SourceOrdinal: 3, SourceSequence: (ulong)(20 + i))).ToArray());
            var w3 = tracker.ProcessFrame(in f3, activeModule: module);
            sink.BeginFrame(w3.NowSec);
            module.Update(in w3);
            module.Emit(in w3, sink);

            // Wave 1 (5) + Wave 2 (4) = 9 active hazards; Wave 3 (4) deferred to FutureHazards so arena stays solvable.
            Assert.Equal(9, sink.Hazards.Length);
            Assert.Equal(4, sink.FutureHazards.Length);

            // Player standing in an active Wave 1 spot still gets an emergency escape outside all 9 W1+W2 circles:
            var resActive = SolveFromSink(sink, new Vector2(playerPos.X, playerPos.Z), w3.NowSec);
            Assert.True(resActive.PlanNeedsMove);
            foreach (var h in sink.Hazards)
            {
                Assert.True(h.SignedDistance(resActive.TargetPoint) >= LiveUserLikeConfig.SafetyMarginYalms - 0.02f,
                    $"Expected safe escape outside W1+W2, got {resActive.TargetPoint} (sdf={h.SignedDistance(resActive.TargetPoint):F2}y).");
            }

            // Wave 1 clears via PAT 4573 at t=90.327s -> Wave 3 promotes into active hazards alongside Wave 2 (4 + 4 = 8).
            var f4 = MakeFrame(90_327L, 4UL, new Vector3(resActive.TargetPoint.X, -38f, resActive.TargetPoint.Y), BuildEntities([], false),
                wave1.Select((w, i) => new CombatEvent(CombatEventKind.PlayActionTimeline, w.Id, 4573u, 90_327L, SourceOrdinal: 2, SourceSequence: (ulong)(30 + i))).ToArray());
            var w4 = tracker.ProcessFrame(in f4, activeModule: module);
            sink.BeginFrame(w4.NowSec);
            module.Update(in w4);
            module.Emit(in w4, sink);

            Assert.Equal(8, sink.Hazards.Length);
            Assert.Equal(0, sink.FutureHazards.Length);

            var resAfterClear = SolveFromSink(sink, resActive.TargetPoint, w4.NowSec);
            Assert.NotEqual(SolveTier.Unavoidable, resAfterClear.Tier);
            foreach (var h in sink.Hazards)
            {
                Assert.True(h.SignedDistance(resAfterClear.TargetPoint) >= LiveUserLikeConfig.SafetyMarginYalms - 0.02f,
                    $"Expected safe escape outside W2+W3, got {resAfterClear.TargetPoint} (sdf={h.SignedDistance(resAfterClear.TargetPoint):F2}y).");
            }
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Boss2PipedPourFallbackTracksHelperFromActionEffect36724AndClearsAfter8Ticks()
    {
        using var loaded = LoadStrayboroughScript(out var cacheDir);
        try
        {
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            var boss = MakeNpc(Boss2EntityId, Boss2DataId, new Vector3(16.983f, -38f, -178.515f), isTargetable: true, isHostile: true);
            var helperPos = new Vector3(29.021f, -38f, -157.979f);
            var helper = MakeNpc(1073795067UL, HelperDataId, helperPos);
            var playerPos = new Vector3(28.220f, -38f, -159.537f);

            // Simulate late-join: 36723 missed, 8 ticks of 36724 arrive every 1.05s.
            EncounterModule? module = null;
            for (var tick = 0; tick < 8; tick++)
            {
                var nowMs = 82_542L + tick * 1_050L;
                var frame = MakeFrame(nowMs, (ulong)(tick + 1), playerPos, [boss, helper],
                    [new CombatEvent(CombatEventKind.ActionEffect, 1073795067UL, 36724u, nowMs, SourceOrdinal: 2, SourceSequence: (ulong)(tick + 1), TargetObjectId: LocalPlayerId)]);
                if (module is null)
                {
                    multi.SyncActiveBoss(in frame);
                    module = multi.ActiveBossModule!;
                }
                var world = tracker.ProcessFrame(in frame, activeModule: module);
                sink.BeginFrame(world.NowSec);
                module.Update(in world);
                module.Emit(in world, sink);

                if (tick < 7)
                    Assert.Equal(1, sink.Hazards.Length);
                else
                    Assert.Equal(0, sink.Hazards.Length);
            }
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Boss2TricksomeTreat36720EmitsOwned19yCircleAndSuppressesAutoHazardSensor()
    {
        using var loaded = LoadStrayboroughScript(out var cacheDir);
        try
        {
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            var boss = MakeNpc(Boss2EntityId, Boss2DataId, new Vector3(16.983f, -38f, -170.001f), isTargetable: true, isHostile: true);
            var cupPos = new Vector3(8.5f, -38f, -173.5f);
            var cup = MakeNpc(1073795056UL, 16850u, cupPos,
                isCasting: true, castActionId: 36720u, castRemainingMs: 2700L, castTotalMs: 2700L, castLocation: cupPos);
            var playerPos = new Vector3(19.338f, -38f, -161.767f);

            var frame = MakeFrame(27_713L, 1UL, playerPos, [boss, cup],
                [new CombatEvent(CombatEventKind.CastStarted, cup.ObjectId, 36720u, 27_713L, SourceOrdinal: 3, SourceSequence: 1)]);
            multi.SyncActiveBoss(in frame);
            var module = multi.ActiveBossModule!;
            var world = tracker.ProcessFrame(in frame, activeModule: module);
            sink.BeginFrame(world.NowSec);
            module.Update(in world);
            module.Emit(in world, sink);

            Assert.Single(sink.Hazards.ToArray());
            Assert.Equal(19f, sink.Hazards[0].Param1);
            Assert.Contains(36720u, sink.EngineOwnedActionIds.ToArray());

            var fakeData = CreateFakeActionGeometryData(new Dictionary<uint, ActionGeometryInfo>
            {
                [36720u] = new ActionGeometryInfo(CastType: 2, EffectRange: 19, XAxisModifier: 0, Range: 0, TargetArea: false),
            });
            var sensor = new AutoHazardSensor(fakeData);
            var autoHazards = new HazardPrimitive[16];
            var autoCount = sensor.SenseHazards(
                in frame, autoHazards, world.NowSec,
                sensorPolicy: ScriptSensorPolicy.FullGeneric,
                engineOwnedActionIds: sink.EngineOwnedActionIds,
                engineOwnedHeadmarkerIds: sink.EngineOwnedHeadmarkerIds,
                engineOwnedTetherIds: sink.EngineOwnedTetherIds);
            Assert.Equal(0, autoCount);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Boss3Fleshbuster37148DirectsLivingPlayerToGhostPanelThenAvoidsPanelsOnceGhostly()
    {
        using var loaded = LoadStrayboroughScript(out var cacheDir);
        try
        {
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            var bossPos = new Vector3(148f, -26f, -463.5f);
            // Exact log player position in 0044 at Fleshbuster #1 (t=94.826s), without Ghostly Guise (3949).
            var playerPos = new Vector3(150.721f, -28f, -424.978f);

            var bossIdle = MakeNpc(Boss3EntityId, Boss3DataId, bossPos, isTargetable: true, isHostile: true);
            var initFrame = MakeFrame(37_827L, 1UL, playerPos, [bossIdle],
            [
                new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00020001u, 37_827L, SourceOrdinal: 2, SourceSequence: 1, AuxiliaryValue: 12u),
                new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00020001u, 37_827L, SourceOrdinal: 2, SourceSequence: 2, AuxiliaryValue: 13u),
                new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00020001u, 37_827L, SourceOrdinal: 2, SourceSequence: 3, AuxiliaryValue: 14u),
                new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00020001u, 37_827L, SourceOrdinal: 2, SourceSequence: 4, AuxiliaryValue: 15u),
            ]);
            multi.SyncActiveBoss(in initFrame);
            var module = multi.ActiveBossModule;
            Assert.NotNull(module);
            tracker.ProcessFrame(in initFrame, activeModule: module);

            // Fleshbuster (37148) starts casting (7.7s) while player is living (no 3949).
            var bossCast = MakeNpc(Boss3EntityId, Boss3DataId, bossPos, isTargetable: true, isHostile: true,
                isCasting: true, castActionId: 37148u, castRemainingMs: 7700L, castTotalMs: 7700L, castLocation: bossPos);
            var castFrame = MakeFrame(94_826L, 2UL, playerPos, [bossCast],
                [new CombatEvent(CombatEventKind.CastStarted, Boss3EntityId, 37148u, 94_826L, SourceOrdinal: 3, SourceSequence: 1)]);

            var worldCast = tracker.ProcessFrame(in castFrame, activeModule: module);
            sink.BeginFrame(worldCast.NowSec);
            module!.Update(in worldCast);
            module.Emit(in worldCast, sink);

            Assert.Contains(37148u, sink.EngineOwnedActionIds.ToArray());
            Assert.True(sink.HasGoal, "Living player must receive mandatory SoakDisk goal to step on a ghost panel during Fleshbuster.");
            Assert.Equal(GoalHintKind.SoakDisk, sink.LastGoalHintKind);
            var expectedSePanel = new Vector2(158f, -423f);
            Assert.Equal(expectedSePanel, sink.Goal.TargetPosition);

            var solveToPanel = SolveFromSink(sink, new Vector2(playerPos.X, playerPos.Z), worldCast.NowSec);
            Assert.True(solveToPanel.PlanNeedsMove);
            Assert.NotEqual(SolveTier.Unavoidable, solveToPanel.Tier);
            Assert.True(Vector2.Distance(solveToPanel.TargetPoint, expectedSePanel) <= 1.55f,
                $"Expected solver target onto SE ghost panel (158, -423), got {solveToPanel.TargetPoint}.");

            // Player steps onto SE panel and gains Ghostly Guise (3949).
            var onPanelPos = new Vector3(156.9f, -28f, -423.8f);
            var ghostFrame = MakeFrame(99_586L, 3UL, onPanelPos, [bossCast],
                [new CombatEvent(CombatEventKind.StatusApplied, 0UL, 3949u, 99_586L, SourceOrdinal: 2, SourceSequence: 20, TargetObjectId: LocalPlayerId)],
                statuses: [new StatusSnapshot(LocalPlayerId, 3949u, 0UL, 0L, 0) { IsPermanent = true }]);

            var worldGhost = tracker.ProcessFrame(in ghostFrame, activeModule: module);
            sink.BeginFrame(worldGhost.NowSec);
            module.Update(in worldGhost);
            module.Emit(in worldGhost, sink);

            Assert.False(sink.HasGoal, "Once Ghostly Guise (3949) is active, panel SoakDisk goal must clear.");
            Assert.Equal(4, sink.Hazards.Length);

            var solveOffPanel = SolveFromSink(sink, new Vector2(onPanelPos.X, onPanelPos.Z), worldGhost.NowSec);
            Assert.NotEqual(SolveTier.Unavoidable, solveOffPanel.Tier);
            foreach (var h in sink.Hazards)
            {
                Assert.True(h.SignedDistance(solveOffPanel.TargetPoint) >= LiveUserLikeConfig.SafetyMarginYalms - 0.02f,
                    $"Ghostly player must step clear of toggle panel {h.Origin} (sdf={h.SignedDistance(solveOffPanel.TargetPoint):F2}y).");
            }
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Boss3Ghostduster37145And37146DirectsGhostlyPlayerToClearPanelThenAvoidsPanelsWhileSpreading()
    {
        using var loaded = LoadStrayboroughScript(out var cacheDir);
        try
        {
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            var bossPos = new Vector3(148f, -26f, -463.5f);
            // Exact log positions in 0044 at Ghostduster (t=54.230s), player currently HAS 3949.
            var playerPos = new Vector3(154.969f, -28f, -425.672f);
            var ally1Pos = new Vector3(149.703f, -28f, -432.647f);
            var ally2Pos = new Vector3(142.107f, -28f, -439.628f);
            var ally3Pos = new Vector3(156.603f, -28f, -438.837f);

            var party = new[]
            {
                MakePartyMember(0, LocalPlayerId, playerPos),
                MakePartyMember(1, Ally1Id, ally1Pos),
                MakePartyMember(2, Ally2Id, ally2Pos),
                MakePartyMember(3, Ally3Id, ally3Pos),
            };

            var bossCast = MakeNpc(Boss3EntityId, Boss3DataId, bossPos, isTargetable: true, isHostile: true,
                isCasting: true, castActionId: 37145u, castRemainingMs: 7700L, castTotalMs: 7700L, castLocation: bossPos);
            var spreadH0 = MakeNpc(1073795458UL, HelperDataId, new Vector3(148f, -28f, -433f),
                isCasting: true, castActionId: 37146u, castRemainingMs: 7700L, castTotalMs: 7700L, castTargetId: LocalPlayerId, castLocation: playerPos);
            var spreadH1 = MakeNpc(1073795459UL, HelperDataId, new Vector3(148f, -28f, -433f),
                isCasting: true, castActionId: 37146u, castRemainingMs: 7700L, castTotalMs: 7700L, castTargetId: Ally1Id, castLocation: ally1Pos);
            var spreadH2 = MakeNpc(1073795456UL, HelperDataId, new Vector3(148f, -28f, -433f),
                isCasting: true, castActionId: 37146u, castRemainingMs: 7700L, castTotalMs: 7700L, castTargetId: Ally2Id, castLocation: ally2Pos);
            var spreadH3 = MakeNpc(1073795457UL, HelperDataId, new Vector3(148f, -28f, -433f),
                isCasting: true, castActionId: 37146u, castRemainingMs: 7700L, castTotalMs: 7700L, castTargetId: Ally3Id, castLocation: ally3Pos);

            EntitySnapshot[] entities =
            [
                bossCast,
                MakeAlly(Ally1Id, ally1Pos),
                MakeAlly(Ally2Id, ally2Pos),
                MakeAlly(Ally3Id, ally3Pos),
                spreadH0, spreadH1, spreadH2, spreadH3,
            ];

            CombatEvent[] castEvents =
            [
                new(CombatEventKind.StatusApplied, 0UL, 3949u, 40_660L, SourceOrdinal: 2, SourceSequence: 1, TargetObjectId: LocalPlayerId),
                new(CombatEventKind.Headmarker, LocalPlayerId, 196u, 54_159L, SourceOrdinal: 2, SourceSequence: 2, TargetObjectId: LocalPlayerId),
                new(CombatEventKind.CastStarted, Boss3EntityId, 37145u, 54_230L, SourceOrdinal: 3, SourceSequence: 1),
                new(CombatEventKind.CastStarted, spreadH0.ObjectId, 37146u, 54_230L, SourceOrdinal: 3, SourceSequence: 2, TargetObjectId: LocalPlayerId),
                new(CombatEventKind.CastStarted, spreadH1.ObjectId, 37146u, 54_230L, SourceOrdinal: 3, SourceSequence: 3, TargetObjectId: Ally1Id),
                new(CombatEventKind.CastStarted, spreadH2.ObjectId, 37146u, 54_230L, SourceOrdinal: 3, SourceSequence: 4, TargetObjectId: Ally2Id),
                new(CombatEventKind.CastStarted, spreadH3.ObjectId, 37146u, 54_230L, SourceOrdinal: 3, SourceSequence: 5, TargetObjectId: Ally3Id),
            ];

            var frame1 = MakeFrame(54_230L, 1UL, playerPos, entities, castEvents, party,
                statuses: [new StatusSnapshot(LocalPlayerId, 3949u, 0UL, 0L, 0) { IsPermanent = true }]);
            multi.SyncActiveBoss(in frame1);
            var module = multi.ActiveBossModule!;
            var world1 = tracker.ProcessFrame(in frame1, activeModule: module);
            sink.BeginFrame(world1.NowSec);
            module.Update(in world1);
            module.Emit(in world1, sink);

            Assert.True(sink.HasGoal, "Ghostly player must receive mandatory SoakDisk goal to remove 3949 during Ghostduster.");
            Assert.Equal(GoalHintKind.SoakDisk, sink.LastGoalHintKind);
            var expectedSePanel = new Vector2(158f, -423f);
            Assert.Equal(expectedSePanel, sink.Goal.TargetPosition);
            Assert.Contains(196u, sink.EngineOwnedHeadmarkerIds.ToArray());

            var solveClear = SolveFromSink(sink, new Vector2(playerPos.X, playerPos.Z), world1.NowSec);
            Assert.NotEqual(SolveTier.Unavoidable, solveClear.Tier);
            Assert.True(Vector2.Distance(solveClear.TargetPoint, expectedSePanel) <= 1.55f,
                $"Expected solver to move ghostly player onto SE panel (158, -423) to remove 3949, got {solveClear.TargetPoint}.");

            // Player removes 3949 at t=57.509s: must now avoid all 4 panels AND stay spread from the 3 allies.
            var clearedPos = new Vector3(158.1f, -28f, -422.8f);
            var frame2 = MakeFrame(57_509L, 2UL, clearedPos, entities,
                [new CombatEvent(CombatEventKind.StatusRemoved, 0UL, 3949u, 57_509L, SourceOrdinal: 2, SourceSequence: 10, TargetObjectId: LocalPlayerId)],
                party, statuses: Array.Empty<StatusSnapshot>());
            var world2 = tracker.ProcessFrame(in frame2, activeModule: module);
            sink.BeginFrame(world2.NowSec);
            module.Update(in world2);
            module.Emit(in world2, sink);

            Assert.False(sink.HasGoal, "After losing 3949, SoakDisk goal must clear.");
            // 3 ally spread circles (37146) + 4 ghost panel avoid circles = 7 hazards.
            Assert.Equal(7, sink.Hazards.Length);

            var solveSpread = SolveFromSink(sink, new Vector2(clearedPos.X, clearedPos.Z), world2.NowSec);
            Assert.NotEqual(SolveTier.Unavoidable, solveSpread.Tier);
            foreach (var h in sink.Hazards)
            {
                Assert.True(h.SignedDistance(solveSpread.TargetPoint) >= LiveUserLikeConfig.SafetyMarginYalms - 0.02f,
                    $"Living player must avoid both 37146 spreads and toggle panels (origin={h.Origin}, sdf={h.SignedDistance(solveSpread.TargetPoint):F2}y).");
            }
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Boss3PoltergeistWallAndTether57FirstAcquiresGhostInQuadrantThenStretchesAndSuppressesAutoTether()
    {
        using var loaded = LoadStrayboroughScript(out var cacheDir);
        try
        {
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            var bossPos = new Vector3(148f, -26f, -463.5f);
            // Exact log coordinates from 0044 t=36.837..44.068s (NW quadrant, tethered by ghost 1073795504).
            var playerPos = new Vector3(141.335f, -28f, -436.409f);
            var ghostPos = new Vector3(133.5f, -28f, -441.5f);
            const ulong ghostId = 1073795504UL;

            var boss = MakeNpc(Boss3EntityId, Boss3DataId, bossPos, isTargetable: true, isHostile: true);
            var ghostBad = MakeNpc(ghostId, GhostAddDataId, ghostPos,
                isCasting: true, castActionId: 39607u, castRemainingMs: 9700L, castTotalMs: 9700L,
                castTargetId: LocalPlayerId);

            // Step 0 (t=37.068s): Wall up (MapEffect 11 = 0x00800040) and bad tether 57 attached, BEFORE panels (MapEffect 12..15) appear at 37.827s.
            // Living player behind solid wall must NOT receive a conflicting StayOutside goal/hazard across the wall.
            var frame0 = MakeFrame(37_068L, 1UL, playerPos, [boss, ghostBad],
            [
                new(CombatEventKind.MapEffect, 0UL, 0x00800040u, 33_974L, SourceOrdinal: 2, SourceSequence: 1, AuxiliaryValue: 11u),
                new(CombatEventKind.Tether, ghostId, 57u, 36_837L, SourceOrdinal: 2, SourceSequence: 2, TargetObjectId: LocalPlayerId),
                new(CombatEventKind.CastStarted, ghostId, 39607u, 37_068L, SourceOrdinal: 3, SourceSequence: 1, TargetObjectId: LocalPlayerId),
            ]);
            multi.SyncActiveBoss(in frame0);
            var module = multi.ActiveBossModule!;
            var world0 = tracker.ProcessFrame(in frame0, activeModule: module);
            sink.BeginFrame(world0.NowSec);
            module.Update(in world0);
            module.Emit(in world0, sink);

            Assert.False(sink.HasGoal, "Living player behind solid Poltergeist wall must not be told to stretch tether before ghost panels appear.");
            Assert.Equal(0, sink.Hazards.Length);

            // Step 1 (t=37.827s): Panels appear (12..15 = 0x00020001), player still has NO 3949.
            var frame1 = MakeFrame(37_827L, 2UL, playerPos, [boss, ghostBad],
            [
                new(CombatEventKind.MapEffect, 0UL, 0x00020001u, 37_827L, SourceOrdinal: 2, SourceSequence: 3, AuxiliaryValue: 12u),
            ]);
            var world1 = tracker.ProcessFrame(in frame1, activeModule: module);
            sink.BeginFrame(world1.NowSec);
            module.Update(in world1);
            module.Emit(in world1, sink);

            // Must target NW quadrant panel (138, -443) first instead of emitting conflicting StayOutside across solid wall.
            Assert.True(sink.HasGoal);
            Assert.Equal(GoalHintKind.SoakDisk, sink.LastGoalHintKind);
            Assert.Equal(new Vector2(138f, -443f), sink.Goal.TargetPosition);
            Assert.Contains(57u, sink.EngineOwnedTetherIds.ToArray());
            Assert.Contains(1u, sink.EngineOwnedTetherIds.ToArray());

            // AutoHazardSensor must emit 0 fake tether capsules for owned tethers 57/1.
            var sensor = new AutoHazardSensor(CreateFakeActionGeometryData(new Dictionary<uint, ActionGeometryInfo>()));
            var autoHazards = new HazardPrimitive[16];
            var autoCount = sensor.SenseHazards(
                in frame1, autoHazards, world1.NowSec,
                sensorPolicy: ScriptSensorPolicy.FullGeneric,
                engineOwnedActionIds: sink.EngineOwnedActionIds,
                engineOwnedHeadmarkerIds: sink.EngineOwnedHeadmarkerIds,
                engineOwnedTetherIds: sink.EngineOwnedTetherIds);
            Assert.Equal(0, autoCount);

            // Step 2: Player steps onto NW panel and gains 3949 -> now StayOutside (20y from ghost) activates.
            var afterPanelPos = new Vector3(138.3f, -28f, -441.4f);
            var frame2 = MakeFrame(40_660L, 3UL, afterPanelPos, [boss, ghostBad],
                [new CombatEvent(CombatEventKind.StatusApplied, 0UL, 3949u, 40_660L, SourceOrdinal: 2, SourceSequence: 10, TargetObjectId: LocalPlayerId)],
                statuses: [new StatusSnapshot(LocalPlayerId, 3949u, 0UL, 0L, 0) { IsPermanent = true }]);
            var world2 = tracker.ProcessFrame(in frame2, activeModule: module);
            sink.BeginFrame(world2.NowSec);
            module.Update(in world2);
            module.Emit(in world2, sink);

            Assert.True(sink.HasGoal);
            Assert.Equal(GoalHintKind.StayOutside, sink.LastGoalHintKind);
            var solveStretch = SolveFromSink(sink, new Vector2(afterPanelPos.X, afterPanelPos.Z), world2.NowSec);
            Assert.True(solveStretch.Tier != SolveTier.Unavoidable,
                $"Unexpected Unavoidable: now={world2.NowSec:F2}, target={solveStretch.TargetPoint}, minSdf={solveStretch.TargetMinHazardSdf:F2}, goal={sink.Goal.Kind}({sink.Goal.TargetPosition},r={sink.Goal.MinRangeYalms:F1},dl={sink.Goal.DeadlineSec:F2}), haz=[{string.Join("; ", sink.Hazards.ToArray().Select(h => $"{h.Origin} r={h.Param1:F1} [{h.StartSec:F2}..{h.EndSec:F2}]"))}]");
            Assert.True(Vector2.Distance(solveStretch.TargetPoint, new Vector2(ghostPos.X, ghostPos.Z)) >= 19.5f,
                $"Expected ghostly player to stretch tether >=20y from ghost, got {solveStretch.TargetPoint}.");

            // Step 3: Tether transitions to good tether 1 -> StayOutside goal clears.
            var ghostGood = MakeNpc(ghostId, GhostAddDataId, ghostPos,
                isCasting: true, castActionId: 39607u, castRemainingMs: 2500L, castTotalMs: 9700L,
                castTargetId: LocalPlayerId);
            var frame3 = MakeFrame(44_068L, 4UL, new Vector3(150.933f, -28f, -428.199f), [boss, ghostGood],
                [new CombatEvent(CombatEventKind.Tether, ghostId, 1u, 44_068L, SourceOrdinal: 2, SourceSequence: 20, TargetObjectId: LocalPlayerId)],
                statuses: [new StatusSnapshot(LocalPlayerId, 3949u, 0UL, 0L, 0) { IsPermanent = true }]);
            var world3 = tracker.ProcessFrame(in frame3, activeModule: module);
            sink.BeginFrame(world3.NowSec);
            module.Update(in world3);
            module.Emit(in world3, sink);

            Assert.False(sink.HasGoal, "Good tether (1) must stop emitting StayOutside goal.");

            // Step 4: Tether breaks (TetherId == 0) and wall drops (MapEffect 11 = 0x00080004) -> all wall panel hazards clear.
            var frame4 = MakeFrame(47_552L, 5UL, new Vector3(154.969f, -28f, -425.672f), [boss],
            [
                new(CombatEventKind.TetherBroken, ghostId, 0u, 46_880L, SourceOrdinal: 2, SourceSequence: 30),
                new(CombatEventKind.MapEffect, 0UL, 0x00080004u, 47_552L, SourceOrdinal: 2, SourceSequence: 31, AuxiliaryValue: 11u),
            ], statuses: [new StatusSnapshot(LocalPlayerId, 3949u, 0UL, 0L, 0) { IsPermanent = true }]);
            var world4 = tracker.ProcessFrame(in frame4, activeModule: module);
            sink.BeginFrame(world4.NowSec);
            module.Update(in world4);
            module.Emit(in world4, sink);

            Assert.False(sink.HasGoal);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Boss1MarchingDolls36534_EmitsMovingChargeRectsAndAvoidsHeadOnCollision()
    {
        using var loaded = LoadStrayboroughScript(out var cacheDir);
        try
        {
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            const ulong boss1Id = 0x40000111UL;
            const uint boss1DataId = 0x4183u;
            const ulong dollId = 1073749460UL;
            var boss = MakeNpc(boss1Id, boss1DataId, new Vector3(0f, 0f, 150f), isTargetable: true, isHostile: true);
            var doll0 = MakeNpc(dollId, HelperDataId, new Vector3(-14.01f, 0f, 153.75f)) with { FacingRadians = 1.464f };
            var doll1 = MakeNpc(dollId, HelperDataId, new Vector3(-13.37f, 0f, 153.82f)) with { FacingRadians = 1.464f };
            var playerPos = new Vector3(-5.3f, 0f, 154.9f);

            var f0 = MakeFrame(44_641L, 1UL, playerPos, [boss, doll0],
                [new CombatEvent(CombatEventKind.ActionEffect, dollId, 36534u, 44_641L, 1, 1UL) { EffectPositionYalms = new Vector3(-14.01f, 0f, 153.75f) }]);
            multi.SyncActiveBoss(in f0);
            var module = multi.ActiveBossModule!;
            var w0 = tracker.ProcessFrame(in f0, activeModule: module);
            sink.BeginFrame(w0.NowSec);
            module.Update(in w0);
            module.Emit(in w0, sink);

            Assert.Contains(36534u, sink.EngineOwnedActionIds.ToArray());
            Assert.Single(sink.Hazards.ToArray());

            // Second tick calibrates velocity heading and extends ahead of the doll.
            var f1 = MakeFrame(44_817L, 2UL, playerPos, [boss, doll1],
                [new CombatEvent(CombatEventKind.ActionEffect, dollId, 36534u, 44_817L, 1, 2UL) { EffectPositionYalms = new Vector3(-13.37f, 0f, 153.82f) }]);
            var w1 = tracker.ProcessFrame(in f1, activeModule: module);
            sink.BeginFrame(w1.NowSec);
            module.Update(in w1);
            module.Emit(in w1, sink);
            Assert.Single(sink.Hazards.ToArray());
            var charge = sink.Hazards[0];
            Assert.Equal(HazardKind.Rect, charge.Kind);
            Assert.Equal(36534u, sink.Hazards[0].ActionId);
            Assert.True(charge.SignedDistance(new Vector2(-10.5f, 154.1f)) < 0f);

            // Hit (TargetObjectId != 0) clears the stopped doll immediately.
            var fHit = MakeFrame(45_000L, 3UL, playerPos, [boss, doll1],
                [new CombatEvent(CombatEventKind.ActionEffect, dollId, 36534u, 45_000L, 1, 3UL, TargetObjectId: LocalPlayerId)]);
            var wHit = tracker.ProcessFrame(in fHit, activeModule: module);
            sink.BeginFrame(wHit.NowSec);
            module.Update(in wHit);
            module.Emit(in wHit, sink);
            Assert.Empty(sink.Hazards.ToArray());
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Boss2TeaAwhirl_ForecastsPossessedTeacupDestinationsBefore36720CastAndIgnoresIdleTeacup()
    {
        using var loaded = LoadStrayboroughScript(out var cacheDir);
        try
        {
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            const ulong boss2Id = 0x40000222UL;
            const uint boss2DataId = 0x41CAu;
            const ulong cup1Id = 1073749534UL;
            const ulong cup2Id = 1073749535UL;
            const ulong idleCupId = 1073749533UL;
            var boss = MakeNpc(boss2Id, boss2DataId, new Vector3(17f, -38f, -170f), isTargetable: true, isHostile: true);
            var cup1Entry = MakeNpc(cup1Id, 16850u, new Vector3(0f, -38f, -170f));
            var cup2Entry = MakeNpc(cup2Id, 16850u, new Vector3(34f, -38f, -170f));
            var idleCup = MakeNpc(idleCupId, 16850u, new Vector3(17f, -38f, -170f));
            var playerPos = new Vector3(14.05f, -38f, -164.62f);

            var f0 = MakeFrame(47_061L, 1UL, playerPos, [boss, cup1Entry, cup2Entry, idleCup],
            [
                new(CombatEventKind.CastStarted, cup1Id, 36721u, 47_061L, 1, 1UL) { EffectPositionYalms = new Vector3(0f, -38f, -170f) },
                new(CombatEventKind.CastStarted, cup2Id, 36721u, 47_061L, 1, 2UL) { EffectPositionYalms = new Vector3(34f, -38f, -170f) },
                new(CombatEventKind.CastStarted, boss2Id, 36717u, 47_400L, 1, 3UL),
            ]);
            multi.SyncActiveBoss(in f0);
            var module = multi.ActiveBossModule!;
            var w0 = tracker.ProcessFrame(in f0, activeModule: module);
            sink.BeginFrame(w0.NowSec);
            module.Update(in w0);
            module.Emit(in w0, sink);
            Assert.Empty(sink.Hazards.ToArray());

            // 36717 finishes and both possessed teacups teleport to their final 19y explosion spots 12s early.
            var cup1Dest = MakeNpc(cup1Id, 16850u, new Vector3(8.5f, -38f, -156.5f));
            var cup2Dest = MakeNpc(cup2Id, 16850u, new Vector3(25.5f, -38f, -183.5f));
            var f1 = MakeFrame(53_336L, 2UL, playerPos, [boss, cup1Dest, cup2Dest, idleCup],
                [new CombatEvent(CombatEventKind.CastFinished, boss2Id, 36717u, 53_169L, 1, 4UL)]);
            var w1 = tracker.ProcessFrame(in f1, activeModule: module);
            sink.BeginFrame(w1.NowSec);
            module.Update(in w1);
            module.Emit(in w1, sink);

            Assert.Equal(2, sink.Hazards.Length);
            Assert.All(sink.Hazards.ToArray(), h => Assert.Equal(19f, h.Param1));
            Assert.Contains(sink.Hazards.ToArray(), h => Vector2.Distance(h.Origin, new Vector2(8.5f, -156.5f)) < 0.1f);
            Assert.Contains(sink.Hazards.ToArray(), h => Vector2.Distance(h.Origin, new Vector2(25.5f, -183.5f)) < 0.1f);
            Assert.DoesNotContain(sink.Hazards.ToArray(), h => Vector2.Distance(h.Origin, new Vector2(17f, -170f)) < 0.1f);

            // Both 36720 casts finish -> clean.
            var f2 = MakeFrame(68_336L, 3UL, playerPos, [boss, cup1Dest, cup2Dest, idleCup],
            [
                new(CombatEventKind.CastFinished, cup1Id, 36720u, 68_336L, 1, 5UL),
                new(CombatEventKind.CastFinished, cup2Id, 36720u, 68_336L, 1, 6UL),
            ]);
            var w2 = tracker.ProcessFrame(in f2, activeModule: module);
            sink.BeginFrame(w2.NowSec);
            module.Update(in w2);
            module.Emit(in w2, sink);
            Assert.Empty(sink.Hazards.ToArray());
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Boss3GhostPanelsCenterPlusMinus10_GuidesDeepInsidePanelAndGuardsGoodTetherFromGapCloser()
    {
        using var loaded = LoadStrayboroughScript(out var cacheDir);
        try
        {
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            var bossPos = new Vector3(148f, -26f, -463.5f);
            var ghostPos = new Vector3(163.5f, -28f, -445.5f);
            const ulong ghostId = 1073749685UL;
            var playerPos = new Vector3(156.18f, -28f, -440.9f); // 0018 exact stuck point outside true NE panel

            var boss = MakeNpc(Boss3EntityId, Boss3DataId, bossPos, isTargetable: true, isHostile: true);
            var ghost = MakeNpc(ghostId, GhostAddDataId, ghostPos,
                isCasting: true, castActionId: 39607u, castRemainingMs: 9000L, castTotalMs: 9700L, castTargetId: LocalPlayerId);

            var f0 = MakeFrame(38_059L, 1UL, playerPos, [boss, ghost],
            [
                new(CombatEventKind.MapEffect, 0UL, 0x00800040u, 34_243L, 2, 1, AuxiliaryValue: 11u),
                new(CombatEventKind.MapEffect, 0UL, 0x00020001u, 38_059L, 2, 2, AuxiliaryValue: 12u),
                new(CombatEventKind.Tether, ghostId, 57u, 36_909L, 2, 3, TargetObjectId: LocalPlayerId),
            ]);
            multi.SyncActiveBoss(in f0);
            var module = multi.ActiveBossModule!;
            var w0 = tracker.ProcessFrame(in f0, activeModule: module);
            sink.BeginFrame(w0.NowSec);
            module.Update(in w0);
            module.Emit(in w0, sink);

            Assert.True(sink.HasGoal);
            Assert.Equal(new Vector2(158f, -443f), sink.Goal.TargetPosition);
            Assert.True(sink.Goal.MaxRangeYalms <= 0.95f);

            // Good tether (1) keeps a soft-barrier circle without forcing movement.
            var stretchedPos = new Vector3(141f, -28f, -443f);
            var fGood = MakeFrame(45_000L, 2UL, stretchedPos, [boss, ghost],
            [
                new(CombatEventKind.StatusApplied, 0UL, 3949u, 44_000L, 2, 4, TargetObjectId: LocalPlayerId),
                new(CombatEventKind.Tether, ghostId, 1u, 44_800L, 2, 5, TargetObjectId: LocalPlayerId),
            ], statuses: [new StatusSnapshot(LocalPlayerId, 3949u, 0UL, 0L, 0) { IsPermanent = true }]);
            var wGood = tracker.ProcessFrame(in fGood, activeModule: module);
            sink.BeginFrame(wGood.NowSec);
            module.Update(in wGood);
            module.Emit(in wGood, sink);

            Assert.False(sink.HasGoal);
            Assert.Contains(sink.Hazards.ToArray(), h => h.Kind == HazardKind.Circle && h.Param1 >= 18f);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }
}
