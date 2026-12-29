using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// GitHub Issue #348 佐迪亚克歼灭战（t01zodiark, Territory 992）回归测试：
/// 复现真实战斗日志中的范式（26568/26559）与星极超流旋转（26159/28361 顺时针、26160 逆时针）
/// 全部 8 组贝希摩斯（26566）与大蟒（26567）坐标与时序，验证延迟 StartSec、归属抑制、
/// 求解器避险目标点、状态清理、27490 死刑（Icon 218）与 26588 仇恨分摊（Icon 316）。
/// </summary>
public sealed class Issue348ZodiarkRegressionTests
{
    private const uint TerritoryZodiark = 992u;
    private const uint BossDataId = 12876u;
    private const uint HelperDataId = 9020u;

    private const uint AidParadigmRotated = 26559u;
    private const uint AidParadigmUnrotated = 26568u;
    private const uint AidAstralFlowCw1 = 26159u;
    private const uint AidAstralFlowCw2 = 28361u;
    private const uint AidAstralFlowCcw = 26160u;
    private const uint AidBehemothResolve = 26566u;
    private const uint AidSnakeResolve = 26567u;
    private const uint AidAniaTankbuster = 27490u;
    private const uint AidStyxStack = 26588u;
    private const uint IconAnia = 218u;
    private const uint IconStyx = 316u;
    private const uint TetherSect = 164u;
    private const uint TetherDyad = 171u;

    private const byte MapIdxRotationDir = 2;
    private const uint StateDirCw = 0x00020001u;
    private const uint StateDirCcw = 0x00200010u;
    private const uint StateSpawn = 0x00200010u;
    private const uint StateChargeUnrotated = 0x20001000u;
    private const uint StateRotateCw = 0x00400080u;
    private const uint StateRotateCcw = 0x01000200u;
    private const uint StateResolveUnrotated = 0x40000004u;
    private const uint StateResolveCw = 0x00080004u;
    private const uint StateResolveCcw = 0x04000004u;

    private const ulong LocalPlayerId = 268541932UL;
    private const ulong AllyId = 268541933UL;
    private const ulong BossEntityId = 1073753235UL;
    private const ulong HelperId1 = 1073753255UL;
    private const ulong HelperId2 = 1073753256UL;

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

    private static EncounterScriptLoadResult LoadZodiarkScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_zodiark_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t01zodiark", "scripts", "T01zodiarkEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"Zodiark script compile failed: {loaded.ErrorSummary}");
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

    private static PlayerSnapshot MakePlayer(Vector2 posXZ) => new(
        ObjectId: LocalPlayerId,
        JobId: JobId.Paladin,
        Level: 90,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRadians: 0f,
        CurrentHp: 296_796u,
        MaxHp: 296_796u,
        CurrentMp: 10_000u,
        MaxMp: 10_000u,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsDead: false,
        InCombat: true,
        CurrentTargetObjectId: BossEntityId)
    {
        Role = JobRole.Tank
    };

    private static EntitySnapshot MakeNpc(
        ulong objectId,
        uint dataId,
        Vector3 pos,
        CombatEntityCategory category = CombatEntityCategory.Friendly,
        bool isTargetable = false,
        bool isHostile = false,
        float hitboxRadius = 0.5f,
        bool isCasting = false,
        uint castActionId = 0u,
        long castRemainingMs = 0L,
        long castTotalMs = 0L,
        Vector3? castLocation = null) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: category,
        PositionYalms: pos,
        HitboxRadiusYalms: hitboxRadius,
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
        ObjectKind = category == CombatEntityCategory.PartyMember ? EntityObjectKind.Player : EntityObjectKind.BattleNpc,
        CastLocation = castLocation,
        CastTotalMs = isCasting ? castTotalMs : null
    };

    private static CombatFrame MakeFrame(
        long nowMs,
        ulong frameIndex,
        Vector2 playerXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events,
        PartyMemberSnapshot[]? party = null) => new()
    {
        Header = new CombatFrameHeader(nowMs, TerritoryZodiark, frameIndex),
        Player = MakePlayer(playerXZ),
        Entities = entities,
        Party = party ??
        [
            new PartyMemberSnapshot(0, LocalPlayerId, JobId.Paladin, 90, 296_796u, 296_796u, 10_000u, 10_000u, false)
            {
                Role = JobRole.Tank,
                PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
            }
        ],
        Statuses = Array.Empty<StatusSnapshot>(),
        Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
    };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIndex,
        Vector2 playerXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events,
        PartyMemberSnapshot[]? party = null)
    {
        var frame = MakeFrame(nowMs, frameIndex++, playerXZ, entities, events, party);
        var world = tracker.ProcessFrame(in frame, activeModule: module);
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return world.NowSec;
    }

    private static SolverResult SolveFromSink(EncounterMechanicSink sink, Vector2 playerPos, float nowSec)
    {
        var domain = WalkableDomain.FromArena(sink.ArenaBounds);
        var player = new SolverPlayerState
        {
            Position = playerPos,
            MoveSpeedYalmsPerSec = 6.0f,
            EffectiveGcdSec = 2.5f
        };
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var goal = sink.HasGoal ? sink.Goal : GoalSpec.None();
        return solver.Solve(workspace, in domain, sink.Hazards, in goal, in player, nowSec, in LiveUserLikeConfig);
    }

    private static EntitySnapshot[] BuildBossEntities(Vector3? h1Pos = null, Vector3? h2Pos = null)
    {
        var list = new List<EntitySnapshot>
        {
            MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 79f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 21f)
        };
        if (h1Pos is { } p1)
            list.Add(MakeNpc(HelperId1, HelperDataId, p1));
        if (h2Pos is { } p2)
            list.Add(MakeNpc(HelperId2, HelperDataId, p2));
        return [.. list];
    }

    private static void AssertPointClose(Vector2 expected, Vector2 actual, float tol = 0.05f)
    {
        Assert.InRange(MathF.Abs(expected.X - actual.X), 0f, tol);
        Assert.InRange(MathF.Abs(expected.Y - actual.Y), 0f, tol);
    }

    private static void AssertAngleEquivalent(float expectedRad, float actualRad, float tol = 0.01f)
    {
        var diff = MathF.Abs(MathF.Atan2(MathF.Sin(actualRad - expectedRad), MathF.Cos(actualRad - expectedRad)));
        Assert.InRange(diff, 0f, tol);
    }

    [Fact]
    public void RegisterOwnedIds_CoversAllParadigmAstralFlowTethersAndMarkers()
    {
        using var loaded = LoadZodiarkScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 100f), BuildBossEntities(), []);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();
            var ownedTethers = sink.EngineOwnedTetherIds.ToArray();

            Assert.Contains(AidParadigmRotated, ownedActions);
            Assert.Contains(AidParadigmUnrotated, ownedActions);
            Assert.Contains(AidAstralFlowCw1, ownedActions);
            Assert.Contains(AidAstralFlowCw2, ownedActions);
            Assert.Contains(AidAstralFlowCcw, ownedActions);
            Assert.Contains(AidBehemothResolve, ownedActions);
            Assert.Contains(AidSnakeResolve, ownedActions);
            Assert.Contains(26191u, ownedActions);
            Assert.Contains(26192u, ownedActions);
            Assert.Contains(AidAniaTankbuster, ownedActions);
            Assert.Contains(AidStyxStack, ownedActions);

            Assert.Contains(IconAnia, ownedIcons);
            Assert.Contains(IconStyx, ownedIcons);
            Assert.Contains(TetherSect, ownedTethers);
            Assert.Contains(TetherDyad, ownedTethers);

            // AutoHazardSensor 仍保留对 Esoteric / Astral Eclipse 的 Lumina Omen 自动规避。
            Assert.DoesNotContain(26570u, ownedActions);
            Assert.DoesNotContain(26571u, ownedActions);
            Assert.DoesNotContain(26572u, ownedActions);
            Assert.DoesNotContain(26573u, ownedActions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Paradigm1And3_UnrotatedBehemoth_PredictsExactCirclesClearsOnResolveAndSolvesSafeCorner()
    {
        using var loaded = LoadZodiarkScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var hitPos = new Vector2(98.92f, 102.95f);

            // 真实日志 P1：t=54.53s 26568 读条，t=58.62s MapEffect idx=9,12 刷出。
            Step(module, tracker, sink, 54_530L, ref frameIdx, hitPos, BuildBossEntities(),
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidParadigmUnrotated, 54_530L, 3, 1UL)]);
            var wSpawnSec = Step(module, tracker, sink, 58_620L, ref frameIdx, hitPos, BuildBossEntities(),
            [
                new CombatEvent(CombatEventKind.MapEffect, 0UL, StateSpawn, 58_620L, 4, 2UL, AuxiliaryValue: 9u),
                new CombatEvent(CombatEventKind.MapEffect, 0UL, StateSpawn, 58_620L, 4, 3UL, AuxiliaryValue: 12u)
            ]);

            Assert.Equal(2, sink.Hazards.Length);
            var spawnHazards = sink.Hazards.ToArray().OrderBy(h => h.Origin.X).ToArray();
            var spawnMeta = sink.HazardMeta.ToArray();
            Assert.All(spawnMeta, m => Assert.Equal(AidBehemothResolve, m.ActionId));
            Assert.All(spawnHazards, h =>
            {
                Assert.Equal(HazardKind.Circle, h.Kind);
                Assert.Equal(15f, h.Param1);
                // 延迟快照：不得在预览刚出现（58.62s）时就提前把 StartSec 设为 nowSec。
                Assert.True(h.StartSec >= h.EndSec - 0.5f);
                Assert.True(h.StartSec > wSpawnSec + 9.0f);
            });
            AssertPointClose(new Vector2(89.5f, 89.5f), spawnHazards[0].Origin);
            AssertPointClose(new Vector2(110.5f, 110.5f), spawnHazards[1].Origin);

            // 真实日志 P1 蓄力：t=64.58s 0x20001000 进入视界，求解器必须把玩家带出 (98.92, 102.95)。
            var wChargeSec = Step(module, tracker, sink, 64_580L, ref frameIdx, hitPos, BuildBossEntities(),
            [
                new CombatEvent(CombatEventKind.MapEffect, 0UL, StateChargeUnrotated, 64_580L, 4, 4UL, AuxiliaryValue: 9u),
                new CombatEvent(CombatEventKind.MapEffect, 0UL, StateChargeUnrotated, 64_580L, 4, 5UL, AuxiliaryValue: 12u)
            ]);
            Assert.Equal(2, sink.Hazards.Length);
            var solved = SolveFromSink(sink, hitPos, wChargeSec);
            Assert.True(solved.PlanNeedsMove);
            Assert.NotEqual(SolveTier.Unavoidable, solved.Tier);
            foreach (var h in sink.Hazards)
                Assert.True(h.SignedDistance(solved.TargetPoint) >= LiveUserLikeConfig.SafetyMarginYalms - 0.02f);

            // 真实日志 P1 结算：t=70.15s 两个 26566 ActionEffect 清除危险区。
            var resolveEntities = BuildBossEntities(new Vector3(110.5f, 0f, 110.5f), new Vector3(89.5f, 0f, 89.5f));
            Step(module, tracker, sink, 70_150L, ref frameIdx, hitPos, resolveEntities,
            [
                new CombatEvent(CombatEventKind.ActionEffect, HelperId1, AidBehemothResolve, 70_150L, 3, 6UL),
                new CombatEvent(CombatEventKind.ActionEffect, HelperId2, AidBehemothResolve, 70_150L, 3, 7UL)
            ]);
            Assert.Equal(0, sink.Hazards.Length);

            // 真实日志 P3：t=111.72s 26568，t=115.81s idx=11,12 -> SW (89.5,110.5) & SE (110.5,110.5)。
            Step(module, tracker, sink, 111_720L, ref frameIdx, new Vector2(100f, 100f), BuildBossEntities(),
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidParadigmUnrotated, 111_720L, 3, 8UL)]);
            Step(module, tracker, sink, 115_810L, ref frameIdx, new Vector2(100f, 100f), BuildBossEntities(),
            [
                new CombatEvent(CombatEventKind.MapEffect, 0UL, StateSpawn, 115_810L, 4, 9UL, AuxiliaryValue: 11u),
                new CombatEvent(CombatEventKind.MapEffect, 0UL, StateSpawn, 115_810L, 4, 10UL, AuxiliaryValue: 12u)
            ]);
            Assert.Equal(2, sink.Hazards.Length);
            var p3Hazards = sink.Hazards.ToArray().OrderBy(h => h.Origin.X).ToArray();
            AssertPointClose(new Vector2(89.5f, 110.5f), p3Hazards[0].Origin);
            AssertPointClose(new Vector2(110.5f, 110.5f), p3Hazards[1].Origin);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Paradigm2_UnrotatedSnake_PredictsEastEdgeRectsAndSolvesSafeLane()
    {
        using var loaded = LoadZodiarkScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var hitPos = new Vector2(99.23f, 97.92f);

            // 真实日志 P2：t=72.30s 26568，t=76.39s idx=20 -> (121,94.5) & (121,115.5) rot=-pi/2。
            Step(module, tracker, sink, 72_300L, ref frameIdx, hitPos, BuildBossEntities(),
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidParadigmUnrotated, 72_300L, 3, 1UL)]);
            Step(module, tracker, sink, 76_390L, ref frameIdx, hitPos, BuildBossEntities(),
                [new CombatEvent(CombatEventKind.MapEffect, 0UL, StateSpawn, 76_390L, 4, 2UL, AuxiliaryValue: 20u)]);

            Assert.Equal(2, sink.Hazards.Length);
            Assert.All(sink.HazardMeta.ToArray(), m => Assert.Equal(AidSnakeResolve, m.ActionId));
            var ordered = sink.Hazards.ToArray().OrderBy(h => h.Origin.Y).ToArray();
            Assert.All(ordered, h =>
            {
                Assert.Equal(HazardKind.Rect, h.Kind);
                Assert.Equal(42f, h.Param1);
                Assert.Equal(5.5f, h.Param2);
                AssertAngleEquivalent(-MathF.PI * 0.5f, h.FacingRadians);
            });
            AssertPointClose(new Vector2(121f, 94.5f), ordered[0].Origin);
            AssertPointClose(new Vector2(121f, 115.5f), ordered[1].Origin);

            // 真实日志 P2 蓄力：t=82.36s 求解器必须引导玩家离开 z=[89,100]。
            var wChargeSec = Step(module, tracker, sink, 82_360L, ref frameIdx, hitPos, BuildBossEntities(),
                [new CombatEvent(CombatEventKind.MapEffect, 0UL, StateChargeUnrotated, 82_360L, 4, 3UL, AuxiliaryValue: 20u)]);
            var solved = SolveFromSink(sink, hitPos, wChargeSec);
            Assert.True(solved.PlanNeedsMove);
            Assert.NotEqual(SolveTier.Unavoidable, solved.Tier);
            foreach (var h in sink.Hazards)
                Assert.True(h.SignedDistance(solved.TargetPoint) >= LiveUserLikeConfig.SafetyMarginYalms - 0.02f);

            // 真实日志 P2 瞬发结算：t=87.44s 两个 26567 ActionEffect 清除危险区。
            var resolveEntities = BuildBossEntities(new Vector3(121f, 0f, 115.5f), new Vector3(121f, 0f, 94.5f));
            Step(module, tracker, sink, 87_440L, ref frameIdx, hitPos, resolveEntities,
            [
                new CombatEvent(CombatEventKind.MapEffect, 0UL, StateResolveUnrotated, 87_350L, 4, 4UL, AuxiliaryValue: 20u),
                new CombatEvent(CombatEventKind.ActionEffect, HelperId1, AidSnakeResolve, 87_440L, 3, 5UL),
                new CombatEvent(CombatEventKind.ActionEffect, HelperId2, AidSnakeResolve, 87_440L, 3, 6UL)
            ]);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Theory]
    [InlineData(175_340L, new byte[] { 9, 10 }, StateDirCw, AidAstralFlowCw2, StateRotateCw, StateResolveCw, false, 110.5f, 89.5f, 0f, 110.5f, 110.5f, 0f)]
    [InlineData(249_640L, new byte[] { 18 }, StateDirCcw, AidAstralFlowCcw, StateRotateCcw, StateResolveCcw, true, 94.5f, 121f, MathF.PI, 115.5f, 121f, MathF.PI)]
    [InlineData(334_480L, new byte[] { 9, 12 }, StateDirCcw, AidAstralFlowCcw, StateRotateCcw, StateResolveCcw, false, 89.5f, 110.5f, 0f, 110.5f, 89.5f, 0f)]
    [InlineData(412_400L, new byte[] { 15 }, StateDirCw, AidAstralFlowCw1, StateRotateCw, StateResolveCw, true, 79f, 84.5f, MathF.PI * 0.5f, 79f, 105.5f, MathF.PI * 0.5f)]
    [InlineData(526_990L, new byte[] { 13 }, StateDirCcw, AidAstralFlowCcw, StateRotateCcw, StateResolveCcw, true, 79f, 94.5f, MathF.PI * 0.5f, 79f, 115.5f, MathF.PI * 0.5f)]
    public void AstralFlow_AllFiveLoggedRotations_MatchExactCoordsIdempotently(
        long startMs,
        byte[] mapIndices,
        uint dirState,
        uint astralFlowAid,
        uint rotateState,
        uint resolveState,
        bool isSnake,
        float expX1, float expZ1, float expRot1,
        float expX2, float expZ2, float expRot2)
    {
        using var loaded = LoadZodiarkScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var entities = BuildBossEntities();

            // 1) 范式 26559 开启旋转预期；旋转方向未知前不得发射未旋转危险区。
            Step(module, tracker, sink, startMs, ref frameIdx, new Vector2(100f, 100f), entities,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidParadigmRotated, startMs, 3, 1UL)]);
            var spawnEvents = mapIndices
                .Select((idx, i) => new CombatEvent(CombatEventKind.MapEffect, 0UL, StateSpawn, startMs + 3_920L, 4, (ulong)(10 + i), AuxiliaryValue: idx))
                .ToArray();
            Step(module, tracker, sink, startMs + 3_920L, ref frameIdx, new Vector2(100f, 100f), entities, spawnEvents);
            Assert.Equal(0, sink.Hazards.Length);

            // 2) MapEffect(idx=2) 与 CastStarted(astralFlowAid) 同帧到达，只能应用一次旋转。
            Step(module, tracker, sink, startMs + 8_160L, ref frameIdx, new Vector2(100f, 100f), entities,
            [
                new CombatEvent(CombatEventKind.MapEffect, 0UL, dirState, startMs + 8_150L, 4, 20UL, AuxiliaryValue: MapIdxRotationDir),
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, astralFlowAid, startMs + 8_160L, 3, 21UL)
            ]);
            Assert.Equal(2, sink.Hazards.Length);
            Assert.All(sink.HazardMeta.ToArray(), m => Assert.Equal(isSnake ? AidSnakeResolve : AidBehemothResolve, m.ActionId));
            Assert.All(sink.Hazards.ToArray(), h => Assert.True(h.StartSec >= h.EndSec - 0.5f));

            // 3) 后续旋转动画与结算 MapEffect 必须保持幂等（严禁二次旋转）。
            var rotEvents = mapIndices
                .Select((idx, i) => new CombatEvent(CombatEventKind.MapEffect, 0UL, rotateState, startMs + 18_200L, 4, (ulong)(30 + i), AuxiliaryValue: idx))
                .ToArray();
            Step(module, tracker, sink, startMs + 18_200L, ref frameIdx, new Vector2(100f, 100f), entities, rotEvents);
            var resEvents = mapIndices
                .Select((idx, i) => new CombatEvent(CombatEventKind.MapEffect, 0UL, resolveState, startMs + 23_900L, 4, (ulong)(40 + i), AuxiliaryValue: idx))
                .ToArray();
            Step(module, tracker, sink, startMs + 23_900L, ref frameIdx, new Vector2(100f, 100f), entities, resEvents);

            Assert.Equal(2, sink.Hazards.Length);
            var ordered = sink.Hazards.ToArray().OrderBy(h => h.Origin.X).ThenBy(h => h.Origin.Y).ToArray();
            AssertPointClose(new Vector2(expX1, expZ1), ordered[0].Origin);
            AssertPointClose(new Vector2(expX2, expZ2), ordered[1].Origin);
            if (isSnake)
            {
                AssertAngleEquivalent(expRot1, ordered[0].FacingRadians);
                AssertAngleEquivalent(expRot2, ordered[1].FacingRadians);
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void AniaTankbusterAndStyxStack_HandleSoloTankAndPartyAllyCleanly()
    {
        using var loaded = LoadZodiarkScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            // 单刷坦克被点名 218（悲伤 27490）：登记坦克死刑目标且不生成自我躲避圈。
            var tbEntities = new[]
            {
                MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 79f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 21f),
                MakeNpc(HelperId2, HelperDataId, new Vector3(100f, 0f, 79f), isCasting: true, castActionId: AidAniaTankbuster, castRemainingMs: 4700L, castTotalMs: 4700L, castLocation: new Vector3(106.584f, 0f, 91.051f))
            };
            Step(module, tracker, sink, 26_750L, ref frameIdx, new Vector2(98.58f, 94.15f), tbEntities,
            [
                new CombatEvent(CombatEventKind.Headmarker, LocalPlayerId, IconAnia, 26_750L, 4, 1UL, TargetObjectId: LocalPlayerId),
                new CombatEvent(CombatEventKind.CastStarted, HelperId2, AidAniaTankbuster, 26_760L, 3, 2UL, TargetObjectId: LocalPlayerId)
            ]);
            Assert.Contains(LocalPlayerId, sink.ActiveTankBusterTargetIds.ToArray());
            Assert.Equal(0, sink.Hazards.Length);

            // 队友被点名 218（悲伤 27490）：本地玩家应看到队友脚下 3y 圆形死刑躲避圈且归属 27490。
            module.ResetRun();
            tracker.Reset();
            var allyPos = new Vector2(102f, 100f);
            EntitySnapshot[] entitiesWithAlly =
            [
                MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 79f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 21f),
                MakeNpc(AllyId, 0u, new Vector3(allyPos.X, 0f, allyPos.Y), CombatEntityCategory.PartyMember, isTargetable: true)
            ];
            PartyMemberSnapshot[] party2 =
            [
                new PartyMemberSnapshot(0, LocalPlayerId, JobId.Paladin, 90, 296_796u, 296_796u, 10_000u, 10_000u, false) { Role = JobRole.Tank, PositionYalms = new Vector3(100f, 0f, 100f) },
                new PartyMemberSnapshot(1, AllyId, JobId.Warrior, 90, 250_000u, 250_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, PositionYalms = new Vector3(allyPos.X, 0f, allyPos.Y) }
            ];
            Step(module, tracker, sink, 30_000L, ref frameIdx, new Vector2(100f, 100f), entitiesWithAlly,
                [new CombatEvent(CombatEventKind.Headmarker, AllyId, IconAnia, 30_000L, 4, 3UL, TargetObjectId: AllyId)],
                party: party2);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(3f, sink.Hazards[0].Param1);
            Assert.Equal(AidAniaTankbuster, sink.HazardMeta[0].ActionId);

            // 单刷坦克被点名 316（仇恨 26588 五连分摊）：不生成自我躲避圈。
            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 97_140L, ref frameIdx, new Vector2(115.1f, 98.05f), BuildBossEntities(),
                [new CombatEvent(CombatEventKind.Headmarker, LocalPlayerId, IconStyx, 97_140L, 4, 4UL, TargetObjectId: LocalPlayerId)]);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Reset_ClearsPendingRotationAndActiveHazards()
    {
        using var loaded = LoadZodiarkScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(100f, 100f), BuildBossEntities(),
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidParadigmUnrotated, 10_000L, 3, 1UL)]);
            Step(module, tracker, sink, 14_000L, ref frameIdx, new Vector2(100f, 100f), BuildBossEntities(),
                [new CombatEvent(CombatEventKind.MapEffect, 0UL, StateSpawn, 14_000L, 4, 2UL, AuxiliaryValue: 20u)]);
            Assert.Equal(2, sink.Hazards.Length);

            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 15_000L, ref frameIdx, new Vector2(100f, 100f), BuildBossEntities(), []);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
