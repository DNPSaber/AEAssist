using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// GitHub Issue #345 终结之战（The Final Day, Territory 997）回归测试：
/// 复现 5 个小头（13557）落地后（26183）释放无读条扩散黑水（26184 + 状态 1749）的真实坐标与时序，
/// 验证危险区提交（供 2D 雷达与求解器识别）、边缘安全区求解、状态 2056 结束清理以及全场审计补齐的归属 ID。
/// </summary>
public sealed class Issue345FinalDayRegressionTests
{
    private const uint TerritoryFinalDay = 997u;
    private const uint BossDataId = 13555u;
    private const uint HeadDataId = 13557u;
    private const uint HelperDataId = 9020u;
    private const uint AidEkstasis = 26181u;
    private const uint AidEkstasisSpawn = 26183u;
    private const uint AidEkstasisExpand = 26184u;
    private const uint AidPoison = 26188u;
    private const uint SidAreaOfInfluenceUp = 1749u;
    private const uint SidHeadActive = 2056u;

    private const ulong LocalPlayerId = 268547337UL;
    private const ulong BossEntityId = 1073755070UL;

    private static readonly (ulong HeadId, ulong HelperId, Vector3 Pos)[] FiveHeads =
    [
        (1073755530UL, 1073755539UL, new Vector3(100.0f, 0f, 100.0f)),
        (1073755531UL, 1073755538UL, new Vector3(91.5f, 0f, 91.5f)),
        (1073755532UL, 1073755537UL, new Vector3(91.5f, 0f, 108.5f)),
        (1073755533UL, 1073755536UL, new Vector3(108.5f, 0f, 108.5f)),
        (1073755534UL, 1073755535UL, new Vector3(108.5f, 0f, 91.5f)),
    ];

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

    private static EncounterScriptLoadResult LoadFinalDayScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_finalday_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t03endsinger", "scripts", "T03endsingerEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"Final Day script compile failed: {loaded.ErrorSummary}");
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

    private static PlayerSnapshot MakePlayer(Vector3 pos) => new(
        ObjectId: LocalPlayerId,
        JobId: JobId.Machinist,
        Level: 90,
        PositionYalms: pos,
        FacingRadians: 0f,
        CurrentHp: 60_000u,
        MaxHp: 60_000u,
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
        Role = JobRole.RangedDps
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
        Vector3? castLocation = null) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: isHostile ? CombatEntityCategory.Hostile : CombatEntityCategory.Friendly,
        PositionYalms: pos,
        HitboxRadiusYalms: isTargetable ? 20.0f : (dataId == HeadDataId ? 2.4f : 0.5f),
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
        CastLocation = castLocation,
        CastTotalMs = isCasting ? castTotalMs : null
    };

    private static CombatFrame MakeFrame(
        long nowMs,
        ulong frameIndex,
        Vector3 playerPos,
        EntitySnapshot[] entities,
        CombatEvent[] events) => new()
    {
        Header = new CombatFrameHeader(nowMs, TerritoryFinalDay, frameIndex),
        Player = MakePlayer(playerPos),
        Entities = entities,
        Party = new[]
        {
            new PartyMemberSnapshot(0, LocalPlayerId, JobId.Machinist, 90, 60_000u, 60_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.RangedDps,
                PositionYalms = playerPos
            }
        },
        Statuses = Array.Empty<StatusSnapshot>(),
        Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
    };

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

    private static EntitySnapshot[] BuildStandardEntities()
    {
        var list = new List<EntitySnapshot>
        {
            MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 80f), isTargetable: true, isHostile: true)
        };
        foreach (var (headId, helperId, pos) in FiveHeads)
        {
            list.Add(MakeNpc(headId, HeadDataId, pos));
            list.Add(MakeNpc(helperId, HelperDataId, pos));
        }
        return list.ToArray();
    }

    [Fact]
    public void EkstasisFiveHeadsEmitsExpandingPoolsAndSolverReachesCardinalSafeEdge()
    {
        using var loaded = LoadFinalDayScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var entities = BuildStandardEntities();

            // 真实战斗日志中躲完 26182 后玩家所在坐标 (107.269, 99.577)
            var playerPos = new Vector3(107.269f, 0f, 99.577f);

            // t=243.609s: 5 个小头 (13557) 触发瞬发 26183
            var spawnEvents = new CombatEvent[FiveHeads.Length];
            for (var i = 0; i < FiveHeads.Length; i++)
                spawnEvents[i] = new CombatEvent(CombatEventKind.ActionEffect, FiveHeads[i].HeadId, AidEkstasisSpawn, 243_609L, 3, (ulong)(i + 1));

            var frameSpawn = MakeFrame(243_609L, 1UL, playerPos, entities, spawnEvents);
            var worldSpawn = tracker.ProcessFrame(in frameSpawn, activeModule: module);
            sink.BeginFrame(worldSpawn.NowSec);
            module.Update(in worldSpawn);
            module.Emit(in worldSpawn, sink);

            Assert.Equal(5, sink.Hazards.Length);
            Assert.All(sink.Hazards.ToArray(), h =>
            {
                Assert.Equal(HazardKind.Circle, h.Kind);
                Assert.Equal(13.0f, h.Param1);
            });
            Assert.All(sink.HazardMeta.ToArray(), m => Assert.Equal(AidEkstasisExpand, m.ActionId));
            Assert.Contains(AidEkstasis, sink.EngineOwnedActionIds.ToArray());
            Assert.Contains(AidEkstasisSpawn, sink.EngineOwnedActionIds.ToArray());
            Assert.Contains(AidEkstasisExpand, sink.EngineOwnedActionIds.ToArray());

            // 求解器必须在 26184 首跳前就将玩家引导至外圈正点安全区
            var preResult = SolveFromSink(sink, new Vector2(playerPos.X, playerPos.Z), worldSpawn.NowSec);
            Assert.True(preResult.PlanNeedsMove, "Solver must proactively move out of upcoming 5-head expanding dark-water pools.");
            Assert.NotEqual(SolveTier.Unavoidable, preResult.Tier);
            foreach (var h in sink.Hazards)
            {
                var sdf = h.SignedDistance(preResult.TargetPoint);
                Assert.True(sdf >= LiveUserLikeConfig.SafetyMarginYalms - 0.02f,
                    $"Target {preResult.TargetPoint} must clear pool at {h.Origin} (sdf={sdf:F2}y).");
            }
            Assert.True(Vector2.Distance(preResult.TargetPoint, new Vector2(100f, 100f)) > 17.5f,
                $"Expected cardinal outer-edge safe point, got {preResult.TargetPoint}.");

            // t=248.175s: 5 个辅助实体 (9020) 首跳 26184，应原地合并而非翻倍成 10 个危险区
            var tick0Events = new CombatEvent[FiveHeads.Length];
            for (var i = 0; i < FiveHeads.Length; i++)
                tick0Events[i] = new CombatEvent(CombatEventKind.ActionEffect, FiveHeads[i].HelperId, AidEkstasisExpand, 248_175L, 3, (ulong)(20 + i));
            var frameTick0 = MakeFrame(248_175L, 2UL, playerPos, entities, tick0Events);
            var worldTick0 = tracker.ProcessFrame(in frameTick0, activeModule: module);
            sink.BeginFrame(worldTick0.NowSec);
            module.Update(in worldTick0);
            module.Emit(in worldTick0, sink);

            Assert.Equal(5, sink.Hazards.Length);
            var tick0Sec = worldTick0.NowSec;
            Assert.All(sink.Hazards.ToArray(), h => Assert.True(h.StartSec <= tick0Sec + 0.01f));

            // t=249.204s: 状态 1749（扩大技能效果范围）上叠层，依然保持 5 个合并危险区
            var statusEvents = new CombatEvent[FiveHeads.Length];
            for (var i = 0; i < FiveHeads.Length; i++)
                statusEvents[i] = new CombatEvent(CombatEventKind.StatusApplied, 0UL, SidAreaOfInfluenceUp, 249_204L, 2, (ulong)(40 + i), TargetObjectId: FiveHeads[i].HelperId, AuxiliaryValue: 1u);
            var frameStatus = MakeFrame(249_204L, 3UL, playerPos, entities, statusEvents);
            var worldStatus = tracker.ProcessFrame(in frameStatus, activeModule: module);
            sink.BeginFrame(worldStatus.NowSec);
            module.Update(in worldStatus);
            module.Emit(in worldStatus, sink);

            Assert.Equal(5, sink.Hazards.Length);

            // t=262.109s: Boss 先移除 2056 不应误清 5 个小头；小头移除 2056 后应立即清空全部 5 个危险区
            var bossClearFrame = MakeFrame(262_000L, 4UL, playerPos, entities,
                [new CombatEvent(CombatEventKind.StatusRemoved, 0UL, SidHeadActive, 262_000L, 2, 60UL, TargetObjectId: BossEntityId, AuxiliaryValue: 0u)]);
            var worldBossClear = tracker.ProcessFrame(in bossClearFrame, activeModule: module);
            sink.BeginFrame(worldBossClear.NowSec);
            module.Update(in worldBossClear);
            module.Emit(in worldBossClear, sink);
            Assert.Equal(5, sink.Hazards.Length);

            var clearEvents = new CombatEvent[FiveHeads.Length];
            for (var i = 0; i < FiveHeads.Length; i++)
                clearEvents[i] = new CombatEvent(CombatEventKind.StatusRemoved, 0UL, SidHeadActive, 262_109L, 2, (ulong)(70 + i), TargetObjectId: FiveHeads[i].HeadId, AuxiliaryValue: 0u);
            var frameClear = MakeFrame(262_109L, 5UL, playerPos, entities, clearEvents);
            var worldClear = tracker.ProcessFrame(in frameClear, activeModule: module);
            sink.BeginFrame(worldClear.NowSec);
            module.Update(in worldClear);
            module.Emit(in worldClear, sink);

            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void EkstasisExpandingPoolsMidMechanicEntryViaStatus1749StillAvoidsAndExpiresAfter14Ticks()
    {
        using var loaded = LoadFinalDayScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var entities = BuildStandardEntities();
            var playerPos = new Vector3(107.269f, 0f, 99.577f);

            // 模拟错过 26183 后直接收到 5 个辅助实体的 1749 状态
            var events = new CombatEvent[FiveHeads.Length];
            for (var i = 0; i < FiveHeads.Length; i++)
                events[i] = new CombatEvent(CombatEventKind.StatusApplied, 0UL, SidAreaOfInfluenceUp, 249_204L, 2, (ulong)(i + 1), TargetObjectId: FiveHeads[i].HelperId, AuxiliaryValue: 1u);

            var frame = MakeFrame(249_204L, 1UL, playerPos, entities, events);
            var world = tracker.ProcessFrame(in frame, activeModule: module);
            sink.BeginFrame(world.NowSec);
            module.Update(in world);
            module.Emit(in world, sink);

            Assert.Equal(5, sink.Hazards.Length);
            var res = SolveFromSink(sink, new Vector2(playerPos.X, playerPos.Z), world.NowSec);
            Assert.True(res.PlanNeedsMove);
            Assert.True(Vector2.Distance(res.TargetPoint, new Vector2(100f, 100f)) > 17.5f,
                $"Expected cardinal outer-edge safe point, got {res.TargetPoint}.");
            foreach (var h in sink.Hazards)
                Assert.True(h.SignedDistance(res.TargetPoint) >= LiveUserLikeConfig.SafetyMarginYalms - 0.02f);

            // 连续 14 次间隔 > 0.5s 的 26184 结算后自动清除
            var frameIdx = 2UL;
            for (var tick = 0; tick < 14; tick++)
            {
                var nowMs = 249_300L + tick * 1_070L;
                var tickEvents = new CombatEvent[FiveHeads.Length];
                for (var i = 0; i < FiveHeads.Length; i++)
                    tickEvents[i] = new CombatEvent(CombatEventKind.ActionEffect, FiveHeads[i].HelperId, AidEkstasisExpand, nowMs, 3, (ulong)(100 + tick * 10 + i));
                var f = MakeFrame(nowMs, frameIdx++, playerPos, entities, tickEvents);
                var w = tracker.ProcessFrame(in f, activeModule: module);
                sink.BeginFrame(w.NowSec);
                module.Update(in w);
                module.Emit(in w, sink);
            }

            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void T03EndsingerOwnsAuditRaidwidesAndPoisonCasts()
    {
        using var loaded = LoadFinalDayScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();

            var playerPos = new Vector3(100f, 0f, 100f);
            var casterPos = new Vector3(96.51f, 0f, 102.23f);
            EntitySnapshot[] entities =
            [
                MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 80f), isTargetable: true, isHostile: true),
                MakeNpc(1073755269UL, 13562u, casterPos, isCasting: true, castActionId: AidPoison, castRemainingMs: 1700L, castTotalMs: 1700L, castLocation: casterPos)
            ];
            var frame = MakeFrame(99_702L, 1UL, playerPos, entities,
                [new CombatEvent(CombatEventKind.CastStarted, 1073755269UL, AidPoison, 99_702L, 3, 1UL)]);
            var world = tracker.ProcessFrame(in frame, activeModule: module);
            sink.BeginFrame(world.NowSec);
            module.Update(in world);
            module.Emit(in world, sink);

            Assert.Single(sink.Hazards.ToArray());
            Assert.Equal(AidPoison, sink.HazardMeta[0].ActionId);
            Assert.Equal(6.0f, sink.Hazards[0].Param1);

            var owned = sink.EngineOwnedActionIds.ToArray();
            Assert.Contains(26618u, owned);
            Assert.Contains(26187u, owned);
            Assert.Contains(26208u, owned);
            Assert.Contains(26209u, owned);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }
}
